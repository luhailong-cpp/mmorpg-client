using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>
    /// 战斗内公开预告、首领试炼 V2 机制条、战意渐盛、物法易势和护卫保全的纯只读轻量叠加层（零 raycast，绝不拦截舞台点选与确认按钮）。
    /// 顶部条紧贴计时环之下（y=122+，x=760..1860，避开左上回合/记录与右上角色卡/胶囊）；
    /// 宝宝一招提示置左下角（x=36..668, y=1010..1062，避开居中 Confirm/Cancel 目标确认条与右下命令环）。
    /// </summary>
    public sealed class BattleCoreHudOverlay : MonoBehaviour
    {
        private CoreGameplayLoopClient _core;
        private GameClient _game;
        private uint _lastEscalationStacks;
        private BossMechanicBannerView _activeMechanicBanner;
        private float _mechanicBannerUntil;
        private RectTransform _escalationPulseRoot;
#if UNITY_WEBGL && !UNITY_EDITOR
        private const float CapsuleTopPixels = 76f;
        private const float CapsuleRightPixels = 140f;
        private RectTransform _capsuleSafeTopBanners;
        private Canvas _overlayCanvas;
#endif

        public static float ActiveTopBannerBottomY { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticLayoutState() => ActiveTopBannerBottomY = 0f;

        public bool IsVisible => gameObject.activeSelf;

        public void Initialize(CoreGameplayUiRoot root, CoreGameplayLoopClient core, GameClient game)
        {
            _core = core;
            _game = game;
            _lastEscalationStacks = 0u;
            _activeMechanicBanner = null;
            Refresh();
            Hide();
        }

        public void Show() { if (IsVisible) return; gameObject.SetActive(true); Refresh(); }
        public void Hide()
        {
            _activeMechanicBanner = null;
            _lastEscalationStacks = 0u;
            ActiveTopBannerBottomY = 0f;
            KillEscalationPulse();
            BattleUiRoot.Instance?.ActiveBattleScreen?.SetCoreLoopActorMarkers((IReadOnlyDictionary<ulong, string>)null, 0ul);
            gameObject.SetActive(false);
        }

        private void OnDisable() => ActiveTopBannerBottomY = 0f;

        private void KillEscalationPulse()
        {
            if (_escalationPulseRoot == null) return;
            RealtimeTween.Kill(_escalationPulseRoot.gameObject);
            _escalationPulseRoot = null;
        }

        public void ShowMechanicBanner(BossMechanicBannerView banner)
        {
            if (banner == null || string.IsNullOrEmpty(banner.Title)) return;
            _activeMechanicBanner = banner;
            _mechanicBannerUntil = Time.unscaledTime + 2.2f;
            if (IsVisible) Refresh();
        }

        private void Update()
        {
            if (_activeMechanicBanner != null && Time.unscaledTime >= _mechanicBannerUntil)
            {
                _activeMechanicBanner = null;
                if (IsVisible) Refresh();
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void LateUpdate() => ApplyCapsuleAvoidance();

        private void ApplyCapsuleAvoidance()
        {
            if (_capsuleSafeTopBanners == null || _overlayCanvas == null) return;
            var layout = (RectTransform)transform;
            var bounds = layout.rect;
            // 上界包含战意渐盛脉冲放大预留，右界包含最宽的首领状态条。
            var topRight = layout.TransformPoint(new UnityEngine.Vector3(bounds.xMin + 1860f, bounds.yMax - 118f));
            var screenTopRight = RectTransformUtility.WorldToScreenPoint(null, topRight);
            var pixels = _overlayCanvas.pixelRect;
            float offset = 0f;
            if (screenTopRight.x > pixels.xMax - CapsuleRightPixels
                && screenTopRight.y > pixels.yMax - CapsuleTopPixels)
            {
                var belowCapsule = new Vector2(screenTopRight.x, pixels.yMax - CapsuleTopPixels);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(layout, belowCapsule, null, out var localBottom))
                    offset = Mathf.Max(0f, bounds.yMax - 118f - localBottom.y);
            }
            _capsuleSafeTopBanners.anchoredPosition = new Vector2(0f, -offset);
        }
#endif

        public void Refresh()
        {
            if (_core == null) return;
            var hud = _core.BuildBattleHud();
            KillEscalationPulse();
            CoreLoopUiArt.Clear(transform);
            if (hud == null) return;
            if (IsVisible)
                BattleUiRoot.Instance?.ActiveBattleScreen?.SetCoreLoopActorMarkers(
                    CoreGameplayLoopModels.CollectTelegraphTargetLabels(hud.Telegraphs), hud.ProtectedGuardActorId);

            var viewportSnap = MmorpgClient.UI.Viewport.ViewportProfileService.Current;
            bool portrait = viewportSnap.IsPortrait;
            float canvasW = portrait ? MmorpgClient.UI.Viewport.UiViewportConstants.PortraitDesignWidthPx : 2560f;
            float centerX = canvasW * 0.5f;

            // 顶部信息带继承战斗画布安全区，在计时环下方及两列角色信息之间排列（竖屏原生 1080 居中排布，零 0.42x 缩图悬空）。
            var topBanners = transform;
#if UNITY_WEBGL && !UNITY_EDITOR
            _capsuleSafeTopBanners = QdaoUguiFactory.CreateStretch("BattleTopBanners", transform, Vector4.zero);
            topBanners = _capsuleSafeTopBanners;
            if (_overlayCanvas == null) _overlayCanvas = GetComponentInParent<Canvas>();
            if (!portrait) ApplyCapsuleAvoidance();
#endif
            float nextY = portrait
                ? Mathf.Max(286f, MmorpgClient.UI.Viewport.UiSafeFrame.ComputeTopHeaderSafeBand(viewportSnap).BelowCapsuleTopPx + 164f)
                : 122f;
            var liveState = _game?.Battle?.State;
            if (liveState != null)
            {
                // 五行阵法 / 五行幻境层数 / 自定义切磋规则 紧凑状态带（零 raycast）
                var wuxingTags = new List<string>(4);
                if (liveState.TeamAFormationId > 0u || liveState.TeamBFormationId > 0u)
                {
                    ulong myId = _game.Battle.MyPlayerId;
                    uint myTeam = 0u;
                    for (int i = 0; i < liveState.Actors.Count; ++i)
                    {
                        if (liveState.Actors[i].ActorId == myId) { myTeam = liveState.Actors[i].TeamIndex; break; }
                    }
                    uint myForm = myTeam == 0u ? liveState.TeamAFormationId : liveState.TeamBFormationId;
                    uint enemyForm = myTeam == 0u ? liveState.TeamBFormationId : liveState.TeamAFormationId;
                    string counter = WuxingExpansionModels.FormationCounterLabel(myForm, enemyForm);
                    string fText = UiText.Format(UiTextIds.UI_CORELOOP_0001,WuxingExpansionModels.FormationName(myForm),WuxingExpansionModels.FormationName(enemyForm));
                    if (!string.IsNullOrEmpty(counter)) fText = UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, fText, counter);
                    wuxingTags.Add(fText);
                }
                if (liveState.TowerContext != null && liveState.TowerContext.Floor > 0u)
                {
                    var tc = liveState.TowerContext;
                    string ley = WuxingExpansionModels.ElementName((uint)tc.LeylineElement);
                    if (tc.RealmVersion >= WuxingExpansionModels.RealmV2Version)
                    {
                        string nodeLbl = WuxingExpansionModels.RealmNodeKindLabel(tc.NodeKind);
                        string tag = UiText.Format(UiTextIds.UI_CORELOOP_0002,tc.Floor,WuxingExpansionModels.RealmV2MaxNodes,nodeLbl,ley,tc.ActiveSigilIds.Count);
                        if (tc.UseFreePreset) tag += UiText.Get(UiTextIds.GAME_CORELOOP_0392);
                        if (tc.ActiveResonanceElement > 0u)
                        {
                            string resName = WuxingExpansionModels.ResonanceName(tc.ActiveResonanceElement);
                            if (!string.IsNullOrEmpty(resName)) tag += $" · ★{resName}";
                        }
                        wuxingTags.Add(tag);
                    }
                    else
                    {
                        wuxingTags.Add(UiText.Format(UiTextIds.UI_CORELOOP_0003,tc.Floor,ley,tc.ActiveSigilIds.Count));
                    }
                }
                if (liveState.TacticalPuzzleContext?.Spec != null)
                {
                    var pSpec = liveState.TacticalPuzzleContext.Spec;
                    if (pSpec.LeylineElement != global::TournamentLeylineElement.TournamentLeylineUnspecified)
                    {
                        wuxingTags.Add(UiText.Get(UiTextIds.UI_CORELOOP_0004) + MmorpgClient.Game.TacticalPuzzle.TacticalPuzzleModels.LeylineName(pSpec.LeylineElement));
                    }
                    if (pSpec.BannedSkillId != 0u)
                    {
                        wuxingTags.Add(UiText.Get(UiTextIds.UI_CORELOOP_0005) + MmorpgClient.Game.TacticalPuzzle.TacticalPuzzleModels.PresetSkillName(pSpec.BannedSkillId));
                    }
                }
                if (liveState.CustomDuelRules != null)
                {
                    wuxingTags.Add(UiText.Get(UiTextIds.UI_CORELOOP_0006) + WuxingExpansionModels.FormatCustomDuelRulesSummary(liveState.CustomDuelRules));
                }
                if ((liveState.TrialVowMask & MmorpgClient.Game.TrialJournal.TrialJournalModels.VowMaskAll) != 0u)
                {
                    wuxingTags.Add(UiText.Get(UiTextIds.UI_CORELOOP_0007) + MmorpgClient.Game.TrialJournal.TrialJournalModels.FormatVowSummary(liveState.TrialVowMask));
                }
                if (liveState.TrialRestraintTier != 0u)
                {
                    wuxingTags.Add(MmorpgClient.Game.TrialJournal.TrialJournalModels.RestraintTierLabel(liveState.TrialRestraintTier));
                }
                if (wuxingTags.Count > 0)
                {
                    float plateW = portrait ? 1012f : 1080f;
                    float plateX = centerX - plateW * 0.5f;
                    CoreLoopUiArt.Image("WuxingBattleInfoPlate", topBanners, plateX, nextY, plateW, 38f,
                        "hud-strip", new Color(0.94f, 0.93f, 0.84f, 0.92f), raycast: false);
                    var infoLbl = CoreLoopUiArt.Text("WuxingBattleInfoText", topBanners, plateX + 16f, nextY + 2f, plateW - 32f, 34f,
                        string.Join("   |   ", wuxingTags), 18f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
                    infoLbl.enableAutoSizing = true;
                    infoLbl.fontSizeMin = 13f;
                    infoLbl.fontSizeMax = 18f;
                    nextY += 42f;
                }
                if (liveState.WuxingSynergyActiveThisRound)
                {
                    float synW = 800f;
                    float synX = centerX - synW * 0.5f;
                    CoreLoopUiArt.Image("WuxingSynergyBanner", topBanners, synX, nextY, synW, 40f,
                        "hud-strip", new Color(0.13f, 0.44f, 0.32f, 0.94f), raycast: false);
                    CoreLoopUiArt.Text("WuxingSynergyText", topBanners, synX + 16f, nextY + 2f, synW - 32f, 36f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0008),
                        19f, SeasonV1UiArt.BadgeIvoryText, true, false, TextAlignmentOptions.Center);
                    nextY += 44f;
                }
            }
            if (hud.IsBossTrial)
            {
                var phaseSprite = hud.IsBossPhaseTwo ? CoreLoopUiArt.LoadV2("banner_boss_phase2") : null;
                float rowLeft = portrait ? 34f : 772f;
                float rowRight = portrait ? 1046f : 1858f;
                float statusX = portrait ? (rowLeft + 250f) : 1022f;
                float statusY = nextY;
                if (phaseSprite != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "BossPhaseBadgePlate", rowLeft, nextY, 314f, 56f,
                        phaseSprite, CoreLoopUiArt.Warning, raycast: false);
                    var phaseLbl = CoreLoopUiArt.Text("BossPhaseBadge", topBanners, rowLeft + 52f, nextY + 6f, 210f, 44f,
                        UiText.Get(UiTextIds.UI_CORELOOP_0009), 22f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
                    phaseLbl.enableAutoSizing = true;
                    phaseLbl.fontSizeMin = 15f;
                    phaseLbl.fontSizeMax = 22f;
                    statusX = rowLeft + 324f;
                    statusY += 8f;
                }
                else
                {
                    string phaseLabel = CoreGameplayLoopModels.IsWildBossTrialKind(hud.BossTrialKind)
                        ? (hud.BossTrialKind == CoreGameplayLoopModels.BossTrialKindWildWind ? UiText.Get(UiTextIds.UI_CORELOOP_0010)
                            : (hud.BossTrialKind == CoreGameplayLoopModels.BossTrialKindWildBell ? UiText.Get(UiTextIds.UI_CORELOOP_0011) : UiText.Get(UiTextIds.UI_CORELOOP_0012)))
                        : (hud.IsBossPhaseTwo ? UiText.Get(UiTextIds.UI_CORELOOP_0013) : UiText.Get(UiTextIds.UI_CORELOOP_0014));
                    CoreLoopUiArt.Badge(topBanners, "BossPhaseBadge", rowLeft, nextY, 240f,
                        phaseLabel, hud.IsBossPhaseTwo ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade);
                }
                var chips = new List<string>(4);
                if (hud.HasBossWeeklyAffix)
                    chips.Add(hud.BossWeeklyAffix.ShortChipText);
                if (hud.IsBossExposed)
                    chips.Add(UiText.Format(UiTextIds.UI_CORELOOP_0015,hud.BossExposedPct,hud.BossExposedUntilRound));
                if (hud.BossMomentumStacks > 0u)
                    chips.Add(UiText.Format(UiTextIds.UI_CORELOOP_0016,hud.BossMomentumStacks));
                if (hud.HasBossStance)
                {
                    string stanceName = hud.BossStanceType == 1u ? UiText.Get(UiTextIds.UI_CORELOOP_0017) : UiText.Get(UiTextIds.UI_CORELOOP_0018);
                    chips.Add(UiText.Format(UiTextIds.UI_CORELOOP_0019,stanceName,hud.BossStanceRemainRounds));
                }
                string summary = chips.Count > 0 ? string.Join("   |   ", chips) : hud.BossStatusSummaryText;
                if (!string.IsNullOrEmpty(summary))
                {
                    CoreLoopUiArt.Image("BossStatusPlate", topBanners, statusX, statusY, rowRight - statusX, 40f,
                        "hud-strip", hud.IsBossExposed
                            ? new Color(.99f, .92f, .72f, .94f)
                            : new Color(.94f, .92f, .84f, .92f), raycast: false);
                    var statusIcon = hud.IsBossExposed
                        ? SeasonEconomyUiArt.LoadBossTrialV2Icon("icon_exposed")
                        : hud.BossMomentumStacks > 0u
                            ? SeasonEconomyUiArt.LoadBossTrialV2Icon("icon_momentum")
                            : hud.HasBossWeeklyAffix
                                ? CoreLoopUiArt.LoadV2("icon_weekly_affix_" + hud.BossWeeklyAffix.ElementKey)
                                : null;
                    float statusTextX = statusX + 14f;
                    if (statusIcon != null)
                    {
                        var iconImg = QdaoUguiFactory.CreateImage("BossStatusIcon", topBanners, statusX + 8f, statusY + 6f,
                            28f, 28f, statusIcon, false);
                        iconImg.preserveAspect = true;
                        statusTextX = statusX + 42f;
                    }
                    var chipLbl = CoreLoopUiArt.Text("BossStatusText", topBanners, statusTextX, statusY + 2f, (rowRight - 14f) - statusTextX, 36f,
                        summary, 18f, hud.IsBossExposed ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.DeepJade,
                        true, false, TextAlignmentOptions.MidlineLeft);
                    chipLbl.enableAutoSizing = true;
                    chipLbl.fontSizeMin = 13f;
                    chipLbl.fontSizeMax = 18f;
                }
                nextY += phaseSprite != null ? 62f : 46f;
            }

            if (_activeMechanicBanner != null && Time.unscaledTime < _mechanicBannerUntil)
            {
                bool pos = _activeMechanicBanner.IsPositiveForPlayer;
                var mechanicSprite = pos ? CoreLoopUiArt.LoadV2("banner_boss_exposed") : null;
                float bannerHeight = mechanicSprite != null ? 56f : 44f;
                float bannerInset = mechanicSprite != null ? 72f : 16f;
                float mechW = 840f;
                float mechX = centerX - mechW * 0.5f;
                if (mechanicSprite != null)
                {
                    SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "BossMechanicBack", mechX, nextY, mechW, bannerHeight,
                        mechanicSprite, CoreLoopUiArt.Ivory, raycast: false);
                }
                else
                {
                    CoreLoopUiArt.Image("BossMechanicBack", topBanners, mechX, nextY, mechW, bannerHeight,
                        "hud-strip", pos ? new Color(.98f, .92f, .71f, .95f) : new Color(.94f, .78f, .75f, .95f),
                        raycast: false);
                }
                string mechIconKey = _activeMechanicBanner.MechanicKind switch
                {
                    1u or 2u or 3u => "icon_exposed",
                    6u => "icon_momentum",
                    7u => "icon_sunder",
                    9u => "icon_dishearten",
                    _ => null,
                };
                var mechIcon = string.IsNullOrEmpty(mechIconKey)
                    ? null
                    : SeasonEconomyUiArt.LoadBossTrialV2Icon(mechIconKey);
                float bannerTextX = mechX + bannerInset;
                if (mechIcon != null)
                {
                    var mImg = QdaoUguiFactory.CreateImage("BossMechanicIcon", topBanners,
                        bannerTextX - 4f, nextY + (bannerHeight - 28f) * .5f, 28f, 28f, mechIcon, false);
                    mImg.preserveAspect = true;
                    bannerTextX += 30f;
                }
                string bannerText = string.IsNullOrEmpty(_activeMechanicBanner.Subtitle)
                    ? _activeMechanicBanner.Title
                    : $"{_activeMechanicBanner.Title} · {_activeMechanicBanner.Subtitle}";
                var bannerLbl = CoreLoopUiArt.Text("BossMechanicText", topBanners, bannerTextX, nextY + 2f,
                    (mechX + mechW) - bannerInset - bannerTextX, bannerHeight - 4f, bannerText, 19f,
                    mechanicSprite != null ? CoreLoopUiArt.DeepJade : pos ? SeasonEconomyUiArt.GoldHighlight : CoreLoopUiArt.Warning,
                    true, false, TextAlignmentOptions.Center);
                bannerLbl.enableAutoSizing = true;
                bannerLbl.fontSizeMin = 14f;
                bannerLbl.fontSizeMax = 19f;
                nextY += bannerHeight + 6f;
            }

            var battle = _game?.Battle;
            uint stacks = battle?.EscalationStacks ?? 0u;
            uint escStart = battle?.EscalationStartRound ?? 0u;
            bool nextRoundStartsEsc = stacks == 0u && escStart > 0u && hud.RoundIndex + 1u == escStart;
            if (stacks > 0u || nextRoundStartsEsc)
            {
                bool stackedUp = stacks > _lastEscalationStacks && stacks > 0u;
                _lastEscalationStacks = stacks;
                uint stepPct = battle.EscalationStepPct;
                uint dmgPct = stacks * stepPct;
                uint healCut = dmgPct > 80u ? 80u : dmgPct;
                string escTitle = stacks > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0020,stacks) : UiText.Format(UiTextIds.UI_CORELOOP_0021,escStart);
                string escSub = stacks > 0u ? UiText.Format(UiTextIds.UI_CORELOOP_0022,dmgPct,healCut) : UiText.Format(UiTextIds.UI_CORELOOP_0023, stepPct);
                var fireSprite = CoreLoopUiArt.LoadV2("banner_escalation_fire");
                var escSprite = fireSprite ?? SeasonEconomyUiArt.LoadRankedPlayV2Control("escalation-badge-base")
                    ?? SeasonEconomyUiArt.LoadBattleArenaControl("escalation-cinnabar");
                RectTransform pulseRoot;
                if (fireSprite != null)
                {
                    const float width = 600f;
                    const float height = 60f;
                    var container = QdaoUguiFactory.CreateRect("EscalationGroup", topBanners, centerX - width * 0.5f, nextY, width, height);
                    container.pivot = new Vector2(.5f, .5f);
                    container.anchoredPosition = new Vector2(centerX, -(nextY + height * .5f));
                    SeasonEconomyUiArt.CreateSlicedOrSimple(container, "EscalationBanner", 0f, 0f, width, height,
                        fireSprite, CoreLoopUiArt.Warning, raycast: false);
                    var escTitleLbl = CoreLoopUiArt.Text("EscalationTitle", container, 68f, 7f, 464f, 25f,
                        escTitle, 20f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
                    escTitleLbl.enableAutoSizing = true;
                    escTitleLbl.fontSizeMin = 14f;
                    escTitleLbl.fontSizeMax = 20f;
                    var escSubLbl = CoreLoopUiArt.Text("EscalationSub", container, 68f, 32f, 464f, 20f,
                        escSub, 16f, CoreLoopUiArt.Ivory, false, false, TextAlignmentOptions.Center);
                    escSubLbl.enableAutoSizing = true;
                    escSubLbl.fontSizeMin = 12f;
                    escSubLbl.fontSizeMax = 16f;
                    pulseRoot = container;
                    nextY += height + 6f;
                }
                else if (escSprite != null)
                {
                    const float ew = 490f;
                    const float eh = 98f;
                    float ex = centerX - ew * 0.5f;
                    var container = QdaoUguiFactory.CreateRect("EscalationGroup", topBanners, ex, nextY, ew, eh);
                    container.pivot = new Vector2(0.5f, 0.5f);
                    container.anchoredPosition = new Vector2(centerX, -(nextY + eh * 0.5f));
                    var escImg = QdaoUguiFactory.CreateImage("EscalationBanner", container, 0f, 0f, ew, eh, escSprite, false);
                    escImg.type = UnityEngine.UI.Image.Type.Simple;
                    escImg.color = Color.white;
                    var titleLbl = CoreLoopUiArt.Text("EscalationTitle", container, 78f, 16f, 392f, 34f,
                        escTitle, 22f, stacks > 0u ? SeasonEconomyUiArt.BattleArenaVermilion : SeasonEconomyUiArt.BattleArenaJade,
                        true, false, TextAlignmentOptions.Center);
                    titleLbl.enableAutoSizing = true; titleLbl.fontSizeMin = 14f; titleLbl.fontSizeMax = 22f;
                    var subLbl = CoreLoopUiArt.Text("EscalationSub", container, 78f, 52f, 392f, 28f,
                        escSub, 17f, SeasonEconomyUiArt.BattleArenaInk, false, false, TextAlignmentOptions.Center);
                    subLbl.enableAutoSizing = true; subLbl.fontSizeMin = 12f; subLbl.fontSizeMax = 17f;
                    pulseRoot = container;
                    nextY += eh + 6f;
                }
                else
                {
                    float escW = 760f;
                    float escX = centerX - escW * 0.5f;
                    string escText = UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, escTitle, escSub);
                    var escStrip = CoreLoopUiArt.Image("EscalationBanner", topBanners, escX, nextY, escW, 40f,
                        "hud-strip", stacks > 0u ? new Color(.97f, .86f, .72f, .94f) : new Color(.95f, .92f, .83f, .9f),
                        raycast: false);
                    var escLbl = CoreLoopUiArt.Text("EscalationText", topBanners, escX + 16f, nextY + 2f, escW - 32f, 36f,
                        escText, 19f, stacks > 0u ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade,
                        true, false, TextAlignmentOptions.Center);
                    escLbl.enableAutoSizing = true; escLbl.fontSizeMin = 13f; escLbl.fontSizeMax = 19f;
                    pulseRoot = escStrip != null ? escStrip.rectTransform : null;
                    nextY += 46f;
                }
                if (stackedUp && pulseRoot != null)
                {
                    // 层数真实递增时触发一次 0.18s 1->1.08->1 局部缩放脉冲，同层快照刷新不重播。
                    var rt = pulseRoot;
                    _escalationPulseRoot = rt;
                    RealtimeTween.To(0f, 1f, 0.18f).SetEase(RealtimeEase.SineInOut)
                        .SetIgnoreEngineTimeScale(true).SetTarget(rt.gameObject)
                        .OnUpdate((RealtimeTweenCallback1)(t =>
                        {
                            if (rt == null) return;
                            float s = 1f + 0.08f * Mathf.Sin(t.Value.x * Mathf.PI);
                            rt.localScale = new UnityEngine.Vector3(s, s, 1f);
                        }))
                        .OnComplete((RealtimeTweenCallback)(() =>
                        {
                            if (rt != null) rt.localScale = UnityEngine.Vector3.one;
                        }));
                }
            }
            else
            {
                _lastEscalationStacks = 0u;
            }
            uint weeklyAffixId = battle?.State?.SeasonWeeklyAffixId ?? 0u;
            if (weeklyAffixId != 0u)
            {
                string affixName = MmorpgClient.Game.Season.SeasonModels.DescribeWeeklyAffixShort(weeklyAffixId);
                string affixDetail = MmorpgClient.Game.Season.SeasonModels.DescribeWeeklyAffixDetail(weeklyAffixId);
                if (!string.IsNullOrEmpty(affixName))
                {
                    float affixW = 640f;
                    float affixX = centerX - affixW * 0.5f;
                    CoreLoopUiArt.Image("SeasonWeeklyAffixHudBack", topBanners, affixX, nextY, affixW, 34f,
                        "hud-strip", new Color(.89f, .95f, .91f, .92f), raycast: false);
                    var affixLbl = CoreLoopUiArt.Text("SeasonWeeklyAffixHudText", topBanners, affixX + 16f, nextY + 2f, affixW - 32f, 30f,
                        UiText.Format(UiTextIds.UI_CORELOOP_0024,affixName,affixDetail), 17f, CoreLoopUiArt.DeepJade,
                        true, false, TextAlignmentOptions.Center);
                    affixLbl.enableAutoSizing = true; affixLbl.fontSizeMin = 12f; affixLbl.fontSizeMax = 17f;
                    nextY += 40f;
                }
            }
            if (hud.HasPolarity)
            {
                bool phys = hud.ActivePolarity == 1u;
                var bannerSprite = SeasonEconomyUiArt.LoadControl(phys ? "polarity_banner_phys" : "polarity_banner_magic");
                var badgeSprite = SeasonEconomyUiArt.LoadIcon(phys ? "badge_polarity_phys" : "badge_polarity_magic");
                if (bannerSprite != null)
                {
                    float polX = centerX - 240f;
                    float detX = centerX - 360f;
                    SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "PolarityBanner", polX, nextY, 480f, 114f,
                        bannerSprite, new Color(.91f, .88f, .73f, .92f), raycast: false);
                    if (badgeSprite != null)
                    {
                        var icon = QdaoUguiFactory.CreateImage("PolarityBadgeIcon", topBanners, polX + 46f, nextY + 33f, 48f, 48f,
                            badgeSprite, false);
                        icon.preserveAspect = true;
                    }
                    var shortTitle = CoreLoopUiArt.Text("PolarityShort", topBanners, polX + 112f, nextY + 34f, 256f, 46f,
                        phys ? UiText.Get(UiTextIds.UI_CORELOOP_0025) : UiText.Get(UiTextIds.UI_CORELOOP_0026), 22f,
                        phys ? CoreLoopUiArt.Warning : CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
                    shortTitle.enableAutoSizing = true;
                    shortTitle.fontSizeMin = 15f;
                    shortTitle.fontSizeMax = 22f;

                    SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "PolarityDetailPlate", detX, nextY + 110f, 720f, 40f,
                        SeasonEconomyUiArt.LoadControl("notice_banner_soft"), new Color(.96f, .93f, .84f, .93f), raycast: false);
                    var detailText = CoreLoopUiArt.Text("Polarity", topBanners, detX + 40f, nextY + 112f, 640f, 36f,
                        hud.PolarityBannerText, 19f, phys ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade,
                        true, false, TextAlignmentOptions.Center);
                    detailText.enableAutoSizing = true;
                    detailText.fontSizeMin = 14f;
                    detailText.fontSizeMax = 19f;
                    nextY += 156f;
                }
                else
                {
                    float polW = portrait ? 1008f : 1020f;
                    float polX = centerX - polW * 0.5f;
                    CoreLoopUiArt.Image("PolarityBanner", topBanners, polX, nextY, polW, 52f,
                        "hud-strip", new Color(.91f, .88f, .73f, .92f), raycast: false);
                    CoreLoopUiArt.Text("Polarity", topBanners, polX + 26f, nextY + 4f, polW - 52f, 44f,
                        hud.PolarityBannerText, 24f, phys ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade,
                        true, false, TextAlignmentOptions.Center);
                    nextY += 58f;
                }
            }

            if (hud.HasProtectedGuard)
            {
                bool hasGuardHp = SeasonEconomyUiArt.TryFindProtectedGuardHp(
                    _game?.Battle?.State, hud.ProtectedGuardActorId, out string guardName, out ulong guardHp, out ulong guardMaxHp);
                var frameSprite = SeasonEconomyUiArt.LoadControl("guard_hp_frame");
                var shieldSprite = SeasonEconomyUiArt.LoadIcon("badge_protect_guard");
                if (frameSprite != null)
                {
                    const float gw = 468f;
                    const float gh = 110f;
                    float gx = centerX - gw * 0.5f;
                    SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "GuardBanner", gx, nextY, gw, gh,
                        frameSprite, new Color(.93f, .9f, .78f, .92f), raycast: false);
                    if (shieldSprite != null)
                    {
                        var shield = QdaoUguiFactory.CreateImage("GuardShieldIcon", topBanners, gx + 28f, nextY + 32f, 46f, 46f,
                            shieldSprite, false);
                        shield.preserveAspect = true;
                    }
                    float barX = gx + gw * (180f / 549f);
                    float barY = nextY + gh * (48f / 129f);
                    float barW = gw * (290f / 549f);
                    float barH = gh * (32f / 129f);
                    float hpRatio = hasGuardHp && guardMaxHp > 0UL ? Mathf.Clamp01((float)guardHp / guardMaxHp) : 1f;
                    CoreLoopUiArt.Image("GuardHpTrack", topBanners, barX, barY, barW, barH,
                        null, new Color(.22f, .28f, .24f, .68f), raycast: false);
                    if (hpRatio > 0f)
                        CoreLoopUiArt.Image("GuardHpFill", topBanners, barX + 2f, barY + 2f, Mathf.Max(2f, (barW - 4f) * hpRatio), barH - 4f,
                            null, hpRatio <= 0.3f ? CoreLoopUiArt.Warning : CoreLoopUiArt.Jade, raycast: false);
                    string guardLabel = hasGuardHp
                        ? UiText.Format(UiTextIds.UI_CORELOOP_0027,guardName,guardHp,guardMaxHp)
                        : UiText.Get(UiTextIds.UI_CORELOOP_0028) + hud.ProtectedGuardBannerText;
                    var guardText = CoreLoopUiArt.Text("Guard", topBanners, barX + 6f, barY, barW - 12f, barH,
                        guardLabel, 17f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
                    guardText.enableAutoSizing = true;
                    guardText.fontSizeMin = 12f;
                    guardText.fontSizeMax = 17f;
                    nextY += gh + 6f;
                }
                else
                {
                    float gw = portrait ? 1008f : 1020f;
                    float gx = centerX - gw * 0.5f;
                    CoreLoopUiArt.Image("GuardBanner", topBanners, gx, nextY, gw, 48f,
                        "hud-strip", new Color(.93f, .9f, .78f, .92f), raycast: false);
                    CoreLoopUiArt.Text("Guard", topBanners, gx + 24f, nextY + 2f, gw - 48f, 44f,
                        hasGuardHp ? UiText.Format(UiTextIds.UI_CORELOOP_0027,guardName,guardHp,guardMaxHp) : UiText.Get(UiTextIds.UI_CORELOOP_0028) + hud.ProtectedGuardBannerText,
                        22f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
                    nextY += 54f;
                }
            }

            if (hud.HasTelegraphs)
            {
                int visibleCount = Mathf.Min(2, hud.Telegraphs.Count);
                var nowStrip = SeasonEconomyUiArt.LoadControl("telegraph_strip_now");
                var upcomingStrip = SeasonEconomyUiArt.LoadControl("telegraph_strip_upcoming");
                bool useArtStrips = nowStrip != null || upcomingStrip != null;
                for (int i = 0; i < visibleCount; ++i)
                {
                    var telegraph = hud.Telegraphs[i];
                    if (telegraph == null) continue;
                    bool interrupted = telegraph.Status == 4u;
                    if (useArtStrips)
                    {
                        const float sw = 468f;
                        const float sh = 125f;
                        float pairW = sw * 2f + 24f;
                        float sx = visibleCount == 1 ? (centerX - sw * 0.5f) : (centerX - pairW * 0.5f + i * (sw + 24f));
                        var stripSprite = telegraph.ExecutesThisRound ? (nowStrip ?? upcomingStrip) : (upcomingStrip ?? nowStrip);
                        var stripImg = SeasonEconomyUiArt.CreateSlicedOrSimple(topBanners, "TelegraphBack" + i,
                            sx, nextY, sw, sh, stripSprite,
                            interrupted ? new Color(.77f, .88f, .81f, .92f) : new Color(.97f, .92f, .8f, .93f), raycast: false);
                        if (interrupted) stripImg.color = new Color(.84f, .92f, .86f, .92f);

                        var intentSprite = SeasonEconomyUiArt.LoadIcon(SeasonEconomyUiArt.IntentIconKey(telegraph.IntentKind));
                        float textX = sx + 112f;
                        float textW = 244f;
                        if (intentSprite != null)
                        {
                            var icon = QdaoUguiFactory.CreateImage("TelegraphIntentIcon" + i, topBanners,
                                sx + 106f, nextY + 40f, 44f, 44f, intentSprite, false);
                            icon.preserveAspect = true;
                            textX = sx + 154f;
                            textW = 204f;
                        }
                        var statusLbl = CoreLoopUiArt.Text("TelegraphStatus" + i, topBanners, textX, nextY + 34f, textW, 22f,
                            telegraph.StatusTag, 16f, interrupted ? CoreLoopUiArt.Jade : CoreLoopUiArt.Warning,
                            true, false, TextAlignmentOptions.MidlineLeft);
                        statusLbl.enableAutoSizing = true;
                        statusLbl.fontSizeMin = 12f;
                        statusLbl.fontSizeMax = 16f;
                        var detailLbl = CoreLoopUiArt.Text("TelegraphDetail" + i, topBanners, textX, nextY + 56f, textW, 38f,
                            telegraph.DetailText, 16f, interrupted ? CoreLoopUiArt.Muted : CoreLoopUiArt.Ink,
                            !interrupted, true, TextAlignmentOptions.TopLeft);
                        detailLbl.enableAutoSizing = true;
                        detailLbl.fontSizeMin = 12f;
                        detailLbl.fontSizeMax = 16f;
                    }
                    else
                    {
                        float y = nextY + i * 52f;
                        float tw = portrait ? 1012f : 1080f;
                        float tx = centerX - tw * 0.5f;
                        CoreLoopUiArt.Image("TelegraphBack" + i, topBanners, tx, y, tw, 46f,
                            "hud-strip", interrupted ? new Color(.77f, .88f, .81f, .92f)
                                : new Color(.97f, .92f, .8f, .93f), raycast: false);
                        CoreLoopUiArt.Badge(topBanners, "TelegraphStatus" + i, tx + 14f, y + 2f, 196f,
                            telegraph.StatusTag, interrupted ? CoreLoopUiArt.Jade : CoreLoopUiArt.Warning);
                        CoreLoopUiArt.Text("TelegraphDetail" + i, topBanners, tx + 222f, y + 2f, tw - 236f, 42f,
                            telegraph.DetailText, 21f, interrupted ? CoreLoopUiArt.Muted : CoreLoopUiArt.Ink,
                            !interrupted, false);
                    }
                }
                nextY += useArtStrips ? 131f : (visibleCount * 52f);
            }

            ActiveTopBannerBottomY = IsVisible && nextY > 122f ? nextY : 0f;

            // 左下角紧凑提示：横屏避开居中 TargetHint/Confirm；竖屏置于底部辅助带上方安全位置
            float petHintY = portrait ? (1296f - Mathf.Max(0f, viewportSnap.LogicalSafeBottomInsetPx)) : 1010f;
            float petHintW = portrait ? 620f : 640f;
            CoreLoopUiArt.Image("PetActionHintBack", transform, 34f, petHintY, petHintW, 52f,
                "hud-strip", new Color(.95f, .92f, .83f, .9f), raycast: false);
            CoreLoopUiArt.Text("PetActionHint", transform, 50f, petHintY + 4f, petHintW - 32f, 44f,
                UiText.Get(UiTextIds.UI_CORELOOP_0029),
                19f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineLeft);
        }
    }
}
