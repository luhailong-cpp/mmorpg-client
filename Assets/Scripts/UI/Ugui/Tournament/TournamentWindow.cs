using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Tournament
{
    using Transform = UnityEngine.Transform;

    /// <summary>
    /// 《群仙问道赛》主窗口 uGUI 视图（1640×900 嵌入 1920×1080 安全区容器）：
    /// - 严格单向数据流：只读取 TournamentOverviewSnapshot / TournamentStandingsSnapshot 与 TournamentUiModel，
    ///   所有点击经事件回抛给 TournamentUiRoot 调 TournamentClient / SpectateClient / BattleReportClient / MailUiRoot；
    /// - 兼容手机横屏 safeArea 与微信/抖音小游戏右上角 140px 胶囊避让（关闭钮避开右上角）；
    /// - 弹窗含 TMP_InputField 时仅在弹窗切换/报错变更时重建，避免刷新打断玩家输入。
    /// </summary>
    public sealed class TournamentWindow
    {
        private const float WinW = TournamentArtCatalog.WindowWidth;
        private const float WinH = TournamentArtCatalog.WindowHeight;
        private const float PadX = 68f;
        private const float InnerW = WinW - PadX * 2f; // 1504

        public RectTransform Root { get; }
        public bool IsVisible => Root != null && Root.gameObject.activeSelf;

        public event Action CloseRequested;
        public event Action RefreshOverviewRequested;
        public event Action<uint, uint> RequestStandingsRequested;
        /// <summary>海选总览卡要本季第 1 页。与 <see cref="RequestStandingsRequested"/> 分开：这一拉不该改掉玩家在列表页选的赛季与页码。</summary>
        public event Action TopStandingsRequested;
        public event Action<string, uint> CreateSquadSubmitted;
        public event Action<uint> UpdateEmblemSubmitted;
        public event Action<ulong, TournamentLeylineElement, IReadOnlyList<ulong>> StartWarmupSubmitted;
        public event Action<ulong, ulong> PredictMatchClicked;
        public event Action<uint> RequestPredictionBoardRequested;
        public event Action<ulong, TournamentLeylineElement> BanLeylineSubmitted;
        public event Action<uint> RequestHighlightsRequested;
        public event Action<ulong> InviteMemberSubmitted;
        public event Action<ulong, bool> RespondInviteClicked;
        public event Action<ulong> LeaveOrKickClicked;
        public event Action<IReadOnlyList<ulong>> UpdateLineupSubmitted;
        public event Action RegisterSquadConfirmed;
        public event Action<ulong, IReadOnlyList<ulong>> StartMatchSubmitted;
        public event Action<ulong> CheerSquadClicked;
        public event Action<uint> ClaimRewardClicked;
        public event Action<ulong> WatchBattleClicked;
        public event Action<ulong> WatchReplayClicked;
        public event Action OpenMailClicked;
        public event Action<TournamentInviteQuickSource> InviteSourceRequested;
        public event Action<uint> EquipLoadoutSwitchRequested;
        public event Action<uint> EquipLoadoutLockedClicked;
        public event Action EquipLoadoutRefreshRequested;

        private readonly TournamentUiModel _model;
        private readonly Func<ulong, string> _resolveCharacterId;

        private readonly RectTransform _windowPanel;
        private readonly TMP_Text _seasonTopLabel;
        private readonly RectTransform _stageRailRoot;
        private readonly RectTransform _tabBarRoot;
        private readonly RectTransform _pageRoot;
        private readonly TMP_Text _footerStatus;
        private readonly RectTransform _modalBackdrop;
        private readonly RectTransform _modalContent;
        private readonly RectTransform _toastBox;
        private readonly Image _toastBg;
        private readonly TMP_Text _toastText;

        private TMP_Text _activeStageSubLabel;
        private TMP_Text _heroStageTagLabel;
        private TMP_Text _intermissionCountdownLabel;
        private TournamentLeylineElement _renderedInspectLeyline = TournamentLeylineElement.TournamentLeylineUnspecified;
        private float _toastHideAt = -1f;

        private TournamentModalKind _renderedModal = TournamentModalKind.None;
        private string _renderedModalError = string.Empty;
        private int _renderedLineupSig = -1;
        private int _renderedInviteSig = -1;
        private TMP_InputField _createInput;
        private TMP_Text _createCounter;
        private TMP_InputField _inviteInput;
        private TMP_InputField _warmupTargetInput;
        private RectTransform _inviteCandidatesHost;

        private uint _renderedCreateEmblem;
        private uint _renderedSelectEmblem;
        private TournamentLeylineElement _renderedWarmupLeyline = TournamentLeylineElement.TournamentLeylineUnspecified;
        private TournamentPredictionBoardSnapshot _renderedPredBoard;
        private TournamentHighlightsSnapshot _renderedHighlights;
        private ulong _renderedMvpMatchId;
        private int _renderedBanSig = -1;
        private int _renderedLoadoutSig;

        private TournamentOverviewSnapshot _lastOverview;
        private TournamentStandingsSnapshot _lastStandings;
        private TournamentPredictionBoardSnapshot _lastPredictionBoard;
        private TournamentHighlightsSnapshot _lastHighlights;
        private PreBattleLoadoutBarState _lastLoadoutBar;
        private ulong _lastPlayerId;
        private bool _lastBusy;
        private string _lastStatus = string.Empty;
        private IReadOnlyList<TournamentInviteCandidate> _lastInviteCandidates = Array.Empty<TournamentInviteCandidate>();
        private string _lastInviteSourceStatus = string.Empty;

        public TournamentWindow(Transform fittedParent, TournamentUiModel model, Func<ulong, string> resolveCharacterId)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _resolveCharacterId = resolveCharacterId;

            Root = QdaoUguiFactory.CreateStretch("TournamentWindowRoot", fittedParent, Vector4.zero);

            // 窗口本体：1640×900 居中，外挂 1:1 精装宣纸母壳（arena_scroll_shell 1913×1020 等比居中）
            _windowPanel = QdaoUguiFactory.CreateCenteredRect("TournamentMainFrame", Root, WinW, WinH);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                _windowPanel, WinW, WinH, QdaoWindowShellKind.ArenaScroll, 1020f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0215), () => CloseRequested?.Invoke(),
                shellObjectName: "FrameBg",
                titleObjectName: "TitleText",
                closeButtonName: "CloseButton",
                titleFontMax: 38f, titleFontMin: 22f);
            if (shell.Mounted && shell.TitleText != null)
            {
                shell.TitleText.characterSpacing = 10f;
            }
            else if (!shell.Mounted)
            {
                TournamentArtCatalog.SpriteBox("FrameBg", _windowPanel, 0f, 0f, WinW, WinH, "window-frame", sliced: true, raycast: true);
                var plaque = TournamentArtCatalog.SpriteBox("TitlePlaque", _windowPanel, (WinW - 480f) * 0.5f, -40f, 480f, 82f, "title-plate");
                var title = TournamentArtCatalog.Label("TitleText", plaque.transform, 20f, 4f, 440f, 74f,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0215), 42f, TournamentArtCatalog.PrimaryBtnText, TextAlignmentOptions.Center, bold: true);
                title.characterSpacing = 12f;
                var closeBtn = QdaoUguiFactory.CreateArtButton("CloseButton", _windowPanel, WinW - 108f, 42f, 52f, 52f,
                    TournamentArtCatalog.Load("close-button"), out var closeImg);
                closeImg.preserveAspect = true;
                closeBtn.onClick.AddListener(() => CloseRequested?.Invoke());
                TournamentArtCatalog.SpriteBox("CloseTassel", _windowPanel, WinW - 92f, 90f, 22f, 58f, "close-tassel");
            }

            // 顶栏信息（整齐排在居中翠玉匾下方宣纸顶栏，零重叠）
            TournamentArtCatalog.SpriteBox("GameTaiji", _windowPanel, PadX, 74f, 22f, 22f, "taiji-badge", preserveAspect: true);
            TournamentArtCatalog.Label("GameSubtitle", _windowPanel, PadX + 30f, 70f, 480f, 28f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0038), 17f, TournamentArtCatalog.GoldTagText, bold: true);
            _seasonTopLabel = TournamentArtCatalog.Label("SeasonTopLabel", _windowPanel, WinW - PadX - 460f, 70f, 460f, 28f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0039), 16f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.MidlineRight);

            // 四阶段时间轴
            _stageRailRoot = QdaoUguiFactory.CreateRect("StageRail", _windowPanel, PadX, 102f, InnerW, 66f);
            TournamentArtCatalog.Box("StageRailDivider", _windowPanel, PadX, 170f, InnerW, 1.5f, TournamentArtCatalog.Line);

            // 五个主分页栏
            _tabBarRoot = QdaoUguiFactory.CreateRect("TabBar", _windowPanel, PadX, 176f, InnerW, 50f);
            TournamentArtCatalog.Box("TabBarDivider", _windowPanel, PadX, 228f, InnerW, 2f, TournamentArtCatalog.Line);

            // 主内容区
            _pageRoot = QdaoUguiFactory.CreateRect("PageBody", _windowPanel, PadX, 234f, InnerW, 592f);

            // 底栏状态提示（左缘避让左下灵兔花枝，稳妥落入宣纸安全带内）
            TournamentArtCatalog.Box("FooterDivider", _windowPanel, PadX, 828f, InnerW, 1.5f, TournamentArtCatalog.Line);
            TournamentArtCatalog.SpriteBox("NoticeIcon", _windowPanel, 132f, 838f, 20f, 20f, "notice-icon", preserveAspect: true);
            _footerStatus = TournamentArtCatalog.Label("FooterStatus", _windowPanel, 160f, 834f, 816f, 28f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0040), 15f, TournamentArtCatalog.Muted);
            TournamentArtCatalog.Label("FooterRightNote", _windowPanel, WinW - PadX - 460f, 834f, 460f, 28f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0041), 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);

            // 弹窗层
            _modalBackdrop = QdaoUguiFactory.CreateStretch("ModalBackdrop", Root, Vector4.zero);
            var modalDim = _modalBackdrop.gameObject.AddComponent<Image>();
            modalDim.color = new Color(0.08f, 0.16f, 0.12f, 0.62f);
            modalDim.raycastTarget = true;
            _modalContent = QdaoUguiFactory.CreateCenteredRect("ModalHost", _modalBackdrop, 580f, 520f);
            _modalBackdrop.gameObject.SetActive(false);

            // 顶部 Toast（独立悬浮在最上层）
            _toastBox = QdaoUguiFactory.CreateRect("ToastBanner", Root, (TournamentArtCatalog.DesignWidth - 680f) * 0.5f, 18f, 680f, 48f);
            var toastBorder = _toastBox.gameObject.AddComponent<Image>();
            toastBorder.color = TournamentArtCatalog.GoldSoft;
            toastBorder.raycastTarget = false;
            var toastInner = QdaoUguiFactory.CreateStretch("Bg", _toastBox, new Vector4(1.5f, 1.5f, 1.5f, 1.5f));
            _toastBg = toastInner.gameObject.AddComponent<Image>();
            _toastBg.color = TournamentArtCatalog.Jade;
            _toastBg.raycastTarget = false;
            _toastText = TournamentArtCatalog.Label("ToastText", _toastBox, 16f, 4f, 648f, 40f,
                string.Empty, 18f, TournamentArtCatalog.PrimaryBtnText, TextAlignmentOptions.Center, bold: true);
            _toastBox.gameObject.SetActive(false);

            Root.gameObject.SetActive(false);
        }

        public void Show() => Root.gameObject.SetActive(true);

        public void Hide()
        {
            _model.CloseModal();
            ForceCloseModalVisual();
            _lastLoadoutBar = null;
            Root.gameObject.SetActive(false);
        }

        public void ShowToast(string message, bool isError, float nowRealtimeSeconds)
        {
            if (string.IsNullOrEmpty(message)) return;
            _toastBg.color = isError ? TournamentArtCatalog.ToastErrorBg : TournamentArtCatalog.Jade;
            _toastText.text = message;
            _toastBox.gameObject.SetActive(true);
            _toastHideAt = nowRealtimeSeconds + 3.2f;
        }

        public void Tick(float nowRealtimeSeconds)
        {
            if (_toastHideAt > 0f && nowRealtimeSeconds >= _toastHideAt)
            {
                _toastHideAt = -1f;
                if (_toastBox != null) _toastBox.gameObject.SetActive(false);
            }
            if (!IsVisible || _lastOverview == null || !_lastOverview.HasSeason) return;
            ulong rem = _model.ComputeStageRemainingMs(_lastOverview, nowRealtimeSeconds);
            string cd = rem > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0042,TournamentFormatting.FormatCountdown(rem)) : UiText.Get(UiTextIds.UI_TOURNAMENT_0043);
            if (_activeStageSubLabel != null) _activeStageSubLabel.text = cd;
            if (_heroStageTagLabel != null && _lastOverview.Season.Stage == TournamentStage.Registration)
                _heroStageTagLabel.text = UiText.Format(UiTextIds.UI_TOURNAMENT_0044,cd);
            if (_intermissionCountdownLabel != null && _model.ActiveModal == TournamentModalKind.IntermissionSwap)
            {
                var active = _lastOverview.MyActiveMatch;
                if (active != null && active.State == TournamentMatchState.Intermission)
                {
                    ulong interRem = _model.ComputeIntermissionRemainingMs(_lastOverview, active, nowRealtimeSeconds);
                    _intermissionCountdownLabel.text = interRem > 0UL
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0045,TournamentFormatting.FormatCountdown(interRem))
                        : UiText.Get(UiTextIds.UI_TOURNAMENT_0046);
                }
                else
                {
                    _intermissionCountdownLabel.text = UiText.Get(UiTextIds.UI_TOURNAMENT_0047);
                }
            }
        }

        public void Render(
            TournamentOverviewSnapshot overview,
            TournamentStandingsSnapshot standings,
            ulong playerId,
            bool isBusy,
            string status,
            float nowRealtimeSeconds,
            IReadOnlyList<TournamentInviteCandidate> inviteCandidates = null,
            string inviteSourceStatus = null,
            TournamentPredictionBoardSnapshot predictionBoard = null,
            TournamentHighlightsSnapshot highlights = null,
            PreBattleLoadoutBarState loadoutBar = null)
        {
            _lastOverview = overview;
            _lastStandings = standings;
            _lastPredictionBoard = predictionBoard;
            _lastHighlights = highlights;
            if (loadoutBar != null) _lastLoadoutBar = loadoutBar;
            _lastPlayerId = playerId;
            _lastBusy = isBusy;
            _lastStatus = status ?? string.Empty;
            _lastInviteCandidates = inviteCandidates ?? Array.Empty<TournamentInviteCandidate>();
            _lastInviteSourceStatus = inviteSourceStatus ?? string.Empty;

            if (overview != null) _model.ObserveOverview(overview, nowRealtimeSeconds);

            RenderTopLine(overview);
            RenderStageRail(overview, nowRealtimeSeconds);
            RenderTabBar(overview);
            RenderActivePage(overview, standings, playerId, isBusy, nowRealtimeSeconds);
            _footerStatus.text = !string.IsNullOrEmpty(_lastStatus)
                ? _lastStatus
                : UiText.Get(UiTextIds.UI_TOURNAMENT_0040);

            SyncModalVisual(overview, isBusy);
        }

        private void RenderTopLine(TournamentOverviewSnapshot overview)
        {
            if (overview == null || !overview.HasSeason)
            {
                _seasonTopLabel.text = _model.ShowNotOpenState ? UiText.Get(UiTextIds.UI_TOURNAMENT_0048) : UiText.Get(UiTextIds.UI_TOURNAMENT_0049);
                return;
            }
            string sName = !string.IsNullOrEmpty(overview.Season.SeasonName)
                ? overview.Season.SeasonName
                : UiText.Format(UiTextIds.GAME_TOURNAMENT_0257,overview.Season.SeasonId);
            _seasonTopLabel.text = $"{sName}  {TournamentFormatting.StageDisplayName(overview.Season.Stage)}";
        }

        private void RenderStageRail(TournamentOverviewSnapshot overview, float nowRealtimeSeconds)
        {
            TournamentArtCatalog.ClearChildren(_stageRailRoot);
            _activeStageSubLabel = null;

            TournamentStage curStage = overview?.Season?.Stage ?? TournamentStage.Unspecified;
            int activeIdx = curStage switch
            {
                TournamentStage.Registration => 0,
                TournamentStage.Qualifier => 1,
                TournamentStage.Knockout => 2,
                TournamentStage.Settled => 3,
                _ => -1,
            };

            string[] titles = { UiText.Get(UiTextIds.GAME_TOURNAMENT_0090), UiText.Get(UiTextIds.GAME_TOURNAMENT_0091), UiText.Get(UiTextIds.GAME_TOURNAMENT_0092), UiText.Get(UiTextIds.GAME_TOURNAMENT_0093) };
            float colW = (_stageRailRoot.sizeDelta.x) / 4f;
            ulong remMs = overview != null ? _model.ComputeStageRemainingMs(overview, nowRealtimeSeconds) : 0UL;
            string activeCd = remMs > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0042,TournamentFormatting.FormatCountdown(remMs)) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121);

            for (int i = 0; i < 4; i++)
            {
                float x = i * colW;
                bool done = activeIdx >= 0 && i < activeIdx;
                bool active = i == activeIdx;

                if (i < 3)
                    TournamentArtCatalog.Box($"StageLine_{i}", _stageRailRoot, x + 210f, 34f, colW - 224f, 1.5f, TournamentArtCatalog.Line);

                Color circleBg = active ? TournamentArtCatalog.Jade : (done ? TournamentArtCatalog.JadeSoft : TournamentArtCatalog.CardAltBg);
                Color circleBorder = active ? TournamentArtCatalog.GoldSoft : (done ? TournamentArtCatalog.Jade : TournamentArtCatalog.Line);
                Color circleText = active ? TournamentArtCatalog.PrimaryBtnText : (done ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Muted);

                var medal = TournamentArtCatalog.BorderedCard($"StageMedal_{i}", _stageRailRoot, x, 14f, 42f, 42f, circleBg, circleBorder, 2f);
                TournamentArtCatalog.Label("Num", medal, 0f, 0f, 42f, 42f, done ? "✓" : (i + 1).ToString(CultureInfo.InvariantCulture),
                    20f, circleText, TextAlignmentOptions.Center, bold: true);

                TournamentArtCatalog.Label($"StageTitle_{i}", _stageRailRoot, x + 52f, 10f, 160f, 28f,
                    titles[i], 20f, active ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Muted, bold: true);
                string sub = active ? activeCd : (done ? UiText.Get(UiTextIds.UI_GAMEPLAY_0864) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120));
                var subLbl = TournamentArtCatalog.Label($"StageSub_{i}", _stageRailRoot, x + 52f, 38f, 175f, 22f,
                    sub, 14f, active ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.Muted);
                if (active) _activeStageSubLabel = subLbl;
            }
        }

        private void RenderTabBar(TournamentOverviewSnapshot overview)
        {
            TournamentArtCatalog.ClearChildren(_tabBarRoot);
            (TournamentTab tab, string label)[] tabs =
            {
                (TournamentTab.Overview, UiText.Get(UiTextIds.UI_TOURNAMENT_0050)),
                (TournamentTab.Squad, UiText.Get(UiTextIds.UI_TOURNAMENT_0051)),
                (TournamentTab.Standings, UiText.Get(UiTextIds.UI_TOURNAMENT_0052)),
                (TournamentTab.Rewards, UiText.Get(UiTextIds.GAME_TOURNAMENT_0187)),
                (TournamentTab.Hall, UiText.Get(UiTextIds.UI_TOURNAMENT_0053)),
            };

            float x = 0f;
            int pendingInvites = overview != null && !overview.HasSquad ? overview.PendingInvites.Count : 0;
            for (int i = 0; i < tabs.Length; i++)
            {
                var entry = tabs[i];
                bool selected = _model.ActiveTab == entry.tab;
                float w = entry.tab == TournamentTab.Standings ? 190f : 156f;
                string caption = entry.tab == TournamentTab.Squad && pendingInvites > 0
                    ? $"{entry.label} ({pendingInvites})"
                    : entry.label;
                var tabKey = entry.tab;
                TournamentArtCatalog.FlatButton($"Tab_{entry.tab}", _tabBarRoot, x, 4f, w, 46f,
                    caption,
                    selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardAltBg,
                    selected ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                    selected ? TournamentArtCatalog.PrimaryBtnText : TournamentArtCatalog.SecondaryBtnText,
                    () => SwitchTab(tabKey),
                    interactable: true,
                    fontSize: 20f,
                    bold: true);
                x += w + 8f;
            }

            // 右侧手动刷新按钮
            TournamentArtCatalog.FlatButton("RefreshBtn", _tabBarRoot, InnerW - 110f, 8f, 110f, 36f,
                _lastBusy ? UiText.Get(UiTextIds.UI_TEAM_0111) : UiText.Get(UiTextIds.UI_BATTLE_0456),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () => RefreshOverviewRequested?.Invoke(),
                interactable: !_lastBusy, fontSize: 16f);
        }

        private void SwitchTab(TournamentTab tab)
        {
            if (_model.ActiveTab == tab) return;
            _model.ActiveTab = tab;
            // 进列表页总要重拉：手上那份可能是上个阶段读的，对阵树还是空的、已截止的助威按钮还亮着，也可能是总览卡拉的第 1 页。
            if (tab == TournamentTab.Standings)
                RequestStandingsRequested?.Invoke(_model.SelectedStandingsSeasonId, _model.StandingsPage);
            else if (tab == TournamentTab.Overview && TournamentUiModel.NeedsTopStandings(_lastOverview, _lastStandings))
                TopStandingsRequested?.Invoke();
            Render(_lastOverview, _lastStandings, _lastPlayerId, _lastBusy, _lastStatus, Time.realtimeSinceStartup,
                _lastInviteCandidates, _lastInviteSourceStatus, _lastPredictionBoard, _lastHighlights);
        }

        private void RenderActivePage(
            TournamentOverviewSnapshot overview,
            TournamentStandingsSnapshot standings,
            ulong playerId,
            bool isBusy,
            float nowRealtimeSeconds)
        {
            TournamentArtCatalog.ClearChildren(_pageRoot);
            _heroStageTagLabel = null;

            if (_model.ShowNotOpenState || (overview != null && overview.HasSeason && !overview.IsEnabled))
            {
                RenderEmptyState(UiText.Get(UiTextIds.UI_TOURNAMENT_0054),
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0055));
                return;
            }

            if (overview == null)
            {
                RenderEmptyState(UiText.Get(UiTextIds.UI_TOURNAMENT_0056),
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0057));
                return;
            }

            switch (_model.ActiveTab)
            {
                case TournamentTab.Overview:
                    RenderOverviewTab(overview, standings, playerId, isBusy, nowRealtimeSeconds);
                    break;
                case TournamentTab.Squad:
                    RenderSquadTab(overview, playerId, isBusy);
                    break;
                case TournamentTab.Standings:
                    RenderStandingsTab(overview, standings, isBusy);
                    break;
                case TournamentTab.Rewards:
                    RenderRewardsTab(overview, isBusy);
                    break;
                case TournamentTab.Hall:
                    RenderHallTab(overview);
                    break;
            }
        }

        private void RenderEmptyState(string heading, string body)
        {
            var card = TournamentArtCatalog.BorderedCard("EmptyCard", _pageRoot, 120f, 80f, InnerW - 240f, 390f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.SpriteBox("EmptyTaiji", card, (card.sizeDelta.x - 92f) * 0.5f, 52f, 92f, 92f,
                "taiji-badge", preserveAspect: true);
            TournamentArtCatalog.Label("Heading", card, 40f, 168f, card.sizeDelta.x - 80f, 44f,
                heading, 30f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
            TournamentArtCatalog.Label("Body", card, 80f, 224f, card.sizeDelta.x - 160f, 90f,
                body, 19f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
        }

        // ==================== 分页 1：赛事总览 ====================

        private void RenderOverviewTab(
            TournamentOverviewSnapshot overview,
            TournamentStandingsSnapshot standings,
            ulong playerId,
            bool isBusy,
            float nowRealtimeSeconds)
        {
            float leftW = 886f;
            float rightX = leftW + 22f;
            float rightW = InnerW - rightX;

            var season = overview.Season;
            uint teamSize = season.BattleTeamSize == 0 ? 3u : season.BattleTeamSize;
            uint subSlots = season.RosterMaxSize > teamSize ? season.RosterMaxSize - teamSize : 1u;
            uint maxQual = season.QualifierMaxMatches == 0 ? 6u : season.QualifierMaxMatches;
            uint minPart = season.ParticipationMinMatches == 0 ? 2u : season.ParticipationMinMatches;
            ulong remMs = _model.ComputeStageRemainingMs(overview, nowRealtimeSeconds);
            string cd = remMs > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0042,TournamentFormatting.FormatCountdown(remMs)) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121);

            // 左上主视觉卡（310px 高）
            var hero = TournamentArtCatalog.BorderedCard("HeroCard", _pageRoot, 0f, 0f, leftW, 310f,
                TournamentArtCatalog.Paper, TournamentArtCatalog.Gold, 2f);
            string kicker = !string.IsNullOrEmpty(season.SeasonName) ? season.SeasonName : UiText.Format(UiTextIds.UI_TOURNAMENT_0058,season.SeasonId);
            string heroTitle, heroCopy, stageTag, sealCaption;
            switch (season.Stage)
            {
                case TournamentStage.Qualifier:
                    heroTitle = UiText.Get(UiTextIds.UI_TOURNAMENT_0059);
                    heroCopy = UiText.Format(UiTextIds.UI_TOURNAMENT_0060,maxQual);
                    stageTag = overview.HasSquad
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0061,overview.MySquad.QualifierPlayed,maxQual)
                        : UiText.Format(UiTextIds.UI_TOURNAMENT_0062,cd);
                    sealCaption = UiText.Get(UiTextIds.UI_TOURNAMENT_0063);
                    break;
                case TournamentStage.Knockout:
                    heroTitle = UiText.Get(UiTextIds.UI_TOURNAMENT_0064);
                    heroCopy = UiText.Get(UiTextIds.UI_TOURNAMENT_0065);
                    stageTag = season.KnockoutTeamCount > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0066,season.KnockoutTeamCount,cd) : UiText.Format(UiTextIds.UI_TOURNAMENT_0067,cd);
                    sealCaption = UiText.Get(UiTextIds.UI_TOURNAMENT_0068);
                    break;
                case TournamentStage.Settled:
                    heroTitle = UiText.Get(UiTextIds.UI_TOURNAMENT_0069);
                    heroCopy = UiText.Get(UiTextIds.UI_TOURNAMENT_0070);
                    stageTag = UiText.Format(UiTextIds.UI_TOURNAMENT_0071,cd);
                    sealCaption = UiText.Get(UiTextIds.UI_TOURNAMENT_0072);
                    break;
                default:
                    heroTitle = UiText.Get(UiTextIds.UI_TOURNAMENT_0073);
                    heroCopy = UiText.Format(UiTextIds.UI_TOURNAMENT_0074,teamSize,subSlots,minPart);
                    stageTag = UiText.Format(UiTextIds.UI_TOURNAMENT_0044,cd);
                    sealCaption = UiText.Get(UiTextIds.UI_TOURNAMENT_0075);
                    break;
            }

            TournamentArtCatalog.Label("HeroKicker", hero, 30f, 24f, 540f, 26f, kicker, 16f, TournamentArtCatalog.GoldTagText, bold: true);
            TournamentArtCatalog.Label("HeroTitle", hero, 30f, 58f, 570f, 54f, heroTitle, 38f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("HeroCopy", hero, 30f, 126f, 550f, 84f, heroCopy, 18f, TournamentArtCatalog.Ink, wrap: true);

            var tagCard = TournamentArtCatalog.BorderedCard("HeroStageTag", hero, 30f, 232f, 260f, 34f,
                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, 1.2f);
            _heroStageTagLabel = TournamentArtCatalog.Label("Text", tagCard, 8f, 0f, 244f, 34f,
                stageTag, 15f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.Center, bold: true);
            TournamentArtCatalog.Tag("HeroFreeTag", hero, 302f, 232f, 112f, 34f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0076), TournamentArtCatalog.TagGreenBg, TournamentArtCatalog.Jade, TournamentArtCatalog.TagGreenText, 15f);

            // 右侧太极玉章装饰
            var seal = TournamentArtCatalog.BorderedCard("JadeSeal", hero, leftW - 244f, 36f, 212f, 212f,
                TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Gold, 3f);
            TournamentArtCatalog.SpriteBox("SealTaiji", seal, 28f, 18f, 156f, 156f, "taiji-badge", preserveAspect: true);
            TournamentArtCatalog.Tag("SealCaption", hero, leftW - 224f, 224f, 172f, 34f,
                sealCaption, TournamentArtCatalog.Jade, TournamentArtCatalog.GoldSoft, TournamentArtCatalog.PrimaryBtnText, 17f);

            // 左下两张阶段自适应卡（高 264px）
            float subY = 328f;
            float subW = (leftW - 18f) * 0.5f;
            float subH = 264f;
            var subLeft = TournamentArtCatalog.BorderedCard("SubLeft", _pageRoot, 0f, subY, subW, subH,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            var subRight = TournamentArtCatalog.BorderedCard("SubRight", _pageRoot, subW + 18f, subY, subW, subH,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);

            if (season.Stage == TournamentStage.Registration)
            {
                TournamentArtCatalog.Label("LTitle", subLeft, 22f, 18f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0077), 23f, TournamentArtCatalog.JadeDeep, bold: true);
                TournamentArtCatalog.Label("LBody", subLeft, 22f, 64f, subW - 44f, 176f,
                    UiText.Format(UiTextIds.UI_TOURNAMENT_0078,teamSize,teamSize,subSlots)
                    + UiText.Format(UiTextIds.UI_TOURNAMENT_0079,maxQual)
                    + UiText.Format(UiTextIds.UI_TOURNAMENT_0080,minPart)
                    + UiText.Format(UiTextIds.UI_TOURNAMENT_0081,season.RegisteredSquadCount),
                    17f, TournamentArtCatalog.Ink, wrap: true);

                TournamentArtCatalog.Label("RTitle", subRight, 22f, 18f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0082), 23f, TournamentArtCatalog.JadeDeep, bold: true);
                var prev = overview.HallOfFame.Count > 0 ? overview.HallOfFame[0] : null;
                if (prev != null && !string.IsNullOrEmpty(prev.ChampionSquadName))
                {
                    TournamentArtCatalog.Label("ChampName", subRight, 22f, 68f, subW - 44f, 48f,
                        prev.ChampionSquadName, 32f, TournamentArtCatalog.Jade, bold: true);
                    TournamentArtCatalog.Label("ChampMembers", subRight, 22f, 126f, subW - 44f, 62f,
                        !string.IsNullOrEmpty(prev.ChampionMemberSummary) ? prev.ChampionMemberSummary : UiText.Get(UiTextIds.UI_TOURNAMENT_0083),
                        16f, TournamentArtCatalog.Muted, wrap: true);
                }
                else
                {
                    TournamentArtCatalog.Label("ChampEmpty", subRight, 22f, 76f, subW - 44f, 92f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0084), 18f, TournamentArtCatalog.Muted, wrap: true);
                }
                TournamentArtCatalog.FlatButton("OpenHallBtn", subRight, 22f, subH - 58f, 168f, 40f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0085), TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                    () => SwitchTab(TournamentTab.Hall), fontSize: 16f);
            }
            else if (season.Stage == TournamentStage.Qualifier)
            {
                TournamentArtCatalog.Label("LTitle", subLeft, 22f, 16f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0086), 22f, TournamentArtCatalog.JadeDeep, bold: true);
                var top = TournamentUiModel.TopStandings(overview, standings);
                if (top == null)
                {
                    TournamentArtCatalog.Label("LoadingTop", subLeft, 22f, 74f, subW - 44f, 40f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0087), 16f, TournamentArtCatalog.Muted);
                    TournamentArtCatalog.FlatButton("LoadStandingsBtn", subLeft, 22f, 130f, 164f, 38f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0088), TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                        () => TopStandingsRequested?.Invoke(), interactable: !isBusy, fontSize: 16f);
                }
                else if (top.Standings.Count == 0)
                {
                    TournamentArtCatalog.Label("EmptyTop", subLeft, 22f, 76f, subW - 44f, 40f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0089), 16f, TournamentArtCatalog.Muted);
                }
                else
                {
                    int limit = Math.Min(5, top.Standings.Count);
                    for (int i = 0; i < limit; i++)
                    {
                        var sq = top.Standings[i];
                        float rowY = 58f + i * 38f;
                        TournamentArtCatalog.Label($"TopName_{i}", subLeft, 22f, rowY, subW - 126f, 32f,
                            $"{i + 1}  {sq.Name}", 16f, TournamentArtCatalog.Ink, bold: i < 3);
                        TournamentArtCatalog.Label($"TopPts_{i}", subLeft, subW - 104f, rowY, 82f, 32f,
                            UiText.Format(UiTextIds.UI_TOURNAMENT_0090,sq.QualifierPoints), 16f, TournamentArtCatalog.Jade, TextAlignmentOptions.MidlineRight, bold: true);
                    }
                }
                RenderFeaturedSpectateCard(subRight, subW, subH, overview, UiText.Get(UiTextIds.UI_TOURNAMENT_0091));
            }
            else if (season.Stage == TournamentStage.Knockout)
            {
                RenderFeaturedSpectateCard(subLeft, subW, subH, overview, UiText.Get(UiTextIds.UI_TOURNAMENT_0092));

                TournamentArtCatalog.Label("RTitle", subRight, 22f, 18f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0093), 22f, TournamentArtCatalog.JadeDeep, bold: true);
                string bracketInfo = season.KnockoutTeamCount >= 2
                    ? UiText.Format(UiTextIds.UI_TOURNAMENT_0094,season.KnockoutTeamCount)
                    : UiText.Get(UiTextIds.UI_TOURNAMENT_0095);
                TournamentArtCatalog.Label("RBody", subRight, 22f, 64f, subW - 44f, 110f, bracketInfo, 17f, TournamentArtCatalog.Ink, wrap: true);
                TournamentArtCatalog.ArtButton("OpenBracketBtn", subRight, 22f, subH - 64f, 200f, 44f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0096), () =>
                    {
                        _model.BoardMode = TournamentBoardMode.Bracket;
                        SwitchTab(TournamentTab.Standings);
                    }, primary: true, fontSize: 18f);
            }
            else
            {
                TournamentArtCatalog.Label("LTitle", subLeft, 22f, 18f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0097), 22f, TournamentArtCatalog.JadeDeep, bold: true);
                string cName = !string.IsNullOrEmpty(season.ChampionSquadName) ? season.ChampionSquadName : UiText.Get(UiTextIds.UI_TOURNAMENT_0098);
                TournamentArtCatalog.Label("ChampName", subLeft, 22f, 68f, subW - 44f, 48f, cName, 30f, TournamentArtCatalog.Jade, bold: true);
                TournamentArtCatalog.Label("ChampMem", subLeft, 22f, 128f, subW - 44f, 90f,
                    !string.IsNullOrEmpty(season.ChampionMemberSummary) ? season.ChampionMemberSummary : UiText.Get(UiTextIds.UI_TOURNAMENT_0099),
                    16f, TournamentArtCatalog.Muted, wrap: true);

                TournamentArtCatalog.Label("RTitle", subRight, 22f, 18f, subW - 44f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0100), 22f, TournamentArtCatalog.JadeDeep, bold: true);
                string myHonor = overview.HasSquad && overview.MySquad.FinalRank > 0
                    ? UiText.Format(UiTextIds.UI_TOURNAMENT_0101,overview.MySquad.FinalRank)
                    : (overview.MyRewards.Count > 0 ? UiText.Get(UiTextIds.UI_TOURNAMENT_0102) : UiText.Get(UiTextIds.UI_TOURNAMENT_0103));
                TournamentArtCatalog.Label("HonorSummary", subRight, 22f, 70f, subW - 44f, 44f, myHonor, 22f, TournamentArtCatalog.Jade, bold: true);
                TournamentArtCatalog.ArtButton("ViewRewardsBtn", subRight, 22f, subH - 64f, 180f, 44f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0104), () => SwitchTab(TournamentTab.Rewards), primary: true, fontSize: 18f);
            }

            // 右侧我的战队 / 行动卡（全高 592px）
            RenderOverviewActionCard(overview, rightX, rightW, 592f, playerId, isBusy);
        }

        private void RenderFeaturedSpectateCard(RectTransform card, float w, float h, TournamentOverviewSnapshot overview, string title)
        {
            TournamentArtCatalog.Label("FTitle", card, 22f, 18f, w - 44f, 34f, title, 22f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentMatchView live = null;
            for (int i = 0; i < overview.FeaturedMatches.Count; i++)
            {
                var m = overview.FeaturedMatches[i];
                if (m != null && m.State == TournamentMatchState.InBattle && m.BattleId != 0UL)
                {
                    live = m;
                    break;
                }
            }
            if (live == null)
            {
                TournamentArtCatalog.Label("NoLive", card, 22f, 78f, w - 44f, 80f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0105), 16f, TournamentArtCatalog.Muted, wrap: true);
                return;
            }
            string aName = !string.IsNullOrEmpty(live.SquadAName) ? live.SquadAName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,live.SquadAId);
            string bName = !string.IsNullOrEmpty(live.SquadBName) ? live.SquadBName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,live.SquadBId);
            string roundDesc = live.Phase == TournamentMatchPhase.Knockout
                ? UiText.Format(UiTextIds.UI_TOURNAMENT_0106,TournamentFormatting.KnockoutRoundTitle(overview.Season.KnockoutTeamCount, live.RoundIndex))
                : UiText.Get(UiTextIds.UI_TOURNAMENT_0107);
            TournamentArtCatalog.Label("MatchVs", card, 22f, 68f, w - 44f, 42f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0108,aName,bName), 20f, TournamentArtCatalog.Ink, bold: true);
            TournamentArtCatalog.Label("MatchDesc", card, 22f, 114f, w - 44f, 32f, roundDesc, 15f, TournamentArtCatalog.Muted);
            ulong bid = live.BattleId;
            TournamentArtCatalog.ArtButton("WatchLiveBtn", card, 22f, h - 64f, 178f, 44f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0109), () => WatchBattleClicked?.Invoke(bid), primary: true, fontSize: 18f);
        }

        private void RenderOverviewActionCard(TournamentOverviewSnapshot overview, float x, float w, float h, ulong playerId, bool isBusy)
        {
            var card = TournamentArtCatalog.BorderedCard("ActionCard", _pageRoot, x, 0f, w, h,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            var cta = TournamentUiModel.DerivePrimaryCta(overview, playerId, isBusy);

            if (!overview.HasSquad)
            {
                TournamentArtCatalog.Label("Title", card, 24f, 20f, 280f, 40f, UiText.Get(UiTextIds.UI_TOURNAMENT_0110), 28f, TournamentArtCatalog.JadeDeep, bold: true);
                TournamentArtCatalog.Tag("StateTag", card, w - 122f, 24f, 98f, 30f, UiText.Get(UiTextIds.UI_TEAM_0106),
                    TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText, 14f);
                TournamentArtCatalog.Label("Sub", card, 24f, 70f, w - 48f, 32f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0111), 16f, TournamentArtCatalog.Muted);

                if (overview.PendingInvites.Count > 0)
                {
                    TournamentArtCatalog.Label("InvTitle", card, 24f, 112f, w - 48f, 28f,
                        UiText.Format(UiTextIds.UI_TOURNAMENT_0112,overview.PendingInvites.Count), 17f, TournamentArtCatalog.JadeDeep, bold: true);
                    int show = Math.Min(3, overview.PendingInvites.Count);
                    for (int i = 0; i < show; i++)
                    {
                        var inv = overview.PendingInvites[i];
                        float iy = 148f + i * 84f;
                        var row = TournamentArtCatalog.BorderedCard($"Inv_{i}", card, 24f, iy, w - 48f, 74f,
                            TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
                        TournamentArtCatalog.Label("Name", row, 14f, 10f, w - 230f, 28f, inv.SquadName, 18f, TournamentArtCatalog.JadeDeep, bold: true);
                        string inviter = !string.IsNullOrEmpty(inv.InviterName) ? inv.InviterName : UiText.Format(UiTextIds.UI_TOURNAMENT_0113,inv.InviterPlayerId);
                        TournamentArtCatalog.Label("Meta", row, 14f, 40f, w - 230f, 24f,
                            UiText.Format(UiTextIds.UI_TOURNAMENT_0114,inviter,inv.CurrentMemberCount,inv.RosterMaxSize), 14f, TournamentArtCatalog.Muted);
                        ulong sid = inv.SquadId;
                        TournamentArtCatalog.ArtButton("Accept", row, w - 216f, 17f, 74f, 38f, UiText.Get(UiTextIds.UI_GUILD_0268),
                            () => RespondInviteClicked?.Invoke(sid, true), primary: true, interactable: !isBusy, fontSize: 16f);
                        TournamentArtCatalog.ArtButton("Decline", row, w - 134f, 17f, 74f, 38f, UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE),
                            () => RespondInviteClicked?.Invoke(sid, false), primary: false, interactable: !isBusy, fontSize: 16f);
                    }
                }
                else
                {
                    TournamentArtCatalog.Label("NoInv", card, 24f, 160f, w - 48f, 40f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0115), 16f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);
                }

                RenderPrimaryCtaFooter(card, w, h, cta, overview);
                return;
            }

            var sq = overview.MySquad;
            TournamentArtCatalog.Label("Title", card, 24f, 20f, 240f, 40f, UiText.Get(UiTextIds.UI_TOURNAMENT_0051), 28f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Tag("StateTag", card, w - 140f, 24f, 116f, 30f,
                TournamentFormatting.SquadStateDisplayName(sq.State),
                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText, 14f);

            var summary = TournamentArtCatalog.BorderedCard("Summary", card, 24f, 72f, w - 48f, 76f,
                TournamentArtCatalog.JadeCard, TournamentArtCatalog.Jade, 1.2f);
            TournamentArtCatalog.EmblemBadge("SqEmblem", summary, 12f, 14f, 48f, sq.EmblemId);
            TournamentArtCatalog.Label("SqName", summary, 68f, 10f, w - 232f, 30f, sq.Name, 21f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("SqId", summary, 68f, 42f, w - 232f, 24f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0116,sq.SquadId,TournamentFormatting.GetEmblemInfo(sq.EmblemId).Name), 14f, TournamentArtCatalog.Muted);
            TournamentArtCatalog.Tag("RoleBadge", summary, w - 160f, 22f, 96f, 30f,
                overview.IsCaptain(playerId) ? UiText.Get(UiTextIds.UI_CORELOOP_0049) : UiText.Get(UiTextIds.UI_TEAM_0105),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep, 14f);

            // 成员头像排（自适应 4 人，兼容未来更多成员截断展示）
            uint maxRoster = overview.Season.RosterMaxSize == 0 ? 4u : overview.Season.RosterMaxSize;
            int slots = (int)Math.Min(maxRoster, 5u);
            float cellW = (w - 48f) / slots;
            for (int i = 0; i < slots; i++)
            {
                float cx = 24f + i * cellW;
                var m = i < sq.Members.Count ? sq.Members[i] : null;
                var portrait = m != null ? TournamentArtCatalog.ResolveMemberPortrait(m, _resolveCharacterId) : null;
                TournamentArtCatalog.AvatarMedallion($"Av_{i}", card, cx + (cellW - 72f) * 0.5f, 174f, 72f, portrait, isEmptySlot: m == null);
                string caption = m == null
                    ? UiText.Get(UiTextIds.UI_TOURNAMENT_0117)
                    : $"{TournamentFormatting.MemberRoleDisplayName(m.Role)} · {DisplayMemberName(m)}";
                TournamentArtCatalog.Label($"AvCap_{i}", card, cx + 2f, 252f, cellW - 4f, 24f,
                    caption, 13f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);
            }

            // 战绩行
            TournamentArtCatalog.Box("RecTop", card, 24f, 294f, w - 48f, 1.2f, TournamentArtCatalog.Line);
            TournamentArtCatalog.Label("RecTxt", card, 24f, 302f, w - 48f, 36f,
                TournamentFormatting.FormatRecord(sq), 21f, TournamentArtCatalog.Jade, TextAlignmentOptions.Center, bold: true);
            TournamentArtCatalog.Box("RecBot", card, 24f, 344f, w - 48f, 1.2f, TournamentArtCatalog.Line);

            string rankHint = sq.FinalRank > 0
                ? UiText.Format(UiTextIds.UI_TOURNAMENT_0118,sq.FinalRank,sq.CheerCount)
                : (sq.SeedRank > 0
                    ? UiText.Format(UiTextIds.UI_TOURNAMENT_0119,sq.SeedRank,sq.CheerCount)
                    : UiText.Format(UiTextIds.UI_TOURNAMENT_0120,sq.CheerCount));
            TournamentArtCatalog.Label("RankHint", card, 24f, 360f, w - 48f, 48f,
                rankHint, 15f, TournamentArtCatalog.Muted, wrap: true);

            if (overview.Season.Stage != TournamentStage.Settled)
                RenderTournamentLoadoutBar(card, "OverviewLoadoutQuickBar", 24f, 414f, w - 48f, 60f);

            RenderPrimaryCtaFooter(card, w, h, cta, overview);
        }

        private void RenderTournamentLoadoutBar(Transform parent, string name, float x, float y, float w, float h)
        {
            if (_lastLoadoutBar == null) return;
            PreBattleLoadoutQuickBar.Render(
                parent, name, x, y, w, h, _lastLoadoutBar,
                onSwitchScheme: id => EquipLoadoutSwitchRequested?.Invoke(id),
                onLockedClicked: id => EquipLoadoutLockedClicked?.Invoke(id),
                onRefreshClicked: () => EquipLoadoutRefreshRequested?.Invoke());
        }

        private void RenderPrimaryCtaFooter(RectTransform card, float w, float h, TournamentPrimaryCta cta, TournamentOverviewSnapshot overview)
        {
            TournamentArtCatalog.ArtButton("PrimaryCtaBtn", card, 32f, h - 108f, w - 64f, 54f,
                cta.Label, () => ExecutePrimaryCta(cta, overview), primary: true, interactable: cta.Interactable, fontSize: 22f);
            TournamentArtCatalog.Label("PrimaryCtaNote", card, 24f, h - 48f, w - 48f, 32f,
                cta.Note, 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);
        }

        private void ExecutePrimaryCta(TournamentPrimaryCta cta, TournamentOverviewSnapshot overview)
        {
            switch (cta.Kind)
            {
                case TournamentPrimaryCtaKind.CreateSquad:
                    _model.OpenCreateModal();
                    SyncModalVisual(overview, _lastBusy);
                    break;
                case TournamentPrimaryCtaKind.RegisterSquad:
                    _model.OpenConfirmLockModal();
                    SyncModalVisual(overview, _lastBusy);
                    break;
                case TournamentPrimaryCtaKind.StartQualifierMatch:
                case TournamentPrimaryCtaKind.StartKnockoutMatch:
                    _model.OpenLineupModal(overview.MySquad, overview.Season.BattleTeamSize, cta.MatchId, forMatchStart: true);
                    SyncModalVisual(overview, _lastBusy);
                    break;
                case TournamentPrimaryCtaKind.IntermissionSwap:
                    _model.OpenIntermissionModal(overview.MySquad, overview.Season.BattleTeamSize, overview.MyActiveMatch);
                    SyncModalVisual(overview, _lastBusy);
                    break;
                case TournamentPrimaryCtaKind.ClaimReward:
                    ClaimRewardClicked?.Invoke(0u);
                    break;
                case TournamentPrimaryCtaKind.PreviewSquad:
                    SwitchTab(TournamentTab.Squad);
                    break;
            }
        }

        // ==================== 分页 2：我的战队 ====================

        private void RenderSquadTab(TournamentOverviewSnapshot overview, ulong playerId, bool isBusy)
        {
            if (!overview.HasSquad)
            {
                var card = TournamentArtCatalog.BorderedCard("NoSquadCard", _pageRoot, 140f, 60f, InnerW - 280f, 420f,
                    TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
                TournamentArtCatalog.SpriteBox("Taiji", card, (card.sizeDelta.x - 84f) * 0.5f, 44f, 84f, 84f, "taiji-badge", preserveAspect: true);
                TournamentArtCatalog.Label("H", card, 40f, 148f, card.sizeDelta.x - 80f, 44f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0121), 30f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                TournamentArtCatalog.Label("P", card, 80f, 202f, card.sizeDelta.x - 160f, 64f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0122), 18f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                if (overview.Season.Stage == TournamentStage.Registration)
                {
                    TournamentArtCatalog.ArtButton("CreateFromSquadTab", card, (card.sizeDelta.x - 220f) * 0.5f, 296f, 220f, 52f,
                        UiText.Get(UiTextIds.GAME_TOURNAMENT_0204), () =>
                        {
                            _model.OpenCreateModal();
                            SyncModalVisual(overview, _lastBusy);
                        }, primary: true, interactable: !isBusy, fontSize: 22f);
                }
                return;
            }

            var sq = overview.MySquad;
            var season = overview.Season;
            bool isCaptain = overview.IsCaptain(playerId);
            bool unlockedDraft = season.Stage == TournamentStage.Registration && sq.State == TournamentSquadState.Draft;
            uint rosterMax = season.RosterMaxSize == 0 ? 4u : season.RosterMaxSize;
            uint teamSize = season.BattleTeamSize == 0 ? 3u : season.BattleTeamSize;

            // 头部信息卡（含 V3 官方预设道家队徽 + 队长更换战旗入口）
            var head = TournamentArtCatalog.BorderedCard("SquadHeader", _pageRoot, 0f, 0f, InnerW, 92f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.EmblemBadge("SqEmblem", head, 20f, 16f, 60f, sq.EmblemId);
            TournamentArtCatalog.Label("SqTitle", head, 92f, 12f, 408f, 40f, sq.Name, 30f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("SqMeta", head, 92f, 54f, 408f, 26f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0123,sq.SquadId,TournamentFormatting.GetEmblemInfo(sq.EmblemId).Name,TournamentFormatting.SquadStateDisplayName(sq.State)),
                15f, TournamentArtCatalog.Muted);
            TournamentArtCatalog.FlatButton("CopyIdBtn", head, 506f, 44f, 72f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0124),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () =>
                {
                    GUIUtility.systemCopyBuffer = sq.SquadId.ToString(CultureInfo.InvariantCulture);
                    ShowToast(UiText.Format(UiTextIds.UI_TOURNAMENT_0125,sq.SquadId), false, Time.realtimeSinceStartup);
                }, fontSize: 14f);
            if (isCaptain && season.Stage != TournamentStage.Settled)
            {
                TournamentArtCatalog.FlatButton("ChangeEmblemBtn", head, 588f, 44f, 100f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0126),
                    TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText,
                    () =>
                    {
                        _model.OpenSelectEmblemModal(sq.EmblemId);
                        SyncModalVisual(overview, _lastBusy);
                    }, interactable: !isBusy, fontSize: 14f);
            }

            string rightStats = UiText.Format(UiTextIds.UI_TOURNAMENT_0127,sq.QualifierWins,sq.QualifierDraws,sq.QualifierLosses,sq.QualifierPoints)
                + (sq.FinalRank > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0128,sq.FinalRank) : (sq.SeedRank > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0129,sq.SeedRank) : string.Empty));
            TournamentArtCatalog.Label("SqStats", head, InnerW - 620f, 28f, 596f, 36f,
                rightStats, 18f, TournamentArtCatalog.Jade, TextAlignmentOptions.MidlineRight, bold: true);

            // 成员卡片区（自适应 RosterMaxSize，默认横排 4 格，超过 4 格自动等比缩宽）
            int slotCount = (int)Math.Max(rosterMax, (uint)sq.Members.Count);
            float gap = 14f;
            float cardW = (InnerW - gap * (slotCount - 1)) / slotCount;
            float cardY = 108f;
            float cardH = 266f;
            for (int i = 0; i < slotCount; i++)
            {
                float cx = i * (cardW + gap);
                if (i < sq.Members.Count)
                {
                    var m = sq.Members[i];
                    var mc = TournamentArtCatalog.BorderedCard($"Mem_{i}", _pageRoot, cx, cardY, cardW, cardH,
                        TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.5f);
                    var portrait = TournamentArtCatalog.ResolveMemberPortrait(m, _resolveCharacterId);
                    TournamentArtCatalog.AvatarMedallion("Av", mc, (cardW - 88f) * 0.5f, 18f, 88f, portrait);
                    TournamentArtCatalog.Label("Name", mc, 12f, 114f, cardW - 24f, 30f,
                        DisplayMemberName(m), 20f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                    string zoneLabel = m.ZoneId > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0130,m.ZoneId) : UiText.Get(UiTextIds.UI_TOURNAMENT_0131);
                    TournamentArtCatalog.Label("Zone", mc, 12f, 146f, cardW - 24f, 24f,
                        $"{zoneLabel} · ID {m.PlayerId}", 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);

                    string roleTxt = m.Role == TournamentMemberRole.Captain
                        ? (m.StarterSlot > 0 ? UiText.Get(UiTextIds.UI_TOURNAMENT_0132) : UiText.Get(UiTextIds.UI_TOURNAMENT_0133))
                        : TournamentFormatting.MemberRoleDisplayName(m.Role);
                    bool goldTag = m.Role == TournamentMemberRole.Captain;
                    TournamentArtCatalog.Tag("Role", mc, (cardW - 116f) * 0.5f, 176f, 116f, 28f, roleTxt,
                        goldTag ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.TagGreenBg,
                        goldTag ? TournamentArtCatalog.Gold : TournamentArtCatalog.Jade,
                        goldTag ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.TagGreenText, 14f);

                    if (isCaptain && unlockedDraft && m.PlayerId != playerId)
                    {
                        ulong targetId = m.PlayerId;
                        TournamentArtCatalog.FlatButton("KickBtn", mc, (cardW - 104f) * 0.5f, 218f, 104f, 32f,
                            UiText.Get(UiTextIds.UI_TOURNAMENT_0134), TournamentArtCatalog.TagRedBg, TournamentArtCatalog.WarnRed, TournamentArtCatalog.WarnRed,
                            () => LeaveOrKickClicked?.Invoke(targetId), interactable: !isBusy, fontSize: 15f);
                    }
                }
                else
                {
                    var emptyCard = TournamentArtCatalog.BorderedCard($"EmptySlot_{i}", _pageRoot, cx, cardY, cardW, cardH,
                        TournamentArtCatalog.CardAltBg, TournamentArtCatalog.Line, 1.5f);
                    TournamentArtCatalog.AvatarMedallion("PlusAv", emptyCard, (cardW - 84f) * 0.5f, 44f, 84f, null, isEmptySlot: true);
                    TournamentArtCatalog.Label("EmptyLbl", emptyCard, 12f, 144f, cardW - 24f, 30f,
                        i < teamSize ? UiText.Get(UiTextIds.UI_TOURNAMENT_0135) : UiText.Get(UiTextIds.UI_TOURNAMENT_0136), 18f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, bold: true);
                    if (isCaptain && unlockedDraft)
                    {
                        TournamentArtCatalog.FlatButton("InviteSlotBtn", emptyCard, (cardW - 128f) * 0.5f, 192f, 128f, 38f,
                            UiText.Get(UiTextIds.UI_TOURNAMENT_0137), TournamentArtCatalog.Ivory, TournamentArtCatalog.Gold, TournamentArtCatalog.JadeDeep,
                            () =>
                            {
                                _model.OpenInviteModal();
                                SyncModalVisual(overview, _lastBusy);
                                InviteSourceRequested?.Invoke(_model.InviteSource);
                            }, interactable: !isBusy, fontSize: 16f);
                    }
                }
            }

            // 战队规则说明卡（左）+ V4 模块 J 赛季荣耀铭牌展示条（右，纯荣誉零战力）
            var rule = TournamentArtCatalog.BorderedCard("SquadRules", _pageRoot, 0f, 390f, 756f, 126f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.Label("RHead", rule, 20f, 12f, 240f, 28f, UiText.Get(UiTextIds.UI_TOURNAMENT_0138), 20f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("RText", rule, 20f, 44f, 716f, 70f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0139)
                + UiText.Format(UiTextIds.UI_TOURNAMENT_0140,sq.MemberCount,rosterMax,teamSize),
                15f, TournamentArtCatalog.Ink, wrap: true);

            var honorCard = TournamentArtCatalog.BorderedCard("SquadHonors", _pageRoot, 772f, 390f, InnerW - 772f, 126f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Gold, 1.5f);
            int unlockedHonors = TournamentFormatting.CountUnlockedHonors(sq.HonorBits);
            TournamentArtCatalog.Label("HHead", honorCard, 16f, 10f, InnerW - 804f, 24f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0141,unlockedHonors),
                15f, TournamentArtCatalog.GoldTagText, bold: true);
            for (int i = 0; i < TournamentFormatting.AllHonors.Length; i++)
            {
                var info = TournamentFormatting.AllHonors[i];
                bool unlocked = TournamentFormatting.HasHonorBit(sq.HonorBits, info.BitIndex);
                float hx = 14f + i * 118f;
                var hBtn = TournamentArtCatalog.FlatButton($"HonorSlot_{info.BitIndex}", honorCard, hx, 38f, 112f, 80f, string.Empty,
                    unlocked ? TournamentArtCatalog.Ivory : TournamentArtCatalog.CardAltBg,
                    unlocked ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                    TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        string st = unlocked ? UiText.Get(UiTextIds.UI_TOURNAMENT_0142) : UiText.Get(UiTextIds.UI_RANKED_0126);
                        ShowToast(UiText.Format(UiTextIds.COMMON_BRACKETED_LEAD_FMT, info.Name, $"{st} · {info.ConditionDesc}"), isError: false, Time.realtimeSinceStartup);
                    }, fontSize: 12f);
                var hRect = (RectTransform)hBtn.transform;
                TournamentArtCatalog.HonorBadge("Icon", hRect, 34f, 6f, 44f, info, unlocked);
                TournamentArtCatalog.Label("Name", hRect, 4f, 52f, 104f, 22f, info.Name, 13f,
                    unlocked ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Muted, TextAlignmentOptions.Center, bold: unlocked);
            }

            // 底部动作条
            float btnY = 534f;
            float rx = InnerW;
            if (isCaptain && unlockedDraft)
            {
                rx -= 200f;
                TournamentArtCatalog.ArtButton("LockRegBtn", _pageRoot, rx, btnY, 200f, 50f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0216),
                    () =>
                    {
                        _model.OpenConfirmLockModal();
                        SyncModalVisual(overview, _lastBusy);
                    }, primary: true, interactable: !isBusy && sq.MemberCount >= teamSize, fontSize: 20f);
                rx -= 166f;
                TournamentArtCatalog.ArtButton("EditLineupBtn", _pageRoot, rx, btnY, 152f, 50f, UiText.Get(UiTextIds.UI_TOURNAMENT_0143),
                    () =>
                    {
                        _model.OpenLineupModal(sq, teamSize, 0UL, forMatchStart: false);
                        SyncModalVisual(overview, _lastBusy);
                    }, primary: false, interactable: !isBusy && sq.MemberCount >= teamSize, fontSize: 20f);
                if (sq.MemberCount < rosterMax)
                {
                    rx -= 166f;
                    TournamentArtCatalog.ArtButton("InviteBtn", _pageRoot, rx, btnY, 152f, 50f, UiText.Get(UiTextIds.UI_TOURNAMENT_0137),
                        () =>
                        {
                            _model.OpenInviteModal();
                            SyncModalVisual(overview, _lastBusy);
                            InviteSourceRequested?.Invoke(_model.InviteSource);
                        }, primary: false, interactable: !isBusy, fontSize: 20f);
                }
            }
            else if (isCaptain && season.Stage != TournamentStage.Settled)
            {
                rx -= 170f;
                TournamentArtCatalog.ArtButton("EditLineupLockedBtn", _pageRoot, rx, btnY, 170f, 50f, UiText.Get(UiTextIds.UI_TOURNAMENT_0144),
                    () =>
                    {
                        _model.OpenLineupModal(sq, teamSize, 0UL, forMatchStart: false);
                        SyncModalVisual(overview, _lastBusy);
                    }, primary: false, interactable: !isBusy && sq.MemberCount >= teamSize, fontSize: 19f);
            }

            if (TournamentUiModel.CanStartWarmup(overview, playerId))
            {
                rx -= 196f + 14f;
                TournamentArtCatalog.V3SkinnedButton("WarmupBtn", _pageRoot, rx, btnY + 1f, 196f, 48f,
                    "v3-d-warmup-btn", UiText.Get(UiTextIds.UI_TOURNAMENT_0145),
                    () =>
                    {
                        _model.OpenWarmupModal(sq, teamSize);
                        SyncModalVisual(overview, _lastBusy);
                    }, primaryFallback: true, interactable: !isBusy, fontSize: 19f);
            }

            if (unlockedDraft)
            {
                TournamentArtCatalog.FlatButton("LeaveSquadBtn", _pageRoot, 0f, btnY + 5f, 148f, 40f,
                    sq.MemberCount <= 1 ? UiText.Get(UiTextIds.UI_TOURNAMENT_0146) : UiText.Get(UiTextIds.UI_TOURNAMENT_0147),
                    TournamentArtCatalog.TagRedBg, TournamentArtCatalog.WarnRed, TournamentArtCatalog.WarnRed,
                    () => LeaveOrKickClicked?.Invoke(0UL), interactable: !isBusy, fontSize: 17f);
            }
        }

        // ==================== 分页 3：全服榜与淘汰赛对阵树 ====================

        private void RenderStandingsTab(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings, bool isBusy)
        {
            standings = _model.SelectedStandings(overview, standings);

            // 双子页签 + 赛季切换
            bool isRanking = _model.BoardMode == TournamentBoardMode.Ranking;
            TournamentArtCatalog.FlatButton("SubRanking", _pageRoot, 0f, 0f, 156f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0148),
                isRanking ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardAltBg,
                isRanking ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                isRanking ? TournamentArtCatalog.PrimaryBtnText : TournamentArtCatalog.SecondaryBtnText,
                () =>
                {
                    _model.BoardMode = TournamentBoardMode.Ranking;
                    Render(_lastOverview, _lastStandings, _lastPlayerId, _lastBusy, _lastStatus, Time.realtimeSinceStartup,
                _lastInviteCandidates, _lastInviteSourceStatus, _lastPredictionBoard, _lastHighlights);
                }, fontSize: 18f);

            TournamentArtCatalog.FlatButton("SubBracket", _pageRoot, 166f, 0f, 170f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0149),
                !isRanking ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardAltBg,
                !isRanking ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                !isRanking ? TournamentArtCatalog.PrimaryBtnText : TournamentArtCatalog.SecondaryBtnText,
                () =>
                {
                    _model.BoardMode = TournamentBoardMode.Bracket;
                    Render(_lastOverview, _lastStandings, _lastPlayerId, _lastBusy, _lastStatus, Time.realtimeSinceStartup,
                _lastInviteCandidates, _lastInviteSourceStatus, _lastPredictionBoard, _lastHighlights);
                }, fontSize: 18f);

            // V3 模块 E：神机问道榜入口（零消耗免费竞猜总榜）
            TournamentArtCatalog.FlatButton("OpenPredictBoardBtn", _pageRoot, 352f, 0f, 168f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0150),
                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText,
                () =>
                {
                    _model.OpenPredictionBoardModal();
                    SyncModalVisual(overview, _lastBusy);
                    RequestPredictionBoardRequested?.Invoke(_model.SelectedStandingsSeasonId);
                }, interactable: !isBusy, fontSize: 17f);

            // V4 模块 I：本季名局录入口（全服公开淘汰赛 Top 10 精选回放）
            TournamentArtCatalog.FlatButton("OpenHighlightsBtn", _pageRoot, 532f, 0f, 168f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0151),
                TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                () =>
                {
                    _model.OpenHighlightsModal();
                    SyncModalVisual(overview, _lastBusy);
                    RequestHighlightsRequested?.Invoke(_model.SelectedStandingsSeasonId);
                }, interactable: !isBusy, fontSize: 17f);

            // 赛季切换按钮（循环切当前赛季 / 历届只读回看）
            var choices = TournamentUiModel.BuildSeasonChoices(overview);
            int curIdx = 0;
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i].SeasonId == _model.SelectedStandingsSeasonId) { curIdx = i; break; }
            }
            var currentChoice = choices[curIdx];
            TournamentArtCatalog.Label("SeasonFilterLbl", _pageRoot, InnerW - 350f, 7f, 70f, 30f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0152), 16f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);
            TournamentArtCatalog.FlatButton("SeasonCycleBtn", _pageRoot, InnerW - 274f, 0f, 274f, 44f,
                choices.Count > 1 ? $"{currentChoice.Label}  ▾" : currentChoice.Label,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () =>
                {
                    if (choices.Count <= 1) return;
                    int next = (curIdx + 1) % choices.Count;
                    _model.SelectedStandingsSeasonId = choices[next].SeasonId;
                    _model.StandingsPage = 1u;
                    RequestStandingsRequested?.Invoke(_model.SelectedStandingsSeasonId, _model.StandingsPage);
                }, interactable: !isBusy, fontSize: 16f);

            if (standings == null)
            {
                RenderEmptyState(UiText.Get(UiTextIds.UI_TOURNAMENT_0153), UiText.Get(UiTextIds.UI_TOURNAMENT_0154));
                TournamentArtCatalog.ArtButton("RetryStandingsBtn", _pageRoot, (InnerW - 180f) * 0.5f, 390f, 180f, 46f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0155), () => RefreshOverviewRequested?.Invoke(), // 连总览一起重拉：换季之后是总览旧了，只重拉榜单永远对不上
                    primary: true, interactable: !isBusy, fontSize: 18f);
                return;
            }

            if (isRanking) RenderRankingList(overview, standings, isBusy, currentChoice.IsCurrent);
            else RenderKnockoutBracket(overview, standings, isBusy, currentChoice.IsCurrent);
        }

        private void RenderRankingList(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings, bool isBusy, bool isCurrentSeason)
        {
            TournamentArtCatalog.Label("BoardHeading", _pageRoot, 0f, 54f, 460f, 36f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0156), 24f, TournamentArtCatalog.JadeDeep, bold: true);
            uint maxQual = standings.Season?.QualifierMaxMatches > 0 ? standings.Season.QualifierMaxMatches : 6u;
            TournamentArtCatalog.Label("BoardRuleHint", _pageRoot, InnerW - 520f, 58f, 520f, 28f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0157,standings.TotalSquads,maxQual),
                15f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);

            var box = TournamentArtCatalog.BorderedCard("StandingsBox", _pageRoot, 0f, 96f, InnerW, 396f,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.5f);

            // 表头
            var th = TournamentArtCatalog.Box("TableHead", box, 2f, 2f, InnerW - 4f, 42f, TournamentArtCatalog.HeaderRowBg).rectTransform;
            RenderRankingRowColumns(th, UiText.Get(UiTextIds.UI_RANK_0005), UiText.Get(UiTextIds.UI_TOURNAMENT_0158), UiText.Get(UiTextIds.UI_TOURNAMENT_0159), UiText.Get(UiTextIds.UI_TOURNAMENT_0160), UiText.Get(UiTextIds.UI_TOURNAMENT_0161), UiText.Get(UiTextIds.UI_TOURNAMENT_0162), UiText.Get(UiTextIds.UI_GAMEPLAY_0384), isHeader: true);

            // 滚动体
            TournamentArtCatalog.CreateScrollView("StandingsScroll", box, 2f, 46f, InnerW - 4f, 346f,
                horizontal: false, vertical: true, out var content);

            bool canCheerSeason = isCurrentSeason && TournamentUiModel.CanCheer(standings.Season, overview.HasCheered);
            uint cut = standings.Season?.KnockoutTeamCount ?? 0u;
            uint baseRank = (standings.Page - 1u) * standings.PageSize;
            float y = 0f;

            if (standings.Standings.Count == 0)
            {
                TournamentArtCatalog.Label("NoSquads", content, 0f, 60f, InnerW - 4f, 40f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0163), 18f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);
                y = 140f;
            }
            else
            {
                for (int i = 0; i < standings.Standings.Count; i++)
                {
                    var sq = standings.Standings[i];
                    uint rank = sq.FinalRank > 0 ? sq.FinalRank : (baseRank + (uint)i + 1u);
                    var rowBg = TournamentArtCatalog.Box($"Row_{i}", content, 0f, y, InnerW - 4f, 50f,
                        (i % 2 == 0) ? TournamentArtCatalog.CardBg : TournamentArtCatalog.Ivory).rectTransform;
                    TournamentArtCatalog.Box("Sep", rowBg, 0f, 49f, InnerW - 4f, 1f, TournamentArtCatalog.Line);

                    bool isMine = overview.HasSquad && overview.MySquad.SquadId == sq.SquadId;
                    string sqLabel = isMine ? UiText.Format(UiTextIds.UI_TOURNAMENT_0164,sq.Name) : sq.Name;
                    TournamentArtCatalog.EmblemBadge("RowEmblem", rowBg, 96f, 11f, 28f, sq.EmblemId);
                    RenderRankingRowColumns(rowBg,
                        rank.ToString(CultureInfo.InvariantCulture),
                        sqLabel,
                        UiText.Format(UiTextIds.UI_TOURNAMENT_0165,sq.MemberCount),
                        $"{sq.QualifierWins}/{sq.QualifierDraws}/{sq.QualifierLosses}",
                        sq.QualifierPoints.ToString(CultureInfo.InvariantCulture),
                        sq.CheerCount.ToString(CultureInfo.InvariantCulture),
                        string.Empty,
                        isHeader: false,
                        nameOffsetX: 34f);

                    bool cheeredThis = isCurrentSeason && overview.MyCheeredSquadId == sq.SquadId;
                    if (cheeredThis)
                    {
                        TournamentArtCatalog.Tag("Cheered", rowBg, InnerW - 144f, 10f, 114f, 30f, UiText.Get(UiTextIds.UI_TOURNAMENT_0166),
                            TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText, 14f);
                    }
                    else if (isCurrentSeason && TournamentUiModel.CanCheerSquad(standings.Season, overview.HasCheered, sq.State))
                    {
                        ulong sid = sq.SquadId;
                        TournamentArtCatalog.ArtButton("CheerBtn", rowBg, InnerW - 148f, 8f, 120f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0167),
                            () => CheerSquadClicked?.Invoke(sid), primary: false, interactable: !isBusy, fontSize: 15f);
                    }
                    else
                    {
                        string readOnlyNote = !isCurrentSeason ? UiText.Get(UiTextIds.UI_TOURNAMENT_0169)
                            : overview.HasCheered ? UiText.Get(UiTextIds.UI_TOURNAMENT_0168)
                            : canCheerSeason ? TournamentFormatting.SquadStateDisplayName(sq.State) // 还收助威，是这支队已经出局
                            : UiText.Get(UiTextIds.UI_RANKED_0094);
                        TournamentArtCatalog.Label("ReadOnly", rowBg, InnerW - 144f, 10f, 114f, 30f,
                            readOnlyNote, 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);
                    }
                    y += 50f;

                    // 晋级线画在最后一支进了淘汰赛对阵树的队（种子 1..KnockoutTeamCount）之后。服务端把对阵树里的队排在榜首，
                    // 晋级队数就是这一行的全榜序号。按名次比对会画错：入围数不是 2 的幂时没有第 K 名，名次有并列，没打满海选场次的队没有种子。
                    bool nextIsKnockoutSeed = i + 1 < standings.Standings.Count && IsKnockoutSeed(standings.Standings[i + 1], cut);
                    if (IsKnockoutSeed(sq, cut) && !nextIsKnockoutSeed)
                    {
                        uint advancedCount = baseRank + (uint)i + 1u;
                        var cutBar = TournamentArtCatalog.Box("CutLine", content, 0f, y, InnerW - 4f, 32f, TournamentArtCatalog.CutLineBg).rectTransform;
                        TournamentArtCatalog.Label("CutTxt", cutBar, 0f, 0f, InnerW - 4f, 32f,
                            UiText.Format(UiTextIds.UI_TOURNAMENT_0170,advancedCount),
                            14f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.Center, bold: true);
                        y += 32f;
                    }
                }
            }
            content.sizeDelta = new Vector2(InnerW - 4f, Mathf.Max(346f, y + 6f));

            // 底部钉住「我的战队」一行 + 分页控制
            if (standings.MySquad != null)
            {
                var mine = TournamentArtCatalog.BorderedCard("PinnedMine", _pageRoot, 0f, 502f, InnerW - 248f, 48f,
                    TournamentArtCatalog.JadeCard, TournamentArtCatalog.Jade, 1.5f);
                var ms = standings.MySquad;
                string rankStr = ms.FinalRank > 0 ? UiText.Format(UiTextIds.UI_RANKED_0114,ms.FinalRank) : (ms.SeedRank > 0 ? $"#{ms.SeedRank}" : UiText.Get(UiTextIds.UI_TOURNAMENT_0051));
                TournamentArtCatalog.Label("MineTxt", mine, 18f, 8f, mine.sizeDelta.x - 36f, 32f,
                    UiText.Format(UiTextIds.UI_TOURNAMENT_0171,rankStr,ms.Name,ms.QualifierWins,ms.QualifierDraws,ms.QualifierLosses,ms.QualifierPoints,ms.CheerCount),
                    17f, TournamentArtCatalog.JadeDeep, bold: true);
            }

            uint totalPages = Math.Max(1u, (standings.TotalSquads + standings.PageSize - 1u) / standings.PageSize);
            TournamentArtCatalog.FlatButton("PrevPage", _pageRoot, InnerW - 232f, 506f, 76f, 38f, UiText.Get(UiTextIds.UI_CORELOOP_0296),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () => RequestStandingsRequested?.Invoke(_model.SelectedStandingsSeasonId, Math.Max(1u, standings.Page - 1u)),
                interactable: !isBusy && standings.Page > 1u, fontSize: 15f);
            TournamentArtCatalog.Label("PageNum", _pageRoot, InnerW - 152f, 506f, 72f, 38f,
                $"{standings.Page}/{totalPages}", 16f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, bold: true);
            TournamentArtCatalog.FlatButton("NextPage", _pageRoot, InnerW - 76f, 506f, 76f, 38f, UiText.Get(UiTextIds.UI_CORELOOP_0297),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () => RequestStandingsRequested?.Invoke(_model.SelectedStandingsSeasonId, Math.Min(totalPages, standings.Page + 1u)),
                interactable: !isBusy && standings.Page < totalPages, fontSize: 15f);
        }

        // 是否进了淘汰赛对阵树：种子在 1..KnockoutTeamCount。对阵树外的队种子大于 K，没打满海选场次的队没有种子。
        private static bool IsKnockoutSeed(TournamentSquadView squad, uint knockoutTeamCount) =>
            knockoutTeamCount >= 2 && squad.SeedRank > 0 && squad.SeedRank <= knockoutTeamCount;

        private static void RenderRankingRowColumns(RectTransform row, string cRank, string cName, string cMem,
            string cWdl, string cPts, string cCheer, string cOp, bool isHeader, float nameOffsetX = 0f)
        {
            Color col = isHeader ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Ink;
            float fs = isHeader ? 15f : 16f;
            TournamentArtCatalog.Label("ColRank", row, 16f, 0f, 76f, row.sizeDelta.y, cRank,
                isHeader ? 15f : 20f, isHeader ? col : TournamentArtCatalog.Gold, TextAlignmentOptions.MidlineLeft, bold: true);
            TournamentArtCatalog.Label("ColName", row, 100f + nameOffsetX, 0f, 440f - nameOffsetX, row.sizeDelta.y, cName, fs,
                isHeader ? col : TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("ColMem", row, 550f, 0f, 140f, row.sizeDelta.y, cMem, fs,
                isHeader ? col : TournamentArtCatalog.Muted);
            TournamentArtCatalog.Label("ColWdl", row, 710f, 0f, 170f, row.sizeDelta.y, cWdl, fs, col);
            TournamentArtCatalog.Label("ColPts", row, 900f, 0f, 120f, row.sizeDelta.y, cPts, fs,
                isHeader ? col : TournamentArtCatalog.Jade, bold: true);
            TournamentArtCatalog.Label("ColCheer", row, 1050f, 0f, 140f, row.sizeDelta.y, cCheer, fs, col);
            if (!string.IsNullOrEmpty(cOp))
                TournamentArtCatalog.Label("ColOp", row, InnerW - 148f, 0f, 120f, row.sizeDelta.y, cOp, fs, col, TextAlignmentOptions.Center, bold: isHeader);
        }

        private void RenderKnockoutBracket(TournamentOverviewSnapshot overview, TournamentStandingsSnapshot standings, bool isBusy, bool isCurrentSeason)
        {
            uint teamCount = standings.Season?.KnockoutTeamCount ?? 0u;
            var columns = standings.GroupKnockoutByRound();

            TournamentArtCatalog.Label("BracketTitle", _pageRoot, 0f, 54f, 600f, 36f,
                teamCount >= 2 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0172,teamCount) : UiText.Get(UiTextIds.UI_TOURNAMENT_0149),
                24f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.Label("BracketHint", _pageRoot, InnerW - 560f, 58f, 560f, 28f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0173), 15f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);

            if (teamCount < 2 || columns.Count == 0)
            {
                var empty = TournamentArtCatalog.BorderedCard("EmptyBracket", _pageRoot, 80f, 112f, InnerW - 160f, 400f,
                    TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
                TournamentArtCatalog.SpriteBox("Taiji", empty, (empty.sizeDelta.x - 84f) * 0.5f, 58f, 84f, 84f, "taiji-badge", preserveAspect: true);
                string heading = standings.Season?.Stage == TournamentStage.Registration || standings.Season?.Stage == TournamentStage.Qualifier
                    ? UiText.Get(UiTextIds.UI_TOURNAMENT_0174)
                    : UiText.Get(UiTextIds.UI_TOURNAMENT_0175);
                string desc = standings.Season?.Stage == TournamentStage.Registration || standings.Season?.Stage == TournamentStage.Qualifier
                    ? UiText.Get(UiTextIds.UI_TOURNAMENT_0176)
                    : UiText.Get(UiTextIds.UI_TOURNAMENT_0177);
                TournamentArtCatalog.Label("H", empty, 40f, 162f, empty.sizeDelta.x - 80f, 42f, heading, 28f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                TournamentArtCatalog.Label("P", empty, 80f, 214f, empty.sizeDelta.x - 160f, 86f, desc, 18f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            TournamentArtCatalog.CreateScrollView("BracketScroll", _pageRoot, 0f, 98f, InnerW, 488f,
                horizontal: true, vertical: true, out var content);

            float colW = 364f;
            float colGap = 40f;
            float cardH = 172f;
            int maxMatchesInCol = 1;
            for (int c = 0; c < columns.Count; c++)
                if (columns[c].Count > maxMatchesInCol) maxMatchesInCol = columns[c].Count;
            float contentH = Mathf.Max(480f, 56f + maxMatchesInCol * (cardH + 16f));
            float totalW = Mathf.Max(InnerW, columns.Count * colW + (columns.Count - 1) * colGap + 40f);
            float startX = columns.Count <= 2 ? Mathf.Max(20f, (InnerW - (columns.Count * colW + (columns.Count - 1) * colGap)) * 0.5f) : 12f;

            for (int c = 0; c < columns.Count; c++)
            {
                var roundMatches = columns[c];
                float cx = startX + c * (colW + colGap);
                uint roundIdx = roundMatches.Count > 0 ? roundMatches[0].RoundIndex : (uint)(c + 1);
                bool hasThirdPlaceInCol = false;
                for (int k = 0; k < roundMatches.Count; k++)
                    if (roundMatches[k].IsThirdPlace) { hasThirdPlaceInCol = true; break; }
                string roundTitle = TournamentFormatting.KnockoutRoundTitle(teamCount, roundIdx);
                string colHeader = hasThirdPlaceInCol ? UiText.Format(UiTextIds.UI_TOURNAMENT_0178,roundTitle) : roundTitle;
                TournamentArtCatalog.Label($"RoundHead_{c}", content, cx, 6f, colW, 34f,
                    colHeader, 20f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.Center, bold: true);

                float usableH = contentH - 52f;
                float slotStep = usableH / Math.Max(1, roundMatches.Count);
                bool isFinalCol = c == columns.Count - 1;

                for (int mIdx = 0; mIdx < roundMatches.Count; mIdx++)
                {
                    var m = roundMatches[mIdx];
                    float cy = 48f + mIdx * slotStep + (slotStep - cardH) * 0.5f;
                    bool highlightFinal = isFinalCol && !m.IsThirdPlace;
                    var mCard = TournamentArtCatalog.BorderedCard($"Match_{c}_{mIdx}", content, cx, cy, colW, cardH,
                        highlightFinal ? TournamentArtCatalog.GoldTagBg : (m.IsThirdPlace ? TournamentArtCatalog.CardAltBg : TournamentArtCatalog.Ivory),
                        (highlightFinal || m.IsThirdPlace) ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                        highlightFinal ? 2f : 1.5f);

                    if (!isFinalCol)
                        TournamentArtCatalog.Box($"Link_{c}_{mIdx}", content, cx + colW, cy + cardH * 0.5f, colGap * 0.6f, 1.5f, TournamentArtCatalog.Gold);

                    // V3 模块 G：季军争夺战九宫格横幅（重绘无字深玉金边底条，居中叠加暖金文字）
                    if (m.IsThirdPlace)
                    {
                        var bronzeSprite = TournamentArtCatalog.Load("v3-g-bronze-banner");
                        if (bronzeSprite != null)
                        {
                            var bImg = QdaoUguiFactory.CreateImage("BronzeBanner", mCard, 10f, 4f, 118f, 24f, bronzeSprite, false);
                            bImg.type = bronzeSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                            bImg.preserveAspect = false;
                            var bTxt = TournamentArtCatalog.Label("BronzeTxt", bImg.transform, 15f, 0f, 88f, 24f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0175),
                                12f, TournamentArtCatalog.PrimaryBtnText, TextAlignmentOptions.Center, bold: true);
                            bTxt.enableAutoSizing = true;
                            bTxt.fontSizeMin = 9f;
                            bTxt.fontSizeMax = 12f;
                        }
                        else
                        {
                            TournamentArtCatalog.Tag("BronzeFallback", mCard, 10f, 5f, 106f, 22f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0175),
                                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText, 12f);
                        }
                    }
                    else
                    {
                        string metaLeft = UiText.Format(UiTextIds.UI_TOURNAMENT_0179,roundTitle,m.SlotIndex + 1);
                        TournamentArtCatalog.Label("MetaL", mCard, 12f, 6f, 196f, 22f, metaLeft, 13f, TournamentArtCatalog.Muted);
                    }

                    string metaRight = TournamentFormatting.MatchStateDisplayName(m.State);
                    Color metaColor = m.State == TournamentMatchState.InBattle
                        ? TournamentArtCatalog.WarnRed
                        : (m.State == TournamentMatchState.Intermission ? TournamentArtCatalog.Jade : TournamentArtCatalog.Muted);
                    TournamentArtCatalog.Label("MetaR", mCard, colW - 116f, 6f, 104f, 22f,
                        m.State == TournamentMatchState.InBattle ? UiText.Get(UiTextIds.UI_TOURNAMENT_0180) : metaRight,
                        13f, metaColor, TextAlignmentOptions.MidlineRight,
                        bold: m.State == TournamentMatchState.InBattle || m.State == TournamentMatchState.Intermission);

                    bool canPredict = isCurrentSeason && TournamentUiModel.CanPredictMatch(standings.Season, m);
                    RenderBracketTeamLine(mCard, 32f, colW, m.SquadAId, m.SquadAName, m.SquadASeed, m.SquadAEmblemId,
                        m.ReadyA, m.WinnerSquadId, m.State, isByeSlot: m.SquadAId == 0UL && m.State == TournamentMatchState.Bye,
                        canPredict, isBusy, m.MatchId, m.MyPredictedSquadId, m.PredictCountA);
                    RenderBracketTeamLine(mCard, 76f, colW, m.SquadBId, m.SquadBName, m.SquadBSeed, m.SquadBEmblemId,
                        m.ReadyB, m.WinnerSquadId, m.State, isByeSlot: m.SquadBId == 0UL && m.State == TournamentMatchState.Bye,
                        canPredict, isBusy, m.MatchId, m.MyPredictedSquadId, m.PredictCountB);

                    // 底部栏（y=124f，保证所有可点击按钮命中高度 >= 44px）：BO3 局分 + 灵脉章 + 竞猜印章(中/惜) + MVP 印章 + 观战/换阵/回放
                    const float barY = 124f;
                    float bottomLeftX = 10f;
                    if (m.BestOf >= 3u)
                    {
                        var boPill = TournamentArtCatalog.SpriteBox("Bo3Pill", mCard, bottomLeftX, barY + 9f, 88f, 26f,
                            "v2-a-score-bo3", preserveAspect: true);
                        TournamentArtCatalog.Label("Bo3Score", boPill.transform, 4f, 0f, 80f, 26f,
                            TournamentFormatting.FormatBo3Score(m), 12f, TournamentArtCatalog.PrimaryBtnText,
                            TextAlignmentOptions.Center, bold: true);
                        bottomLeftX += 92f;
                    }
                    if (m.CurrentLeylineElement != TournamentLeylineElement.TournamentLeylineUnspecified)
                    {
                        var leyInfo = TournamentFormatting.GetLeylineInfo(m.CurrentLeylineElement);
                        var leyHit = QdaoUguiFactory.CreateRect("LeylineBadge", mCard, bottomLeftX, barY, 36f, 44f);
                        var leyHitImg = leyHit.gameObject.AddComponent<Image>();
                        leyHitImg.color = new Color(1f, 1f, 1f, 0f);
                        leyHitImg.raycastTarget = true;
                        var leyBtn = leyHit.gameObject.AddComponent<Button>();
                        var lImg = QdaoUguiFactory.CreateImage("Icon", leyHit, 5f, 9f, 26f, 26f,
                            TournamentArtCatalog.Load(leyInfo.SpriteKey), false);
                        lImg.preserveAspect = true;
                        leyBtn.targetGraphic = lImg;
                        string tipMsg = UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, leyInfo.FullName, leyInfo.EffectSummary);
                        leyBtn.onClick.AddListener(() => ShowToast(tipMsg, isError: false, Time.realtimeSinceStartup));
                        bottomLeftX += 38f;
                    }

                    // V3 模块 E：已决出对局若本人曾预测，盖无字印章并动态叠「中/惜」
                    bool isSettledMatch = m.State == TournamentMatchState.Finished || m.State == TournamentMatchState.Forfeit;
                    if (isSettledMatch && m.MyPredictedSquadId != 0UL && m.WinnerSquadId != 0UL)
                    {
                        bool hit = m.MyPredictedSquadId == m.WinnerSquadId;
                        var sealSprite = TournamentArtCatalog.Load(hit ? "v3-e-predict-hit" : "v3-e-predict-miss");
                        if (sealSprite != null)
                        {
                            var sImg = QdaoUguiFactory.CreateImage("PredSeal", mCard, bottomLeftX, barY + 6f, 32f, 32f, sealSprite, false);
                            sImg.preserveAspect = true;
                            TournamentArtCatalog.SealOverlayLabel(sImg.transform, 2f, 2f, 28f, 28f,
                                hit ? UiText.Get(UiTextIds.UI_TOURNAMENT_0181) : UiText.Get(UiTextIds.UI_TOURNAMENT_0182), 15f, 11f,
                                hit ? new Color32(16, 46, 32, 245) : new Color32(72, 22, 16, 245));
                        }
                        else
                        {
                            TournamentArtCatalog.Tag("PredSealFallback", mCard, bottomLeftX, barY + 9f, 30f, 26f,
                                hit ? UiText.Get(UiTextIds.UI_TOURNAMENT_0181) : UiText.Get(UiTextIds.UI_TOURNAMENT_0182),
                                hit ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.TagGrayBg,
                                hit ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                                hit ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.Muted, 13f);
                        }
                        bottomLeftX += 34f;
                    }

                    // V3 模块 F：已决出且评出 MVP 时显示鎏金 MVP 印章（44×44 透明点击热区包 36×36 无字原图，动态叠「问鼎」）
                    if (m.MvpPlayerId != 0UL)
                    {
                        var mvpMatch = m;
                        var mvpSprite = TournamentArtCatalog.Load("v3-f-mvp-seal");
                        if (mvpSprite != null)
                        {
                            var mvpHit = QdaoUguiFactory.CreateRect("MvpSealBtn", mCard, bottomLeftX, barY, 44f, 44f);
                            var mvpHitImg = mvpHit.gameObject.AddComponent<Image>();
                            mvpHitImg.color = new Color(1f, 1f, 1f, 0f);
                            mvpHitImg.raycastTarget = true;
                            var mvpBtn = mvpHit.gameObject.AddComponent<Button>();
                            var mImg = QdaoUguiFactory.CreateImage("Visual", mvpHit, 4f, 4f, 36f, 36f, mvpSprite, false);
                            mImg.preserveAspect = true;
                            TournamentArtCatalog.SealOverlayLabel(mImg.transform, 3f, 2f, 30f, 30f,
                                UiText.Get(UiTextIds.UI_TOURNAMENT_0183), 12f, 8.5f, new Color32(14, 42, 30, 245));
                            mvpBtn.targetGraphic = mImg;
                            mvpBtn.onClick.AddListener(() =>
                            {
                                _model.OpenMvpHighlightModal(mvpMatch);
                                SyncModalVisual(_lastOverview, _lastBusy);
                            });
                            bottomLeftX += 46f;
                        }
                        else
                        {
                            TournamentArtCatalog.FlatButton("MvpSealFallback", mCard, bottomLeftX, barY, 48f, 44f, "MVP",
                                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText,
                                () =>
                                {
                                    _model.OpenMvpHighlightModal(mvpMatch);
                                    SyncModalVisual(_lastOverview, _lastBusy);
                                }, fontSize: 12f);
                            bottomLeftX += 52f;
                        }
                    }

                    // 节点动作按钮：激战中 -> 围观；本队局间换阵 -> 换阵弹层；淘汰赛公开战报 / 本队已结束局 -> 战报回放
                    if (m.State == TournamentMatchState.InBattle && m.BattleId != 0UL)
                    {
                        ulong bid = m.BattleId;
                        TournamentArtCatalog.ArtButton("WatchBtn", mCard, colW - 88f, barY, 78f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0184),
                            () => WatchBattleClicked?.Invoke(bid), primary: true, fontSize: 14f);
                    }
                    else if (m.State == TournamentMatchState.Intermission
                        && overview.HasSquad && (m.SquadAId == overview.MySquad.SquadId || m.SquadBId == overview.MySquad.SquadId))
                    {
                        var capturedMatch = m;
                        TournamentArtCatalog.ArtButton("IntermissionBtn", mCard, colW - 94f, barY, 84f, 44f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0111),
                            () =>
                            {
                                _model.OpenIntermissionModal(overview.MySquad, overview.Season.BattleTeamSize, capturedMatch);
                                SyncModalVisual(_lastOverview, _lastBusy);
                            }, primary: true, fontSize: 13f);
                    }
                    else if (TournamentUiModel.CanWatchReplay(m, overview.MySquad))
                    {
                        if (m.GameBattleIds.Count > 1)
                        {
                            int count = Math.Min(3, m.GameBattleIds.Count);
                            float bx = colW - 10f - count * 40f;
                            for (int g = 0; g < count; g++)
                            {
                                ulong gBid = m.GameBattleIds[g];
                                if (gBid == 0UL) continue;
                                TournamentArtCatalog.FlatButton($"ReplayG{g + 1}", mCard, bx + g * 40f, barY, 38f, 44f,
                                    $"G{g + 1}", TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                                    () => WatchReplayClicked?.Invoke(gBid), fontSize: 12f);
                            }
                        }
                        else
                        {
                            ulong bid = TournamentUiModel.ResolveLatestReplayBattleId(m);
                            TournamentArtCatalog.FlatButton("ReplayBtn", mCard, colW - 84f, barY, 74f, 44f, UiText.Get(UiTextIds.UI_JIANGHU_0053),
                                TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                                () => WatchReplayClicked?.Invoke(bid), fontSize: 13f);
                        }
                    }
                    else if (m.State == TournamentMatchState.Bye)
                    {
                        TournamentArtCatalog.Label("ByeNote", mCard, bottomLeftX, barY + 11f, colW - bottomLeftX - 12f, 22f,
                            UiText.Get(UiTextIds.GAME_TOURNAMENT_0109), 13f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.MidlineRight);
                    }
                    else if (m.State == TournamentMatchState.WaitingOpponent || m.State == TournamentMatchState.Ready)
                    {
                        bool canBan = isCurrentSeason && TournamentUiModel.CanBanLeyline(m, overview, _lastPlayerId);
                        if (canBan)
                        {
                            var capturedBanMatch = m;
                            TournamentArtCatalog.FlatButton("BanLeylineBtn", mCard, colW - 88f, barY, 78f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0185),
                                TournamentArtCatalog.TagRedBg, TournamentArtCatalog.WarnRed, TournamentArtCatalog.WarnRed,
                                () =>
                                {
                                    _model.OpenBanLeylineModal(capturedBanMatch);
                                    SyncModalVisual(_lastOverview, _lastBusy);
                                }, interactable: !isBusy, fontSize: 12f);
                        }
                        bool hasBans = m.BannedLeylineA != TournamentLeylineElement.TournamentLeylineUnspecified
                            || m.BannedLeylineB != TournamentLeylineElement.TournamentLeylineUnspecified;
                        string banTag = hasBans
                            ? UiText.Format(UiTextIds.UI_TOURNAMENT_0186,(m.BannedLeylineA != TournamentLeylineElement.TournamentLeylineUnspecified ? TournamentFormatting.GetLeylineInfo(m.BannedLeylineA).ShortName : "-"),(m.BannedLeylineB != TournamentLeylineElement.TournamentLeylineUnspecified ? TournamentFormatting.GetLeylineInfo(m.BannedLeylineB).ShortName : "-"))
                            : string.Empty;
                        string note = !string.IsNullOrEmpty(banTag)
                            ? banTag
                            : (m.MyPredictedSquadId != 0UL
                                ? UiText.Format(UiTextIds.UI_TOURNAMENT_0187,m.PredictCountA,m.PredictCountB)
                                : (canPredict ? UiText.Get(UiTextIds.UI_TOURNAMENT_0188) : UiText.Get(UiTextIds.UI_TOURNAMENT_0189)));
                        float rightLimit = canBan ? (colW - 94f) : (colW - 12f);
                        float noteW = Mathf.Max(40f, rightLimit - bottomLeftX);
                        TournamentArtCatalog.Label("WaitNote", mCard, bottomLeftX, barY + 11f, noteW, 22f,
                            note, 12f, hasBans ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.Muted,
                            canBan ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight);
                    }
                }
            }
            content.sizeDelta = new Vector2(totalW, contentH);
        }

        private void RenderBracketTeamLine(RectTransform card, float y, float cardW, ulong squadId, string name,
            uint seed, uint emblemId, bool ready, ulong winnerId, TournamentMatchState state, bool isByeSlot,
            bool canPredict, bool isBusy, ulong matchId, ulong myPredictedSquadId, uint predictCount)
        {
            string seedTxt = seed > 0 ? $"#{seed} " : string.Empty;
            string display = squadId == 0UL
                ? (isByeSlot ? UiText.Get(UiTextIds.UI_TOURNAMENT_0190) : UiText.Get(UiTextIds.UI_TOURNAMENT_0191))
                : (!string.IsNullOrEmpty(name) ? name : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,squadId));
            bool isWinner = winnerId != 0UL && winnerId == squadId;
            bool isLoser = winnerId != 0UL && squadId != 0UL && winnerId != squadId;
            Color txtCol = isWinner ? TournamentArtCatalog.Jade : (isLoser ? TournamentArtCatalog.Muted : TournamentArtCatalog.Ink);

            float textX = 12f;
            if (squadId != 0UL)
            {
                TournamentArtCatalog.EmblemBadge("Emblem", card, 10f, y + 10f, 24f, emblemId);
                textX = 38f;
            }
            float rightReserve = canPredict ? 104f : 56f;
            TournamentArtCatalog.Label("Team", card, textX, y + 9f, cardW - textX - rightReserve, 26f, seedTxt + display, 15f, txtCol, bold: isWinner);

            if (canPredict && squadId != 0UL)
            {
                bool picked = myPredictedSquadId == squadId;
                var pickSprite = TournamentArtCatalog.Load("v3-e-predict-pick");
                bool showPickIcon = picked && pickSprite != null;
                string btnLbl = picked
                    ? (showPickIcon ? UiText.Format(UiTextIds.UI_TOURNAMENT_0192,predictCount) : UiText.Format(UiTextIds.UI_TOURNAMENT_0193,predictCount))
                    : (predictCount > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0194,predictCount) : UiText.Get(UiTextIds.UI_TOURNAMENT_0195));
                ulong capMatch = matchId;
                ulong capSquad = squadId;
                // 重绘 predict-pick 为 64×64 圆形对勾角标：按钮本身走清晰高对比底框，已选中时左侧叠加 1:1 对勾角标不拉伸
                var btn = TournamentArtCatalog.FlatButton("PickBtn", card, cardW - 96f, y, 88f, 44f, btnLbl,
                    picked ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.JadeSoft,
                    picked ? TournamentArtCatalog.Gold : TournamentArtCatalog.Jade,
                    picked ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.JadeDeep,
                    () => PredictMatchClicked?.Invoke(capMatch, capSquad), interactable: !isBusy, fontSize: 11.5f);
                if (showPickIcon)
                {
                    var pIcon = QdaoUguiFactory.CreateImage("PickIcon", btn.transform, 5f, 13f, 18f, 18f, pickSprite, false);
                    pIcon.preserveAspect = true;
                    pIcon.raycastTarget = false;
                    var txt = btn.GetComponentInChildren<TMP_Text>(true);
                    if (txt != null)
                    {
                        var tr = txt.rectTransform;
                        tr.anchoredPosition = new Vector2(23f, 0f);
                        tr.sizeDelta = new Vector2(61f, 44f);
                        txt.enableAutoSizing = true;
                        txt.fontSizeMin = 9f;
                        txt.fontSizeMax = 11.5f;
                    }
                }
                return;
            }

            string suffix = isWinner ? "✓" : ((state == TournamentMatchState.WaitingOpponent || state == TournamentMatchState.Ready) && ready ? UiText.Get(UiTextIds.UI_TOURNAMENT_0196) : string.Empty);
            if (!string.IsNullOrEmpty(suffix))
                TournamentArtCatalog.Label("Flag", card, cardW - 56f, y + 9f, 44f, 26f, suffix, 14f, TournamentArtCatalog.Jade, TextAlignmentOptions.MidlineRight, bold: true);
        }

        // ==================== 分页 4：赛季奖励与免费助威 ====================

        private void RenderRewardsTab(TournamentOverviewSnapshot overview, bool isBusy)
        {
            float leftW = 600f;
            float rightX = leftW + 20f;
            float rightW = InnerW - rightX;

            // 左上：我的本季奖励账单
            var myCard = TournamentArtCatalog.BorderedCard("MyRewardCard", _pageRoot, 0f, 0f, leftW, 430f,
                TournamentArtCatalog.JadeCard, TournamentArtCatalog.Jade, 1.5f);
            TournamentArtCatalog.Label("MyRewHead", myCard, 24f, 18f, leftW - 48f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0197), 24f, TournamentArtCatalog.JadeDeep, bold: true);

            if (overview.MyRewards.Count == 0)
            {
                TournamentArtCatalog.Label("NoRew", myCard, 24f, 96f, leftW - 48f, 110f,
                    overview.Season.Stage == TournamentStage.Settled
                        ? UiText.Get(UiTextIds.UI_TOURNAMENT_0198)
                        : UiText.Get(UiTextIds.UI_TOURNAMENT_0199),
                    17f, TournamentArtCatalog.Ink, wrap: true);
            }
            else
            {
                TournamentArtCatalog.CreateScrollView("MyRewScroll", myCard, 18f, 60f, leftW - 36f, 286f,
                    horizontal: false, vertical: true, out var myContent);
                float ry = 0f;
                for (int i = 0; i < overview.MyRewards.Count; i++)
                {
                    var r = overview.MyRewards[i];
                    var rc = TournamentArtCatalog.BorderedCard($"MyRew_{i}", myContent, 0f, ry, leftW - 40f, 124f,
                        TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
                    string tierName = TournamentFormatting.RewardTierDisplayName(r.TierKind);
                    string stateTxt = TournamentFormatting.RewardDeliveryDisplayName(r.DeliveryState);
                    TournamentArtCatalog.Label("Tier", rc, 14f, 10f, 320f, 30f, $"S{r.SeasonId} · {tierName}", 20f, TournamentArtCatalog.JadeDeep, bold: true);
                    TournamentArtCatalog.Tag("State", rc, rc.sizeDelta.x - 118f, 10f, 104f, 28f, stateTxt,
                        r.DeliveryState == TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable
                            ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.TagGreenBg,
                        TournamentArtCatalog.Gold,
                        r.DeliveryState == TournamentRewardDeliveryState.TournamentRewardDeliveryClaimable
                            ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.TagGreenText, 13f);

                    string itemsSummary = FormatRewardItems(r.Items, r.GoldAmount);
                    TournamentArtCatalog.Label("Items", rc, 14f, 46f, rc.sizeDelta.x - 28f, 40f,
                        UiText.Get(UiTextIds.UI_TOURNAMENT_0200) + itemsSummary, 15f, TournamentArtCatalog.Ink, wrap: true);
                    string honor = FormatHonorLine(r.TitleCode, r.BadgeCode);
                    if (!string.IsNullOrEmpty(honor))
                        TournamentArtCatalog.Label("Honor", rc, 14f, 90f, rc.sizeDelta.x - 28f, 24f, honor, 14f, TournamentArtCatalog.GoldTagText);
                    ry += 134f;
                }
                myContent.sizeDelta = new Vector2(leftW - 40f, Mathf.Max(286f, ry));
            }

            // 底部领奖 / 前往邮箱按钮
            if (overview.HasClaimableReward)
            {
                TournamentArtCatalog.Label("ClaimHint", myCard, 24f, 366f, 310f, 36f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0201), 15f, TournamentArtCatalog.Muted);
                TournamentArtCatalog.ArtButton("ClaimBtn", myCard, leftW - 216f, 358f, 192f, 48f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0206),
                    () => ClaimRewardClicked?.Invoke(0u), primary: true, interactable: !isBusy, fontSize: 19f);
            }
            else
            {
                TournamentArtCatalog.Label("MailHint", myCard, 24f, 366f, 350f, 36f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0202), 15f, TournamentArtCatalog.Muted);
                TournamentArtCatalog.FlatButton("OpenMailBtn", myCard, leftW - 154f, 362f, 130f, 40f, UiText.Get(UiTextIds.UI_TOURNAMENT_0203),
                    TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                    () => OpenMailClicked?.Invoke(), fontSize: 16f);
            }

            // 右上：全档位奖励总览（真源为 Overview.RewardTiers，零硬编码数值）
            var tierCard = TournamentArtCatalog.BorderedCard("TierTableCard", _pageRoot, rightX, 0f, rightW, 430f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.Label("TierHead", tierCard, 24f, 18f, rightW - 48f, 34f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0204), 22f, TournamentArtCatalog.JadeDeep, bold: true);

            TournamentArtCatalog.CreateScrollView("TierScroll", tierCard, 18f, 60f, rightW - 36f, 354f,
                horizontal: false, vertical: true, out var tierContent);
            float ty = 0f;
            if (overview.RewardTiers.Count > 0)
            {
                for (int i = 0; i < overview.RewardTiers.Count; i++)
                {
                    var t = overview.RewardTiers[i];
                    RenderRewardTierRow(tierContent, ty, rightW - 40f,
                        TournamentFormatting.RewardTierDisplayName(t.TierKind),
                        FormatRewardItems(t.Items, t.GoldAmount),
                        FormatHonorLine(t.TitleCode, t.BadgeCode));
                    ty += 52f;
                }
            }
            else
            {
                // 兜底直读客户端同步的 TournamentRewardTableManager（绝不手写样例数字）
                var rows = TournamentRewardTableManager.Instance.FindAll();
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var items = new List<TournamentRewardItem>();
                    for (int k = 0; k < row.ItemIds.Count && k < row.ItemCounts.Count; k++)
                        items.Add(new TournamentRewardItem { ItemId = row.ItemIds[k], Count = row.ItemCounts[k] });
                    RenderRewardTierRow(tierContent, ty, rightW - 40f,
                        TournamentFormatting.RewardTierDisplayName((TournamentRewardTierKind)row.TierKind),
                        FormatRewardItems(items, row.GoldAmount),
                        FormatHonorLine(row.TitleCode, row.BadgeCode));
                    ty += 52f;
                }
            }
            tierContent.sizeDelta = new Vector2(rightW - 40f, Mathf.Max(354f, ty));

            // 底部：免费助威专区（零消耗明示）
            var cheer = TournamentArtCatalog.BorderedCard("CheerStrip", _pageRoot, 0f, 448f, InnerW, 132f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            var stamp = TournamentArtCatalog.BorderedCard("CheerStamp", cheer, 24f, 32f, 66f, 66f,
                TournamentArtCatalog.JadeSoft, TournamentArtCatalog.GoldSoft, 2f);
            TournamentArtCatalog.Label("Glyph", stamp, 0f, 0f, 66f, 66f, UiText.Get(UiTextIds.UI_TOURNAMENT_0205), 32f, TournamentArtCatalog.Jade, TextAlignmentOptions.Center, bold: true);
            TournamentArtCatalog.Label("CHead", cheer, 108f, 24f, 760f, 34f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0206), 22f, TournamentArtCatalog.JadeDeep, bold: true);
            // 「去选队助威」只在服务端说还收助威、本人还没投时显示；投过或已截止都换成「查看榜单」，没投的说明行也不再邀请去助威。
            bool canCheer = TournamentUiModel.CanCheer(overview.Season, overview.HasCheered);
            string cheerDesc = overview.HasCheered
                ? UiText.Format(UiTextIds.UI_TOURNAMENT_0207,(!string.IsNullOrEmpty(overview.MyCheeredSquadName) ? overview.MyCheeredSquadName : "#" + overview.MyCheeredSquadId))
                : canCheer ? UiText.Get(UiTextIds.UI_TOURNAMENT_0208) : UiText.Get(UiTextIds.UI_TOURNAMENT_0317);
            TournamentArtCatalog.Label("CDesc", cheer, 108f, 64f, InnerW - 360f, 48f, cheerDesc, 16f, TournamentArtCatalog.Muted, wrap: true);
            TournamentArtCatalog.ArtButton("GoCheerBtn", cheer, InnerW - 210f, 40f, 184f, 48f,
                canCheer ? UiText.Get(UiTextIds.UI_TOURNAMENT_0210) : UiText.Get(UiTextIds.UI_TOURNAMENT_0209),
                () =>
                {
                    _model.BoardMode = TournamentBoardMode.Ranking;
                    _model.SelectedStandingsSeasonId = 0u;
                    _model.StandingsPage = 1u;
                    SwitchTab(TournamentTab.Standings); // 切页时会重拉这一页
                }, primary: canCheer, fontSize: 19f);
        }

        private static void RenderRewardTierRow(RectTransform parent, float y, float w, string tierName, string items, string honor)
        {
            TournamentArtCatalog.Label("TierName", parent, 6f, y + 8f, 128f, 34f, tierName, 17f, TournamentArtCatalog.GoldTagText, bold: true);
            TournamentArtCatalog.Label("TierItems", parent, 140f, y + 8f, w - 340f, 34f, items, 15f, TournamentArtCatalog.JadeDeep);
            TournamentArtCatalog.Label("TierHonor", parent, w - 194f, y + 8f, 188f, 34f,
                string.IsNullOrEmpty(honor) ? UiText.Get(UiTextIds.UI_TOURNAMENT_0211) : honor, 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);
            TournamentArtCatalog.Box("Sep", parent, 0f, y + 50f, w, 1f, TournamentArtCatalog.Line);
        }

        // ==================== 分页 5：冠军殿堂（V2 玉石基座 + 牌匾） ====================

        private void RenderHallTab(TournamentOverviewSnapshot overview)
        {
            var latest = overview.FindLatestChampionSeason();
            if (latest == null)
            {
                RenderEmptyState(UiText.Get(UiTextIds.UI_TOURNAMENT_0212),
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0213));
                return;
            }

            float leftW = 780f;
            float rightX = leftW + 22f;
            float rightW = InnerW - rightX;

            var spot = TournamentArtCatalog.BorderedCard("LatestChampion", _pageRoot, 0f, 0f, leftW, 574f,
                TournamentArtCatalog.Paper, TournamentArtCatalog.Gold, 2f);
            string sTitle = !string.IsNullOrEmpty(latest.SeasonName) ? latest.SeasonName : UiText.Format(UiTextIds.UI_TOURNAMENT_0058,latest.SeasonId);
            string champName = !string.IsNullOrEmpty(latest.ChampionSquadName) ? latest.ChampionSquadName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,latest.ChampionSquadId);
            TournamentArtCatalog.Label("Kicker", spot, 28f, 18f, 520f, 26f, sTitle, 16f, TournamentArtCatalog.GoldTagText, bold: true);

            // V2 模块 B + V3 战旗：牌匾（420×96 等比）+ 冠军战旗纹章 + 独立楷体字
            TournamentArtCatalog.EmblemBadge("ChampEmblem", spot, 106f, 64f, 60f, latest.ChampionEmblemId);
            var plaque = TournamentArtCatalog.SpriteBox("ChampPlaque", spot, (leftW - 420f) * 0.5f, 46f, 420f, 96f,
                "v2-b-champion-plaque", preserveAspect: true);
            TournamentArtCatalog.Label("PlaqueChampName", plaque.transform, 36f, 16f, 348f, 64f,
                champName, 30f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);

            // V2 模块 B：玉石基座（480×320 等比居中）+ 真实冠军成员头像（无数据时中性太极占位，严禁借演示图冒充）
            TournamentArtCatalog.SpriteBox("ChampPedestal", spot, (leftW - 420f) * 0.5f, 178f, 420f, 280f,
                "v2-b-champion-pedestal", preserveAspect: true);

            if (latest.ChampionMembers.Count > 0)
            {
                int mCount = Math.Min(4, latest.ChampionMembers.Count);
                float avSize = 86f;
                float avGap = 24f;
                float rowW = mCount * avSize + (mCount - 1) * avGap;
                float startAvX = (leftW - rowW) * 0.5f;
                for (int i = 0; i < mCount; i++)
                {
                    var cm = latest.ChampionMembers[i];
                    float ax = startAvX + i * (avSize + avGap);
                    var portrait = TournamentArtCatalog.ResolveMemberPortrait(cm, _resolveCharacterId);
                    TournamentArtCatalog.AvatarMedallion($"ChampAv_{i}", spot, ax, 152f, avSize, portrait);
                    TournamentArtCatalog.Label($"ChampMemName_{i}", spot, ax - 14f, 244f, avSize + 28f, 24f,
                        DisplayMemberName(cm), 14f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                }
            }
            else
            {
                TournamentArtCatalog.Label("MembersFallback", spot, 60f, 180f, leftW - 120f, 70f,
                    !string.IsNullOrEmpty(latest.ChampionMemberSummary) ? latest.ChampionMemberSummary : UiText.Get(UiTextIds.UI_TOURNAMENT_0214),
                    18f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, wrap: true);
            }

            // V3/V4 模块 F/G/J：总决赛问鼎之星（MVP）、季军荣耀与冠军铭牌数横条
            if (latest.FinalMvpPlayerId != 0UL || latest.ThirdPlaceSquadId != 0UL || latest.ChampionHonorBits != 0u)
            {
                var honorBar = TournamentArtCatalog.BorderedCard("V3HonorStrip", spot, 28f, 424f, leftW - 56f, 36f,
                    TournamentArtCatalog.Ivory, TournamentArtCatalog.GoldSoft, 1.2f);
                var parts = new List<string>();
                if (latest.FinalMvpPlayerId != 0UL)
                {
                    string mvpName = !string.IsNullOrEmpty(latest.FinalMvpPlayerName)
                        ? latest.FinalMvpPlayerName : UiText.Format(UiTextIds.UI_TOURNAMENT_0215,latest.FinalMvpPlayerId);
                    parts.Add(UiText.Format(UiTextIds.UI_TOURNAMENT_0216,mvpName,latest.FinalMvpScore));
                }
                if (latest.ThirdPlaceSquadId != 0UL)
                {
                    string thirdName = !string.IsNullOrEmpty(latest.ThirdPlaceSquadName)
                        ? latest.ThirdPlaceSquadName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,latest.ThirdPlaceSquadId);
                    string emb = TournamentFormatting.GetEmblemInfo(latest.ThirdPlaceEmblemId).Name;
                    parts.Add(UiText.Format(UiTextIds.UI_TOURNAMENT_0217,emb,thirdName));
                }
                if (latest.ChampionHonorBits != 0u)
                {
                    parts.Add(UiText.Format(UiTextIds.UI_TOURNAMENT_0218,TournamentFormatting.CountUnlockedHonors(latest.ChampionHonorBits)));
                }
                TournamentArtCatalog.Label("V3HonorText", honorBar, 14f, 0f, leftW - 84f, 36f,
                    string.Join("   |   ", parts), 14f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
            }

            // 底部：赛季封榜日期与纯荣誉铭记
            string dateText = latest.EndMs > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0219,FormatUtc8Date(latest.EndMs)) : UiText.Format(UiTextIds.UI_TOURNAMENT_0220,latest.SeasonId);
            TournamentArtCatalog.Label("ChampionDateSummary", spot, 28f, 476f, leftW - 56f, 28f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0221,dateText),
                16f, TournamentArtCatalog.GoldTagText, bold: true);
            TournamentArtCatalog.Label("ChampionHonorSub", spot, 28f, 508f, leftW - 56f, 26f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0222),
                14f, TournamentArtCatalog.Muted);

            // 右侧历届列表
            var histBox = TournamentArtCatalog.BorderedCard("HistoryListBox", _pageRoot, rightX, 0f, rightW, 574f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.Label("HHead", histBox, 24f, 20f, rightW - 48f, 34f, UiText.Get(UiTextIds.UI_TOURNAMENT_0223), 22f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.CreateScrollView("HallScroll", histBox, 18f, 66f, rightW - 36f, 490f,
                horizontal: false, vertical: true, out var content);

            float hy = 0f;
            for (int i = 0; i < overview.HallOfFame.Count; i++)
            {
                var s = overview.HallOfFame[i];
                var item = TournamentArtCatalog.BorderedCard($"Hof_{i}", content, 0f, hy, rightW - 40f, 114f,
                    TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
                TournamentArtCatalog.EmblemBadge("HofEmblem", item, 14f, 14f, 36f, s.ChampionEmblemId);
                TournamentArtCatalog.Label("Title", item, 58f, 12f, item.sizeDelta.x - 200f, 32f,
                    UiText.Format(UiTextIds.UI_TOURNAMENT_0224,s.SeasonId,s.ChampionSquadName), 20f, TournamentArtCatalog.JadeDeep, bold: true);
                string subLine = !string.IsNullOrEmpty(s.ChampionMemberSummary) ? s.ChampionMemberSummary : UiText.Get(UiTextIds.GAME_TOURNAMENT_0098);
                if (s.FinalMvpPlayerId != 0UL && !string.IsNullOrEmpty(s.FinalMvpPlayerName))
                    subLine += "  ·  " + UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, "MVP", s.FinalMvpPlayerName);
                if (s.ThirdPlaceSquadId != 0UL && !string.IsNullOrEmpty(s.ThirdPlaceSquadName))
                    subLine += UiText.Format(UiTextIds.UI_TOURNAMENT_0225,s.ThirdPlaceSquadName);
                if (s.ChampionHonorBits != 0u)
                    subLine += UiText.Format(UiTextIds.UI_TOURNAMENT_0226,TournamentFormatting.CountUnlockedHonors(s.ChampionHonorBits));
                TournamentArtCatalog.Label("Members", item, 18f, 54f, item.sizeDelta.x - 36f, 48f,
                    subLine, 14f, TournamentArtCatalog.Muted, wrap: true);
                uint sid = s.SeasonId;
                TournamentArtCatalog.FlatButton("ViewPast", item, item.sizeDelta.x - 130f, 12f, 114f, 32f, UiText.Get(UiTextIds.UI_TOURNAMENT_0227),
                    TournamentArtCatalog.CardAltBg, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        _model.SelectedStandingsSeasonId = sid;
                        _model.StandingsPage = 1u;
                        _model.ActiveTab = TournamentTab.Standings;
                        RequestStandingsRequested?.Invoke(sid, 1u);
                    }, fontSize: 14f);
                hy += 124f;
            }
            content.sizeDelta = new Vector2(rightW - 40f, Mathf.Max(490f, hy));
        }

        // ==================== 4 个轻量弹窗 ====================

        private void SyncModalVisual(TournamentOverviewSnapshot overview, bool isBusy)
        {
            if (_model.ActiveModal == TournamentModalKind.None)
            {
                ForceCloseModalVisual();
                return;
            }

            int lineupSig = ComputeLineupSig();
            int inviteSig = ComputeInviteSig();
            ulong mvpMatchIdNow = _model.InspectedMvpMatch?.MatchId ?? 0UL;
            int banSigNow = ComputeBanSig(ResolveBanTargetMatch(overview));
            int loadoutSigNow = EquipLoadoutModel.ComputePreBattleBarSignature(_lastLoadoutBar);
            bool modalShowsLoadout = _model.ActiveModal == TournamentModalKind.IntermissionSwap
                || _model.ActiveModal == TournamentModalKind.BanLeyline
                || _model.ActiveModal == TournamentModalKind.WarmupSpar
                || (_model.ActiveModal == TournamentModalKind.ConfirmLineup && _model.LineupModalIsForMatchStart);
            bool needRebuild = _renderedModal != _model.ActiveModal
                || !string.Equals(_renderedModalError, _model.ModalInlineError, StringComparison.Ordinal)
                || (_model.ActiveModal == TournamentModalKind.CreateSquad && _renderedCreateEmblem != _model.SelectedCreateEmblemId)
                || (_model.ActiveModal == TournamentModalKind.SelectEmblem && _renderedSelectEmblem != _model.SelectedEmblemDraft)
                || ((_model.ActiveModal == TournamentModalKind.ConfirmLineup
                    || _model.ActiveModal == TournamentModalKind.IntermissionSwap
                    || _model.ActiveModal == TournamentModalKind.WarmupSpar) && lineupSig != _renderedLineupSig)
                || (_model.ActiveModal == TournamentModalKind.WarmupSpar && _renderedWarmupLeyline != _model.WarmupLeylineDraft)
                || (_model.ActiveModal == TournamentModalKind.PredictionBoard && !ReferenceEquals(_renderedPredBoard, _lastPredictionBoard))
                || (_model.ActiveModal == TournamentModalKind.HighlightsHall && !ReferenceEquals(_renderedHighlights, _lastHighlights))
                || (_model.ActiveModal == TournamentModalKind.BanLeyline && _renderedBanSig != banSigNow)
                || (_model.ActiveModal == TournamentModalKind.MvpHighlight && _renderedMvpMatchId != mvpMatchIdNow)
                || (_model.ActiveModal == TournamentModalKind.IntermissionSwap && _renderedInspectLeyline != _model.SelectedLeylineInspect)
                || (modalShowsLoadout && _renderedLoadoutSig != loadoutSigNow);

            if (!needRebuild && _modalBackdrop.gameObject.activeSelf)
            {
                if (_model.ActiveModal == TournamentModalKind.InviteMember && inviteSig != _renderedInviteSig)
                {
                    _renderedInviteSig = inviteSig;
                    RenderInviteCandidatesSection(isBusy);
                }
                return;
            }

            _renderedModal = _model.ActiveModal;
            _renderedModalError = _model.ModalInlineError ?? string.Empty;
            _renderedLineupSig = lineupSig;
            _renderedInviteSig = inviteSig;
            _renderedInspectLeyline = _model.SelectedLeylineInspect;
            _renderedCreateEmblem = _model.SelectedCreateEmblemId;
            _renderedSelectEmblem = _model.SelectedEmblemDraft;
            _renderedWarmupLeyline = _model.WarmupLeylineDraft;
            _renderedPredBoard = _lastPredictionBoard;
            _renderedHighlights = _lastHighlights;
            _renderedMvpMatchId = mvpMatchIdNow;
            _renderedBanSig = banSigNow;
            _renderedLoadoutSig = loadoutSigNow;
            _intermissionCountdownLabel = null;
            _createInput = null;
            _createCounter = null;
            _inviteInput = null;
            _warmupTargetInput = null;
            _inviteCandidatesHost = null;

            TournamentArtCatalog.ClearChildren(_modalContent);
            _modalBackdrop.gameObject.SetActive(true);

            switch (_model.ActiveModal)
            {
                case TournamentModalKind.CreateSquad:
                    BuildCreateSquadModal(isBusy);
                    break;
                case TournamentModalKind.InviteMember:
                    BuildInviteMemberModal(isBusy);
                    break;
                case TournamentModalKind.ConfirmLineup:
                    BuildConfirmLineupModal(overview, isBusy);
                    break;
                case TournamentModalKind.ConfirmLock:
                    BuildConfirmLockModal(overview, isBusy);
                    break;
                case TournamentModalKind.IntermissionSwap:
                    BuildIntermissionModal(overview, isBusy);
                    break;
                case TournamentModalKind.SelectEmblem:
                    BuildSelectEmblemModal(isBusy);
                    break;
                case TournamentModalKind.WarmupSpar:
                    BuildWarmupSparModal(overview, isBusy);
                    break;
                case TournamentModalKind.PredictionBoard:
                    BuildPredictionBoardModal(overview, isBusy);
                    break;
                case TournamentModalKind.MvpHighlight:
                    BuildMvpHighlightModal(overview);
                    break;
                case TournamentModalKind.BanLeyline:
                    BuildBanLeylineModal(overview, isBusy);
                    break;
                case TournamentModalKind.HighlightsHall:
                    BuildHighlightsModal(overview, isBusy);
                    break;
            }
        }

        private void ForceCloseModalVisual()
        {
            _renderedModal = TournamentModalKind.None;
            _renderedModalError = string.Empty;
            _renderedLineupSig = -1;
            _renderedInviteSig = -1;
            _renderedPredBoard = null;
            _renderedHighlights = null;
            _renderedMvpMatchId = 0UL;
            _renderedBanSig = -1;
            _renderedLoadoutSig = 0;
            _intermissionCountdownLabel = null;
            _createInput = null;
            _createCounter = null;
            _inviteInput = null;
            _warmupTargetInput = null;
            _inviteCandidatesHost = null;
            if (_modalContent != null) TournamentArtCatalog.ClearChildren(_modalContent);
            if (_modalBackdrop != null) _modalBackdrop.gameObject.SetActive(false);
        }

        private RectTransform BuildModalFrame(string title, float w, float h)
        {
            _modalContent.sizeDelta = new Vector2(w, h);
            TournamentArtCatalog.SpriteBox("ModalFrame", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);
            TournamentArtCatalog.Label("ModalTitle", _modalContent, 48f, 34f, w - 96f, 44f,
                title, 30f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 78f, 28f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });
            return _modalContent;
        }

        private void BuildCreateSquadModal(bool isBusy)
        {
            var host = BuildModalFrame(UiText.Get(UiTextIds.GAME_TOURNAMENT_0204), 620f, 444f);
            TournamentArtCatalog.Label("Lbl", host, 52f, 88f, 516f, 28f, UiText.Get(UiTextIds.UI_TOURNAMENT_0228), 17f, TournamentArtCatalog.SecondaryBtnText, bold: true);

            var fieldBorder = TournamentArtCatalog.BorderedCard("InputBorder", host, 52f, 120f, 516f, 46f,
                TournamentArtCatalog.Ivory,
                string.IsNullOrEmpty(_model.ModalInlineError) ? TournamentArtCatalog.Gold : TournamentArtCatalog.WarnRed, 2f);
            _createInput = QdaoUguiFactory.CreateInputField("SquadNameInput", fieldBorder, 4f, 4f, 508f, 38f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0229), TournamentUiModel.MaxSquadNameChars);
            _createInput.text = _model.CreateNameDraft;
            _createCounter = TournamentArtCatalog.Label("Counter", host, 456f, 170f, 112f, 22f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0230,TournamentUiModel.CountUnicodeCodePoints(_model.CreateNameDraft)), 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);
            _createInput.onValueChanged.AddListener(val =>
            {
                _model.CreateNameDraft = val ?? string.Empty;
                if (_createCounter != null)
                    _createCounter.text = UiText.Format(UiTextIds.UI_TOURNAMENT_0230,TournamentUiModel.CountUnicodeCodePoints(_model.CreateNameDraft));
            });

            string help = string.IsNullOrEmpty(_model.ModalInlineError)
                ? UiText.Get(UiTextIds.UI_TOURNAMENT_0231)
                : _model.ModalInlineError;
            TournamentArtCatalog.Label("Help", host, 52f, 170f, 400f, 38f, help, 14f,
                string.IsNullOrEmpty(_model.ModalInlineError) ? TournamentArtCatalog.Muted : TournamentArtCatalog.WarnRed, wrap: true);

            // V3 模块 G：建队同步择选官方预设道家战旗（1..8）
            TournamentArtCatalog.Label("EmbLbl", host, 52f, 214f, 516f, 24f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0232,TournamentFormatting.GetEmblemInfo(_model.SelectedCreateEmblemId).Name),
                15f, TournamentArtCatalog.JadeDeep, bold: true);
            float embStep = 64f;
            for (int i = 0; i < TournamentFormatting.AllEmblems.Length; i++)
            {
                var info = TournamentFormatting.AllEmblems[i];
                float ex = 54f + i * embStep;
                bool sel = _model.SelectedCreateEmblemId == info.Id;
                uint capId = info.Id;
                var slot = TournamentArtCatalog.FlatButton($"CreateEmb_{info.Id}", host, ex, 246f, 56f, 76f, string.Empty,
                    sel ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.Ivory,
                    sel ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                    TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        _model.SelectedCreateEmblemId = capId;
                        SyncModalVisual(_lastOverview, _lastBusy);
                    }, fontSize: 12f);
                var sRect = (RectTransform)slot.transform;
                TournamentArtCatalog.EmblemBadge("Icon", sRect, 8f, 6f, 40f, info.Id);
                TournamentArtCatalog.Label("Name", sRect, 2f, 50f, 52f, 22f, info.Name, 12f,
                    sel ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.Muted, TextAlignmentOptions.Center, bold: sel);
            }

            TournamentArtCatalog.ArtButton("CancelBtn", host, 154f, 356f, 140f, 48f, UiText.Get(UiTextIds.COMMON_CANCEL), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 19f);
            TournamentArtCatalog.ArtButton("ConfirmBtn", host, 322f, 356f, 152f, 48f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0204), () =>
            {
                string name = _createInput != null ? _createInput.text : _model.CreateNameDraft;
                _model.CreateNameDraft = name ?? string.Empty;
                if (!TournamentUiModel.ValidateSquadNameLength(_model.CreateNameDraft, out _))
                {
                    _model.ModalInlineError = UiText.Get(UiTextIds.UI_TOURNAMENT_0233);
                    SyncModalVisual(_lastOverview, _lastBusy);
                    return;
                }
                CreateSquadSubmitted?.Invoke(_model.CreateNameDraft.Trim(), _model.SelectedCreateEmblemId);
            }, primary: true, interactable: !isBusy, fontSize: 19f);
        }

        private void BuildInviteMemberModal(bool isBusy)
        {
            const float modalW = 660f;
            const float modalH = 584f;
            var host = BuildModalFrame(UiText.Get(UiTextIds.UI_TOURNAMENT_0137), modalW, modalH);

            TournamentArtCatalog.Label("Copy", host, 48f, 84f, modalW - 96f, 24f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0234), 15f, TournamentArtCatalog.Muted);

            // 顶部：精确角色 ID 输入行（保留全服跨区直邀能力）
            var fieldBorder = TournamentArtCatalog.BorderedCard("InputBorder", host, 48f, 114f, modalW - 232f, 44f,
                TournamentArtCatalog.Ivory,
                string.IsNullOrEmpty(_model.ModalInlineError) ? TournamentArtCatalog.Gold : TournamentArtCatalog.WarnRed, 2f);
            _inviteInput = QdaoUguiFactory.CreateInputField("InviteIdInput", fieldBorder, 4f, 4f, modalW - 240f, 36f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0235), 20);
            _inviteInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            _inviteInput.text = _model.InvitePlayerIdDraft;
            _inviteInput.onValueChanged.AddListener(v => _model.InvitePlayerIdDraft = v ?? string.Empty);

            TournamentArtCatalog.ArtButton("SendInviteBtn", host, modalW - 174f, 112f, 126f, 48f, UiText.Get(UiTextIds.UI_TOURNAMENT_0236), () =>
            {
                string raw = _inviteInput != null ? _inviteInput.text : _model.InvitePlayerIdDraft;
                _model.InvitePlayerIdDraft = raw ?? string.Empty;
                if (!TournamentUiModel.TryParsePlayerId(_model.InvitePlayerIdDraft, out ulong pid))
                {
                    _model.ModalInlineError = UiText.Get(UiTextIds.UI_TOURNAMENT_0237);
                    SyncModalVisual(_lastOverview, _lastBusy);
                    return;
                }
                InviteMemberSubmitted?.Invoke(pid);
            }, primary: true, interactable: !isBusy, fontSize: 18f);

            if (!string.IsNullOrEmpty(_model.ModalInlineError))
            {
                TournamentArtCatalog.Label("Err", host, 48f, 162f, modalW - 96f, 22f,
                    _model.ModalInlineError, 14f, TournamentArtCatalog.WarnRed);
            }

            // 中部：好友 / 同帮 / 附近快捷名单容器（异步刷新只更新此区域，不打断上方输入）
            _inviteCandidatesHost = QdaoUguiFactory.CreateRect("InviteQuickHost", host, 48f, 188f, modalW - 96f, 326f);
            RenderInviteCandidatesSection(isBusy);

            TournamentArtCatalog.ArtButton("CancelBtn", host, (modalW - 144f) * 0.5f, modalH - 64f, 144f, 44f, UiText.Get(UiTextIds.COMMON_CLOSE), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 18f);
        }

        private void RenderInviteCandidatesSection(bool isBusy)
        {
            if (_inviteCandidatesHost == null) return;
            TournamentArtCatalog.ClearChildren(_inviteCandidatesHost);
            float w = _inviteCandidatesHost.sizeDelta.x;

            // 来源切换栏 + 刷新
            (TournamentInviteQuickSource src, string label)[] tabs =
            {
                (TournamentInviteQuickSource.Friends, UiText.Get(UiTextIds.GAME_TEAM_0162)),
                (TournamentInviteQuickSource.Guild, UiText.Get(UiTextIds.UI_TOURNAMENT_0030)),
                (TournamentInviteQuickSource.Nearby, UiText.Get(UiTextIds.UI_TOURNAMENT_0033)),
            };
            float tx = 0f;
            for (int i = 0; i < tabs.Length; i++)
            {
                var (src, label) = tabs[i];
                bool active = _model.InviteSource == src;
                TournamentArtCatalog.FlatButton($"SrcTab_{i}", _inviteCandidatesHost, tx, 0f, 102f, 34f, label,
                    active ? TournamentArtCatalog.Jade : TournamentArtCatalog.Ivory,
                    active ? TournamentArtCatalog.GoldSoft : TournamentArtCatalog.Line,
                    active ? TournamentArtCatalog.PrimaryBtnText : TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        _model.InviteSource = src;
                        _renderedInviteSig = -1;
                        RenderInviteCandidatesSection(_lastBusy);
                        InviteSourceRequested?.Invoke(src);
                    }, fontSize: 15f);
                tx += 110f;
            }
            TournamentArtCatalog.FlatButton("SrcRefresh", _inviteCandidatesHost, w - 82f, 0f, 82f, 34f, UiText.Get(UiTextIds.UI_BATTLE_0456),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, TournamentArtCatalog.JadeDeep,
                () => InviteSourceRequested?.Invoke(_model.InviteSource), fontSize: 14f);

            string note = !string.IsNullOrEmpty(_lastInviteSourceStatus)
                ? _lastInviteSourceStatus
                : UiText.Get(UiTextIds.UI_TOURNAMENT_0238);
            TournamentArtCatalog.Label("SrcStatus", _inviteCandidatesHost, 0f, 38f, w, 22f, note, 13f, TournamentArtCatalog.Muted);

            var listCard = TournamentArtCatalog.BorderedCard("CandBox", _inviteCandidatesHost, 0f, 64f, w, 258f,
                TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1.5f);
            TournamentArtCatalog.CreateScrollView("CandScroll", listCard, 2f, 2f, w - 4f, 254f,
                horizontal: false, vertical: true, out var content);

            float y = 4f;
            if (_lastInviteCandidates == null || _lastInviteCandidates.Count == 0)
            {
                TournamentArtCatalog.Label("Empty", content, 16f, 90f, w - 36f, 44f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0239),
                    15f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                y = 200f;
            }
            else
            {
                for (int i = 0; i < _lastInviteCandidates.Count; i++)
                {
                    var c = _lastInviteCandidates[i];
                    var row = TournamentArtCatalog.Box($"Cand_{i}", content, 6f, y, w - 16f, 52f,
                        (i % 2 == 0) ? TournamentArtCatalog.Ivory : TournamentArtCatalog.CardAltBg).rectTransform;
                    TournamentArtCatalog.Box("Sep", row, 0f, 51f, w - 16f, 1f, TournamentArtCatalog.Line);

                    var portrait = TournamentArtCatalog.ResolveCharacterPortrait(c.CharacterId, _resolveCharacterId, c.PlayerId);
                    TournamentArtCatalog.AvatarMedallion("Av", row, 10f, 6f, 40f, portrait);
                    string disp = !string.IsNullOrEmpty(c.Name) ? c.Name : UiText.Format(UiTextIds.UI_TOURNAMENT_0215,c.PlayerId);
                    TournamentArtCatalog.Label("Name", row, 60f, 4f, 250f, 24f, disp, 16f, TournamentArtCatalog.JadeDeep, bold: true);
                    string stateText = c.OnlineStatusKnown ? (c.IsOnline ? UiText.Get(UiTextIds.UI_GUILD_0229) : UiText.Get(UiTextIds.UI_GUILD_0235)) : c.SourceTag;
                    Color stateColor = c.OnlineStatusKnown && c.IsOnline ? TournamentArtCatalog.Jade : TournamentArtCatalog.Muted;
                    TournamentArtCatalog.Label("Sub", row, 60f, 28f, 280f, 20f,
                        $"ID {c.PlayerId} · {c.SourceTag} · {stateText}", 13f, stateColor);

                    ulong pid = c.PlayerId;
                    TournamentArtCatalog.ArtButton("QuickInv", row, row.sizeDelta.x - 104f, 9f, 92f, 34f, UiText.Get(UiTextIds.UI_TEAM_0092),
                        () => InviteMemberSubmitted?.Invoke(pid),
                        primary: false, interactable: !isBusy, fontSize: 15f);
                    y += 54f;
                }
            }
            content.sizeDelta = new Vector2(w - 4f, Mathf.Max(254f, y + 4f));
        }

        private void BuildConfirmLineupModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            uint teamSize = overview?.Season?.BattleTeamSize > 0 ? overview.Season.BattleTeamSize : 3u;
            var members = overview?.MySquad?.Members;
            int count = members?.Count ?? 0;
            bool forStart = _model.LineupModalIsForMatchStart;
            float modalW = forStart ? 640f : 580f;
            float innerW = modalW - 96f;
            float modalH = Mathf.Clamp((forStart ? 364f : 290f) + count * 62f, forStart ? 494f : 420f, 692f);
            var host = BuildModalFrame(forStart ? UiText.Get(UiTextIds.UI_TOURNAMENT_0240) : UiText.Get(UiTextIds.UI_TOURNAMENT_0144), modalW, modalH);

            string desc = forStart
                ? UiText.Format(UiTextIds.UI_TOURNAMENT_0241,teamSize)
                : UiText.Format(UiTextIds.UI_TOURNAMENT_0242,teamSize);
            TournamentArtCatalog.Label("Desc", host, 48f, 86f, innerW, 48f, desc, 15f, TournamentArtCatalog.Muted, wrap: true);

            float y = 142f;
            if (members != null)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    var m = members[i];
                    bool selected = _model.IsMemberSelectedInDraft(m.PlayerId);
                    ulong pid = m.PlayerId;
                    var rowBtn = TournamentArtCatalog.FlatButton($"Pick_{i}", host, 48f, y, innerW, 52f, string.Empty,
                        selected ? TournamentArtCatalog.JadeCard : TournamentArtCatalog.Ivory,
                        selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.Line,
                        TournamentArtCatalog.Ink,
                        () =>
                        {
                            _model.ToggleLineupMember(pid, teamSize);
                            SyncModalVisual(_lastOverview, _lastBusy);
                        }, interactable: !isBusy, fontSize: 16f);

                    var rowRect = (RectTransform)rowBtn.transform;
                    TournamentArtCatalog.Tag("Chk", rowRect, 12f, 11f, 30f, 30f, selected ? "✓" : string.Empty,
                        selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardBg,
                        selected ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Line,
                        TournamentArtCatalog.PrimaryBtnText, 18f);
                    var portrait = TournamentArtCatalog.ResolvePlayerPortrait(_resolveCharacterId, m.PlayerId);
                    TournamentArtCatalog.AvatarMedallion("Av", rowRect, 52f, 6f, 40f, portrait);
                    TournamentArtCatalog.Label("Name", rowRect, 102f, 10f, innerW - 264f, 32f, DisplayMemberName(m), 17f, TournamentArtCatalog.JadeDeep, bold: true);
                    TournamentArtCatalog.Label("Role", rowRect, innerW - 158f, 10f, 146f, 32f,
                        TournamentFormatting.MemberRoleDisplayName(m.Role), 15f, TournamentArtCatalog.Muted, TextAlignmentOptions.MidlineRight);
                    y += 60f;
                }
            }

            if (forStart)
            {
                RenderTournamentLoadoutBar(host, "ConfirmLineupLoadoutBar", 48f, modalH - 188f, innerW, 62f);
            }

            string statusTxt = !string.IsNullOrEmpty(_model.ModalInlineError)
                ? _model.ModalInlineError
                : UiText.Format(UiTextIds.UI_TOURNAMENT_0243,_model.LineupDraft.Count,teamSize);
            TournamentArtCatalog.Label("CountLbl", host, 48f, modalH - 118f, innerW, 28f, statusTxt, 15f,
                !string.IsNullOrEmpty(_model.ModalInlineError) ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.JadeDeep, bold: true);

            float btnStartX = (modalW - 348f) * 0.5f;
            TournamentArtCatalog.ArtButton("CancelBtn", host, btnStartX, modalH - 76f, 140f, 48f, UiText.Get(UiTextIds.COMMON_CANCEL), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 19f);

            bool complete = _model.IsLineupDraftComplete(teamSize);
            TournamentArtCatalog.ArtButton("SubmitLineupBtn", host, btnStartX + 160f, modalH - 76f, 188f, 48f,
                forStart ? UiText.Get(UiTextIds.UI_TOURNAMENT_0244) : UiText.Get(UiTextIds.UI_TOURNAMENT_0245),
                () =>
                {
                    if (!_model.IsLineupDraftComplete(teamSize))
                    {
                        _model.ModalInlineError = UiText.Format(UiTextIds.UI_TOURNAMENT_0246,teamSize);
                        SyncModalVisual(_lastOverview, _lastBusy);
                        return;
                    }
                    var copy = new List<ulong>(_model.LineupDraft);
                    if (forStart)
                        StartMatchSubmitted?.Invoke(_model.PendingMatchId, copy);
                    else
                        UpdateLineupSubmitted?.Invoke(copy);
                }, primary: true, interactable: !isBusy && complete, fontSize: 18f);
        }

        private void BuildConfirmLockModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            var host = BuildModalFrame(UiText.Get(UiTextIds.GAME_TOURNAMENT_0216), 560f, 300f);
            uint teamSize = overview?.Season?.BattleTeamSize > 0 ? overview.Season.BattleTeamSize : 3u;
            uint memCount = overview?.MySquad?.MemberCount ?? 0u;
            TournamentArtCatalog.Label("Warn", host, 52f, 96f, 456f, 88f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0247,memCount,teamSize),
                17f, TournamentArtCatalog.Ink, TextAlignmentOptions.Center, wrap: true);

            TournamentArtCatalog.ArtButton("BackBtn", host, 118f, 206f, 150f, 48f, UiText.Get(UiTextIds.UI_TOURNAMENT_0248), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 19f);
            TournamentArtCatalog.ArtButton("LockBtn", host, 288f, 206f, 168f, 48f, UiText.Get(UiTextIds.GAME_TOURNAMENT_0216),
                () => RegisterSquadConfirmed?.Invoke(), primary: true, interactable: !isBusy, fontSize: 19f);
        }

        /// <summary>V2 模块 A：BO3 局间换阵与五行灵脉弹层（760×540 原图面板 + a-intermission-title 原生毛笔字稿，严禁叠字）。</summary>
        private void BuildIntermissionModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            const float w = 760f;
            const float h = 540f;
            _modalContent.sizeDelta = new Vector2(w, h);
            TournamentArtCatalog.SpriteBox("IntermissionBg", _modalContent, 0f, 0f, w, h,
                "v2-a-intermission-panel", sliced: false, preserveAspect: false, raycast: true);

            // 原生毛笔标题图（340×40，严禁重复叠字）
            var titleImg = TournamentArtCatalog.SpriteBox("IntermissionTitleArt", _modalContent, (w - 340f) * 0.5f, 24f, 340f, 40f,
                "v2-title-intermission", preserveAspect: true);
            if (titleImg.sprite == null)
                TournamentArtCatalog.Label("FallbackTitle", _modalContent, 60f, 24f, w - 120f, 40f, UiText.Get(UiTextIds.UI_TOURNAMENT_0249), 28f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 68f, 20f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            var match = overview?.MyActiveMatch;
            var squad = overview?.MySquad;
            uint teamSize = overview?.Season?.BattleTeamSize > 0 ? overview.Season.BattleTeamSize : 3u;
            bool isCaptain = overview != null && overview.IsCaptain(_lastPlayerId);
            bool myReady = match != null && squad != null
                && ((match.SquadAId == squad.SquadId && match.ReadyA) || (match.SquadBId == squad.SquadId && match.ReadyB));

            // 局分与校准倒计时行
            string boScore = match != null ? TournamentFormatting.FormatBo3Score(match) : "BO3";
            uint gameIdx = match != null && match.CurrentGameIndex > 0 ? match.CurrentGameIndex : 2u;
            string aName = !string.IsNullOrEmpty(match?.SquadAName) ? match.SquadAName : UiText.Get(UiTextIds.UI_TOURNAMENT_0017);
            string bName = !string.IsNullOrEmpty(match?.SquadBName) ? match.SquadBName : UiText.Get(UiTextIds.UI_TOURNAMENT_0018);
            TournamentArtCatalog.Label("SeriesInfo", _modalContent, 48f, 74f, 370f, 30f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0250,aName,bName,boScore,gameIdx), 16f, TournamentArtCatalog.JadeDeep, bold: true);

            ulong remMs = match != null
                ? _model.ComputeIntermissionRemainingMs(overview, match, Time.realtimeSinceStartup)
                : 0UL;
            _intermissionCountdownLabel = TournamentArtCatalog.Label("IntermissionCd", _modalContent, w - 340f, 74f, 292f, 30f,
                remMs > 0UL ? UiText.Format(UiTextIds.UI_TOURNAMENT_0045,TournamentFormatting.FormatCountdown(remMs)) : UiText.Get(UiTextIds.UI_TOURNAMENT_0046),
                16f, TournamentArtCatalog.WarnRed, TextAlignmentOptions.MidlineRight, bold: true);

            // 五行灵脉圆章排（128×128 等比缩至 56×56；点击任意圆章切文字说明，不依赖 Hover）
            var activeLeyline = match != null ? match.CurrentLeylineElement : TournamentLeylineElement.TournamentLeylineUnspecified;
            var inspectLeyline = _model.SelectedLeylineInspect != TournamentLeylineElement.TournamentLeylineUnspecified
                ? _model.SelectedLeylineInspect
                : (activeLeyline != TournamentLeylineElement.TournamentLeylineUnspecified
                    ? activeLeyline
                    : TournamentLeylineElement.TournamentLeylineMetal);

            float medalStartX = 76f;
            float medalStep = 128f;
            for (int i = 0; i < TournamentFormatting.AllLeylines.Length; i++)
            {
                var info = TournamentFormatting.AllLeylines[i];
                float mx = medalStartX + i * medalStep;
                bool isCurrent = info.Element == activeLeyline;
                bool isInspected = info.Element == inspectLeyline;

                if (isCurrent || isInspected)
                {
                    TournamentArtCatalog.Box($"MedalRing_{i}", _modalContent, mx - 3f, 111f, 62f, 62f,
                        isCurrent ? TournamentArtCatalog.Gold : TournamentArtCatalog.JadeSoft, false);
                }
                var elem = info.Element;
                var mBtn = QdaoUguiFactory.CreateArtButton($"Leyline_{i}", _modalContent, mx, 114f, 56f, 56f,
                    TournamentArtCatalog.Load(info.SpriteKey), out var mImg);
                mImg.preserveAspect = true;
                mBtn.onClick.AddListener(() =>
                {
                    _model.SelectedLeylineInspect = elem;
                    SyncModalVisual(_lastOverview, _lastBusy);
                });
                TournamentArtCatalog.Label($"LeyLbl_{i}", _modalContent, mx - 18f, 172f, 92f, 22f,
                    isCurrent ? $"★{info.ShortName}" : info.ShortName, 13f,
                    isCurrent ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.Muted,
                    TextAlignmentOptions.Center, bold: isCurrent);
            }

            var inspectInfo = TournamentFormatting.GetLeylineInfo(inspectLeyline);
            string leyTag = inspectInfo.Element == activeLeyline ? UiText.Get(UiTextIds.UI_TOURNAMENT_0251) : UiText.Get(UiTextIds.UI_TOURNAMENT_0252);
            var leyCard = TournamentArtCatalog.BorderedCard("LeylineDescCard", _modalContent, 56f, 198f, w - 112f, 44f,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Gold, 1.2f);
            TournamentArtCatalog.Label("LeyDesc", leyCard, 14f, 4f, w - 140f, 36f,
                UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, leyTag + inspectInfo.FullName, inspectInfo.EffectSummary),
                15f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);

            // 首发 / 替补换阵区（微调行高至 48px，为下方 BO3 局间个人 1..5 换流派快捷条腾出空间，保持 760×540 原图零拉伸）
            float y = 246f;
            var members = squad?.Members;
            if (members != null)
            {
                int show = Math.Min(4, members.Count);
                float rowW = (w - 124f) * 0.5f;
                for (int i = 0; i < show; i++)
                {
                    var m = members[i];
                    int col = i % 2;
                    int row = i / 2;
                    float rx = 56f + col * (rowW + 12f);
                    float ry = y + row * 54f;
                    bool selected = _model.IsMemberSelectedInDraft(m.PlayerId);
                    ulong pid = m.PlayerId;
                    var rowBtn = TournamentArtCatalog.FlatButton($"InterPick_{i}", _modalContent, rx, ry, rowW, 48f, string.Empty,
                        selected ? TournamentArtCatalog.JadeCard : TournamentArtCatalog.Ivory,
                        selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.Line,
                        TournamentArtCatalog.Ink,
                        () =>
                        {
                            if (!isCaptain || myReady || isBusy) return;
                            _model.ToggleLineupMember(pid, teamSize);
                            SyncModalVisual(_lastOverview, _lastBusy);
                        }, interactable: isCaptain && !myReady && !isBusy, fontSize: 15f);

                    var rRect = (RectTransform)rowBtn.transform;
                    TournamentArtCatalog.Tag("Chk", rRect, 10f, 11f, 26f, 26f, selected ? "✓" : string.Empty,
                        selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardBg,
                        selected ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Line,
                        TournamentArtCatalog.PrimaryBtnText, 15f);
                    var portrait = TournamentArtCatalog.ResolveMemberPortrait(m, _resolveCharacterId);
                    TournamentArtCatalog.AvatarMedallion("Av", rRect, 44f, 6f, 36f, portrait);
                    TournamentArtCatalog.Label("Name", rRect, 88f, 4f, rowW - 96f, 22f, DisplayMemberName(m), 15f, TournamentArtCatalog.JadeDeep, bold: true);
                    TournamentArtCatalog.Label("Role", rRect, 88f, 26f, rowW - 96f, 18f,
                        selected ? UiText.Get(UiTextIds.UI_TOURNAMENT_0253) : UiText.Get(UiTextIds.UI_TOURNAMENT_0254), 12f, selected ? TournamentArtCatalog.Jade : TournamentArtCatalog.Muted);
                }
            }

            // BO3 局间倒计时个人一键换流派（看到对手战队与本局五行灵脉后，队长与全体队员均可直接切装）
            RenderTournamentLoadoutBar(_modalContent, "IntermissionLoadoutBar", 56f, 356f, w - 112f, 56f);

            string errOrNote = !string.IsNullOrEmpty(_model.ModalInlineError)
                ? _model.ModalInlineError
                : (myReady
                    ? UiText.Get(UiTextIds.UI_TOURNAMENT_0255)
                    : (isCaptain
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0256,_model.LineupDraft.Count,teamSize)
                        : UiText.Get(UiTextIds.UI_TOURNAMENT_0257)));
            TournamentArtCatalog.Label("InterNote", _modalContent, 56f, 418f, w - 112f, 36f, errOrNote, 14f,
                !string.IsNullOrEmpty(_model.ModalInlineError) ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.Muted,
                TextAlignmentOptions.Center, wrap: true);

            TournamentArtCatalog.ArtButton("InterCloseBtn", _modalContent, 182f, h - 78f, 160f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0258), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 18f);

            bool canSubmit = isCaptain && !myReady && !isBusy && _model.IsLineupDraftComplete(teamSize) && match != null;
            TournamentArtCatalog.V2PrimaryButton("InterSubmitBtn", _modalContent, 366f, h - 78f, 212f, 44f,
                myReady ? UiText.Get(UiTextIds.UI_TOURNAMENT_0259) : UiText.Get(UiTextIds.UI_TOURNAMENT_0244),
                () =>
                {
                    if (!canSubmit) return;
                    var copy = new List<ulong>(_model.LineupDraft);
                    StartMatchSubmitted?.Invoke(match.MatchId, copy);
                }, interactable: canSubmit, fontSize: 18f);
        }

        /// <summary>V3 模块 G：择选道家战队战旗轻弹窗（4×2 官方预设纹章，v3-title-emblem 无字底板 + 动态叠字「择选战旗」）。</summary>
        private void BuildSelectEmblemModal(bool isBusy)
        {
            const float w = 640f;
            const float h = 440f;
            _modalContent.sizeDelta = new Vector2(w, h);
            TournamentArtCatalog.SpriteBox("EmblemFrame", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);

            TournamentArtCatalog.ModalTitleBanner("EmblemTitleArt", _modalContent, (w - 300f) * 0.5f, 24f, 300f, 44f,
                "v3-title-emblem", UiText.Get(UiTextIds.UI_TOURNAMENT_0260));

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 68f, 22f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            TournamentArtCatalog.Label("EmbSub", _modalContent, 52f, 76f, w - 104f, 26f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0261),
                14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center);

            float cardW = 122f;
            float cardH = 112f;
            float gapX = 16f;
            float gapY = 14f;
            float startX = (w - (4f * cardW + 3f * gapX)) * 0.5f;
            float startY = 114f;
            for (int i = 0; i < TournamentFormatting.AllEmblems.Length; i++)
            {
                var info = TournamentFormatting.AllEmblems[i];
                int col = i % 4;
                int row = i / 4;
                float ex = startX + col * (cardW + gapX);
                float ey = startY + row * (cardH + gapY);
                bool sel = _model.SelectedEmblemDraft == info.Id;
                uint capId = info.Id;
                var btn = TournamentArtCatalog.FlatButton($"PickEmb_{info.Id}", _modalContent, ex, ey, cardW, cardH, string.Empty,
                    sel ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.Ivory,
                    sel ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                    TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        _model.SelectedEmblemDraft = capId;
                        SyncModalVisual(_lastOverview, _lastBusy);
                    }, interactable: !isBusy, fontSize: 14f);
                var rect = (RectTransform)btn.transform;
                TournamentArtCatalog.EmblemBadge("Icon", rect, (cardW - 64f) * 0.5f, 10f, 64f, info.Id);
                TournamentArtCatalog.Label("Name", rect, 6f, 78f, cardW - 12f, 24f,
                    sel ? $"★ {info.Name}" : info.Name, 15f,
                    sel ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: sel);
            }

            if (!string.IsNullOrEmpty(_model.ModalInlineError))
            {
                TournamentArtCatalog.Label("Err", _modalContent, 52f, h - 104f, w - 104f, 24f,
                    _model.ModalInlineError, 14f, TournamentArtCatalog.WarnRed, TextAlignmentOptions.Center);
            }

            TournamentArtCatalog.ArtButton("CancelBtn", _modalContent, 154f, h - 74f, 148f, 44f, UiText.Get(UiTextIds.COMMON_CANCEL), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 18f);
            TournamentArtCatalog.ArtButton("ConfirmEmbBtn", _modalContent, 326f, h - 74f, 168f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0262), () =>
            {
                UpdateEmblemSubmitted?.Invoke(_model.SelectedEmblemDraft);
            }, primary: true, interactable: !isBusy, fontSize: 18f);
        }

        /// <summary>V3 模块 D：赛前零积分热身约战轻弹窗（随机池 / 定向战队 ID + 演练灵脉 + 首发勾选）。</summary>
        private void BuildWarmupSparModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            const float w = 720f;
            const float h = 628f;
            _modalContent.sizeDelta = new Vector2(w, h);
            TournamentArtCatalog.SpriteBox("WarmupFrame", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);

            TournamentArtCatalog.ModalTitleBanner("WarmupTitleArt", _modalContent, (w - 300f) * 0.5f, 22f, 300f, 44f,
                "v3-title-warmup", UiText.Get(UiTextIds.UI_TOURNAMENT_0145));

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 68f, 20f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            // 零积分演练状态标（重绘 v3-d-warmup-badge 为 96×96 圆形双剑徽章：左侧 1:1 渲染，右侧紧跟青玉状态胶囊）
            var badgeSprite = TournamentArtCatalog.Load("v3-d-warmup-badge");
            if (badgeSprite != null)
            {
                var bImg = QdaoUguiFactory.CreateImage("WarmBadge", _modalContent, 52f, 72f, 36f, 36f, badgeSprite, false);
                bImg.preserveAspect = true;
                TournamentArtCatalog.Tag("WarmBadgeTag", _modalContent, 92f, 75f, 100f, 30f, UiText.Get(UiTextIds.UI_TOURNAMENT_0009),
                    TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep, 13f);
            }
            else
            {
                TournamentArtCatalog.Tag("WarmBadgeFallback", _modalContent, 52f, 74f, 130f, 30f, UiText.Get(UiTextIds.UI_TOURNAMENT_0009),
                    TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep, 13f);
            }
            TournamentArtCatalog.Label("WarmNote", _modalContent, 202f, 76f, w - 254f, 30f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0263), 14f, TournamentArtCatalog.Muted);

            // 目标战队 ID 输入（留空=全服随机热身池）
            TournamentArtCatalog.Label("TargetLbl", _modalContent, 52f, 114f, 220f, 26f, UiText.Get(UiTextIds.UI_TOURNAMENT_0264), 15f, TournamentArtCatalog.JadeDeep, bold: true);
            var targetBorder = TournamentArtCatalog.BorderedCard("WarmTargetBorder", _modalContent, 52f, 142f, w - 104f, 42f,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Gold, 1.5f);
            _warmupTargetInput = QdaoUguiFactory.CreateInputField("WarmTargetInput", targetBorder, 4f, 3f, w - 112f, 36f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0265), 20);
            _warmupTargetInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            _warmupTargetInput.text = _model.WarmupTargetSquadIdDraft;
            _warmupTargetInput.onValueChanged.AddListener(v => _model.WarmupTargetSquadIdDraft = v ?? string.Empty);

            // 演练五行灵脉自选（无脉 + 金木水火土，按钮高 44px 满足移动端触控下限）
            TournamentArtCatalog.Label("LeyLbl", _modalContent, 52f, 192f, 360f, 24f, UiText.Get(UiTextIds.UI_TOURNAMENT_0266), 15f, TournamentArtCatalog.JadeDeep, bold: true);
            var leyOptions = new (TournamentLeylineElement elem, string label)[]
            {
                (TournamentLeylineElement.TournamentLeylineUnspecified, UiText.Get(UiTextIds.GAME_TOURNAMENT_0128)),
                (TournamentLeylineElement.TournamentLeylineMetal, UiText.Get(UiTextIds.GAME_TOURNAMENT_0113)),
                (TournamentLeylineElement.TournamentLeylineWood, UiText.Get(UiTextIds.GAME_TOURNAMENT_0116)),
                (TournamentLeylineElement.TournamentLeylineWater, UiText.Get(UiTextIds.GAME_TOURNAMENT_0119)),
                (TournamentLeylineElement.TournamentLeylineFire, UiText.Get(UiTextIds.GAME_TOURNAMENT_0122)),
                (TournamentLeylineElement.TournamentLeylineEarth, UiText.Get(UiTextIds.GAME_TOURNAMENT_0125)),
            };
            float lw = 94f;
            for (int i = 0; i < leyOptions.Length; i++)
            {
                var opt = leyOptions[i];
                bool sel = _model.WarmupLeylineDraft == opt.elem;
                TournamentArtCatalog.FlatButton($"WarmLey_{i}", _modalContent, 52f + i * (lw + 10f), 218f, lw, 44f, opt.label,
                    sel ? TournamentArtCatalog.Jade : TournamentArtCatalog.Ivory,
                    sel ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line,
                    sel ? TournamentArtCatalog.PrimaryBtnText : TournamentArtCatalog.JadeDeep,
                    () =>
                    {
                        _model.WarmupLeylineDraft = opt.elem;
                        SyncModalVisual(_lastOverview, _lastBusy);
                    }, fontSize: 14f);
            }

            var selLeyInfo = TournamentFormatting.GetLeylineInfo(_model.WarmupLeylineDraft);
            TournamentArtCatalog.Label("LeyEffect", _modalContent, 52f, 266f, w - 104f, 22f,
                UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, selLeyInfo.FullName, selLeyInfo.EffectSummary), 13f, TournamentArtCatalog.GoldTagText);

            // 出战阵容勾选（2×2 紧凑排布）
            uint teamSize = overview?.Season?.BattleTeamSize > 0 ? overview.Season.BattleTeamSize : 3u;
            TournamentArtCatalog.Label("LineupLbl", _modalContent, 52f, 294f, w - 104f, 24f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0267,_model.LineupDraft.Count,teamSize), 15f, TournamentArtCatalog.JadeDeep, bold: true);
            var members = overview?.MySquad?.Members;
            if (members != null)
            {
                int show = Math.Min(4, members.Count);
                float rw = (w - 116f) * 0.5f;
                for (int i = 0; i < show; i++)
                {
                    var m = members[i];
                    float rx = 52f + (i % 2) * (rw + 12f);
                    float ry = 322f + (i / 2) * 60f;
                    bool sel = _model.IsMemberSelectedInDraft(m.PlayerId);
                    ulong pid = m.PlayerId;
                    var rBtn = TournamentArtCatalog.FlatButton($"WarmMem_{i}", _modalContent, rx, ry, rw, 52f, string.Empty,
                        sel ? TournamentArtCatalog.JadeCard : TournamentArtCatalog.Ivory,
                        sel ? TournamentArtCatalog.Jade : TournamentArtCatalog.Line,
                        TournamentArtCatalog.Ink,
                        () =>
                        {
                            _model.ToggleLineupMember(pid, teamSize);
                            SyncModalVisual(_lastOverview, _lastBusy);
                        }, interactable: !isBusy, fontSize: 14f);
                    var rRect = (RectTransform)rBtn.transform;
                    TournamentArtCatalog.Tag("Chk", rRect, 10f, 11f, 28f, 28f, sel ? "✓" : string.Empty,
                        sel ? TournamentArtCatalog.Jade : TournamentArtCatalog.CardBg,
                        sel ? TournamentArtCatalog.JadeDeep : TournamentArtCatalog.Line,
                        TournamentArtCatalog.PrimaryBtnText, 16f);
                    var portrait = TournamentArtCatalog.ResolveMemberPortrait(m, _resolveCharacterId);
                    TournamentArtCatalog.AvatarMedallion("Av", rRect, 46f, 6f, 40f, portrait);
                    TournamentArtCatalog.Label("Name", rRect, 94f, 8f, rw - 104f, 22f, DisplayMemberName(m), 15f, TournamentArtCatalog.JadeDeep, bold: true);
                    TournamentArtCatalog.Label("Role", rRect, 94f, 30f, rw - 104f, 18f, sel ? UiText.Get(UiTextIds.UI_TOURNAMENT_0268) : UiText.Get(UiTextIds.UI_TOURNAMENT_0269), 12f, TournamentArtCatalog.Muted);
                }
            }

            RenderTournamentLoadoutBar(_modalContent, "WarmupLoadoutBar", 52f, 446f, w - 104f, 62f);

            if (!string.IsNullOrEmpty(_model.ModalInlineError))
            {
                TournamentArtCatalog.Label("Err", _modalContent, 52f, h - 106f, w - 104f, 24f,
                    _model.ModalInlineError, 14f, TournamentArtCatalog.WarnRed, TextAlignmentOptions.Center);
            }

            TournamentArtCatalog.ArtButton("WarmCancelBtn", _modalContent, 174f, h - 74f, 152f, 48f, UiText.Get(UiTextIds.COMMON_CANCEL), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 18f);

            bool complete = _model.IsLineupDraftComplete(teamSize);
            TournamentArtCatalog.V3SkinnedButton("WarmSubmitBtn", _modalContent, 350f, h - 74f, 196f, 48f,
                "v3-d-warmup-btn", UiText.Get(UiTextIds.UI_TOURNAMENT_0270),
                () =>
                {
                    string rawTarget = (_warmupTargetInput != null ? _warmupTargetInput.text : _model.WarmupTargetSquadIdDraft ?? string.Empty).Trim();
                    ulong targetId = 0UL;
                    if (!string.IsNullOrEmpty(rawTarget))
                    {
                        if (!TournamentUiModel.TryParsePlayerId(rawTarget, out targetId))
                        {
                            _model.ModalInlineError = UiText.Get(UiTextIds.UI_TOURNAMENT_0271);
                            SyncModalVisual(_lastOverview, _lastBusy);
                            return;
                        }
                        if (overview?.MySquad != null && targetId == overview.MySquad.SquadId)
                        {
                            _model.ModalInlineError = UiText.Get(UiTextIds.UI_TOURNAMENT_0272);
                            SyncModalVisual(_lastOverview, _lastBusy);
                            return;
                        }
                    }
                    if (!_model.IsLineupDraftComplete(teamSize))
                    {
                        _model.ModalInlineError = UiText.Format(UiTextIds.UI_TOURNAMENT_0273,teamSize);
                        SyncModalVisual(_lastOverview, _lastBusy);
                        return;
                    }
                    StartWarmupSubmitted?.Invoke(targetId, _model.WarmupLeylineDraft, new List<ulong>(_model.LineupDraft));
                }, primaryFallback: true, interactable: !isBusy && complete, fontSize: 18f);
        }

        /// <summary>V3 模块 E：《神机问道榜》免费竞猜弹窗（780×560 predict-panel + e-predict-title 无字底板与动态叠字）。</summary>
        private void BuildPredictionBoardModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            const float w = 780f;
            const float h = 560f;
            _modalContent.sizeDelta = new Vector2(w, h);
            var panelSprite = TournamentArtCatalog.Load("v3-e-predict-panel");
            if (panelSprite != null)
            {
                TournamentArtCatalog.SpriteBox("PredictBg", _modalContent, 0f, 0f, w, h, "v3-e-predict-panel", sliced: true, raycast: true);
            }
            else
            {
                TournamentArtCatalog.SpriteBox("PredictBgFallback", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);
            }

            TournamentArtCatalog.ModalTitleBanner("PredictTitleArt", _modalContent, (w - 300f) * 0.5f, 20f, 300f, 44f,
                "v3-title-predict", UiText.Get(UiTextIds.UI_TOURNAMENT_0150));

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 68f, 18f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            var board = _lastPredictionBoard;
            string summaryLine = board == null
                ? UiText.Get(UiTextIds.UI_TOURNAMENT_0274)
                : UiText.Format(UiTextIds.UI_TOURNAMENT_0275,board.MyHitCount,board.MyTotalPoints,(board.MyRank > 0 ? UiText.Format(UiTextIds.UI_RANKED_0114,board.MyRank) : UiText.Get(UiTextIds.UI_RANKED_0115)),Math.Max(1u, board.MinHitsForReward));
            var sumBar = TournamentArtCatalog.BorderedCard("PredSumBar", _modalContent, 42f, 72f, w - 84f, 40f,
                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, 1.2f);
            TournamentArtCatalog.Label("SumTxt", sumBar, 12f, 0f, w - 108f, 40f, summaryLine, 14f,
                TournamentArtCatalog.GoldTagText, TextAlignmentOptions.Center, bold: true);

            float colY = 122f;
            float colH = 356f;
            float leftW = 340f;
            float rightX = 42f + leftW + 16f;
            float rightW = w - 42f - rightX;

            // 左列：我的免费预测明细
            var myBox = TournamentArtCatalog.BorderedCard("MyPredBox", _modalContent, 42f, colY, leftW, colH,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
            TournamentArtCatalog.Label("H", myBox, 12f, 8f, leftW - 24f, 26f, UiText.Get(UiTextIds.UI_TOURNAMENT_0276), 16f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.CreateScrollView("MyPredScroll", myBox, 6f, 38f, leftW - 12f, colH - 44f, false, true, out var myContent);
            float myY = 0f;
            if (board == null || board.MyPredictions.Count == 0)
            {
                TournamentArtCatalog.Label("Empty", myContent, 10f, 60f, leftW - 32f, 64f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0277),
                    14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                myY = 160f;
            }
            else
            {
                for (int i = 0; i < board.MyPredictions.Count; i++)
                {
                    var p = board.MyPredictions[i];
                    var row = TournamentArtCatalog.BorderedCard($"MP_{i}", myContent, 2f, myY, leftW - 20f, 64f,
                        TournamentArtCatalog.CardBg, TournamentArtCatalog.Line, 1f);
                    string roundName = p.IsThirdPlace ? UiText.Get(UiTextIds.GAME_TOURNAMENT_0175) : UiText.Format(UiTextIds.GAME_TOURNAMENT_0196,p.RoundIndex);
                    string pickName = p.PredictedSquadId == p.SquadAId ? p.SquadAName : p.SquadBName;
                    if (string.IsNullOrEmpty(pickName)) pickName = UiText.Format(UiTextIds.UI_TOURNAMENT_0006,p.PredictedSquadId);
                    TournamentArtCatalog.Label("Vs", row, 10f, 6f, leftW - 112f, 24f,
                        $"{roundName} · {p.SquadAName} vs {p.SquadBName}", 13f, TournamentArtCatalog.Ink, bold: true);
                    TournamentArtCatalog.Label("Pick", row, 10f, 34f, leftW - 112f, 22f,
                        UiText.Format(UiTextIds.UI_TOURNAMENT_0278,pickName) + (p.EarnedPoints > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0279,p.EarnedPoints) : string.Empty), 12f, TournamentArtCatalog.Jade);
                    string stateStr = TournamentFormatting.PredictionResultDisplayName(p.ResultState);
                    Color stCol = p.ResultState == 1u ? TournamentArtCatalog.WarnRed : (p.ResultState == 2u ? TournamentArtCatalog.Muted : TournamentArtCatalog.GoldTagText);
                    TournamentArtCatalog.Label("St", row, leftW - 96f, 18f, 68f, 26f, stateStr, 13f, stCol, TextAlignmentOptions.MidlineRight, bold: true);
                    myY += 70f;
                }
            }
            myContent.sizeDelta = new Vector2(leftW - 12f, Mathf.Max(colH - 44f, myY));

            // 右列：全服神机问道 Top 榜
            var topBox = TournamentArtCatalog.BorderedCard("TopPredBox", _modalContent, rightX, colY, rightW, colH,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
            TournamentArtCatalog.Label("H", topBox, 12f, 8f, rightW - 24f, 26f, UiText.Get(UiTextIds.UI_TOURNAMENT_0280), 14f, TournamentArtCatalog.JadeDeep, bold: true);
            TournamentArtCatalog.CreateScrollView("TopPredScroll", topBox, 6f, 38f, rightW - 12f, colH - 44f, false, true, out var topContent);
            float ty = 0f;
            if (board == null || board.TopPredictors.Count == 0)
            {
                TournamentArtCatalog.Label("EmptyTop", topContent, 10f, 60f, rightW - 32f, 54f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0281), 14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                ty = 160f;
            }
            else
            {
                for (int i = 0; i < board.TopPredictors.Count; i++)
                {
                    var r = board.TopPredictors[i];
                    var row = TournamentArtCatalog.Box($"TP_{i}", topContent, 2f, ty, rightW - 16f, 40f,
                        (i % 2 == 0) ? TournamentArtCatalog.CardBg : TournamentArtCatalog.Ivory).rectTransform;
                    string pName = !string.IsNullOrEmpty(r.PlayerName) ? r.PlayerName : UiText.Format(UiTextIds.UI_TOURNAMENT_0215,r.PlayerId);
                    TournamentArtCatalog.Label("Rk", row, 8f, 0f, 44f, 40f, $"#{r.Rank}", 15f, TournamentArtCatalog.Gold, bold: true);
                    TournamentArtCatalog.Label("Nm", row, 54f, 0f, rightW - 196f, 40f, pName, 14f, TournamentArtCatalog.JadeDeep, bold: i < 3);
                    TournamentArtCatalog.Label("Sc", row, rightW - 140f, 0f, 118f, 40f,
                        UiText.Format(UiTextIds.UI_TOURNAMENT_0282,r.TotalPoints,r.HitCount,r.TotalPredictions), 13f, TournamentArtCatalog.Jade, TextAlignmentOptions.MidlineRight, bold: true);
                    ty += 42f;
                }
            }
            topContent.sizeDelta = new Vector2(rightW - 12f, Mathf.Max(colH - 44f, ty));

            TournamentArtCatalog.FlatButton("RefreshPredBtn", _modalContent, 224f, h - 68f, 152f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0283),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Gold, TournamentArtCatalog.JadeDeep,
                () => RequestPredictionBoardRequested?.Invoke(_model.SelectedStandingsSeasonId), interactable: !isBusy, fontSize: 16f);
            TournamentArtCatalog.ArtButton("ClosePredBtn", _modalContent, 404f, h - 68f, 152f, 44f, UiText.Get(UiTextIds.COMMON_CLOSE), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 17f);
        }

        /// <summary>V3 模块 F：问鼎之星（MVP）高光战报卡弹窗（680×360 mvp-card-bg + 真实头像 + 输出/治疗/硬控统计）。</summary>
        private void BuildMvpHighlightModal(TournamentOverviewSnapshot overview)
        {
            var m = _model.InspectedMvpMatch;
            if (m == null || m.MvpPlayerId == 0UL)
            {
                ForceCloseModalVisual();
                return;
            }
            const float w = 680f;
            const float h = 360f;
            _modalContent.sizeDelta = new Vector2(w, h);
            var bgSprite = TournamentArtCatalog.Load("v3-f-mvp-card-bg");
            if (bgSprite != null)
            {
                TournamentArtCatalog.SpriteBox("MvpBg", _modalContent, 0f, 0f, w, h, "v3-f-mvp-card-bg", sliced: true, raycast: true);
            }
            else
            {
                TournamentArtCatalog.SpriteBox("MvpBgFallback", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);
            }

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 62f, 16f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            // 左侧：真实玩家头像 + 鎏金 MVP 玉印（无字原图动态叠「问鼎」）
            Sprite portrait = ResolveMvpPortrait(overview, m.MvpPlayerId);
            TournamentArtCatalog.AvatarMedallion("MvpPortrait", _modalContent, 56f, 84f, 128f, portrait);
            var sealSprite = TournamentArtCatalog.Load("v3-f-mvp-seal");
            if (sealSprite != null)
            {
                var sImg = QdaoUguiFactory.CreateImage("MvpSeal", _modalContent, 146f, 168f, 68f, 68f, sealSprite, false);
                sImg.preserveAspect = true;
                TournamentArtCatalog.SealOverlayLabel(sImg.transform, 10f, 10f, 48f, 42f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0183), 17f, 12f, new Color32(14, 42, 30, 245));
            }
            else
            {
                TournamentArtCatalog.Tag("MvpSealFallback", _modalContent, 128f, 198f, 76f, 28f, UiText.Get(UiTextIds.UI_TOURNAMENT_0284),
                    TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText, 13f);
            }

            // 右侧：权威战功分与三项统计
            string mvpName = !string.IsNullOrEmpty(m.MvpPlayerName) ? m.MvpPlayerName : UiText.Format(UiTextIds.UI_TOURNAMENT_0215,m.MvpPlayerId);
            string mvpSquadName = m.MvpSquadId == m.SquadAId ? m.SquadAName : (m.MvpSquadId == m.SquadBId ? m.SquadBName : string.Empty);
            string matchTitle = TournamentFormatting.KnockoutMatchTitle(overview?.Season?.KnockoutTeamCount ?? 0u, m);

            TournamentArtCatalog.Label("MvpKicker", _modalContent, 224f, 36f, 380f, 24f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0285,matchTitle), 14f, TournamentArtCatalog.GoldTagText, bold: true);
            TournamentArtCatalog.Label("MvpName", _modalContent, 224f, 66f, 380f, 40f,
                string.IsNullOrEmpty(mvpSquadName) ? mvpName : $"{mvpName}  ·  {mvpSquadName}",
                26f, TournamentArtCatalog.JadeDeep, bold: true);

            var statCard = TournamentArtCatalog.BorderedCard("MvpStats", _modalContent, 224f, 118f, 408f, 148f,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Gold, 1.5f);
            TournamentArtCatalog.Label("ScoreLine", statCard, 18f, 14f, 372f, 32f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0286,m.MvpScore), 21f, TournamentArtCatalog.WarnRed, bold: true);
            TournamentArtCatalog.Label("DmgLine", statCard, 18f, 54f, 372f, 26f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0287,m.MvpDamage.ToString("N0", CultureInfo.InvariantCulture)), 16f, TournamentArtCatalog.Ink);
            TournamentArtCatalog.Label("HealLine", statCard, 18f, 84f, 372f, 26f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0288,m.MvpHealing.ToString("N0", CultureInfo.InvariantCulture)), 16f, TournamentArtCatalog.Jade);
            TournamentArtCatalog.Label("CtrlLine", statCard, 18f, 114f, 372f, 26f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0289,m.MvpControls), 16f, TournamentArtCatalog.JadeDeep);

            ulong replayBid = TournamentUiModel.ResolveLatestReplayBattleId(m);
            bool canReplay = replayBid != 0UL && TournamentUiModel.CanWatchReplay(m, overview?.MySquad);
            TournamentArtCatalog.ArtButton("MvpReplayBtn", _modalContent, 224f, h - 68f, 184f, 44f,
                canReplay ? UiText.Get(UiTextIds.UI_TOURNAMENT_0290) : UiText.Get(UiTextIds.UI_TOURNAMENT_0291), () =>
                {
                    if (!canReplay) return;
                    _model.CloseModal();
                    ForceCloseModalVisual();
                    WatchReplayClicked?.Invoke(replayBid);
                }, primary: true, interactable: canReplay, fontSize: 17f);
            TournamentArtCatalog.ArtButton("MvpCloseBtn", _modalContent, 434f, h - 68f, 148f, 44f, UiText.Get(UiTextIds.COMMON_CLOSE), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 17f);
        }

        /// <summary>V4 模块 H：BO3 首局开战前五行灵脉禁选轻窗（参战双方队长各禁 1 条，重算后实时预览 3 局序列）。</summary>
        private void BuildBanLeylineModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            var m = ResolveBanTargetMatch(overview);
            if (m == null)
            {
                ForceCloseModalVisual();
                return;
            }
            const float w = 680f;
            const float h = 538f;
            var host = BuildModalFrame(UiText.Get(UiTextIds.UI_TOURNAMENT_0292), w, h);

            string nameA = !string.IsNullOrEmpty(m.SquadAName) ? m.SquadAName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,m.SquadAId);
            string nameB = !string.IsNullOrEmpty(m.SquadBName) ? m.SquadBName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,m.SquadBId);
            bool isSideA = overview?.MySquad != null && overview.MySquad.SquadId == m.SquadAId;
            TournamentLeylineElement myBan = isSideA ? m.BannedLeylineA : m.BannedLeylineB;
            TournamentLeylineElement oppBan = isSideA ? m.BannedLeylineB : m.BannedLeylineA;

            TournamentArtCatalog.Label("BanRule", host, 40f, 82f, w - 80f, 38f,
                UiText.Get(UiTextIds.UI_TOURNAMENT_0293),
                14f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);

            string banAName = m.BannedLeylineA != TournamentLeylineElement.TournamentLeylineUnspecified
                ? TournamentFormatting.GetLeylineInfo(m.BannedLeylineA).ShortName : UiText.Get(UiTextIds.UI_BATTLE_0357);
            string banBName = m.BannedLeylineB != TournamentLeylineElement.TournamentLeylineUnspecified
                ? TournamentFormatting.GetLeylineInfo(m.BannedLeylineB).ShortName : UiText.Get(UiTextIds.UI_BATTLE_0357);
            var banBar = TournamentArtCatalog.BorderedCard("BanStatusBar", host, 40f, 124f, w - 80f, 36f,
                TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, 1.2f);
            TournamentArtCatalog.Label("BanStatusTxt", banBar, 12f, 0f, w - 104f, 36f,
                UiText.Format(UiTextIds.UI_TOURNAMENT_0294,nameA,banAName,nameB,banBName),
                15f, TournamentArtCatalog.GoldTagText, TextAlignmentOptions.Center, bold: true);

            // 五行灵脉按钮行（每卡 114×144，间隔 10）
            var banSealSprite = TournamentArtCatalog.Load("v4-h-ban-seal");
            float cardW = 114f;
            float cardGap = 10f;
            float startX = (w - (5 * cardW + 4 * cardGap)) * 0.5f;
            for (int i = 0; i < TournamentFormatting.AllLeylines.Length; i++)
            {
                var info = TournamentFormatting.AllLeylines[i];
                bool bannedByMe = myBan == info.Element;
                bool bannedByOpp = oppBan == info.Element;
                bool anyBan = bannedByMe || bannedByOpp;
                float bx = startX + i * (cardW + cardGap);
                ulong capMatchId = m.MatchId;
                var capElement = info.Element;

                var cardBtn = TournamentArtCatalog.FlatButton($"BanLey_{i}", host, bx, 174f, cardW, 148f, string.Empty,
                    anyBan ? TournamentArtCatalog.TagRedBg : TournamentArtCatalog.Ivory,
                    bannedByMe ? TournamentArtCatalog.WarnRed : (bannedByOpp ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line),
                    TournamentArtCatalog.JadeDeep,
                    () => BanLeylineSubmitted?.Invoke(capMatchId, capElement),
                    interactable: !isBusy, fontSize: 12f);
                var rect = (RectTransform)cardBtn.transform;
                var iconSprite = TournamentArtCatalog.Load(info.SpriteKey);
                if (iconSprite != null)
                {
                    var img = QdaoUguiFactory.CreateImage("Icon", rect, (cardW - 52f) * 0.5f, 12f, 52f, 52f, iconSprite, false);
                    img.preserveAspect = true;
                    if (anyBan) img.color = new Color(0.65f, 0.65f, 0.65f, 0.72f);
                }
                if (anyBan)
                {
                    if (banSealSprite != null)
                    {
                        var seal = QdaoUguiFactory.CreateImage("BanSeal", rect, (cardW - 44f) * 0.5f, 16f, 44f, 44f, banSealSprite, false);
                        seal.preserveAspect = true;
                        TournamentArtCatalog.SealOverlayLabel(seal.transform, 4f, 4f, 36f, 36f,
                            UiText.Get(UiTextIds.UI_TOURNAMENT_0295), 19f, 13f, new Color32(72, 18, 14, 245));
                    }
                    else
                    {
                        TournamentArtCatalog.Tag("BanSealFallback", rect, (cardW - 34f) * 0.5f, 22f, 34f, 26f, UiText.Get(UiTextIds.UI_TOURNAMENT_0295),
                            TournamentArtCatalog.WarnRed, TournamentArtCatalog.Gold, TournamentArtCatalog.PrimaryBtnText, 14f);
                    }
                }
                TournamentArtCatalog.Label("Name", rect, 6f, 68f, cardW - 12f, 24f, info.ShortName, 16f,
                    anyBan ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                TournamentArtCatalog.Label("Eff", rect, 6f, 92f, cardW - 12f, 30f, info.EffectSummary, 11f,
                    TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                string tagText = bannedByMe && bannedByOpp ? UiText.Get(UiTextIds.UI_TOURNAMENT_0296) : (bannedByMe ? UiText.Get(UiTextIds.UI_TOURNAMENT_0297) : (bannedByOpp ? UiText.Get(UiTextIds.UI_TOURNAMENT_0298) : UiText.Get(UiTextIds.UI_TOURNAMENT_0299)));
                TournamentArtCatalog.Label("Tag", rect, 6f, 122f, cardW - 12f, 20f, tagText, 12f,
                    anyBan ? TournamentArtCatalog.WarnRed : TournamentArtCatalog.Jade, TextAlignmentOptions.Center, bold: anyBan);
            }

            // 当前重算后的 3 局灵脉序列预览
            var seqParts = new List<string>();
            for (int i = 0; i < m.LeylineSequence.Count; i++)
            {
                seqParts.Add(UiText.Format(UiTextIds.UI_TOURNAMENT_0300,i + 1,TournamentFormatting.GetLeylineInfo(m.LeylineSequence[i]).ShortName));
            }
            var seqBox = TournamentArtCatalog.BorderedCard("SeqPreview", host, 40f, 336f, w - 80f, 44f,
                TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Jade, 1.2f);
            TournamentArtCatalog.Label("SeqTxt", seqBox, 14f, 0f, w - 108f, 44f,
                seqParts.Count > 0 ? UiText.Format(UiTextIds.UI_TOURNAMENT_0301,string.Join("   →   ", seqParts)) : UiText.Get(UiTextIds.UI_TOURNAMENT_0302),
                15f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);

            RenderTournamentLoadoutBar(host, "BanLeylineLoadoutBar", 40f, 392f, w - 80f, 62f);

            TournamentArtCatalog.ArtButton("CloseBanBtn", host, (w - 156f) * 0.5f, h - 68f, 156f, 44f, UiText.Get(UiTextIds.COMMON_CLOSE), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 17f);
        }

        /// <summary>V4 模块 I：《本季名局录》Top 10 精选公开淘汰赛回放轻窗（780×560 highlights-panel + 无字标题底板与动态叠字）。</summary>
        private void BuildHighlightsModal(TournamentOverviewSnapshot overview, bool isBusy)
        {
            const float w = 780f;
            const float h = 560f;
            _modalContent.sizeDelta = new Vector2(w, h);
            var panelSprite = TournamentArtCatalog.Load("v4-i-highlights-panel");
            if (panelSprite != null)
            {
                TournamentArtCatalog.SpriteBox("HighlightsBg", _modalContent, 0f, 0f, w, h, "v4-i-highlights-panel", sliced: true, raycast: true);
            }
            else
            {
                TournamentArtCatalog.SpriteBox("HighlightsBgFallback", _modalContent, 0f, 0f, w, h, "window-frame", sliced: true, raycast: true);
            }

            // 无字标题底板（320×64 固定比例居中呈现于原 300×44 区域，动态叠字「本季名局录」）
            TournamentArtCatalog.ModalTitleBanner("HighlightsTitleArt", _modalContent, (w - 300f) * 0.5f, 18f, 300f, 44f,
                "v4-title-highlights", UiText.Get(UiTextIds.UI_TOURNAMENT_0151));

            var close = QdaoUguiFactory.CreateArtButton("ModalClose", _modalContent, w - 68f, 18f, 44f, 44f,
                TournamentArtCatalog.Load("close-button"), out var ci);
            ci.preserveAspect = true;
            close.onClick.AddListener(() =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            });

            var snap = _lastHighlights;
            var sumBar = TournamentArtCatalog.BorderedCard("HighSumBar", _modalContent, 42f, 70f, w - 84f, 38f,
                TournamentArtCatalog.JadeSoft, TournamentArtCatalog.Jade, 1.2f);
            string sumText = snap == null
                ? UiText.Get(UiTextIds.UI_TOURNAMENT_0303)
                : UiText.Format(UiTextIds.UI_TOURNAMENT_0304,snap.SeasonId,snap.Highlights.Count);
            TournamentArtCatalog.Label("SumTxt", sumBar, 12f, 0f, w - 108f, 38f, sumText, 14f,
                TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);

            var listBox = TournamentArtCatalog.BorderedCard("HighlightsListBox", _modalContent, 42f, 118f, w - 84f, 362f,
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Line, 1.2f);
            TournamentArtCatalog.CreateScrollView("HighlightsScroll", listBox, 6f, 6f, w - 96f, 350f, false, true, out var content);

            float y = 0f;
            float rowW = w - 108f;
            if (snap == null || snap.Highlights.Count == 0)
            {
                TournamentArtCatalog.Label("EmptyHigh", content, 20f, 110f, rowW - 40f, 64f,
                    UiText.Get(UiTextIds.UI_TOURNAMENT_0305),
                    15f, TournamentArtCatalog.Muted, TextAlignmentOptions.Center, wrap: true);
                y = 240f;
            }
            else
            {
                for (int i = 0; i < snap.Highlights.Count; i++)
                {
                    var entry = snap.Highlights[i];
                    var m = entry?.Match;
                    if (m == null) continue;
                    var row = TournamentArtCatalog.BorderedCard($"HighRow_{i}", content, 2f, y, rowW, 102f,
                        (i % 2 == 0) ? TournamentArtCatalog.CardBg : TournamentArtCatalog.Ivory,
                        entry.Tag == TournamentHighlightTag.Final ? TournamentArtCatalog.Gold : TournamentArtCatalog.Line, 1.2f);

                    string tagLbl = !string.IsNullOrEmpty(entry.TagLabel)
                        ? entry.TagLabel : TournamentFormatting.HighlightTagDisplayName(entry.Tag);
                    bool isGoldTag = entry.Tag == TournamentHighlightTag.Final || entry.Tag == TournamentHighlightTag.Bo3Thriller;
                    TournamentArtCatalog.Tag("Tag", row, 12f, 10f, 116f, 26f, tagLbl,
                        isGoldTag ? TournamentArtCatalog.GoldTagBg : TournamentArtCatalog.TagGreenBg,
                        isGoldTag ? TournamentArtCatalog.Gold : TournamentArtCatalog.Jade,
                        isGoldTag ? TournamentArtCatalog.GoldTagText : TournamentArtCatalog.TagGreenText, 12f);

                    string nameA = !string.IsNullOrEmpty(m.SquadAName) ? m.SquadAName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,m.SquadAId);
                    string nameB = !string.IsNullOrEmpty(m.SquadBName) ? m.SquadBName : UiText.Format(UiTextIds.UI_TOURNAMENT_0006,m.SquadBId);
                    string scoreText = m.BestOf >= 3u ? $"{m.WinsA}:{m.WinsB}" : (m.WinnerSquadId == m.SquadAId ? UiText.Get(UiTextIds.UI_TOURNAMENT_0306) : UiText.Get(UiTextIds.UI_TOURNAMENT_0307));
                    TournamentArtCatalog.EmblemBadge("EmbA", row, 136f, 10f, 26f, m.SquadAEmblemId);
                    var vsLbl = TournamentArtCatalog.Label("Vs", row, 168f, 8f, rowW - 298f, 30f,
                        $"{nameA}  {scoreText}  {nameB}", 17f, TournamentArtCatalog.JadeDeep, TextAlignmentOptions.Center, bold: true);
                    vsLbl.enableAutoSizing = true;
                    vsLbl.fontSizeMin = 12f;
                    vsLbl.fontSizeMax = 17f;
                    TournamentArtCatalog.EmblemBadge("EmbB", row, rowW - 124f, 10f, 26f, m.SquadBEmblemId);

                    string winnerName = m.WinnerSquadId == m.SquadAId ? nameA : (m.WinnerSquadId == m.SquadBId ? nameB : string.Empty);
                    string mvpLine = m.MvpPlayerId != 0UL
                        ? UiText.Format(UiTextIds.UI_TOURNAMENT_0308,winnerName,(!string.IsNullOrEmpty(m.MvpPlayerName) ? m.MvpPlayerName : $"#{m.MvpPlayerId}"),m.MvpScore)
                        : UiText.Format(UiTextIds.UI_TOURNAMENT_0309,winnerName);
                    TournamentArtCatalog.Label("Sub", row, 14f, 52f, rowW - 180f, 40f, mvpLine, 13f, TournamentArtCatalog.Muted, wrap: true);

                    // 右侧：MVP 卡按钮 + 各小局回放按钮（均满足 >= 44px 触控高度）
                    if (m.MvpPlayerId != 0UL)
                    {
                        var capM = m;
                        TournamentArtCatalog.FlatButton("MvpBtn", row, rowW - 88f, 6f, 76f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0310),
                            TournamentArtCatalog.GoldTagBg, TournamentArtCatalog.Gold, TournamentArtCatalog.GoldTagText,
                            () =>
                            {
                                _model.OpenMvpHighlightModal(capM);
                                SyncModalVisual(_lastOverview, _lastBusy);
                            }, fontSize: 12f);
                    }
                    if (m.GameBattleIds.Count > 1)
                    {
                        int cnt = Math.Min(3, m.GameBattleIds.Count);
                        float bx = rowW - 12f - cnt * 48f;
                        for (int g = 0; g < cnt; g++)
                        {
                            ulong gBid = m.GameBattleIds[g];
                            if (gBid == 0UL) continue;
                            TournamentArtCatalog.FlatButton($"PlayG{g + 1}", row, bx + g * 48f, 54f, 44f, 44f, $"G{g + 1}",
                                TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                                () =>
                                {
                                    _model.CloseModal();
                                    ForceCloseModalVisual();
                                    WatchReplayClicked?.Invoke(gBid);
                                }, fontSize: 13f);
                        }
                    }
                    else
                    {
                        ulong bid = TournamentUiModel.ResolveLatestReplayBattleId(m);
                        if (bid != 0UL)
                        {
                            TournamentArtCatalog.ArtButton("PlayOne", row, rowW - 108f, 54f, 96f, 44f, UiText.Get(UiTextIds.UI_BATTLE_0105), () =>
                            {
                                _model.CloseModal();
                                ForceCloseModalVisual();
                                WatchReplayClicked?.Invoke(bid);
                            }, primary: true, fontSize: 14f);
                        }
                    }
                    y += 110f;
                }
            }
            content.sizeDelta = new Vector2(rowW, Mathf.Max(350f, y));

            TournamentArtCatalog.FlatButton("RefreshHighBtn", _modalContent, 224f, h - 68f, 152f, 44f, UiText.Get(UiTextIds.UI_TOURNAMENT_0311),
                TournamentArtCatalog.Ivory, TournamentArtCatalog.Jade, TournamentArtCatalog.JadeDeep,
                () => RequestHighlightsRequested?.Invoke(_model.SelectedStandingsSeasonId), interactable: !isBusy, fontSize: 16f);
            TournamentArtCatalog.ArtButton("CloseHighBtn", _modalContent, 404f, h - 68f, 152f, 44f, UiText.Get(UiTextIds.COMMON_CLOSE), () =>
            {
                _model.CloseModal();
                ForceCloseModalVisual();
            }, primary: false, fontSize: 17f);
        }

        private TournamentMatchView ResolveBanTargetMatch(TournamentOverviewSnapshot overview)
        {
            var target = _model.BanTargetMatch;
            if (target == null || target.MatchId == 0UL) return null;
            if (_lastStandings != null)
            {
                for (int i = 0; i < _lastStandings.KnockoutBracket.Count; i++)
                {
                    var m = _lastStandings.KnockoutBracket[i];
                    if (m != null && m.MatchId == target.MatchId) return m;
                }
            }
            if (overview?.MyActiveMatch != null && overview.MyActiveMatch.MatchId == target.MatchId)
                return overview.MyActiveMatch;
            return target;
        }

        private static int ComputeBanSig(TournamentMatchView m)
        {
            if (m == null) return 0;
            unchecked
            {
                int h = m.MatchId.GetHashCode();
                h = h * 31 + (int)m.BannedLeylineA;
                h = h * 31 + (int)m.BannedLeylineB;
                h = h * 31 + (int)m.CurrentLeylineElement;
                h = h * 31 + m.LeylineSequence.Count;
                for (int i = 0; i < m.LeylineSequence.Count; i++)
                    h = h * 31 + (int)m.LeylineSequence[i];
                return h;
            }
        }

        private Sprite ResolveMvpPortrait(TournamentOverviewSnapshot overview, ulong mvpPlayerId)
        {
            if (overview?.MySquad != null)
            {
                for (int i = 0; i < overview.MySquad.Members.Count; i++)
                    if (overview.MySquad.Members[i].PlayerId == mvpPlayerId)
                        return TournamentArtCatalog.ResolveMemberPortrait(overview.MySquad.Members[i], _resolveCharacterId);
            }
            var champ = overview?.FindLatestChampionSeason();
            if (champ != null)
            {
                for (int i = 0; i < champ.ChampionMembers.Count; i++)
                    if (champ.ChampionMembers[i].PlayerId == mvpPlayerId)
                        return TournamentArtCatalog.ResolveMemberPortrait(champ.ChampionMembers[i], _resolveCharacterId);
            }
            return TournamentArtCatalog.ResolvePlayerPortrait(_resolveCharacterId, mvpPlayerId);
        }

        // ==================== 格式化辅助 ====================

        private int ComputeLineupSig()
        {
            int hash = _model.LineupDraft.Count * 397;
            for (int i = 0; i < _model.LineupDraft.Count; i++)
                hash = unchecked(hash * 31 + _model.LineupDraft[i].GetHashCode());
            return hash;
        }

        private int ComputeInviteSig()
        {
            int hash = unchecked(((int)_model.InviteSource * 397) ^ (_lastInviteSourceStatus?.GetHashCode() ?? 0));
            if (_lastInviteCandidates != null)
            {
                hash = unchecked(hash * 31 + _lastInviteCandidates.Count);
                for (int i = 0; i < _lastInviteCandidates.Count; i++)
                {
                    var c = _lastInviteCandidates[i];
                    hash = unchecked(hash * 31 + c.PlayerId.GetHashCode());
                    hash = unchecked(hash * 31 + (c.IsOnline ? 1 : 0));
                }
            }
            return hash;
        }

        private static string DisplayMemberName(TournamentMemberView m) =>
            m == null ? string.Empty : (!string.IsNullOrEmpty(m.PlayerName) ? m.PlayerName : UiText.Format(UiTextIds.UI_TOURNAMENT_0215,m.PlayerId));

        private static string FormatRewardItems(IList<TournamentRewardItem> items, ulong gold)
        {
            var parts = new List<string>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it != null && it.ItemId != 0 && it.Count > 0)
                        parts.Add($"{TournamentArtCatalog.ResolveItemName(it.ItemId)} ×{it.Count}");
                }
            }
            if (gold > 0UL) parts.Add(UiText.Format(UiTextIds.UI_TOURNAMENT_0312,gold.ToString("N0", CultureInfo.InvariantCulture)));
            return parts.Count > 0 ? string.Join(" · ", parts) : UiText.Get(UiTextIds.UI_TOURNAMENT_0313);
        }

        private static string FormatHonorLine(string titleCode, string badgeCode)
        {
            bool hasTitle = !string.IsNullOrEmpty(titleCode);
            bool hasBadge = !string.IsNullOrEmpty(badgeCode);
            if (hasTitle && hasBadge) return UiText.Format(UiTextIds.UI_TOURNAMENT_0314,titleCode,badgeCode);
            if (hasTitle) return UiText.Format(UiTextIds.UI_TOURNAMENT_0315,titleCode);
            if (hasBadge) return UiText.Format(UiTextIds.UI_TOURNAMENT_0316,badgeCode);
            return string.Empty;
        }

        private static string FormatUtc8Date(ulong unixMs)
        {
            try
            {
                var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)unixMs).ToOffset(TimeSpan.FromHours(8));
                return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
