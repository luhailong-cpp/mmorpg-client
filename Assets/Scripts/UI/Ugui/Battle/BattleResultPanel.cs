using System;
using System.Collections.Generic;
using MmorpgClient.Game.Battle;
using MmorpgClient.UI.Ugui.TacticalPuzzle;
using MmorpgClient.UI.Ugui.TrialJournal;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 结算屏(turn-battle-presentation.md §4):OnBattleEnd 后
    /// "胜利 / 失败 / 平局"大字弹入(2.4 → 1.0 BackOut)→ 奖励逐条从右飞入 → 确认按钮淡入;
    /// 按钮淡入后倒计时 <see cref="AutoReturnSeconds"/> 秒自动收起、回到场景,也可提前点「返回场景」
    /// (两条路径同一个回调,BattleUiRoot 在回调里调 AckBattleEnd,契约不变)。补弹的结果不倒计时,等玩家点「知道了」。
    /// </summary>
    public sealed class BattleResultPanel
    {
        private const float PanelW = 900f;
        private const float PanelH = 720f;
        private const float RowStartY = 236f;
        private const float RowsViewportHeight = 360f;
        private const float RowHeight = 44f;
        private const float RowDelay = 0.12f;

        private readonly RectTransform _root;
        private readonly RectTransform _rewardViewport;
        private readonly CanvasGroup _group;
        private readonly TMP_Text _titleText;
        private readonly TMP_Text _roundsText;
        private readonly RectTransform _rows;
        private readonly ScrollRect _rewardScroll;
        private readonly UiTextButton _confirmButton;
        private readonly UiTextButton _watchReplayButton;
        private readonly UiTextButton _shareReplayButton;
        private readonly CanvasGroup _confirmGroup;
        private readonly List<GameObject> _rowObjects = new List<GameObject>();
        private readonly object _token = new object();
        private readonly Action _onConfirm;
        private readonly Action<ulong> _onWatchReplay;
        private readonly Action<uint> _onOpenTrialJournal;
        private readonly Action<ulong> _onShareReplay;
        private readonly TrialJournalBattleResultHint _trialJournalHint;
        private readonly TacticalPuzzleBattleResultHint _tacticalPuzzleHint;
        private ulong _replayBattleId;
        private string _activeConfirmText = string.Empty;
        private float _currentRowsViewportHeight = RowsViewportHeight;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RectTransform Root => _root;

        public BattleResultPanel(UnityEngine.Transform parent, Action onConfirm, Action<ulong> onWatchReplay = null,
            Action<uint> onOpenTrialJournal = null, Action<ulong> onShareReplay = null)
        {
            _onConfirm = onConfirm;
            _onWatchReplay = onWatchReplay;
            _onOpenTrialJournal = onOpenTrialJournal;
            _onShareReplay = onShareReplay;
            _root = QdaoUguiFactory.CreateCenteredRect("BattleResultPanel", parent, PanelW, PanelH);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.raycastTarget = true;
            QdaoMaster1to1.AttachSafeFit(_root, PanelW + 112f, PanelH + 112f);
            _group = _root.gameObject.AddComponent<CanvasGroup>();

            _titleText = QdaoUguiFactory.CreateText("Title", _root, 0f, 36f, PanelW, 110f,
                string.Empty, 92f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_titleText, true);
            _titleText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _titleText.rectTransform.anchoredPosition += new Vector2(PanelW * 0.5f, -55f);
            try
            {
                _titleText.outlineWidth = 0.25f;
                _titleText.outlineColor = new Color32(40, 20, 10, 230);
            }
            catch (Exception)
            {
                // 无 SDF 材质实例时描边不可用
            }
            _roundsText = QdaoUguiFactory.CreateText("Rounds", _root, 0f, 156f, PanelW, 36f,
                string.Empty, 24f, QdaoUguiTheme.MutedBrown, TextAlignmentOptions.Center);
            var viewport = QdaoUguiFactory.CreateRect("RowsViewport", _root, 120f, RowStartY, PanelW - 240f, RowsViewportHeight);
            _rewardViewport = viewport;
            viewport.gameObject.AddComponent<RectMask2D>();
            var surface = viewport.gameObject.AddComponent<Image>();
            surface.color = new Color(1f, 1f, 1f, 0.001f);
            surface.raycastTarget = true;
            _rows = QdaoUguiFactory.CreateRect("Rows", viewport, 0f, 0f, PanelW - 240f, RowsViewportHeight);
            _rewardScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _rewardScroll.viewport = viewport;
            _rewardScroll.content = _rows;
            _rewardScroll.horizontal = false;
            _rewardScroll.vertical = true;
            _rewardScroll.movementType = ScrollRect.MovementType.Clamped;
            _rewardScroll.scrollSensitivity = RowHeight;
            _rewardScroll.inertia = false;

            _confirmButton = BattleUiWidgets.CreateTextButton("Confirm", _root,
                (PanelW - 260f) * 0.5f, PanelH - 116f, 260f, 76f,
                LiveConfirmText, 26f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_confirmButton.Plate, "button_9slice");
            _confirmGroup = _confirmButton.Rect.gameObject.AddComponent<CanvasGroup>();
            _confirmButton.Button.onClick.AddListener(() => _onConfirm?.Invoke());

            // 现场与补弹结算的「看回放」与「分享战报回放」入口
            _watchReplayButton = BattleUiWidgets.CreateTextButton("WatchReplay", _root,
                PanelW * 0.5f - 390f, PanelH - 116f, 236f, 76f,
                UiText.Get(UiTextIds.GAME_UNDERDOG_WATCH_REPLAY_BTN), 24f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_watchReplayButton.Plate, "button_9slice");
            _watchReplayButton.Button.onClick.AddListener(() =>
            {
                if (_replayBattleId != 0) _onWatchReplay?.Invoke(_replayBattleId);
            });
            _watchReplayButton.SetVisible(false);

            _shareReplayButton = BattleUiWidgets.CreateTextButton("ShareReplay", _root,
                (PanelW - 246f) * 0.5f, PanelH - 116f, 246f, 76f,
                UiText.Get(UiTextIds.GAME_UNDERDOG_SHARE_REPORT_BTN), 24f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_shareReplayButton.Plate, "button_9slice");
            _shareReplayButton.Button.onClick.AddListener(() =>
            {
                if (_replayBattleId == 0) return;
                CancelAutoConfirmCountdown();
                _onShareReplay?.Invoke(_replayBattleId);
            });
            _shareReplayButton.SetVisible(false);

            // 试炼志行内提示条（仅在 TrialJournalEntryId != 0 时展示，不弹窗打断）
            _trialJournalHint = new TrialJournalBattleResultHint(_root, 40f, 510f, entryId => _onOpenTrialJournal?.Invoke(entryId));
            // 万象残局坊结算条（仅在 TacticalPuzzleContext != null 时展示，与试炼志互斥）
            _tacticalPuzzleHint = new TacticalPuzzleBattleResultHint(_root, 40f, 476f);

            BattleFidelityArt.ApplyPanel(_root);
            Hide();
        }

        /// <summary>
        /// 展示结算。fallbackTeamIndex:结算数据缺失时用战斗屏记录的我方 team。
        /// autoConfirm:true 时按钮淡入后倒数 <see cref="AutoReturnSeconds"/> 秒自动确认（不再因嵌入核心结算块而隐式关闭）。
        /// </summary>
        public void Show(BattleEndS2C end, uint fallbackTeamIndex, bool coreSettlementVisible = false,
            bool autoConfirm = true, string confirmText = null)
        {
            if (end == null || _root == null) return;
            var settlement = end.Settlement;
            eBattleOutcome outcome = settlement != null ? settlement.Outcome : end.Outcome;
            uint myTeam = settlement != null ? settlement.PlayerTeamIndex : fallbackTeamIndex;
            // 本局作废(服务端为这一局写了作废决定):没有胜负、奖励、消耗与战后状态,settlement 里只有身份与展示字段。
            // 必须排在胜负判断之前 —— 落进下面的 else 会显示成「失败」,奖励行还会列出「HP 0 / MP 0」。
            bool voided = BattleClient.IsVoidEnd(end);

            bool puzzleHintVisible = !voided && _tacticalPuzzleHint != null && _tacticalPuzzleHint.ShowForLive(end);
            if (!puzzleHintVisible) _tacticalPuzzleHint?.Hide();
            var journalSnap = AppBootstrap.Instance?.GameClient?.TrialJournal?.Snapshot;
            bool hintVisible = !voided && !puzzleHintVisible && _onOpenTrialJournal != null && _trialJournalHint != null
                && _trialJournalHint.ShowForLive(end, journalSnap);
            if (!hintVisible) _trialJournalHint?.Hide();
            ApplySettlementBandLayout(coreSettlementVisible, hintVisible || puzzleHintVisible);

            ResolveTitle(outcome, myTeam, voided, out string title, out Color titleColor);
            string subtitle = voided ? VoidSubtitle
                : settlement != null ? UiText.Format(UiTextIds.GAME_BATTLE_0142,settlement.TotalRounds) : string.Empty;
            var lines = voided ? BuildVoidLines() : BuildRewardLines(end);
            ulong liveReplayId = _onWatchReplay != null && BattleReportClient.CanWatchReplayFromLive(end)
                ? (end.BattleId != 0ul ? end.BattleId : (settlement?.BattleId ?? 0ul))
                : 0ul;
            ConfigureActionButtons(liveReplayId);
            string buttonText = string.IsNullOrEmpty(confirmText) ? LiveConfirmText : confirmText;
            // 有以弱胜强金印或 PVE 首领战败需要看破招诊断时自动延长停留秒数，免得玩家还没来得及晒单/看诊断就被 3 秒切走
            bool holdLonger = autoConfirm && !voided && settlement != null && (
                settlement.UnderdogDeficitPct >= 12u
                || settlement.HighlightKind == BattleHighlightKind.BattleHighlightUnderdogReversal
                || (MmorpgClient.Game.CoreLoop.CoreGameplayLoopModels.IsBossTrialKind(settlement.BossTrialKind)
                    && !((outcome == eBattleOutcome.BattleOutcomeSideAWin && myTeam == 0u)
                         || (outcome == eBattleOutcome.BattleOutcomeSideBWin && myTeam == 1u))));
            int confirmSeconds = !autoConfirm ? 0 : (holdLonger ? 10 : AutoReturnSeconds);
            Present(title, titleColor, subtitle, lines, buttonText, confirmSeconds);
        }

        /// <summary>
        /// 从场景轻量战果浮条点击「详情」展开：角色此时已回到场景，按钮文案为「关闭」且不自动倒计时，
        /// 方便玩家细看奖励明细、材料拆解与试炼志/残局操作条。
        /// </summary>
        public void ShowDetail(BattleEndS2C end, uint fallbackTeamIndex, bool coreSettlementVisible = false)
            => Show(end, fallbackTeamIndex, coreSettlementVisible, autoConfirm: false, confirmText: DetailConfirmText);

        /// <summary>
        /// 补弹一局近期战斗结果(落地补查到的、玩家还没看过的那一局,服务端 docs/design/battle-result-recovery.md §7)。
        /// 胜负口径与 <see cref="Show"/> 相同，奖励明细取已提交的战果。
        /// </summary>
        public void ShowRecovered(PlayerBattleResult result)
        {
            if (result == null || _root == null) return;
            bool voided = BattleResultRecoveryClient.IsVoid(result);
            _tacticalPuzzleHint?.Hide();
            var journalSnap = AppBootstrap.Instance?.GameClient?.TrialJournal?.Snapshot;
            bool hintVisible = !voided && _onOpenTrialJournal != null && _trialJournalHint != null
                && _trialJournalHint.ShowForRecovered(result, journalSnap);
            if (!hintVisible) _trialJournalHint?.Hide();
            ApplySettlementBandLayout(coreSettlementVisible: false, hintVisible);
            ResolveTitle((eBattleOutcome)result.Outcome, result.TeamIndex, voided, out string title, out Color titleColor);
            ulong replayBattleId = _onWatchReplay != null && BattleReportClient.CanWatchReplayFromRecovered(result)
                ? result.BattleId
                : 0UL;
            ConfigureActionButtons(replayBattleId);
            Present(title, titleColor, voided ? VoidSubtitle : BuildRecoveredSubtitle(result), BuildRecoveredLines(result),
                RecoveredConfirmText, autoConfirmSeconds: 0);
        }

        /// <summary>权威材料拆解块占据奖励列表下方时，为它留出独立区域。</summary>
        public void SetCoreSettlementVisible(bool visible)
            => ApplySettlementBandLayout(visible, (_trialJournalHint != null && _trialJournalHint.IsVisible)
                || (_tacticalPuzzleHint != null && _tacticalPuzzleHint.IsVisible));

        private void ApplySettlementBandLayout(bool coreSettlementVisible, bool trialHintVisible)
        {
            bool puzzleVisible = _tacticalPuzzleHint != null && _tacticalPuzzleHint.IsVisible;
            if (coreSettlementVisible && trialHintVisible)
            {
                _currentRowsViewportHeight = 88f;
                _trialJournalHint?.SetVerticalPosition(330f);
                _tacticalPuzzleHint?.SetVerticalPosition(312f);
            }
            else if (coreSettlementVisible)
            {
                _currentRowsViewportHeight = 170f;
            }
            else if (trialHintVisible)
            {
                _currentRowsViewportHeight = puzzleVisible ? 228f : 264f;
                _trialJournalHint?.SetVerticalPosition(510f);
                _tacticalPuzzleHint?.SetVerticalPosition(476f);
            }
            else
            {
                _currentRowsViewportHeight = RowsViewportHeight;
            }
            _rewardViewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _currentRowsViewportHeight);
            _rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(_currentRowsViewportHeight, _rowObjects.Count * RowHeight));
        }

        private void ConfigureActionButtons(ulong replayBattleId)
        {
            _replayBattleId = replayBattleId;
            bool showReplay = replayBattleId != 0 && _watchReplayButton != null;
            bool showShare = replayBattleId != 0 && _shareReplayButton != null && _onShareReplay != null;
            _watchReplayButton?.SetVisible(showReplay);
            _shareReplayButton?.SetVisible(showShare);
            if (_confirmButton?.Rect != null)
            {
                if (showReplay && showShare)
                {
                    _watchReplayButton.Rect.anchoredPosition = new Vector2(68f, -(PanelH - 116f));
                    _shareReplayButton.Rect.anchoredPosition = new Vector2(322f, -(PanelH - 116f));
                    _confirmButton.Rect.anchoredPosition = new Vector2(586f, -(PanelH - 116f));
                }
                else if (showReplay)
                {
                    _watchReplayButton.Rect.anchoredPosition = new Vector2(PanelW * 0.5f - 280f, -(PanelH - 116f));
                    _confirmButton.Rect.anchoredPosition = new Vector2(PanelW * 0.5f + 40f, -(PanelH - 116f));
                }
                else
                {
                    _confirmButton.Rect.anchoredPosition = new Vector2((PanelW - 260f) * 0.5f, -(PanelH - 116f));
                }
            }
        }

        private void CancelAutoConfirmCountdown()
        {
            KillTweens();
            if (_confirmGroup != null)
            {
                _confirmGroup.alpha = 1f;
                _confirmGroup.interactable = true;
                _confirmGroup.blocksRaycasts = true;
            }
            if (!string.IsNullOrEmpty(_activeConfirmText))
                _confirmButton?.SetText(_activeConfirmText);
        }

        // 胜负大字:作废排在最前(落进「失败」分支会显示成输了);胜 = outcome 对照我方 team。
        private static void ResolveTitle(eBattleOutcome outcome, uint myTeam, bool voided, out string title, out Color color)
        {
            if (voided)
            {
                title = VoidTitle;
                color = QdaoUguiTheme.MutedBrown;
            }
            else if (outcome == eBattleOutcome.BattleOutcomeDraw)
            {
                title = UiText.Get(UiTextIds.GAME_BATTLE_0143);
                color = QdaoUguiTheme.MutedBrown;
            }
            else if ((outcome == eBattleOutcome.BattleOutcomeSideAWin && myTeam == 0) ||
                     (outcome == eBattleOutcome.BattleOutcomeSideBWin && myTeam == 1))
            {
                title = UiText.Get(UiTextIds.GAME_BATTLE_0144);
                color = QdaoUguiTheme.Html("#205B46");
            }
            else if (outcome == eBattleOutcome.BattleOutcomeOngoing)
            {
                title = UiText.Get(UiTextIds.GAME_BATTLE_0140);
                color = BattleFidelityArt.Ink;
            }
            else
            {
                title = UiText.Get(UiTextIds.GAME_BATTLE_0145);
                color = BattleUiStyle.DamageText;
            }
        }

        // autoConfirmSeconds > 0:确认键淡入后倒计时这么多秒自动确认;0 = 只能手动点。
        private void Present(string title, Color titleColor, string subtitle, List<string> lines, string confirmText,
            int autoConfirmSeconds)
        {
            _activeConfirmText = confirmText ?? string.Empty;
            _titleText.text = title;
            _titleText.color = titleColor;
            _roundsText.text = subtitle;
            _confirmButton.SetText(confirmText);
            KillTweens();
            ClearRows();
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            _group.alpha = 1f;
            // 奖励数量可配置：内容增长后仍能滚动查看末行，每次展示从顶部开始。
            _rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(_currentRowsViewportHeight, lines.Count * RowHeight));
            _rewardScroll.StopMovement();
            _rows.anchoredPosition = Vector2.zero;
            _rewardScroll.verticalNormalizedPosition = 1f;

            // 大字弹入
            var titleRect = _titleText.rectTransform;
            titleRect.localScale = Vector3.one * 2.4f;
            var tc = _titleText.color; tc.a = 0f; _titleText.color = tc;
            RealtimeTween.To(2.4f, 1f, 0.42f).SetEase(RealtimeEase.BackOut).SetIgnoreEngineTimeScale(true).SetTarget(_token)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (titleRect == null) return;
                    titleRect.localScale = new Vector3(t.Value.x, t.Value.x, 1f);
                    var c = _titleText.color;
                    c.a = Mathf.Clamp01((2.4f - t.Value.x) / 1.0f);
                    _titleText.color = c;
                }));

            // 奖励逐条飞入
            float rowsW = PanelW - 240f;
            for (int i = 0; i < lines.Count; i++)
            {
                var text = QdaoUguiFactory.CreateText($"Row{i}", _rows, 0f, i * RowHeight, rowsW, RowHeight,
                    lines[i], 26f, BattleFidelityArt.Ink);
                var go = text.gameObject;
                _rowObjects.Add(go);
                var rect = text.rectTransform;
                var c0 = text.color; c0.a = 0f; text.color = c0;
                float rowY = -i * RowHeight;
                RealtimeTween.To(0f, 1f, 0.3f).SetDelay(0.45f + i * RowDelay).SetEase(RealtimeEase.CubicOut).SetIgnoreEngineTimeScale(true).SetTarget(_token)
                    .OnUpdate((RealtimeTweenCallback1)(t =>
                    {
                        if (go == null) return;
                        float k = t.Value.x;
                        rect.anchoredPosition = new Vector2(260f * (1f - k), rowY);
                        var c = text.color; c.a = k; text.color = c;
                    }));
            }

            // 确认键淡入(等最后一条飞入完)
            _confirmGroup.alpha = 0f;
            _confirmGroup.interactable = false;
            _confirmGroup.blocksRaycasts = false;
            float confirmDelay = 0.45f + lines.Count * RowDelay + 0.2f;
            RealtimeTween.To(0f, 1f, 0.3f).SetDelay(confirmDelay).SetIgnoreEngineTimeScale(true).SetTarget(_token)
                .OnUpdate((RealtimeTweenCallback1)(t => { if (_confirmGroup != null) _confirmGroup.alpha = t.Value.x; }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (_confirmGroup == null) return;
                    _confirmGroup.alpha = 1f;
                    _confirmGroup.interactable = true;
                    _confirmGroup.blocksRaycasts = true;
                    if (autoConfirmSeconds > 0) StartAutoConfirm(confirmText, autoConfirmSeconds);
                }));
        }

        // 倒计时走完按点了确认键处理(同一个回调)。挂在 _token 上:Hide / 再次展示时随 KillTweens 作废,不会迟到确认。
        private void StartAutoConfirm(string confirmText, int seconds)
        {
            int shown = -1;
            void Render(float left)
            {
                int whole = Mathf.CeilToInt(left);
                if (whole == shown) return; // 只在整秒变化时改字
                shown = whole;
                _confirmButton.SetText($"{confirmText}({whole})");
            }
            Render(seconds);
            RealtimeTween.To(seconds, 0f, seconds).SetEase(RealtimeEase.Linear).SetIgnoreEngineTimeScale(true).SetTarget(_token)
                .OnUpdate((RealtimeTweenCallback1)(t => Render(t.Value.x)))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    // 画布已随场景切换销毁时不再回调宿主
                    if (IsVisible) _onConfirm?.Invoke();
                }));
        }

        public void Hide()
        {
            KillTweens();
            _trialJournalHint?.Hide();
            _tacticalPuzzleHint?.Hide();
            if (_root != null) _root.gameObject.SetActive(false);
        }

        /// <summary>
        /// 两个背包都放不下时,服务器把本局获得的道具整批改由邮件发放(BattleEndS2C.items_mailed,
        /// 服务端 docs/design/battle-overflow-mail.md)。这一行告诉玩家去邮箱领,别在背包里找。
        /// 写「改由」不写「已」:收到结算时邮件多半还在寄送途中(存档提交之后才寄),邮件服务不可达时会更晚到。
        /// </summary>
        public static string ItemsMailedLine => UiText.Get(UiTextIds.UI_BATTLE_0140);

        /// <summary>本局作废时结算面板的标题。</summary>
        public static string VoidTitle => UiText.Get(UiTextIds.GAME_BATTLE_0137);
        /// <summary>本局作废时标题下的一行(平时这里是「共 N 回合」)。</summary>
        public static string VoidSubtitle => UiText.Get(UiTextIds.UI_BATTLE_0141);

        /// <summary>现场结算面板的确认键:收起之后回到场景。</summary>
        public static string LiveConfirmText => UiText.Get(UiTextIds.UI_BATTLE_0142);
        /// <summary>回到场景后从轻量浮条展开详情时的确认键文案。</summary>
        public static string DetailConfirmText => UiText.Get(UiTextIds.COMMON_CLOSE);
        /// <summary>
        /// 现场结算的确认键淡入后,再停这么多秒自动返回场景(键上显示「返回场景(3)」倒数)。
        /// 回合制战斗打完全员自动回场景,不要求每人点一下;想早点回可以提前点。
        /// </summary>
        public const int AutoReturnSeconds = 3;
        /// <summary>补弹结果的确认键:玩家已经在场景里,只是看完。</summary>
        public static string RecoveredConfirmText => UiText.Get(UiTextIds.UI_BATTLE_0143);
        /// <summary>补弹结果说明行的开头:告诉玩家这是之前没看到的一局。</summary>
        public static string RecoveredSubtitlePrefix => UiText.Get(UiTextIds.UI_BATTLE_0144);
        /// <summary>服务端只存下了一部分物品行(配置号最小的那些)时补一句。</summary>
        public static string TruncatedLinesLine => UiText.Get(UiTextIds.UI_BATTLE_0145);

        /// <summary>
        /// 本局作废时的说明行(纯逻辑,EditMode 可测),代替奖励行:作废的 settlement 里没有任何效果,
        /// 按 <see cref="BuildRewardLines"/> 列出来会是一串 +0 和「HP 0 / MP 0」。
        /// 原因(战斗服故障、超过期限、活动取消)服务端不区分下发,这里只说对玩家有用的事实。
        /// </summary>
        public static List<string> BuildVoidLines()
        {
            return new List<string>
            {
                UiText.Get(UiTextIds.UI_BATTLE_0146),
                UiText.Get(UiTextIds.UI_BATTLE_0147),
                UiText.Get(UiTextIds.UI_BATTLE_0148),
            };
        }

        /// <summary>现场结算奖励行（优先叠加 scene 落账后的经验、银两、升级与周软上限衰减信息，保持旧结算兼容）。</summary>
        public static List<string> BuildRewardLines(BattleEndS2C end)
        {
            if (end == null) return BuildRewardLines((BattleSettlementData)null, false);
            var lines = BuildRewardLines(end.Settlement, end.ItemsMailed);
            if (end.Settlement == null) return lines;

            if (end.ExpGain > end.Settlement.ExpGain && lines.Count > 0 && lines[0].StartsWith(UiText.Get(UiTextIds.UI_BATTLE_0149), StringComparison.Ordinal))
            {
                lines[0] = UiText.Format(UiTextIds.UI_BATTLE_0150,end.ExpGain);
            }
            if (end.SilverGain > 0 && end.Settlement.CurrencyGains.Count == 0
                && end.SilverGain > end.Settlement.GoldGain && lines.Count > 1 && lines[1].StartsWith(UiText.Get(UiTextIds.CURRENCY_GOLD), StringComparison.Ordinal))
            {
                lines[1] = end.BattleSilverDiminished
                    ? UiText.Format(UiTextIds.UI_BATTLE_0151,end.SilverGain)
                    : UiText.Format(UiTextIds.UI_BATTLE_0152,end.SilverGain);
            }
            else if (end.BattleSilverDiminished)
            {
                lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0153));
            }
            if (end.LevelAfter > end.LevelBefore && end.LevelBefore > 0)
            {
                lines.Insert(0, UiText.Format(UiTextIds.UI_BATTLE_0154,end.LevelBefore,end.LevelAfter));
            }
            return lines;
        }

        /// <summary>
        /// 奖励行文案(纯逻辑,EditMode 可测)。itemsMailed:本局获得的道具改由邮件发放,在道具行之后加一行提示;
        /// 没有获得道具时不加。
        /// </summary>
        public static List<string> BuildRewardLines(BattleSettlementData settlement, bool itemsMailed = false)
        {
            var lines = new List<string>();
            if (settlement == null)
            {
                lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0155));
                return lines;
            }
            lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0150,settlement.ExpGain));
            if (settlement.CurrencyGains.Count > 0)
            {
                foreach (var currency in settlement.CurrencyGains)
                    lines.Add($"{CurrencyName(currency.CurrencyType)}  +{currency.Amount}");
            }
            else
            {
                // 兼容旧结算：GoldGain 入的是 kCurrencyGold，契约 §0-1 叫“银两”。
                lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0152,settlement.GoldGain));
            }
            if (settlement.ItemsGained != null && settlement.ItemsGained.Count > 0)
            {
                foreach (var item in settlement.ItemsGained)
                    lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0156,item.ItemTableId,item.Count));
                if (itemsMailed) lines.Add(ItemsMailedLine);
            }
            else
            {
                lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0157));
            }
            if (settlement.ItemsConsumed != null && settlement.ItemsConsumed.Count > 0)
            {
                foreach (var item in settlement.ItemsConsumed)
                    lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0158,item.ItemTableId,item.Count));
            }
            string state = UiText.Format(UiTextIds.UI_BATTLE_0159,settlement.Health,settlement.Mana);
            if (settlement.IsDead) state += UiText.Get(UiTextIds.UI_BATTLE_0160);
            if (settlement.Fled) state += UiText.Get(UiTextIds.UI_BATTLE_0161);
            lines.Add(state);
            return lines;
        }

        /// <summary>
        /// 补弹结果的说明行:这是之前没看到的一局、什么时候结束、打了几回合。
        /// 时间用 finished_at_ms,为 0 时用 settled_at_ms,两者都没有就不写时间。
        /// </summary>
        public static string BuildRecoveredSubtitle(PlayerBattleResult result)
        {
            if (result == null) return string.Empty;
            ulong ms = result.FinishedAtMs != 0 ? result.FinishedAtMs : result.SettledAtMs;
            string when = ms != 0 && ms <= MaxUnixMilliseconds
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms).ToLocalTime()
                      .ToString("MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + UiText.Get(UiTextIds.UI_BATTLE_0162)
                : string.Empty;
            return UiText.Format(UiTextIds.UI_BATTLE_0163,RecoveredSubtitlePrefix,when,result.TotalRounds);
        }

        private static readonly ulong MaxUnixMilliseconds = (ulong)DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

        /// <summary>
        /// 补弹结果取自服务端存下的近期战果。作废局与现场面板共用说明行。
        /// </summary>
        public static List<string> BuildRecoveredLines(PlayerBattleResult result)
        {
            if (result == null) return new List<string> { UiText.Get(UiTextIds.UI_BATTLE_0155) };
            if (BattleResultRecoveryClient.IsVoid(result)) return BuildVoidLines();
            var lines = new List<string>();
            if (result.LevelAfter > result.LevelBefore && result.LevelBefore > 0)
                lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0154,result.LevelBefore,result.LevelAfter));
            if (result.ExpGain > 0) lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0150,result.ExpGain));
            if (result.Currencies.Count > 0)
            {
                foreach (var currency in result.Currencies)
                    lines.Add($"{CurrencyName(currency.CurrencyType)}  +{currency.Amount}");
            }
            else
            {
                lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0164));
            }
            if (result.BattleSilverDiminished) lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0153));
            if (result.ItemsGained.Count > 0)
            {
                foreach (var item in result.ItemsGained)
                    lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0156,item.ItemTableId,item.Count));
                if (result.ItemsMailed) lines.Add(ItemsMailedLine);
            }
            else
            {
                lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0157));
            }
            foreach (var item in result.ItemsConsumed)
                lines.Add(UiText.Format(UiTextIds.UI_BATTLE_0158,item.ItemTableId,item.Count));
            if (result.LinesTruncated) lines.Add(TruncatedLinesLine);
            if (result.IsDead && result.Fled) lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0165));
            else if (result.IsDead) lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0166));
            else if (result.Fled) lines.Add(UiText.Get(UiTextIds.UI_BATTLE_0167));
            return lines;
        }

        /// <summary>货币显示名(契约 §0-1 的叫法);不认识的类型原样带编号。</summary>
        private static string CurrencyName(uint currencyType)
            => MmorpgClient.Game.Common.CurrencyLabels.Name(currencyType, UiText.Format(UiTextIds.GAME_BATTLE_0157,currencyType));

        private void KillTweens()
        {
            RealtimeTween.Kill(_token);
            if (_confirmGroup != null)
            {
                _confirmGroup.alpha = 1f;
                _confirmGroup.interactable = true;
                _confirmGroup.blocksRaycasts = true;
            }
            if (_titleText != null)
            {
                _titleText.rectTransform.localScale = Vector3.one;
                var c = _titleText.color; c.a = 1f; _titleText.color = c;
            }
        }

        private void ClearRows()
        {
            foreach (var go in _rowObjects)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
            _rowObjects.Clear();
        }
    }
}
