using System;
using System.Collections.Generic;
using MmorpgClient.Audio;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.UI.Ugui.Tweening;
using UnityEngine;
using MmorpgClient.Game.Battle.Presentation;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 回合演出驱动(turn-battle-presentation.md §3 BattlePresenter):
    /// TurnPlan 的拍序列由 <see cref="BattleSequencer"/> 计时,本类把每一拍翻译成
    /// BattleUnitView 动作 + BattleFxPlayer 特效 + DamageNumberPool 数字 + 震屏/顿帧,并产出战斗记录行。
    ///
    ///  - Attack 拍:出手者冲到目标前 → 命中帧:目标 PlayHit + 伤害数字 + 命中特效(slash_arc/hit_star)→ 回位;
    ///  - Cast 拍:出手者 PlayCast → 释放:技能特效(BattleArtCatalog.FxForSkill)覆盖所有目标(并行),
    ///    特效命中帧全部目标同一拍飙血;Heal → heal_ring;BuffAdd → buff_rise + 图标入场;Miss → 闪避 + "闪";
    ///  - Death → PlayDeath(death_dissolve);Mana → 蓝条缓动;Defend → 护盾闪金;Flee → 冲出/缩回;
    ///  - 暴击:数字放大 1.3(DamageNumberLayout.CritScale)+ 顿帧 0.08s(BattleHitStop)+ 震屏 6px(BattleCameraFx);
    ///  - BuffTick:无 buff 表可查,按 target_health_after 与单位当前 HP 比较决定回血(heal_ring + 绿 "+N")还是掉血;
    ///  - SpeedScale 同步写入 <see cref="BattleTempo"/>:拍时长、单位动作、多段错拍、特效帧率、数字寿命同倍率缩放;
    ///  - Skip():剩余拍只落终态(HP/MP/死亡),供 BattleScreen 在演出预算不足(PlaybackBudget)时调用;
    ///    Abort():复位所有 tween/飘字/特效/残影/舞台位移(观战抢占/断线)。
    /// 播完 OnFinished(由 BattleScreen 转给 BattleUiRoot → AckTurnPlayed);本类不碰 BattleClient。
    /// </summary>
    public sealed class BattlePresenter
    {
        /// <summary>自动战斗时的基础播放倍率(spec §3:1.5-2.0;预算不足时由 PlaybackBudget 再往上压)。</summary>
        public const float AutoBattleSpeed = 1.5f;
        public const float SingleTargetFxSize = 300f;
        public const float MultiTargetFxSize = 380f;
        /// <summary>多段攻击每段错开的秒数。</summary>
        public const float MultiHitStagger = 0.12f;
        private const string MirrorRingFxId = "mirror_cast_ring";

        public event Action OnFinished;
        public event Action OnAborted;
        /// <summary>(beat, index) 拍开始(HUD 高亮行动预告)。</summary>
        public event Action<Beat, int> OnBeatStarted;
        /// <summary>战斗记录行。</summary>
        public event Action<string> OnLog;
        /// <summary>(actorId, hp) 播放中 HP 变化(右上角色卡同步)。</summary>
        public event Action<ulong, ulong> OnHealthChanged;
        /// <summary>(actorId, mp) 播放中 MP 变化。</summary>
        public event Action<ulong, ulong> OnManaChanged;

        public BattleFxPlayer Fx { get; }
        public DamageNumberPool Numbers { get; }
        /// <summary>残影池(舞台层,单位注入后冲刺/逃跑用)。</summary>
        public BattleAfterimagePool Ghosts { get; }
        public BattleCameraFx Camera { get; }
        public bool IsPlaying => _sequencer.IsRunning;
        public Beat CurrentBeat => _sequencer.CurrentBeat;

        /// <summary>播放倍率:拍序列与全部表现(BattleTempo)同步缩放。</summary>
        public float SpeedScale
        {
            get => _sequencer.SpeedScale;
            set
            {
                _sequencer.SpeedScale = value;
                BattleTempo.Speed = _sequencer.SpeedScale;
            }
        }

        private readonly MonoBehaviour _runner;
        private readonly RectTransform _overlayLayer;
        private readonly Func<ulong, BattleUnitView> _resolveView;
        private readonly Func<IEnumerable<BattleUnitView>> _allViews;
        private readonly Func<ulong, string> _resolveName;
        private readonly BattleSequencer _sequencer = new BattleSequencer();
        private readonly List<GameObject> _transient = new List<GameObject>();
        private readonly object _token = new object();
        private bool _fastForward;
        private CastPresentation _pendingCast;

        private sealed class CastPresentation
        {
            public Beat Beat;
            public int RemainingImpacts;
        }

        public BattlePresenter(MonoBehaviour runner, RectTransform stageRoot, RectTransform fxLayer,
            RectTransform numberLayer, RectTransform overlayLayer,
            Func<ulong, BattleUnitView> resolveView, Func<IEnumerable<BattleUnitView>> allViews, Func<ulong, string> resolveName,
            RectTransform shakeRoot = null)
        {
            _runner = runner;
            _overlayLayer = overlayLayer;
            _resolveView = resolveView;
            _allViews = allViews;
            _resolveName = resolveName;
            Fx = new BattleFxPlayer(fxLayer);
            Numbers = new DamageNumberPool(numberLayer);
            Ghosts = new BattleAfterimagePool(stageRoot);
            // 震屏作用在 shakeRoot(舞台+特效+名牌+数字的共同父节点),没给就只震舞台层
            Camera = new BattleCameraFx(shakeRoot != null ? shakeRoot : stageRoot);

            _sequencer.OnBeatStart += HandleBeatStart;
            _sequencer.OnBeatEnd += HandleBeatEnd;
            _sequencer.OnFinished += () => OnFinished?.Invoke();
            _sequencer.OnAborted += () => OnAborted?.Invoke();
            _sequencer.CanEndBeat = beat => _pendingCast == null || !ReferenceEquals(_pendingCast.Beat, beat);
        }

        // ── 播放控制 ─────────────────────────────────────────

        /// <summary>开始播放一回合(空计划立即 OnFinished)。</summary>
        public void Play(TurnPlan plan)
        {
            PreparePlan(plan);
            _fastForward = false;
            PresentArtifactAndSeasonSealTriggers(plan);
            _sequencer.Run(plan);
        }

        /// <summary>播放本回合内触发的永久法宝与单槽赛季印战报与飘字（按 SeasonSealId 与永久法宝严格分通道）。</summary>
        private void PresentArtifactAndSeasonSealTriggers(TurnPlan plan)
        {
            if (plan == null || plan.ArtifactEvents == null || plan.ArtifactEvents.Count == 0) return;
            for (int i = 0; i < plan.ArtifactEvents.Count; ++i)
            {
                var ev = plan.ArtifactEvents[i].Input;
                bool isSeasonSeal = ev.SeasonSealId != 0u && ev.ArtifactItemId == 0UL;
                string label = isSeasonSeal
                    ? MmorpgClient.Game.Season.SeasonModels.FormatSeasonSealTriggerText(
                        ev.SeasonSealId, ev.ArtifactEffectId, ev.Value)
                    : MmorpgClient.Game.Season.SeasonModels.FormatArtifactTriggerText(
                        ev.ArtifactEffectId, ev.Value);
                ulong ownerId = ev.SourceId != 0UL ? ev.SourceId : ev.TargetId;
                Log(ownerId != 0UL ? $"{Name(ownerId)} {label}" : label);
                var view = ownerId != 0UL ? _resolveView(ownerId) : null;
                if (view != null)
                {
                    bool isResonance = isSeasonSeal && ev.ArtifactEffectId >= 101u && ev.ArtifactEffectId <= 108u;
                    Color tint = isResonance
                        ? new Color(1f, 0.90f, 0.48f, 1f)
                        : isSeasonSeal
                            ? new Color(0.56f, 0.94f, 0.74f, 1f)
                            : new Color(1f, 0.88f, 0.44f, 1f);
                    view.SpawnFloatText(label, tint, true);
                }
            }
        }

        /// <summary>Include authored clip lengths before the screen computes its deadline budget.</summary>
        public void PreparePlan(TurnPlan plan)
        {
            if (plan == null) return;
            foreach (var beat in plan.Beats)
            {
                var actor = _resolveView(beat.ActorId);
                string action = beat.Kind == BeatKind.Attack ? "attack" :
                    beat.Kind == BeatKind.Cast || beat.Kind == BeatKind.Item ? "cast" : null;
                if (action != null && actor != null)
                    beat.DurationSeconds = Mathf.Max(beat.DurationSeconds, actor.ActionDurationSeconds(action) + 0.03f);
                float impact = action != null && actor != null ? actor.ActionEventDelaySeconds(action) : 0f;
                if (action == "cast" && actor != null)
                {
                    if (IsMirrorCast(beat))
                    {
                        var ring = BattleArtCatalog.LoadFx(MirrorRingFxId);
                        if (ring != null)
                            beat.DurationSeconds = Mathf.Max(beat.DurationSeconds, impact + ring.DurationSeconds + .03f);
                    }
                    if (UsesCastImpact(beat))
                    {
                        var presentation = BattleArtCatalog.ResolveSkillFxForActor(actor.LastState, beat.SkillId, false);
                        float lead = !string.IsNullOrEmpty(presentation.ProjectileFxId) ? presentation.FlightSeconds :
                            !string.IsNullOrEmpty(presentation.TelegraphFxId) ? presentation.TelegraphSeconds : 0f;
                        impact += Mathf.Max(0f, lead);
                        var fx = BattleArtCatalog.LoadFx(presentation.FxId);
                        if (fx?.Count > 0)
                        {
                            // The next beat must also leave room for the authored tail of the impact.
                            beat.DurationSeconds = Mathf.Max(beat.DurationSeconds, impact + fx.DurationSeconds + .03f);
                            impact += Mathf.Clamp(presentation.HitFrame, 0, fx.Count - 1) /
                                (fx.Fps > 0f ? fx.Fps : BattleFxPlayer.DefaultFps);
                        }
                    }
                }
                var segments = new Dictionary<ulong, int>();
                foreach (var target in beat.Targets)
                {
                    segments.TryGetValue(target.ActorId, out int segment);
                    segments[target.ActorId] = segment + 1;
                    var view = _resolveView(target.ActorId);
                    float reaction = target.Effect == TargetEffect.Miss ? .3f :
                        view != null && (target.Effect == TargetEffect.Damage || target.Effect == TargetEffect.Block ||
                            target.Effect == TargetEffect.Tick) ? view.ActionDurationSeconds("hit") : 0f;
                    beat.DurationSeconds = Mathf.Max(beat.DurationSeconds,
                        impact + segment * MultiHitStagger + reaction + .03f);
                }
            }
        }

        /// <summary>跳过剩余表现:剩余拍只落终态。</summary>
        public void Skip()
        {
            if (!_sequencer.IsRunning) return;
            _fastForward = true;
            var views = _allViews?.Invoke();
            if (views != null) foreach (var view in views) view?.StopAction();
            ClearTransient();
            _sequencer.Skip();
        }

        /// <summary>静默终止并复位一切表现(观战抢占/断线/关屏)。</summary>
        public void Abort()
        {
            _fastForward = false;
            _sequencer.Abort();
            ClearTransient();
            ResetViews();
        }

        public void Dispose()
        {
            Abort();
            Fx.Dispose();
            Numbers.Dispose();
            Ghosts.Dispose();
        }

        /// <summary>只清演出残留(特效/数字/残影/一次性覆盖层/震屏),不动单位状态。</summary>
        public void ClearTransient()
        {
            _pendingCast = null;
            RealtimeTween.Kill(_token);
            BattleHitStop.Reset();
            Fx.Clear();
            Numbers.Clear();
            Ghosts.Clear();
            Camera.Reset();
            foreach (var go in _transient)
            {
                if (go == null) continue;
                RealtimeTween.Kill(go);
                DestroyPresentationObject(go);
            }
            _transient.Clear();
        }

        private void ResetViews()
        {
            var views = _allViews?.Invoke();
            if (views == null) return;
            foreach (var view in views) view?.ResetVisual();
        }

        // ── 开场 / 收尾 ──────────────────────────────────────

        /// <summary>开场:入场插画淡出、边缘云框淡入淡出、每个单位脚下出生光环展开。</summary>
        public void PlayEntrance(IEnumerable<BattleUnitView> views)
        {
            if (_overlayLayer == null) return;
            // The accepted entrance painting is a brief visual transition only.
            // It never gates protocol updates, turn playback, or player input.
            var illustration = BattleArtCatalog.LoadSprite(BattleArtCatalog.EntryLoadingPath);
            if (illustration != null)
            {
                var image = QdaoUguiFactory.CreateImage("EntryIllustration", _overlayLayer,
                    0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight, illustration);
                image.preserveAspect = true;
                image.raycastTarget = false;
                var go = image.gameObject;
                _transient.Add(go);
                RealtimeTween.To(1f, 0f, 0.45f).SetDelay(0.35f).SetEase(RealtimeEase.QuadInOut)
                    .SetIgnoreEngineTimeScale(true).SetTarget(go)
                    .OnUpdate((RealtimeTweenCallback1)(t =>
                    {
                        if (go == null) { RealtimeTween.Kill(go); return; }
                        image.color = new Color(1f, 1f, 1f, t.Value.x);
                    }))
                    .OnComplete((RealtimeTweenCallback)(() => DestroyTransient(go)));
            }
            var clouds = BattleArtCatalog.LoadEntryClouds();
            if (clouds != null)
            {
                float w = QdaoUguiTheme.DesignWidth, h = QdaoUguiTheme.DesignHeight;
                // Keep the full-viewport edge frame registered to the viewport.
                var image = QdaoUguiFactory.CreateImage("EntryClouds", _overlayLayer, 0f, 0f, w, h, clouds);
                image.preserveAspect = true;
                image.color = new Color(1f, 1f, 1f, 0f);
                image.raycastTarget = false;
                var go = image.gameObject;
                _transient.Add(go);
                RealtimeTween.To(0f, 1f, 1.3f).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true).SetTarget(go)
                    .OnUpdate((RealtimeTweenCallback1)(t =>
                    {
                        if (go == null) { RealtimeTween.Kill(go); return; }
                        image.color = new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Sin(Mathf.PI * t.Value.x)));
                    }))
                    .OnComplete((RealtimeTweenCallback)(() => DestroyTransient(go)));
            }

            if (views == null) return;
            int index = 0;
            foreach (var view in views)
            {
                if (view == null) continue;
                var ring = BattleArtCatalog.LoadSpawnRing(view.TeamIsMine);
                if (ring == null) continue;
                float size = 300f * Mathf.Max(0.6f, view.Scale);
                var foot = view.FootPosition;
                var image = QdaoUguiFactory.CreateImage("SpawnRing", _overlayLayer, foot.x - size * 0.5f, foot.y - size * 0.25f, size, size * 0.5f, ring);
                image.preserveAspect = false;
                image.raycastTarget = false;
                var rect = image.rectTransform;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition += new Vector2(size * 0.5f, -size * 0.25f);
                rect.localScale = Vector3.zero;
                var go = image.gameObject;
                _transient.Add(go);
                float delay = 0.25f + 0.05f * index++;
                RealtimeTween.To(0f, 1f, 0.45f).SetDelay(delay).SetEase(RealtimeEase.BackOut).SetIgnoreEngineTimeScale(true).SetTarget(go)
                    .OnUpdate((RealtimeTweenCallback1)(t =>
                    {
                        if (go == null) { RealtimeTween.Kill(go); return; }
                        rect.localScale = new Vector3(t.Value.x, t.Value.x, 1f);
                    }))
                    .OnComplete((RealtimeTweenCallback)(() =>
                    {
                        if (go == null) return;
                        RealtimeTween.To(1f, 0f, 0.5f).SetDelay(0.35f).SetEase(RealtimeEase.QuadIn).SetIgnoreEngineTimeScale(true).SetTarget(go)
                            .OnUpdate((RealtimeTweenCallback1)(t2 =>
                            {
                                if (go == null) { RealtimeTween.Kill(go); return; }
                                image.color = new Color(1f, 1f, 1f, t2.Value.x);
                            }))
                            .OnComplete((RealtimeTweenCallback)(() => DestroyTransient(go)));
                    }));
            }
        }

        /// <summary>胜利方存活单位做胜利姿势。</summary>
        public void PlayVictory(IEnumerable<BattleUnitView> views, bool winnersAreMine)
        {
            GameAudioService.NotifyBattleOutcome(winnersAreMine);
            if (views == null) return;
            foreach (var view in views)
            {
                if (view == null || view.TeamIsMine != winnersAreMine || view.IsDead || view.Fled) continue;
                view.PlayWin();
            }
        }

        // ── 拍处理 ──────────────────────────────────────────

        private void HandleBeatStart(Beat beat, int index)
        {
            OnBeatStarted?.Invoke(beat, index);
            if (_fastForward) return;

            var actor = beat.ActorId != 0 ? _resolveView(beat.ActorId) : null;
            switch (beat.Kind)
            {
                case BeatKind.Attack:
                    PlayAttack(beat, actor);
                    break;
                case BeatKind.Cast:
                {
                    string skillName = SkillUiRoot.FindPresentation(beat.SkillId)?.name ?? SkillCatalog.Name(beat.SkillId);
                    if (IsMirrorCast(beat))
                        PlayCast(beat, actor, UiText.Format(UiTextIds.UI_BATTLE_0032,skillName), UiText.Format(UiTextIds.UI_BATTLE_0033,skillName));
                    else
                        PlayCast(beat, actor, UiText.Format(UiTextIds.UI_BATTLE_0034,skillName));
                    break;
                }
                case BeatKind.Item:
                    PlayCast(beat, actor, UiText.Format(UiTextIds.UI_BATTLE_0035,beat.ItemId));
                    break;
                case BeatKind.Death:
                    Log(UiText.Format(UiTextIds.UI_BATTLE_0484,Name(beat.ActorId)));
                    GameAudioService.NotifyBattleDeath();
                    if (actor != null) actor.PlayDeath();
                    break;
                case BeatKind.Defend:
                    Log(UiText.Format(UiTextIds.UI_BATTLE_0485,Name(beat.ActorId)));
                    GameAudioService.NotifyBattleDefend();
                    actor?.PlayDefend();
                    break;
                case BeatKind.Flee:
                    Log($"{Name(beat.ActorId)} {(beat.Success ? UiText.Get(UiTextIds.UI_BATTLE_0486) : UiText.Get(UiTextIds.UI_BATTLE_0487))}");
                    actor?.PlayFlee(beat.Success);
                    break;
                case BeatKind.Capture:
                    Log(UiText.Format(UiTextIds.UI_BATTLE_0490,Name(beat.ActorId),Name(beat.CaptureTargetId),(beat.Success ? UiText.Get(UiTextIds.UI_BATTLE_0488) : UiText.Get(UiTextIds.UI_BATTLE_0489))));
                    actor?.PlayDefend();
                    if (beat.Success) _resolveView(beat.CaptureTargetId)?.PlayCaptured();
                    break;
                case BeatKind.BuffTick:
                    Log(UiText.Format(UiTextIds.UI_BATTLE_0491,Name(beat.ActorId),beat.BuffId));
                    ApplyOutcomes(beat);
                    break;
                case BeatKind.BossMechanic:
                    PlayBossMechanic(beat);
                    break;
                default:
                    // 孤立 Hit/Miss/Heal/BuffAdd/BuffRemove/Mana:直接结算
                    ApplyOutcomes(beat);
                    break;
            }

            if (beat.HasActorManaAfter && actor != null)
            {
                actor.SetManaDuringPlayback(beat.ActorManaAfter);
                OnManaChanged?.Invoke(beat.ActorId, beat.ActorManaAfter);
            }
        }

        /// <summary>拍结束:无论表现是否播完(Skip),把本拍终态落下,保证与权威状态衔接。</summary>
        private void HandleBeatEnd(Beat beat, int index)
        {
            foreach (var target in beat.Targets)
            {
                var view = _resolveView(target.ActorId);
                if (view == null) continue;
                if (target.HasHealthAfter)
                {
                    view.SetHealthDuringPlayback(target.HealthAfter);
                    OnHealthChanged?.Invoke(target.ActorId, target.HealthAfter);
                }
                if (target.HasManaAfter)
                {
                    view.SetManaDuringPlayback(target.ManaAfter);
                    OnManaChanged?.Invoke(target.ActorId, target.ManaAfter);
                }
            }
            if (_fastForward)
            {
                if (beat.Kind == BeatKind.Death) _resolveView(beat.ActorId)?.ShowDeadMark();
                if (beat.Kind == BeatKind.Capture && beat.Success) _resolveView(beat.CaptureTargetId)?.PlayCaptured();
                if (beat.HasActorManaAfter) _resolveView(beat.ActorId)?.SetManaDuringPlayback(beat.ActorManaAfter);
            }
        }

        private void PlayBossMechanic(Beat beat)
        {
            ulong targetId = beat.MechanicTargetId != 0 ? beat.MechanicTargetId : beat.ActorId;
            var view = targetId != 0 ? _resolveView(targetId) : null;
            var banner = MmorpgClient.Game.CoreLoop.CoreGameplayLoopModels.DescribeBossMechanicEvent(new global::BattleEventItem
            {
                EventType = eBattleEventType.BattleEventBossMechanic,
                SourceId = beat.ActorId,
                TargetId = targetId,
                MechanicKind = beat.MechanicKind,
                Value = beat.MechanicValue > 0 ? (ulong)beat.MechanicValue : 0UL,
            });
            if (banner == null) return;
            Log(string.IsNullOrEmpty(banner.Subtitle) ? banner.Title : $"{banner.Title} · {banner.Subtitle}");
            if (view == null) return;
            string fxId = beat.MechanicKind switch
            {
                1u or 2u => "boss_exposed_crack",
                3u => "boss_stance_break",
                5u => "boss_phase2_enrage",
                _ => null,
            };
            if (!string.IsNullOrEmpty(fxId))
                view.SpawnFx(fxId, atFeet: false, beat.MechanicKind == 5u ? 420f : 340f);
            Color tint = banner.IsPositiveForPlayer
                ? new Color(1f, 0.86f, 0.36f, 1f)
                : new Color(1f, 0.42f, 0.34f, 1f);
            view.SpawnFloatText(banner.Title, tint, beat.MechanicKind == 1u || beat.MechanicKind == 3u || beat.MechanicKind == 5u);
            if (beat.MechanicKind == 3u || beat.MechanicKind == 5u)
                Camera.Shake(BattleCameraFx.CritShakePixels * 0.8f, BattleCameraFx.CritShakeSeconds);
        }

        private void PlayAttack(Beat beat, BattleUnitView actor)
        {
            var first = FirstTargetView(beat);
            Log(first != null ? UiText.Format(UiTextIds.UI_BATTLE_0492,Name(beat.ActorId),Name(first.ActorId)) : UiText.Format(UiTextIds.UI_BATTLE_0493,Name(beat.ActorId)));
            if (actor == null)
            {
                ApplyOutcomes(beat);
                return;
            }
            string fxId = BattleArtCatalog.FxForSkill(beat.SkillId, true);
            var targetFoot = first != null ? first.FootPosition : actor.FootPosition;
            bool mirror = !actor.FacingEast;
            GameAudioService.NotifyBattleAttackSwing(beat.SkillId);
            actor.PlayAttackLunge(targetFoot, () =>
            {
                foreach (var view in DistinctTargetViews(beat))
                    Fx.Play(fxId, view.ChestPosition, SingleTargetFxSize * Mathf.Max(0.6f, view.Scale), 0f, null, BattleFxPlayer.DefaultHitFrame, mirror);
                ApplyOutcomes(beat);
            });
        }

        private static bool IsMirrorCopyCast(Beat beat) => beat.Kind == BeatKind.Cast && beat.SkillId == TurnPlan.MirrorCopySkillId;

        private static bool IsMirrorCast(Beat beat) => beat.Kind == BeatKind.Cast && beat.HitKind == eBattleHitKind.BattleHitMirror;

        private static bool UsesCastImpact(Beat beat) => IsMirrorCopyCast(beat) ||
            beat.Targets.Exists(target => target.Effect == TargetEffect.Damage ||
                target.Effect == TargetEffect.Miss || target.Effect == TargetEffect.Block);

        private void PlayCast(Beat beat, BattleUnitView actor, string verb, string mirrorLabel = null)
        {
            Log($"{Name(beat.ActorId)} {verb}");
            if (actor == null)
            {
                ApplyOutcomes(beat);
                return;
            }
            var pres = BattleArtCatalog.ResolveSkillFxForActor(actor.LastState, beat.SkillId, false);
            bool mirror = !actor.FacingEast;
            GameAudioService.NotifyBattleCast(beat.SkillId, pres.FxId);
            actor.PlayCast(() =>
            {
                if (mirrorLabel != null)
                {
                    Fx.Play(MirrorRingFxId, actor.FootPosition, SingleTargetFxSize * Mathf.Max(0.6f, actor.Scale));
                    actor.SpawnFloatText(mirrorLabel, new Color(0.84f, 0.95f, 0.91f), true);
                }
                var targets = IsMirrorCopyCast(beat) ? new List<BattleUnitView>() : DistinctTargetViews(beat);
                // 玄镜映法第一拍成功时没有目标结算，沿 PrimaryTargetId 在源敌方身上播汲取特效。
                if (targets.Count == 0 && IsMirrorCopyCast(beat) && beat.PrimaryTargetId != 0)
                {
                    var primary = _resolveView(beat.PrimaryTargetId);
                    if (primary != null) targets.Add(primary);
                }
                if (targets.Count == 0)
                {
                    ApplyOutcomes(beat);
                    return;
                }
                bool applied = false;
                Action applyOnce = () =>
                {
                    if (applied) return;
                    applied = true;
                    ApplyOutcomes(beat);
                };
                float size = targets.Count > 1 ? MultiTargetFxSize : SingleTargetFxSize;
                if (!UsesCastImpact(beat))
                {
                    // 纯治疗/上 buff 技能:目标特效由 ApplyOutcomes 各自铺(heal_ring/buff_rise),不再叠攻击特效
                    applyOnce();
                    return;
                }
                // Count the entire batch before starting any FX: missing strips may complete synchronously.
                var pending = new CastPresentation { Beat = beat, RemainingImpacts = targets.Count };
                _pendingCast = pending;
                Action impactComplete = () =>
                {
                    if (!ReferenceEquals(_pendingCast, pending)) return;
                    if (--pending.RemainingImpacts == 0) _pendingCast = null;
                };
                Action playImpacts = () =>
                {
                    // All targets enter this stage in one callback and share one result application.
                    foreach (var view in targets)
                        Fx.Play(pres.FxId, pres.TargetAtFeet ? view.FootPosition : view.ChestPosition,
                            size * Mathf.Max(0.6f, view.Scale), 0f, applyOnce, pres.HitFrame, mirror,
                            onComplete: impactComplete, tint: pres.TintColor);
                };
                if (!string.IsNullOrEmpty(pres.ProjectileFxId))
                {
                    var target = targets[0];
                    Vector2 from = actor.ChestPosition;
                    Vector2 to = target.ChestPosition;
                    // E artwork points right; place its core in front of the caster and mirror for left travel.
                    bool travelsLeft = to.x < from.x;
                    float frontOffset = 70f * Mathf.Max(0.6f, actor.Scale);
                    if (pres.AlignProjectileToPath)
                        from += (to - from).normalized * frontOffset;
                    else
                        from.x += (travelsLeft ? -1f : 1f) * frontOffset;
                    Fx.PlayTravel(pres.ProjectileFxId, from, to, SingleTargetFxSize * Mathf.Max(0.6f, actor.Scale),
                        pres.FlightSeconds, playImpacts, travelsLeft, pres.AlignProjectileToPath, tint: pres.TintColor);
                }
                else if (!string.IsNullOrEmpty(pres.TelegraphFxId))
                {
                    // One clock starts every telegraph and every strike; target count does not add delay.
                    foreach (var view in targets)
                        Fx.Play(pres.TelegraphFxId, view.FootPosition, size * Mathf.Max(0.6f, view.Scale),
                            0f, null, BattleFxPlayer.DefaultHitFrame, false,
                            TelegraphFps(pres), null, tint: pres.TintColor);
                    Delay(Mathf.Max(0f, pres.TelegraphSeconds), playImpacts);
                }
                else playImpacts();
            });
        }

        private static float TelegraphFps(SkillPresentation presentation)
        {
            var strip = BattleArtCatalog.LoadFx(presentation.TelegraphFxId);
            return strip != null && presentation.TelegraphSeconds > 0f ? strip.Count / presentation.TelegraphSeconds : 0f;
        }

        /// <summary>
        /// 本拍所有目标**同一拍**结算表现(spec §1:群攻所有目标同一拍飙血,数字按目标错位不重叠);
        /// 只有同一目标被打多段(同 target 多条、hit_index 递增)才按段错拍 <see cref="MultiHitStagger"/>。
        /// hit_index 在不同目标之间递增(按目标序编号)时不当作多段,否则 5 目标群攻会拖成 0.5s 的连珠
        /// (2026-09-04 帧验收:c-aoe5 命中拍只见 2 串数字)。
        /// </summary>
        private void ApplyOutcomes(Beat beat)
        {
            bool anyCrit = false;
            var perTargetSeen = new Dictionary<ulong, int>();
            var targetOrdinal = new Dictionary<ulong, int>();
            foreach (var target in beat.Targets)
            {
                var view = _resolveView(target.ActorId);
                // 同一目标第 n 次出现 → 第 n 段;不同目标各自从 0 起
                perTargetSeen.TryGetValue(target.ActorId, out int segment);
                perTargetSeen[target.ActorId] = segment + 1;
                float delay = segment * MultiHitStagger;
                // 目标序号(按首次出现),用于同拍数字的水平错位
                if (!targetOrdinal.TryGetValue(target.ActorId, out int ordinal))
                {
                    ordinal = targetOrdinal.Count;
                    targetOrdinal[target.ActorId] = ordinal;
                }
                float groupX = beat.Targets.Count > 1 ? DamageNumberLayout.GroupOffsetX(ordinal) : 0f;
                switch (target.Effect)
                {
                    case TargetEffect.Damage:
                        if (view != null)
                        {
                            bool isMagicDamage = beat.Kind == BeatKind.Cast;
                            if (delay > 0f)
                            {
                                var v = view;
                                bool crit = target.IsCrit;
                                uint castSkillId = beat.SkillId;
                                Delay(delay, () =>
                                {
                                    v.PlayHit(crit);
                                    GameAudioService.NotifyBattleHit(crit, isBlock: false, isMagic: isMagicDamage, skillId: castSkillId);
                                });
                            }
                            else
                            {
                                view.PlayHit(target.IsCrit);
                                GameAudioService.NotifyBattleHit(target.IsCrit, isBlock: false, isMagic: isMagicDamage, skillId: beat.SkillId);
                            }
                            var focusMode = target.IsPrimaryFocus ? DamageNumberFocusMode.PrimaryFocus
                                : target.IsSplashReduced ? DamageNumberFocusMode.SplashReduced
                                : DamageNumberFocusMode.None;
                            view.ShowNumber(target.Value, target.IsCrit ? NumberKind.Crit : NumberKind.Normal, groupX, delay, focusMode);
                        }
                        string focusTag = target.IsPrimaryFocus ? UiText.Get(UiTextIds.UI_BATTLE_0036) : target.IsSplashReduced ? UiText.Get(UiTextIds.UI_BATTLE_0037) : string.Empty;
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0495,Name(target.ActorId),target.Value,(target.IsCrit ? UiText.Get(UiTextIds.UI_BATTLE_0494) : string.Empty),focusTag));
                        if (target.IsCrit) anyCrit = true;
                        break;
                    case TargetEffect.Tick:
                    {
                        // BUFF_TICK:回血(HealthRegeneration 等)与 dot 伤害同事件同字段,按结算后 HP 与当前 HP 判
                        if (view != null && TurnPlan.TickIsHeal(target, view.CurrentHealth))
                        {
                            long healed = target.Value != 0 ? Math.Abs(target.Value) : (long)(target.HealthAfter - view.CurrentHealth);
                            view.SpawnFx("heal_ring", true, 320f);
                            GameAudioService.NotifyBattleHeal();
                            view.ShowNumber(healed, NumberKind.Heal, groupX, delay);
                            Log(UiText.Format(UiTextIds.UI_BATTLE_0496,Name(target.ActorId),healed,target.BuffId));
                        }
                        else
                        {
                            view?.PlayHit(false);
                            GameAudioService.NotifyBattleHit(false, isBlock: false, isMagic: true, skillId: beat.SkillId);
                            view?.ShowNumber(target.Value, NumberKind.Normal, groupX, delay);
                            Log(UiText.Format(UiTextIds.UI_BATTLE_0497,Name(target.ActorId),target.Value,target.BuffId));
                        }
                        break;
                    }
                    case TargetEffect.Block:
                        view?.PlayHit(false);
                        GameAudioService.NotifyBattleHit(false, isBlock: true, isMagic: beat.Kind == BeatKind.Cast, skillId: beat.SkillId);
                        view?.ShowNumber(target.Value, NumberKind.Normal, groupX, delay);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0498,Name(target.ActorId),target.Value));
                        break;
                    case TargetEffect.Miss:
                        view?.PlayDodge();
                        GameAudioService.NotifyBattleDodge();
                        view?.ShowNumber(0, NumberKind.Miss, groupX, delay);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0499,Name(target.ActorId)));
                        break;
                    case TargetEffect.Resist:
                        string resistLabel = UiText.Get(UiTextIds.UI_BATTLE_0038);
                        view?.SpawnFloatText(resistLabel, BattleUiStyle.WarnText, false);
                        Log($"{Name(target.ActorId)} {resistLabel}");
                        break;
                    case TargetEffect.Heal:
                        view?.SpawnFx("heal_ring", true, 320f);
                        GameAudioService.NotifyBattleHeal();
                        view?.ShowNumber(target.Value, NumberKind.Heal, groupX, delay);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0500,Name(target.ActorId),target.Value));
                        break;
                    case TargetEffect.BuffAdd:
                        if (target.Success || target.BuffId != 0) view?.PlayBuffGain(target.BuffId);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0501,Name(target.ActorId),target.BuffId));
                        break;
                    case TargetEffect.BuffRemove:
                        view?.PlayBuffLose(target.BuffId);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0502,Name(target.ActorId),target.BuffId));
                        break;
                    case TargetEffect.Mana:
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0503,Name(target.ActorId),(target.Value >= 0 ? "+" : string.Empty),target.Value));
                        break;
                    case TargetEffect.Revive:
                        view?.ReviveDuringPlayback(target.HealthAfter, target.MaxHealthAfter);
                        view?.SpawnFx("heal_ring", true, 320f);
                        GameAudioService.NotifyBattleHeal();
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0504,Name(target.ActorId)));
                        break;
                    case TargetEffect.MaxHealth:
                        view?.SetMaxHealthDuringPlayback(target.MaxHealthAfter);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0505,Name(target.ActorId),target.MaxHealthAfter));
                        break;
                    case TargetEffect.PetRetreat:
                        if (!target.Success) { Log(UiText.Format(UiTextIds.UI_BATTLE_0506,Name(target.ActorId))); break; }
                        if (target.Value == 0) view?.ReturnDuringPlayback();
                        else view?.PlayCaptured();
                        Log($"{Name(target.ActorId)} {(target.Value == 0 ? UiText.Get(UiTextIds.UI_BATTLE_0507) : UiText.Get(UiTextIds.UI_BATTLE_0508))}");
                        break;
                    case TargetEffect.Shield:
                        GameAudioService.NotifyBattleDefend();
                        view?.SpawnFloatText(UiText.Format(UiTextIds.UI_BATTLE_0039,target.ShieldAfter), BattleUiStyle.WarnText, false);
                        Log(UiText.Format(UiTextIds.UI_BATTLE_0509,Name(target.ActorId),target.ShieldAfter));
                        break;
                }
                if (target.Absorbed > 0) Log(UiText.Format(UiTextIds.UI_BATTLE_0510,Name(target.ActorId),target.Absorbed));

                if (view != null)
                {
                    if (target.HasHealthAfter)
                    {
                        if (delay > 0f)
                        {
                            var v = view;
                            ulong hp = target.HealthAfter;
                            ulong id = target.ActorId;
                            Delay(delay, () => { v.SetHealthDuringPlayback(hp); OnHealthChanged?.Invoke(id, hp); });
                        }
                        else
                        {
                            view.SetHealthDuringPlayback(target.HealthAfter);
                            OnHealthChanged?.Invoke(target.ActorId, target.HealthAfter);
                        }
                    }
                    if (target.HasManaAfter)
                    {
                        view.SetManaDuringPlayback(target.ManaAfter);
                        OnManaChanged?.Invoke(target.ActorId, target.ManaAfter);
                    }
                }
            }

            if (anyCrit)
            {
                Camera.Shake(BattleCameraFx.CritShakePixels, BattleCameraFx.CritShakeSeconds);
                BattleHitStop.Freeze(_runner, BattleHitStop.CritFreezeSeconds);
            }
        }

        // ── 小工具 ──────────────────────────────────────────

        private BattleUnitView FirstTargetView(Beat beat)
        {
            foreach (var target in beat.Targets)
            {
                if (target.Effect == TargetEffect.Mana) continue;
                var view = _resolveView(target.ActorId);
                if (view != null) return view;
            }
            return null;
        }

        private List<BattleUnitView> DistinctTargetViews(Beat beat)
        {
            var list = new List<BattleUnitView>();
            var seen = new HashSet<ulong>();
            foreach (var target in beat.Targets)
            {
                if (target.Effect == TargetEffect.Mana) continue;
                if (!seen.Add(target.ActorId)) continue;
                var view = _resolveView(target.ActorId);
                if (view != null) list.Add(view);
            }
            return list;
        }

        private string Name(ulong actorId)
        {
            string name = _resolveName?.Invoke(actorId);
            return string.IsNullOrEmpty(name) ? UiText.Format(UiTextIds.GAME_BATTLE_0089,actorId) : name;
        }

        private void Log(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            try { OnLog?.Invoke(line); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>按 BattleTempo 倍率缩放的延时(多段攻击错拍等)。</summary>
        private void Delay(float seconds, Action action)
        {
            if (action == null) return;
            RealtimeTween.DelayedCall(BattleTempo.Scale(seconds)).SetIgnoreEngineTimeScale(true).SetTarget(_token)
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    try { action(); }
                    catch (Exception e) { Debug.LogException(e); }
                }));
        }

        private static void DestroyPresentationObject(GameObject target)
        {
            if (target == null) return;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEngine.Object.DestroyImmediate(target);
                return;
            }
#endif
            UnityEngine.Object.Destroy(target);
        }

        private void DestroyTransient(GameObject go)
        {
            if (go == null) return;
            _transient.Remove(go);
            DestroyPresentationObject(go);
        }
    }
}
