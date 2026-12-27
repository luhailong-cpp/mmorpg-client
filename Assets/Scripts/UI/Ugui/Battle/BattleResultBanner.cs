using System;
using MmorpgClient.Game.Battle;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 场景非阻断战果浮条（战斗退出回场景后浮于场景中上部空域）：
    /// - 绝不开启全屏暗罩、绝不挂载 GameplayInputBlocker，屏幕其余区域立即可点击行走与交互；
    /// - 淡入后倒计时 <see cref="AutoDismissSeconds"/> 秒自动淡出并通知宿主（AckBattleEnd）；
    /// - 玩家可随时点击「详情」展开完整 <see cref="BattleResultPanel"/>（展开时中止自动淡出），
    ///   或点击上下文快捷入口（如升级「前往加点」/ 试炼志「看试炼志」），也可提前点倒计时按钮收起。
    /// </summary>
    public sealed class BattleResultBanner
    {
        /// <summary>
        /// 2560×1080 设计区中上部空域：避开顶部定位/ToastRect(y=150..206)、主城进度条(y=138..312)、
        /// 右侧任务组队栏(x>=1704)、小游戏右上胶囊(x>=2200)与屏幕中央主角(y=540)。
        /// </summary>
        public static readonly Rect BannerRect = new Rect(700f, 326f, 980f, 96f);

        /// <summary>淡入完成后自动停留的秒数，与既有自动退出节奏一致。</summary>
        public const int AutoDismissSeconds = BattleResultPanel.AutoReturnSeconds;
        private const float FadeInSeconds = 0.2f;
        private const float FadeOutSeconds = 0.3f;

        private const float BadgeWidth = 148f;
        private const float SummaryX = 168f;
        private const float QuickBtnX = 618f;
        private const float QuickBtnW = 132f;
        private const float DetailBtnX = 760f;
        private const float DetailBtnW = 104f;
        private const float DismissBtnX = 874f;
        private const float DismissBtnW = 90f;

        private static readonly Color BannerBg = new Color(0.95f, 0.92f, 0.85f, 0.96f);
        private static readonly Color BadgeBgVictory = new Color(0.12f, 0.37f, 0.28f, 0.96f);
        private static readonly Color BadgeBgDefeat = new Color(0.56f, 0.18f, 0.16f, 0.96f);
        private static readonly Color BadgeBgNeutral = new Color(0.36f, 0.31f, 0.25f, 0.94f);
        private static readonly Color ProgressTrackColor = new Color(0.76f, 0.74f, 0.66f, 0.75f);
        private static readonly Color ProgressFillVictory = QdaoUguiTheme.Html("#205B46");
        private static readonly Color ProgressFillDefeat = new Color(0.68f, 0.22f, 0.18f, 1f);
        private static readonly Color ProgressFillNeutral = QdaoUguiTheme.MutedBrown;

        private readonly RectTransform _root;
        private readonly CanvasGroup _group;
        private readonly Image _badgeBg;
        private readonly TMP_Text _titleText;
        private readonly TMP_Text _subtitleText;
        private readonly TMP_Text _summaryText;
        private readonly UiTextButton _quickButton;
        private readonly UiTextButton _detailButton;
        private readonly UiTextButton _dismissButton;
        private readonly Image _progressFill;
        private readonly RectTransform _progressFillRect;

        private readonly object _token = new object();
        private readonly Action _onDismissed;
        private readonly Action _onOpenDetail;
        private readonly Action<BattleResultQuickActionKind, uint> _onQuickAction;

        private BattleResultQuickActionKind _quickActionKind;
        private uint _trialJournalEntryId;

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RectTransform Root => _root;

        public BattleResultBanner(
            UnityEngine.Transform parent,
            Action onDismissed,
            Action onOpenDetail,
            Action<BattleResultQuickActionKind, uint> onQuickAction = null)
        {
            _onDismissed = onDismissed;
            _onOpenDetail = onOpenDetail;
            _onQuickAction = onQuickAction;

            var bg = BattleUiWidgets.CreatePanel(
                "BattleResultBanner",
                parent,
                BannerRect.x,
                BannerRect.y,
                BannerRect.width,
                BannerRect.height,
                BannerBg,
                raycastTarget: true);
            BattleRoundCounter.ApplyNineSlice(bg, "panel_9slice");
            bg.color = BannerBg;
            _root = (RectTransform)bg.transform;
            _group = _root.gameObject.AddComponent<CanvasGroup>();

            _badgeBg = QdaoUguiFactory.CreateImage(
                "OutcomeBadge", _root, 12f, 12f, BadgeWidth, 68f, null, raycastTarget: false);
            _badgeBg.color = BadgeBgVictory;

            _titleText = QdaoUguiFactory.CreateText(
                "Title", _badgeBg.transform, 0f, 4f, BadgeWidth, 38f,
                string.Empty, 28f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_titleText, true);
            _titleText.raycastTarget = false;

            _subtitleText = QdaoUguiFactory.CreateText(
                "Subtitle", _badgeBg.transform, 0f, 42f, BadgeWidth, 22f,
                string.Empty, 16f, QdaoUguiTheme.StatusCream, TextAlignmentOptions.Center);
            _subtitleText.raycastTarget = false;

            _summaryText = QdaoUguiFactory.CreateText(
                "Summary", _root, SummaryX, 12f, DetailBtnX - SummaryX - 16f, 68f,
                string.Empty, 22f, BattleFidelityArt.Ink, TextAlignmentOptions.MidlineLeft);
            _summaryText.textWrappingMode = TextWrappingModes.Normal;
            _summaryText.enableAutoSizing = true;
            _summaryText.fontSizeMin = 15f;
            _summaryText.fontSizeMax = 22f;
            _summaryText.overflowMode = TextOverflowModes.Ellipsis;
            _summaryText.raycastTarget = false;

            _quickButton = BattleUiWidgets.CreateTextButton(
                "BannerQuickAction", _root, QuickBtnX, 18f, QuickBtnW, 56f,
                string.Empty, 20f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_quickButton.Plate, "button_9slice");
            BattleFidelityArt.Button(_quickButton.Button, primary: true);
            _quickButton.Button.onClick.AddListener(HandleQuickClicked);
            _quickButton.SetVisible(false);

            _detailButton = BattleUiWidgets.CreateTextButton(
                "BannerDetail", _root, DetailBtnX, 18f, DetailBtnW, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0138), 20f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_detailButton.Plate, "button_9slice");
            BattleFidelityArt.Button(_detailButton.Button, primary: false);
            _detailButton.Button.onClick.AddListener(HandleDetailClicked);

            _dismissButton = BattleUiWidgets.CreateTextButton(
                "BannerDismiss", _root, DismissBtnX, 18f, DismissBtnW, 56f,
                $"{AutoDismissSeconds}s", 20f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_dismissButton.Plate, "button_9slice");
            BattleFidelityArt.Button(_dismissButton.Button, primary: false);
            _dismissButton.Button.onClick.AddListener(HandleDismissClicked);

            var track = QdaoUguiFactory.CreateImage(
                "AutoDismissTrack", _root, 12f, BannerRect.height - 8f, BannerRect.width - 24f, 4f,
                null, raycastTarget: false);
            track.color = ProgressTrackColor;
            _progressFill = QdaoUguiFactory.CreateImage(
                "AutoDismissFill", track.transform, 0f, 0f, BannerRect.width - 24f, 4f,
                null, raycastTarget: false);
            _progressFillRect = _progressFill.rectTransform;
            _progressFill.color = ProgressFillVictory;

            Hide();
        }

        public void Show(BattleResultBannerSummary summary, int autoDismissSeconds = AutoDismissSeconds)
        {
            if (summary == null || _root == null) return;
            KillTweens();

            _titleText.text = summary.Title;
            _subtitleText.text = summary.Subtitle;
            _summaryText.text = summary.SummaryLine;
            ApplyOutcomeColors(summary.OutcomeKind);

            _quickActionKind = summary.QuickActionKind;
            _trialJournalEntryId = summary.TrialJournalEntryId;
            bool hasQuick = _quickActionKind != BattleResultQuickActionKind.None
                && !string.IsNullOrEmpty(summary.QuickActionLabel)
                && _onQuickAction != null;
            _quickButton.SetVisible(hasQuick);
            if (hasQuick) _quickButton.SetText(summary.QuickActionLabel);

            float summaryRight = hasQuick ? QuickBtnX - 14f : DetailBtnX - 14f;
            _summaryText.rectTransform.sizeDelta = new Vector2(Mathf.Max(160f, summaryRight - SummaryX), 68f);

            float fullBarWidth = BannerRect.width - 24f;
            _progressFillRect.sizeDelta = new Vector2(fullBarWidth, 4f);

            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            _group.alpha = 0f;
            _group.interactable = true;
            _group.blocksRaycasts = true;

            int holdSeconds = Mathf.Max(0, autoDismissSeconds);
            _dismissButton.SetText(holdSeconds > 0 ? $"{holdSeconds}s" : UiText.Get(UiTextIds.UI_BATTLE_0139));

            RealtimeTween.To(0f, 1f, FadeInSeconds)
                .SetEase(RealtimeEase.CubicOut)
                .SetIgnoreEngineTimeScale(true)
                .SetTarget(_token)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (_group != null) _group.alpha = t.Value.x;
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (_group == null || !IsVisible) return;
                    _group.alpha = 1f;
                    if (holdSeconds > 0) StartAutoDismiss(holdSeconds, fullBarWidth);
                }));
        }

        public void Hide()
        {
            KillTweens();
            _quickActionKind = BattleResultQuickActionKind.None;
            _trialJournalEntryId = 0u;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void StartAutoDismiss(int seconds, float fullBarWidth)
        {
            int shown = -1;
            void Render(float left)
            {
                int whole = Mathf.Max(1, Mathf.CeilToInt(left));
                if (whole != shown)
                {
                    shown = whole;
                    _dismissButton.SetText($"{whole}s");
                }
                if (_progressFillRect != null)
                {
                    float ratio = seconds > 0 ? Mathf.Clamp01(left / seconds) : 0f;
                    _progressFillRect.sizeDelta = new Vector2(fullBarWidth * ratio, 4f);
                }
            }

            Render(seconds);
            RealtimeTween.To(seconds, 0f, seconds)
                .SetEase(RealtimeEase.Linear)
                .SetIgnoreEngineTimeScale(true)
                .SetTarget(_token)
                .OnUpdate((RealtimeTweenCallback1)(t => Render(t.Value.x)))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (!IsVisible || _group == null) return;
                    if (_progressFillRect != null) _progressFillRect.sizeDelta = new Vector2(0f, 4f);
                    RealtimeTween.To(1f, 0f, FadeOutSeconds)
                        .SetEase(RealtimeEase.QuadIn)
                        .SetIgnoreEngineTimeScale(true)
                        .SetTarget(_token)
                        .OnUpdate((RealtimeTweenCallback1)(t =>
                        {
                            if (_group != null) _group.alpha = t.Value.x;
                        }))
                        .OnComplete((RealtimeTweenCallback)(() =>
                        {
                            if (!IsVisible) return;
                            Hide();
                            _onDismissed?.Invoke();
                        }));
                }));
        }

        private void HandleDismissClicked()
        {
            if (!IsVisible) return;
            Hide();
            _onDismissed?.Invoke();
        }

        private void HandleDetailClicked()
        {
            if (!IsVisible) return;
            Hide();
            _onOpenDetail?.Invoke();
        }

        private void HandleQuickClicked()
        {
            if (!IsVisible) return;
            var action = _quickActionKind;
            uint entryId = _trialJournalEntryId;
            Hide();
            _onQuickAction?.Invoke(action, entryId);
        }

        private void ApplyOutcomeColors(BattleResultBannerOutcomeKind kind)
        {
            switch (kind)
            {
                case BattleResultBannerOutcomeKind.Victory:
                    _badgeBg.color = BadgeBgVictory;
                    _progressFill.color = ProgressFillVictory;
                    break;
                case BattleResultBannerOutcomeKind.Defeat:
                    _badgeBg.color = BadgeBgDefeat;
                    _progressFill.color = ProgressFillDefeat;
                    break;
                default:
                    _badgeBg.color = BadgeBgNeutral;
                    _progressFill.color = ProgressFillNeutral;
                    break;
            }
        }

        private void KillTweens()
        {
            RealtimeTween.Kill(_token);
            if (_group != null)
            {
                _group.alpha = 1f;
                _group.interactable = true;
                _group.blocksRaycasts = true;
            }
        }
    }
}
