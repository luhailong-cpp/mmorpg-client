using System;
using System.Collections.Generic;
using System.Globalization;
using Match;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Rank;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Table;
using Rankpb;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Ranked.RankedArtCatalog;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Ranked
{
    using Transform = UnityEngine.Transform;
    public enum RankedDrawerTab { Leaderboard = 0, SeasonRecord = 1, Cosmetics = 2, FeaturedBuilds = 3 }

    /// <summary>
    /// 论剑右侧共享抽屉（1920x1080 坐标系，严格采用 component-export-manifest.json 的 pngDisplayRect 摆位）：
    /// Tab 0：排行榜（Top100 / 我的附近 + 翻页 + 异常/未亮段/上季结算中态）；
    /// Tab 1：赛季记录（本季战绩、4/8/12 三档展示权益、宿敌账本与历届榜首）；
    /// Tab 2：已获外观（实景名片与玉符预览、头像纹样/名片底纹/青云玉符佩戴与隐藏开关）；
    /// Tab 3：问道名局（本季高段位热门配招汇总、直看公开名局回放、一键套用已拥有的赛季印与首发灵宠）。
    /// </summary>
    public sealed class RankedSharedDrawer
    {
        private const int DrawerTabCount = 4;
        private const int FeaturedCardsPerPage = 3;
        private static string DefaultFeaturedStatus => UiText.Get(UiTextIds.UI_RANKED_0066);

        private sealed class RankRowView
        {
            public GameObject Root;
            public Image Bg;
            public TMP_Text RankText;
            public TMP_Text NameText;
            public TMP_Text ScoreText;
        }

        private sealed class CosmeticRowView
        {
            public Image RowBg;
            public Image Icon;
            public TMP_Text Title;
            public TMP_Text Sub;
            public Button ActionBtn;
            public Image ActionBg;
            public TMP_Text ActionLabel;
        }

        private sealed class FeaturedBuildRowView
        {
            public GameObject Root;
            public Image Bg;
            public TMP_Text TitleText;
            public TMP_Text LoadoutText;
            public TMP_Text SkillsText;
            public Button ReplayBtn;
            public Button CopyBtn;
            public RankedFeaturedBuildView BoundBuild;
            public RankedUnderdogBattleView BoundUnderdog;
        }

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RankedDrawerTab CurrentTab { get; private set; } = RankedDrawerTab.Leaderboard;

        public event Action Closed;
        public event Action<RankedDrawerTab> TabSelected;
        public event Action<bool> LeaderboardModeRequested; // true = around self, false = top page
        public event Action<uint> LeaderboardPageRequested;
        public event Action LeaderboardRefreshRequested;
        public event Action<RankedCosmeticLoadout> CosmeticUpdateRequested;
        public event Action<ulong> WatchFeaturedReplayRequested;
        public event Action<RankedFeaturedBuildView> ApplyFeaturedBuildRequested;
        public event Action<RankedUnderdogBattleView> ApplyUnderdogBattleBuildRequested;
        public event Action RefreshLiveRankedRequested;
        public event Action<ulong> WatchLiveRankedRequested;

        private readonly RectTransform _root;
        private readonly Image[] _tabImages = new Image[DrawerTabCount];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[DrawerTabCount];
        private readonly GameObject[] _tabBodies = new GameObject[DrawerTabCount];

        // Tab 0: 排行榜
        private bool _aroundMode;
        private Image _filterTopImg, _filterSelfImg;
        private TMP_Text _filterTopLabel, _filterSelfLabel;
        private TMP_Text _rankStatusText;
        private TMP_Text _rankPageText;
        private Button _rankPrevBtn, _rankNextBtn, _rankRefreshBtn;
        private readonly List<RankRowView> _rankRows = new List<RankRowView>(5);
        private TMP_Text _selfRankText, _selfNameText, _selfScoreText;

        // Tab 1: 赛季记录
        private TMP_Text _seasonTitleText, _seasonStatsText;
        private TMP_Text _rewardSummaryText;
        private TMP_Text _pastSeasonsText;

        // Tab 2: 玉符与称号
        private Image _previewCardBg, _previewAvatar, _previewFrame, _previewTalisman;
        private TMP_Text _previewAvatarGlyph;
        private TMP_Text _previewNameText, _previewSubtitleText;
        private readonly CosmeticRowView[] _cosmeticRows = new CosmeticRowView[4];
        private readonly TMP_Text[] _seasonHonorStatus = new TMP_Text[3];
        private TMP_Text _cosmeticStatusText;
        private Sprite _portraitOverride;

        // Tab 3: 问道名局与擂台直播（V6 + V7）
        private TMP_Text _featuredStatusText;
        private TMP_Text _featuredEmptyText;
        private TMP_Text _liveBannerTitle;
        private TMP_Text _liveBannerBody;
        private Button _liveCycleBtn;
        private TMP_Text _liveCycleLabel;
        private Button _liveRefreshBtn;
        private Button _liveWatchBtn;
        private TMP_Text _liveWatchLabel;
        private bool _liveBannerHasArt;
        private readonly List<BattleWatchSummary> _liveRankedMatches = new List<BattleWatchSummary>();
        private int _liveRankedIndex;
        private readonly FeaturedBuildRowView[] _featuredRows = new FeaturedBuildRowView[FeaturedCardsPerPage];
        private GameObject _featuredPagerRoot;
        private Button _featuredPrevBtn;
        private Button _featuredNextBtn;
        private TMP_Text _featuredPageText;
        private int _featuredPageIndex;
        private bool _underdogSubMode;
        private Button _subTabMetaBtn, _subTabUnderdogBtn;
        private Image _subTabMetaImg, _subTabUnderdogImg;
        private TMP_Text _subTabMetaLabel, _subTabUnderdogLabel;

        private RankedProfileSnapshot _profile;
        private string _playerName = UiText.Get(UiTextIds.UI_ATTRIBUTE_0050);
        private uint _currentPage = 1;
        private ulong _pageCount = 1;

        public RankedSharedDrawer(Transform designParent)
        {
            _root = QdaoUguiFactory.CreateRect("RankedSharedDrawer", designParent, 0f, 0f, DesignWidth, DesignHeight);

            // 点击抽屉外透明遮罩可收起抽屉，但不破坏主界面操作
            var backdrop = QdaoUguiFactory.CreateHitButton("DrawerBackdrop", _root, 0f, 0f, DesignWidth, DesignHeight);
            backdrop.onClick.AddListener(Hide);

            // 抽屉底板：采用已验收 9-slice 宣纸金边切片，彻底消除纯色矩形底板与旧论剑杂框
            var panel = QdaoWindowShellV3.CreatePaperCard(_root, "DrawerPanel", 915f, 265f, 860f, 714f,
                SeasonEconomyUiArt.BattleArenaPaper, raycast: true);
            panel.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_root);

            CreateGuildArt("DrawerHeaderBar", _root, 938f, 282f, 814f, 56f, "guild_table_header");
            CreateLabel("DrawerTitle", _root, 956f, 286f, 420f, 48f, UiText.Get(UiTextIds.UI_RANKED_0067), 30f, JadeHeading, bold: true);

            // 收起按钮：统一使用已验收帮会次按钮
            var collapse = CreateGuildButton("DrawerCollapse", _root, 1618f, 285f, 122f, 50f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_BATTLE_0139), 21f, JadeDark, out _, out _);
            collapse.onClick.AddListener(Hide);

            // 4 个顶栏页签：统一使用已验收帮会页签切片（guild_tab_selected / guild_tab_normal）
            string[] tabTitles = { UiText.Get(UiTextIds.UI_CORELOOP_0143), UiText.Get(UiTextIds.UI_CORELOOP_0144), UiText.Get(UiTextIds.UI_CORELOOP_0145), UiText.Get(UiTextIds.UI_CORELOOP_0146) };
            float[] tabXs = { 950f, 1148f, 1346f, 1544f };
            for (int i = 0; i < DrawerTabCount; i++)
            {
                int idx = i;
                var tabBtn = CreateGuildButton("DrawerTab_" + i, _root, tabXs[i], 348f, 190f, 59f,
                    i == 0 ? "guild_tab_selected" : "guild_tab_normal",
                    tabTitles[i], 21f, i == 0 ? ButtonGoldText : InkSecondary,
                    out _tabImages[i], out _tabLabels[i]);
                tabBtn.onClick.AddListener(() => SelectTab((RankedDrawerTab)idx));
            }

            BuildLeaderboardTab();
            BuildSeasonRecordTab();
            BuildCosmeticsTab();
            BuildFeaturedBuildsTab();

            _root.gameObject.SetActive(false);
        }

        public void Show(RankedDrawerTab tab)
        {
            _root.SetAsLastSibling();
            _root.gameObject.SetActive(true);
            SetFeaturedBuildStatus(DefaultFeaturedStatus);
            SelectTab(tab);
        }

        public void Hide()
        {
            if (!IsVisible) return;
            _root.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        public void SelectTab(RankedDrawerTab tab)
        {
            CurrentTab = tab;
            for (int i = 0; i < DrawerTabCount; i++)
            {
                bool active = (int)tab == i;
                _tabImages[i].sprite = LoadGuildApproved(active ? "guild_tab_selected" : "guild_tab_normal");
                _tabLabels[i].color = active ? ButtonGoldText : InkSecondary;
                _tabBodies[i].SetActive(active);
            }
            TabSelected?.Invoke(tab);
            if (tab == RankedDrawerTab.Leaderboard)
                LeaderboardModeRequested?.Invoke(_aroundMode);
        }

        public void SetFeaturedBuildStatus(string status, bool isError = false)
        {
            if (_featuredStatusText == null) return;
            _featuredStatusText.text = string.IsNullOrEmpty(status) ? DefaultFeaturedStatus : status;
            _featuredStatusText.color = isError ? WarnRed : BronzeHint;
        }

        public void RenderProfile(RankedProfileSnapshot profile, string playerName, bool cosmeticSaving, string statusText,
            Sprite portraitOverride = null)
        {
            _profile = profile;
            _playerName = string.IsNullOrEmpty(playerName) ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0050) : playerName;
            _portraitOverride = portraitOverride;
            RenderSeasonRecord();
            RenderCosmetics(cosmeticSaving, statusText);
            RenderFeaturedBuilds();
        }

        public void RenderLeaderboard(RankClient rankClient, RankedProfileSnapshot profile)
        {
            _profile = profile;
            if (rankClient == null)
            {
                _rankStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0068);
                ClearRankRows();
                return;
            }

            bool settling = profile != null && profile.IsSeasonSettling;
            bool qualified = profile?.CurrentProgress?.Qualified == true;
            var page = rankClient.Page;
            var around = rankClient.Around;
            ulong limit = rankClient.RankLimit;

            if (rankClient.Waiting)
                _rankStatusText.text = RankClient.LoadingMessage;
            else if (!string.IsNullOrEmpty(rankClient.Status))
                _rankStatusText.text = settling ? UiText.Format(UiTextIds.UI_RANKED_0069,rankClient.Status) : rankClient.Status;
            else if (settling)
                _rankStatusText.text = UiText.Get(UiTextIds.UI_RANKED_0070);
            else if (!qualified)
                _rankStatusText.text = UiText.Format(UiTextIds.UI_RANKED_0071,RankedFormatting.FormatAllowedSizesLabel(profile?.AllowedTeamSizes));
            else
                _rankStatusText.text = _aroundMode ? UiText.Get(UiTextIds.UI_RANKED_0072) : UiText.Get(UiTextIds.UI_RANKED_0073);

            IList<RankEntry> entries = _aroundMode
                ? (IList<RankEntry>)around?.Entries ?? Array.Empty<RankEntry>()
                : (IList<RankEntry>)page?.Entries ?? Array.Empty<RankEntry>();
            RankEntry self = _aroundMode ? around?.Self : page?.Self;

            _currentPage = rankClient.CurrentPage;
            _pageCount = rankClient.PageCount;
            _rankPageText.text = _aroundMode ? UiText.Get(UiTextIds.UI_RANKED_0074) : UiText.Format(UiTextIds.UI_RANKED_0075,_currentPage,_pageCount);
            _rankPrevBtn.interactable = !_aroundMode && !rankClient.Waiting && _currentPage > 1;
            _rankNextBtn.interactable = !_aroundMode && !rankClient.Waiting && _currentPage < _pageCount;

            for (int i = 0; i < _rankRows.Count; i++)
            {
                var row = _rankRows[i];
                if (i < entries.Count)
                {
                    var e = entries[i];
                    row.Root.SetActive(true);
                    row.RankText.text = RankClient.FormatRowRank(e, limit);
                    row.NameText.text = string.IsNullOrEmpty(e.Name) ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163,e.EntityId) : e.Name;
                    row.ScoreText.text = RankedFormatting.FormatRating(e.Score) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0046);
                }
                else
                {
                    row.Root.SetActive(false);
                }
            }

            if (self != null && (self.Rank > 0 || self.BeyondRankLimit))
            {
                _selfRankText.text = RankClient.FormatSelfRank(self, limit);
                _selfNameText.text = string.IsNullOrEmpty(self.Name) ? _playerName : self.Name;
                _selfScoreText.text = RankedFormatting.FormatRating(self.Score) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0046);
            }
            else if (profile?.CurrentProgress != null)
            {
                _selfRankText.text = qualified ? UiText.Get(UiTextIds.UI_RANKED_0076) : UiText.Get(UiTextIds.UI_RANKED_0077);
                _selfNameText.text = _playerName;
                _selfScoreText.text = UiText.Format(UiTextIds.UI_RANKED_0078,RankedFormatting.FormatRating(profile.CurrentProgress.RatingCenti),RankedFormatting.TierDisplayName(profile.CurrentProgress.CurrentTier, qualified));
            }
            else
            {
                _selfRankText.text = UiText.Get(UiTextIds.UI_RANKED_0079);
                _selfNameText.text = _playerName;
                _selfScoreText.text = "--";
            }
        }

        private void BuildLeaderboardTab()
        {
            var body = QdaoUguiFactory.CreateRect("TabLeaderboard", _root, 0f, 0f, DesignWidth, DesignHeight);
            _tabBodies[0] = body.gameObject;

            var topBtn = CreateGuildButton("RankFilterTop100", body, 950f, 418f, 132f, 48f,
                "guild_tab_selected", UiText.Get(UiTextIds.UI_RANKED_0080), 20f, ButtonGoldText, out _filterTopImg, out _filterTopLabel);
            topBtn.onClick.AddListener(() => SetLeaderboardMode(false));

            var selfBtn = CreateGuildButton("RankFilterSelf", body, 1090f, 418f, 132f, 48f,
                "guild_tab_normal", UiText.Get(UiTextIds.UI_RANKED_0081), 20f, JadeDark, out _filterSelfImg, out _filterSelfLabel);
            selfBtn.onClick.AddListener(() => SetLeaderboardMode(true));

            _rankRefreshBtn = CreateGuildButton("RankRefresh", body, 1618f, 418f, 118f, 48f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_BATTLE_0456), 20f, JadeDark, out _, out _);
            _rankRefreshBtn.onClick.AddListener(() => LeaderboardRefreshRequested?.Invoke());

            _rankStatusText = CreateLabel("RankStatus", body, 954f, 472f, 780f, 32f,
                UiText.Get(UiTextIds.UI_RANKED_0082), 19f, BronzeHint);

            for (int i = 0; i < 5; i++)
            {
                float y = 508f + i * 54f;
                var bg = CreateGuildArt("RankRow_" + i, body, 950f, y, 786f, 52f, "guild_row_normal");
                var rankTxt = CreateLabel("RankNo", bg.transform, 20f, 0f, 130f, 52f, "", 22f, JadeDark, bold: true);
                var nameTxt = CreateLabel("RankName", bg.transform, 160f, 0f, 410f, 52f, "", 22f, InkSecondary);
                var scoreTxt = CreateLabel("RankScore", bg.transform, 580f, 0f, 184f, 52f, "", 22f, JadeAccent,
                    TextAlignmentOptions.MidlineRight, bold: true);
                _rankRows.Add(new RankRowView { Root = bg.gameObject, Bg = bg, RankText = rankTxt, NameText = nameTxt, ScoreText = scoreTxt });
                bg.gameObject.SetActive(false);
            }

            // 固定本人行：采用已验收帮会高亮行（guild_row_self）
            var selfBg = CreateGuildArt("RankSelfRow", body, 950f, 799f, 786f, 72f, "guild_row_self");
            _selfRankText = CreateLabel("SelfRank", selfBg.transform, 22f, 0f, 170f, 72f, UiText.Get(UiTextIds.UI_RANKED_0077), 22f, JadeSelected, bold: true);
            _selfNameText = CreateLabel("SelfName", selfBg.transform, 200f, 0f, 320f, 72f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0050), 22f, JadeDark, bold: true);
            _selfScoreText = CreateLabel("SelfScore", selfBg.transform, 530f, 0f, 234f, 72f, UiText.Get(UiTextIds.UI_RANKED_0083), 22f, BronzeHint,
                TextAlignmentOptions.MidlineRight, bold: true);

            // 翻页栏
            _rankPrevBtn = CreateGuildButton("RankPrevPage", body, 950f, 888f, 128f, 48f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_CORELOOP_0296), 19f, JadeDark, out _, out _);
            _rankPrevBtn.onClick.AddListener(() => { if (_currentPage > 1) LeaderboardPageRequested?.Invoke(_currentPage - 1); });

            _rankPageText = CreateLabel("RankPageNo", body, 1100f, 888f, 490f, 48f,
                UiText.Get(UiTextIds.UI_RANKED_0084), 20f, InkMuted, TextAlignmentOptions.Center);

            _rankNextBtn = CreateGuildButton("RankNextPage", body, 1608f, 888f, 128f, 48f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_CORELOOP_0297), 19f, JadeDark, out _, out _);
            _rankNextBtn.onClick.AddListener(() => { if (_currentPage < _pageCount) LeaderboardPageRequested?.Invoke(_currentPage + 1); });
        }

        private void SetLeaderboardMode(bool around)
        {
            _aroundMode = around;
            if (_filterTopImg != null) _filterTopImg.sprite = LoadGuildApproved(around ? "guild_tab_normal" : "guild_tab_selected");
            if (_filterSelfImg != null) _filterSelfImg.sprite = LoadGuildApproved(around ? "guild_tab_selected" : "guild_tab_normal");
            _filterTopLabel.color = around ? JadeDark : ButtonGoldText;
            _filterSelfLabel.color = around ? ButtonGoldText : JadeDark;
            LeaderboardModeRequested?.Invoke(_aroundMode);
        }

        private void ClearRankRows()
        {
            foreach (var r in _rankRows) r.Root.SetActive(false);
        }

        private void BuildSeasonRecordTab()
        {
            var body = QdaoUguiFactory.CreateRect("TabSeasonRecord", _root, 0f, 0f, DesignWidth, DesignHeight);
            _tabBodies[1] = body.gameObject;

            // 本季摘要卡：采用帮会宣纸卡 + 表头栏
            var curCard = CreateGuildArt("SeasonCurrentCard", body, 950f, 428f, 786f, 136f, "guild_row_normal");
            CreateGuildArt("SeasonCurrentHeader", curCard.transform, 0f, 0f, 786f, 46f, "guild_table_header");
            _seasonTitleText = CreateLabel("SeasonCurTitle", curCard.transform, 28f, 6f, 730f, 36f,
                UiText.Get(UiTextIds.UI_RANKED_0085), 22f, JadeHeading, bold: true);
            _seasonStatsText = CreateLabel("SeasonCurStats", curCard.transform, 28f, 54f, 730f, 72f,
                "", 20f, InkSecondary, wrap: true);

            // 里程碑展示权益卡
            var rewardCard = CreateGuildArt("SeasonRewardCard", body, 950f, 580f, 786f, 176f, "guild_row_normal");
            CreateGuildArt("SeasonRewardHeader", rewardCard.transform, 0f, 0f, 786f, 44f, "guild_table_header");
            CreateLabel("SeasonRewardTitle", rewardCard.transform, 28f, 6f, 730f, 34f,
                UiText.Get(UiTextIds.UI_RANKED_0086), 20f, JadeHeading, bold: true);
            _rewardSummaryText = CreateLabel("SeasonRewardBody", rewardCard.transform, 28f, 50f, 730f, 118f,
                "", 18f, InkSecondary, wrap: true);

            // 宿敌账本与历届赛季榜首卡
            var pastCard = CreateGuildArt("PreviousSeasonsCard", body, 950f, 772f, 786f, 148f, "guild_row_normal");
            CreateGuildArt("PastSeasonsHeader", pastCard.transform, 0f, 0f, 786f, 42f, "guild_table_header");
            var rivalryHeaderIcon = SeasonEconomyUiArt.LoadRankedPlayV6Asset("icon_rivalry_crossed");
            float pastTitleX = 28f;
            if (rivalryHeaderIcon != null)
            {
                var rIcon = QdaoUguiFactory.CreateImage("PastSeasonsRivalryIcon", pastCard.transform, 20f, 9f, 24f, 24f, rivalryHeaderIcon, false);
                rIcon.preserveAspect = true;
                pastTitleX = 50f;
            }
            CreateLabel("PastSeasonsTitle", pastCard.transform, pastTitleX, 6f, 758f - pastTitleX, 32f,
                UiText.Get(UiTextIds.UI_RANKED_0087), 20f, JadeHeading, bold: true);
            _pastSeasonsText = CreateLabel("PastSeasonsBody", pastCard.transform, 28f, 48f, 730f, 94f,
                UiText.Get(UiTextIds.UI_RANKED_0088), 17f, InkMuted, wrap: true);

            body.gameObject.SetActive(false);
        }

        private void RenderSeasonRecord()
        {
            if (_profile == null || !_profile.HasSeason)
            {
                _seasonTitleText.text = UiText.Get(UiTextIds.UI_RANKED_0089);
                _seasonStatsText.text = UiText.Get(UiTextIds.UI_RANKED_0090);
                _rewardSummaryText.text = UiText.Get(UiTextIds.UI_RANKED_0091);
                _pastSeasonsText.text = UiText.Get(UiTextIds.UI_RANKED_0092);
                return;
            }

            var s = _profile.CurrentSeason;
            var p = _profile.CurrentProgress;
            string stateTag = s.State == RankedSeasonState.Settling ? UiText.Get(UiTextIds.UI_RANKED_0093)
                : s.State == RankedSeasonState.Closed ? UiText.Get(UiTextIds.UI_RANKED_0094) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121);
            string periodTag = FormatSeasonWindow(s.StartMs, s.EndMs);
            _seasonTitleText.text = UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT, s.SeasonName,
                string.IsNullOrEmpty(periodTag) ? s.SeasonKey : periodTag) + " · " + stateTag;
            if (p != null)
            {
                string tier = RankedFormatting.TierDisplayName(p.CurrentTier, p.Qualified);
                string peakTier = RankedFormatting.TierDisplayName(p.PeakTier, p.Qualified);
                string openSizes = FormatOpenTeamSizes(_profile.AllowedTeamSizes);
                _seasonStatsText.text =
                    UiText.Format(UiTextIds.UI_RANKED_0095,tier,RankedFormatting.FormatRating(p.RatingCenti),peakTier,RankedFormatting.FormatRating(p.PeakRatingCenti)) +
                    UiText.Format(UiTextIds.UI_RANKED_0096,p.ValidMatches,p.Wins,p.Losses,p.Draws,openSizes);
            }

            bool hasAvatar = _profile.HasEntitlement(RankedRewardKind.RankedRewardAvatarPattern);
            bool hasCard = _profile.HasEntitlement(RankedRewardKind.RankedRewardCardBackground);
            bool hasTalisman = _profile.HasEntitlement(RankedRewardKind.RankedRewardTalisman);
            bool hasWinTitle = _profile.HasEntitlement(RankedRewardKind.RankedRewardWinMilestone);
            bool hasRankHonor = _profile.HasEntitlement(RankedRewardKind.RankedRewardTierBadge)
                || _profile.HasEntitlement(RankedRewardKind.RankedRewardTierTitle);
            uint valid = p?.ValidMatches ?? 0u;
            uint winTarget = _profile.MilestoneWinMatches;
            uint wins = p?.Wins ?? 0u;
            _rewardSummaryText.text =
                UiText.Format(UiTextIds.UI_RANKED_0098,(hasAvatar ? UiText.Get(UiTextIds.UI_RANKED_0097) : $"{Math.Min(valid, 4u)}/4")) +
                UiText.Format(UiTextIds.UI_RANKED_0099,(hasCard ? UiText.Get(UiTextIds.UI_RANKED_0097) : $"{Math.Min(valid, 8u)}/8")) +
                UiText.Format(UiTextIds.UI_RANKED_0100,(hasTalisman ? UiText.Get(UiTextIds.UI_RANKED_0097) : $"{Math.Min(valid, 12u)}/12")) +
                UiText.Format(UiTextIds.UI_RANKED_0102,winTarget,(hasWinTitle ? UiText.Get(UiTextIds.UI_RANKED_0101) : $"{Math.Min(wins, winTarget)}/{winTarget}")) +
                UiText.Format(UiTextIds.UI_RANKED_0105,(hasRankHonor ? UiText.Get(UiTextIds.UI_RANKED_0103) : UiText.Get(UiTextIds.UI_RANKED_0104)));

            var lines = new List<string>(5);
            if (_profile.TopRivals != null && _profile.TopRivals.Count > 0)
            {
                var rivalParts = new List<string>(3);
                int rivalCount = Math.Min(_profile.TopRivals.Count, 3);
                for (int i = 0; i < rivalCount; i++)
                {
                    var r = _profile.TopRivals[i];
                    if (r == null || r.OpponentId == 0UL) continue;
                    string oppName = string.IsNullOrEmpty(r.OpponentName) ? UiText.Format(UiTextIds.UI_BATTLE_0228,r.OpponentId) : r.OpponentName;
                    bool canRevenge = r.LastOutcome == 2u || r.Losses > r.Wins;
                    rivalParts.Add(canRevenge
                        ? UiText.Format(UiTextIds.UI_RANKED_0106,oppName,r.Wins,r.Losses)
                        : UiText.Format(UiTextIds.UI_RANKED_0107,oppName,r.Wins,r.Losses));
                }
                if (rivalParts.Count > 0)
                    lines.Add(UiText.Get(UiTextIds.UI_RANKED_0108) + string.Join(" · ", rivalParts));
            }

            if (_profile.PastSeasons.Count == 0)
            {
                lines.Add(s.State == RankedSeasonState.Settling
                    ? UiText.Get(UiTextIds.UI_RANKED_0109)
                    : UiText.Get(UiTextIds.UI_RANKED_0110));
            }
            else
            {
                for (int i = 0; i < Math.Min(_profile.PastSeasons.Count, 2); i++)
                {
                    var ps = _profile.PastSeasons[i];
                    if (ps.State == RankedSeasonState.Settling)
                    {
                        lines.Add(UiText.Format(UiTextIds.UI_RANKED_0111,ps.SeasonName));
                    }
                    else if (ps.ChampionPlayerId != 0)
                    {
                        string champName = string.IsNullOrEmpty(ps.ChampionName) ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163,ps.ChampionPlayerId) : ps.ChampionName;
                        lines.Add(UiText.Format(UiTextIds.UI_RANKED_0112,ps.SeasonName,champName,RankedFormatting.FormatRating(ps.ChampionRatingCenti)));
                    }
                    else
                    {
                        lines.Add(UiText.Format(UiTextIds.UI_RANKED_0113,ps.SeasonName));
                    }
                }
                if (_profile.History.Count > 0)
                {
                    var last = _profile.History[0];
                    string rankStr = last.FinalRank > 0 ? UiText.Format(UiTextIds.UI_RANKED_0114,last.FinalRank) : UiText.Get(UiTextIds.UI_RANKED_0115);
                    lines.Add(UiText.Format(UiTextIds.UI_RANKED_0116,last.SeasonKey,RankedFormatting.TierDisplayName(last.CurrentTier, last.Qualified),rankStr));
                }
            }
            _pastSeasonsText.text = string.Join("\n", lines);
        }

        private void BuildCosmeticsTab()
        {
            var body = QdaoUguiFactory.CreateRect("TabCosmetics", _root, 0f, 0f, DesignWidth, DesignHeight);
            _tabBodies[2] = body.gameObject;

            // 顶部实景预览卡（真实玩家头像由 QdaoCharacterCatalog.LoadPortrait 绑定，严禁回退旧论剑错误人物素材）
            var previewCard = CreateGuildArt("NamePreviewCard", body, 950f, 428f, 786f, 123f, "guild_row_normal");
            _previewCardBg = CreateGuildArt("PreviewCardPattern", previewCard.transform, 16f, 12f, 754f, 99f, "guild_announcement");
            _previewCardBg.color = new Color(1f, 1f, 1f, 0.42f);
            _previewAvatar = QdaoUguiFactory.CreateImage("PreviewAvatar", previewCard.transform, 32f, 22f, 78f, 78f, null, false);
            _previewAvatar.preserveAspect = true;
            _previewAvatar.color = SeasonEconomyUiArt.BattleArenaJade;
            _previewAvatarGlyph = CreateLabel("PreviewAvatarGlyph", _previewAvatar.transform, 0f, 0f, 78f, 78f,
                UiText.Get(UiTextIds.UI_GAMEPLAY_0969), 32f, GoldCream, TextAlignmentOptions.Center, bold: true);
            var teamPortraitFrame = Resources.Load<Sprite>("UI/Ugui/TeamV2/portrait_frame");
            _previewFrame = teamPortraitFrame != null
                ? QdaoUguiFactory.CreateImage("PreviewFrame", previewCard.transform, 24f, 14f, 94f, 94f, teamPortraitFrame, false)
                : CreateArt("PreviewFrame", previewCard.transform, 24f, 14f, 94f, 94f, "frame-pattern", preserveAspect: true);
            _previewFrame.preserveAspect = true;
            _previewNameText = CreateLabel("PreviewPlayerName", previewCard.transform, 134f, 22f, 360f, 40f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0050), 26f, JadeDark, bold: true);
            var mailTalismanSprite = Resources.Load<Sprite>("UI/Ugui/MailV1/icon-talisman");
            _previewTalisman = mailTalismanSprite != null
                ? QdaoUguiFactory.CreateImage("PreviewTalisman", previewCard.transform, 496f, 28f, 28f, 28f, mailTalismanSprite, false)
                : CreateArt("PreviewTalisman", previewCard.transform, 496f, 28f, 28f, 28f, "talisman", preserveAspect: true);
            _previewTalisman.preserveAspect = true;
            _previewSubtitleText = CreateLabel("PreviewSubtitle", previewCard.transform, 134f, 66f, 610f, 36f,
                UiText.Get(UiTextIds.UI_RANKED_0117), 18f, InkMuted);

            Sprite[] approvedCosmeticIcons =
            {
                Resources.Load<Sprite>("UI/Ugui/WorldHudV3/icon_role") ?? teamPortraitFrame,
                Resources.Load<Sprite>("UI/Ugui/WorldHudV3/icon_cat_cultivation") ?? LoadGuildApproved("guild_badge_frame"),
                mailTalismanSprite,
                null
            };
            string[] iconKeys = { "frame-pattern", "namecard-pattern", "talisman", "rank-3" };
            string[] titles = { UiText.Get(UiTextIds.UI_RANKED_0118), UiText.Get(UiTextIds.UI_RANKED_0119), UiText.Get(UiTextIds.UI_RANKED_0120), UiText.Get(UiTextIds.UI_RANKED_0121) };
            string[] subs = { UiText.Get(UiTextIds.UI_RANKED_0122), UiText.Get(UiTextIds.UI_RANKED_0123), UiText.Get(UiTextIds.UI_RANKED_0124), UiText.Get(UiTextIds.UI_RANKED_0125) };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float rowY = 556f + i * 68f;
                var rowBg = CreateGuildArt("CosmeticRow_" + i, body, 950f, rowY, 786f, 62f, "guild_row_normal");
                var icon = approvedCosmeticIcons[i] != null
                    ? QdaoUguiFactory.CreateImage("CosmeticIcon_" + i, rowBg.transform, 18f, 8f, 46f, 46f, approvedCosmeticIcons[i], false)
                    : CreateArt("CosmeticIcon_" + i, rowBg.transform, 18f, 8f, 46f, 46f, iconKeys[i], preserveAspect: true);
                icon.preserveAspect = true;
                var title = CreateLabel("CosmeticTitle_" + i, rowBg.transform, 78f, 6f, 480f, 28f, titles[i], 20f, JadeDark, bold: true);
                var sub = CreateLabel("CosmeticSub_" + i, rowBg.transform, 78f, 34f, 480f, 24f, subs[i], 16f, InkMuted);

                var btn = CreateGuildButton("CosmeticAction_" + i, rowBg.transform, 598f, 9f, 160f, 44f,
                    "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0126), 18f, JadeDark, out var btnImg, out var btnLabel);
                btn.onClick.AddListener(() => OnCosmeticActionClicked(idx));
                _cosmeticRows[i] = new CosmeticRowView
                {
                    RowBg = rowBg, Icon = icon, Title = title, Sub = sub,
                    ActionBtn = btn, ActionBg = btnImg, ActionLabel = btnLabel,
                };
            }

            // 季末荣誉三卡（云章 / 天枢 / 无双，与上方 4 项永久展示外观分区展示，数据完全取自权威档案）
            CreateLabel("SeasonHonorHeading", body, 954f, 830f, 774f, 24f,
                UiText.Get(UiTextIds.UI_RANKED_0127), 17f, JadeHeading, bold: true);
            string[] honorTitles = { UiText.Get(UiTextIds.UI_RANKED_0128), UiText.Get(UiTextIds.UI_RANKED_0129), UiText.Get(UiTextIds.UI_RANKED_0130) };
            string[] honorIcons = { "rank-3", "rank-4", "rank-5" };
            for (int i = 0; i < 3; i++)
            {
                float cardX = 950f + i * 266f;
                var hBg = CreateGuildArt("SeasonHonorCard_" + i, body, cardX, 856f, 254f, 64f, "guild_row_normal");
                CreateArt("SeasonHonorIcon_" + i, hBg.transform, 8f, 10f, 44f, 44f, honorIcons[i], preserveAspect: true);
                CreateLabel("SeasonHonorTitle_" + i, hBg.transform, 58f, 8f, 188f, 24f, honorTitles[i] + UiText.Get(UiTextIds.UI_RANKED_0131), 18f, JadeDark, bold: true);
                _seasonHonorStatus[i] = CreateLabel("SeasonHonorSub_" + i, hBg.transform, 58f, 34f, 188f, 22f,
                    UiText.Get(UiTextIds.UI_RANKED_0132), 15f, InkMuted);
            }

            _cosmeticStatusText = CreateLabel("CosmeticStatus", body, 954f, 924f, 774f, 30f,
                "", 17f, BronzeHint);

            body.gameObject.SetActive(false);
        }

        private void RenderCosmetics(bool saving, string statusText)
        {
            _previewNameText.text = _playerName;
            _cosmeticStatusText.text = statusText ?? string.Empty;
            var loadout = _profile?.CosmeticLoadout ?? new RankedCosmeticLoadout();

            _previewAvatar.sprite = _portraitOverride;
            _previewAvatar.color = _portraitOverride != null ? Color.white : SeasonEconomyUiArt.BattleArenaJade;
            if (_previewAvatarGlyph != null)
            {
                _previewAvatarGlyph.gameObject.SetActive(_portraitOverride == null);
                if (_portraitOverride == null)
                    _previewAvatarGlyph.text = !string.IsNullOrEmpty(_playerName) ? _playerName.Substring(0, 1) : UiText.Get(UiTextIds.UI_GAMEPLAY_0969);
            }

            var avatarEnt = _profile?.FindEntitlement(RankedRewardKind.RankedRewardAvatarPattern);
            var cardEnt = _profile?.FindEntitlement(RankedRewardKind.RankedRewardCardBackground);
            var talismanEnt = _profile?.FindEntitlement(RankedRewardKind.RankedRewardTalisman);
            var titleEnt = _profile?.FindEntitlement(RankedRewardKind.RankedRewardWinMilestone)
                ?? _profile?.FindEntitlement(RankedRewardKind.RankedRewardTierTitle);

            bool avatarEquipped = avatarEnt != null && !string.IsNullOrEmpty(loadout.EquippedAvatarPatternCode);
            bool cardEquipped = cardEnt != null && !string.IsNullOrEmpty(loadout.EquippedCardBgCode);
            bool talismanEquipped = talismanEnt != null && !string.IsNullOrEmpty(loadout.EquippedTalismanCode) && !loadout.HideTalisman;
            bool titleEquipped = titleEnt != null && !string.IsNullOrEmpty(loadout.EquippedTitleCode);

            _previewFrame.gameObject.SetActive(avatarEquipped);
            _previewCardBg.gameObject.SetActive(cardEquipped);
            _previewTalisman.gameObject.SetActive(talismanEquipped);
            _previewSubtitleText.text = titleEquipped
                ? UiText.Format(UiTextIds.UI_RANKED_0133,RankedFormatting.RewardKindName(titleEnt.Kind))
                : UiText.Get(UiTextIds.UI_RANKED_0134);

            UpdateCosmeticRow(0, avatarEnt != null, avatarEquipped, saving,
                avatarEquipped ? UiText.Get(UiTextIds.UI_RANKED_0135) : UiText.Get(UiTextIds.UI_GUILD_0409), UiText.Get(UiTextIds.UI_RANKED_0136));
            UpdateCosmeticRow(1, cardEnt != null, cardEquipped, saving,
                cardEquipped ? UiText.Get(UiTextIds.UI_RANKED_0135) : UiText.Get(UiTextIds.UI_GUILD_0409), UiText.Get(UiTextIds.UI_RANKED_0137));
            UpdateCosmeticRow(2, talismanEnt != null, talismanEquipped, saving,
                talismanEquipped ? UiText.Get(UiTextIds.UI_RANKED_0138) : UiText.Get(UiTextIds.UI_RANKED_0139), UiText.Get(UiTextIds.UI_RANKED_0140));
            uint winTarget = _profile?.MilestoneWinMatches ?? RankedFormatting.DefaultMilestoneWinMatches;
            UpdateCosmeticRow(3, titleEnt != null, titleEquipped, saving,
                titleEquipped ? UiText.Get(UiTextIds.UI_RANKED_0141) : UiText.Get(UiTextIds.UI_RANKED_0142), UiText.Format(UiTextIds.UI_RANKED_0143,winTarget));

            bool hasTierHonor = _profile?.HasEntitlement(RankedRewardKind.RankedRewardTierBadge) == true
                || _profile?.HasEntitlement(RankedRewardKind.RankedRewardTierTitle) == true;
            var curTier = _profile?.CurrentProgress?.CurrentTier ?? RankedTier.Unspecified;
            var requiredTiers = new[] { RankedTier.Yunzhang, RankedTier.Tianshu, RankedTier.Wushuang };
            for (int i = 0; i < 3; i++)
            {
                if (_seasonHonorStatus[i] == null) continue;
                bool reachedNow = _profile?.CurrentProgress?.Qualified == true && curTier >= requiredTiers[i];
                _seasonHonorStatus[i].text = hasTierHonor && reachedNow
                    ? UiText.Get(UiTextIds.UI_RANKED_0144)
                    : reachedNow ? UiText.Get(UiTextIds.UI_RANKED_0145) : UiText.Get(UiTextIds.UI_RANKED_0146);
                _seasonHonorStatus[i].color = reachedNow ? JadeAccent : InkMuted;
            }
        }

        private void UpdateCosmeticRow(int idx, bool owned, bool active, bool saving, string ownedLabel, string lockedLabel)
        {
            var row = _cosmeticRows[idx];
            row.RowBg.sprite = LoadGuildApproved(owned ? "guild_row_self" : "guild_row_normal");
            row.ActionBg.sprite = LoadGuildApproved(active ? "guild_button_primary" : "guild_button_secondary");
            row.ActionLabel.text = saving ? UiText.Get(UiTextIds.UI_GAMEPLAY_0640) : (owned ? ownedLabel : lockedLabel);
            row.ActionLabel.color = active ? ButtonGoldText : (owned ? JadeDark : InkMuted);
            row.ActionBtn.interactable = owned && !saving;
        }

        private void OnCosmeticActionClicked(int idx)
        {
            if (_profile == null) return;
            var next = _profile.CosmeticLoadout?.Clone() ?? new RankedCosmeticLoadout();
            if (idx == 0)
            {
                var ent = _profile.FindEntitlement(RankedRewardKind.RankedRewardAvatarPattern);
                if (ent == null) return;
                next.EquippedAvatarPatternCode = string.IsNullOrEmpty(next.EquippedAvatarPatternCode) ? ent.ItemCode : string.Empty;
            }
            else if (idx == 1)
            {
                var ent = _profile.FindEntitlement(RankedRewardKind.RankedRewardCardBackground);
                if (ent == null) return;
                next.EquippedCardBgCode = string.IsNullOrEmpty(next.EquippedCardBgCode) ? ent.ItemCode : string.Empty;
            }
            else if (idx == 2)
            {
                var ent = _profile.FindEntitlement(RankedRewardKind.RankedRewardTalisman);
                if (ent == null) return;
                if (string.IsNullOrEmpty(next.EquippedTalismanCode))
                {
                    next.EquippedTalismanCode = ent.ItemCode;
                    next.HideTalisman = false;
                }
                else
                {
                    next.HideTalisman = !next.HideTalisman;
                }
            }
            else if (idx == 3)
            {
                var ent = _profile.FindEntitlement(RankedRewardKind.RankedRewardWinMilestone)
                    ?? _profile.FindEntitlement(RankedRewardKind.RankedRewardTierTitle);
                if (ent == null) return;
                next.EquippedTitleCode = string.IsNullOrEmpty(next.EquippedTitleCode) ? ent.ItemCode : string.Empty;
            }
            CosmeticUpdateRequested?.Invoke(next);
        }

        private void BuildFeaturedBuildsTab()
        {
            var body = QdaoUguiFactory.CreateRect("TabFeaturedBuilds", _root, 0f, 0f, DesignWidth, DesignHeight);
            _tabBodies[3] = body.gameObject;

            _subTabMetaBtn = CreateGuildButton("FeaturedSubTabMeta", body, 963f, 412f, 168f, 32f,
                "guild_tab_selected", UiText.Get(UiTextIds.GAME_UNDERDOG_RANKED_TAB_META), 15f, ButtonGoldText,
                out _subTabMetaImg, out _subTabMetaLabel);
            _subTabMetaBtn.onClick.AddListener(() =>
            {
                if (!_underdogSubMode) return;
                _underdogSubMode = false;
                _featuredPageIndex = 0;
                RenderFeaturedBuilds();
            });

            _subTabUnderdogBtn = CreateGuildButton("FeaturedSubTabUnderdog", body, 1139f, 412f, 168f, 32f,
                "guild_tab_normal", UiText.Get(UiTextIds.GAME_UNDERDOG_RANKED_TAB_UNDERDOG), 15f, InkSecondary,
                out _subTabUnderdogImg, out _subTabUnderdogLabel);
            _subTabUnderdogBtn.onClick.AddListener(() =>
            {
                if (_underdogSubMode) return;
                _underdogSubMode = true;
                _featuredPageIndex = 0;
                RenderFeaturedBuilds();
            });

            _featuredStatusText = CreateLabel("FeaturedStatus", body, 1318f, 414f, 405f, 28f,
                DefaultFeaturedStatus, 15f, BronzeHint);
            _featuredStatusText.enableAutoSizing = true;
            _featuredStatusText.fontSizeMin = 11f;
            _featuredStatusText.fontSizeMax = 15f;

            // V7 擂台直播横幅（760×76 三段 [50,50] 纯净玉绿底板，无烘焙按钮槽；图标 (42,20,36×36)、文字 (92,16,340×44)、右侧三独立按钮 x=440..706）
            var liveBannerSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("live_ranked_spectate_banner");
            var liveIconSprite = SeasonEconomyUiArt.LoadRankedPlayV7Asset("icon_live_spectate");
            _liveBannerHasArt = liveBannerSprite != null;
            var liveBg = QdaoUguiFactory.CreateImage("LiveRankedSpectateBanner", body, 963f, 448f, 760f, 76f,
                _liveBannerHasArt ? liveBannerSprite : LoadGuildApproved("guild_row_self"), false);
            liveBg.type = liveBg.sprite != null && liveBg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            liveBg.pixelsPerUnitMultiplier = 1f;
            if (liveBg.sprite == null) liveBg.color = SeasonEconomyUiArt.BattleArenaJadeLight;

            if (liveIconSprite != null)
            {
                float iconX = _liveBannerHasArt ? 42f : 16f;
                var liveIcon = QdaoUguiFactory.CreateImage("LiveSpectateIcon", liveBg.transform, iconX, 20f, 36f, 36f, liveIconSprite, false);
                liveIcon.preserveAspect = true;
            }
            float liveTextX = _liveBannerHasArt
                ? (liveIconSprite != null ? 92f : 56f)
                : (liveIconSprite != null ? 60f : 20f);
            float liveTextW = (_liveBannerHasArt ? 432f : 474f) - liveTextX;
            _liveBannerTitle = CreateLabel("LiveBannerTitle", liveBg.transform, liveTextX, 12f, liveTextW, 25f,
                UiText.Get(UiTextIds.UI_RANKED_0147), 17f, _liveBannerHasArt ? ButtonGoldText : JadeDark, bold: true);
            _liveBannerTitle.enableAutoSizing = true;
            _liveBannerTitle.fontSizeMin = 12f;
            _liveBannerTitle.fontSizeMax = 17f;

            _liveBannerBody = CreateLabel("LiveBannerBody", liveBg.transform, liveTextX, 40f, liveTextW, 24f,
                UiText.Get(UiTextIds.UI_RANKED_0148), 15f, _liveBannerHasArt ? GoldSoft : InkSecondary);
            _liveBannerBody.enableAutoSizing = true;
            _liveBannerBody.fontSizeMin = 11f;
            _liveBannerBody.fontSizeMax = 15f;

            float cycleX = _liveBannerHasArt ? 440f : 480f;
            float refreshX = _liveBannerHasArt ? 524f : 564f;
            float watchX = _liveBannerHasArt ? 596f : 638f;
            float btnY = _liveBannerHasArt ? 18f : 19f;
            float btnH = _liveBannerHasArt ? 40f : 38f;
            _liveCycleBtn = CreateGuildButton("LiveCycleBtn", liveBg.transform, cycleX, btnY, 78f, btnH,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0149), 16f, JadeDark, out _, out _liveCycleLabel);
            _liveRefreshBtn = CreateGuildButton("LiveRefreshBtn", liveBg.transform, refreshX, btnY, 66f, btnH,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_BATTLE_0456), 16f, JadeDark, out _, out _);
            _liveWatchBtn = CreateGuildButton("LiveWatchBtn", liveBg.transform, watchX, btnY, _liveBannerHasArt ? 110f : 106f, btnH,
                "guild_button_primary", UiText.Get(UiTextIds.UI_RANKED_0150), 16f, ButtonGoldText, out _, out _liveWatchLabel);
            _liveCycleBtn.onClick.AddListener(() =>
            {
                if (_liveRankedMatches.Count > 1)
                {
                    _liveRankedIndex = (_liveRankedIndex + 1) % _liveRankedMatches.Count;
                    RefreshLiveBannerView();
                }
            });
            _liveCycleBtn.interactable = false;
            _liveCycleBtn.gameObject.SetActive(false);

            _liveRefreshBtn.onClick.AddListener(() => RefreshLiveRankedRequested?.Invoke());

            _liveWatchBtn.onClick.AddListener(() =>
            {
                if (_liveRankedMatches.Count == 0) return;
                int idx = Mathf.Clamp(_liveRankedIndex, 0, _liveRankedMatches.Count - 1);
                ulong bid = _liveRankedMatches[idx].BattleId;
                if (bid != 0UL) WatchLiveRankedRequested?.Invoke(bid);
            });
            _liveWatchBtn.interactable = false;

            _featuredEmptyText = CreateLabel("FeaturedEmpty", body, 974f, 630f, 738f, 120f,
                UiText.Get(UiTextIds.UI_RANKED_0151),
                20f, InkMuted, TextAlignmentOptions.Center, wrap: true);

            var cardSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("featured_build_card_base");
            var replayIconSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("icon_featured_replay");
            var copyIconSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("icon_copy_build");

            for (int i = 0; i < FeaturedCardsPerPage; i++)
            {
                float y = 532f + i * 126f;
                bool hasCardArt = cardSprite != null;
                var bg = QdaoUguiFactory.CreateImage("FeaturedBuildCard_" + i, body, 963f, y, 760f, 120f,
                    hasCardArt ? cardSprite : LoadGuildApproved("guild_row_normal"), false);
                bg.type = Image.Type.Simple;
                if (bg.sprite == null) bg.color = SeasonEconomyUiArt.BattleArenaPaper;

                // 严格对齐 featured_build_card_base.png 左列信息安全区（x=28..558）与右侧双按钮槽（x=591..741, y=15..53 / 67..105）
                float infoX = hasCardArt ? 28f : 18f;
                float infoW = hasCardArt ? 530f : 548f;
                var title = CreateLabel("FeaturedTitle_" + i, bg.transform, infoX, 10f, infoW, 30f, "", 19f, JadeDark, bold: true);
                title.enableAutoSizing = true;
                title.fontSizeMin = 13f;
                title.fontSizeMax = 19f;

                var loadout = CreateLabel("FeaturedLoadout_" + i, bg.transform, infoX, 45f, infoW, 30f, "", 17f, JadeAccent, bold: true);
                loadout.enableAutoSizing = true;
                loadout.fontSizeMin = 13f;
                loadout.fontSizeMax = 17f;

                var skills = CreateLabel("FeaturedSkills_" + i, bg.transform, infoX, 80f, infoW, 30f, "", 16f, InkSecondary);
                skills.enableAutoSizing = true;
                skills.fontSizeMin = 12f;
                skills.fontSizeMax = 16f;

                Button replayBtn;
                TMP_Text replayLbl;
                if (hasCardArt)
                {
                    // 卡片底图已在 [591, 15, 150, 38] 绘好上槽金边宣纸按钮，用透明点击层叠图标与字，杜绝双框重叠
                    replayBtn = QdaoUguiFactory.CreateHitButton("FeaturedReplayBtn_" + i, bg.transform, 591f, 15f, 150f, 38f);
                    replayLbl = CreateLabel("FeaturedReplayBtn_" + i + "_Label", replayBtn.transform, 8f, 0f, 134f, 38f,
                        UiText.Get(UiTextIds.UI_RANKED_0152), 18f, JadeDark, TextAlignmentOptions.Center, bold: true);
                    replayLbl.enableAutoSizing = true;
                    replayLbl.fontSizeMin = 13f;
                    replayLbl.fontSizeMax = 18f;
                }
                else
                {
                    replayBtn = CreateGuildButton("FeaturedReplayBtn_" + i, bg.transform, 591f, 15f, 150f, 38f,
                        "guild_button_secondary", UiText.Get(UiTextIds.UI_RANKED_0152), 18f, JadeDark, out _, out replayLbl);
                }
                AttachSmallButtonIcon(replayBtn.transform, replayLbl, "ReplayIcon_" + i, replayIconSprite, 150f, 38f);

                var copyBtn = CreateGuildButton("FeaturedCopyBtn_" + i, bg.transform, 591f, 67f, 150f, 38f,
                    "guild_button_primary", UiText.Get(UiTextIds.UI_RANKED_0153), 18f, ButtonGoldText, out _, out var copyLbl);
                AttachSmallButtonIcon(copyBtn.transform, copyLbl, "CopyIcon_" + i, copyIconSprite, 150f, 38f);

                var row = new FeaturedBuildRowView
                {
                    Root = bg.gameObject,
                    Bg = bg,
                    TitleText = title,
                    LoadoutText = loadout,
                    SkillsText = skills,
                    ReplayBtn = replayBtn,
                    CopyBtn = copyBtn,
                };
                replayBtn.onClick.AddListener(() =>
                {
                    if (row.BoundUnderdog != null && row.BoundUnderdog.BattleId != 0UL)
                        WatchFeaturedReplayRequested?.Invoke(row.BoundUnderdog.BattleId);
                    else if (row.BoundBuild != null && row.BoundBuild.FeaturedBattleId != 0UL)
                        WatchFeaturedReplayRequested?.Invoke(row.BoundBuild.FeaturedBattleId);
                });
                copyBtn.onClick.AddListener(() =>
                {
                    if (row.BoundUnderdog != null)
                        ApplyUnderdogBattleBuildRequested?.Invoke(row.BoundUnderdog);
                    else if (row.BoundBuild != null)
                        ApplyFeaturedBuildRequested?.Invoke(row.BoundBuild);
                });
                bg.gameObject.SetActive(false);
                _featuredRows[i] = row;
            }

            // 热门流派分页栏（每页 3 张，完整覆盖 Top 5 流派，y=914..952）
            var pager = QdaoUguiFactory.CreateRect("FeaturedBuildsPager", body, 963f, 914f, 760f, 38f);
            _featuredPagerRoot = pager.gameObject;
            _featuredPrevBtn = CreateGuildButton("FeaturedPrevPage", pager, 0f, 0f, 112f, 36f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_CORELOOP_0296), 16f, JadeDark, out _, out _);
            _featuredPrevBtn.onClick.AddListener(() =>
            {
                if (_featuredPageIndex > 0) { _featuredPageIndex--; RenderFeaturedBuilds(); }
            });
            _featuredPageText = CreateLabel("FeaturedPageText", pager, 120f, 0f, 520f, 36f,
                UiText.Get(UiTextIds.UI_RANKED_0084), 17f, InkMuted, TextAlignmentOptions.Center);
            _featuredNextBtn = CreateGuildButton("FeaturedNextPage", pager, 648f, 0f, 112f, 36f,
                "guild_button_secondary", UiText.Get(UiTextIds.UI_CORELOOP_0297), 16f, JadeDark, out _, out _);
            _featuredNextBtn.onClick.AddListener(() =>
            {
                int total = _underdogSubMode
                    ? (_profile?.UnderdogBattles?.Count ?? 0)
                    : (_profile?.FeaturedBuilds?.Count ?? 0);
                int maxPage = Math.Max(0, (total - 1) / FeaturedCardsPerPage);
                if (_featuredPageIndex < maxPage) { _featuredPageIndex++; RenderFeaturedBuilds(); }
            });
            _featuredPagerRoot.SetActive(false);

            body.gameObject.SetActive(false);
        }

        public void RenderLiveRankedMatches(IReadOnlyList<BattleWatchSummary> liveMatches, bool loading = false)
        {
            if (loading)
            {
                if (_liveBannerTitle != null) _liveBannerTitle.text = UiText.Get(UiTextIds.UI_RANKED_0147);
                if (_liveBannerBody != null) _liveBannerBody.text = UiText.Get(UiTextIds.UI_RANKED_0154);
                ApplyLiveButtonStates(canWatch: false, canCycle: false);
                return;
            }
            _liveRankedMatches.Clear();
            if (liveMatches != null)
            {
                for (int i = 0; i < liveMatches.Count; i++)
                {
                    if (liveMatches[i] != null && liveMatches[i].BattleId != 0UL)
                        _liveRankedMatches.Add(liveMatches[i]);
                }
            }
            if (_liveRankedIndex >= _liveRankedMatches.Count) _liveRankedIndex = 0;
            RefreshLiveBannerView();
        }

        private void RefreshLiveBannerView()
        {
            if (_liveBannerTitle == null || _liveBannerBody == null) return;
            if (_liveRankedMatches.Count == 0)
            {
                _liveBannerTitle.text = UiText.Get(UiTextIds.UI_RANKED_0147);
                _liveBannerBody.text = UiText.Get(UiTextIds.UI_RANKED_0155);
                ApplyLiveButtonStates(canWatch: false, canCycle: false);
                return;
            }
            int idx = Mathf.Clamp(_liveRankedIndex, 0, _liveRankedMatches.Count - 1);
            var current = _liveRankedMatches[idx];
            _liveBannerTitle.text = _liveRankedMatches.Count > 1
                ? UiText.Format(UiTextIds.UI_RANKED_0156,idx + 1,_liveRankedMatches.Count)
                : UiText.Get(UiTextIds.UI_RANKED_0157);
            _liveBannerBody.text = RankedFormatting.FormatLiveRankedMatchSummary(current);
            ApplyLiveButtonStates(canWatch: true, canCycle: _liveRankedMatches.Count > 1);
        }

        private void ApplyLiveButtonStates(bool canWatch, bool canCycle)
        {
            if (_liveWatchBtn != null) _liveWatchBtn.interactable = canWatch;
            if (_liveWatchLabel != null)
                _liveWatchLabel.color = canWatch ? ButtonGoldText : new Color(0.82f, 0.78f, 0.68f, 0.58f);
            if (_liveCycleBtn != null)
            {
                _liveCycleBtn.interactable = canCycle;
                _liveCycleBtn.gameObject.SetActive(canCycle);
            }
            if (_liveCycleLabel != null)
                _liveCycleLabel.color = canCycle ? JadeDark : InkMuted;
        }

        private static void AttachSmallButtonIcon(Transform btnTransform, TMP_Text label, string iconName,
            Sprite iconSprite, float btnWidth, float btnHeight)
        {
            if (iconSprite == null) return;
            const float iconSize = 24f;
            float iconY = Mathf.Max(0f, (btnHeight - iconSize) * 0.5f);
            var icon = QdaoUguiFactory.CreateImage(iconName, btnTransform, 10f, iconY, iconSize, iconSize, iconSprite, false);
            icon.preserveAspect = true;
            if (label != null && label.rectTransform != null)
            {
                var rt = label.rectTransform;
                rt.anchoredPosition = new Vector2(36f, 0f);
                rt.sizeDelta = new Vector2(Mathf.Max(60f, btnWidth - 44f), btnHeight);
            }
        }

        private void RenderFeaturedBuilds()
        {
            if (_subTabMetaImg != null)
                _subTabMetaImg.sprite = LoadGuildApproved(!_underdogSubMode ? "guild_tab_selected" : "guild_tab_normal");
            if (_subTabMetaLabel != null)
                _subTabMetaLabel.color = !_underdogSubMode ? ButtonGoldText : InkSecondary;
            if (_subTabUnderdogImg != null)
                _subTabUnderdogImg.sprite = LoadGuildApproved(_underdogSubMode ? "guild_tab_selected" : "guild_tab_normal");
            if (_subTabUnderdogLabel != null)
                _subTabUnderdogLabel.color = _underdogSubMode ? ButtonGoldText : InkSecondary;

            if (_underdogSubMode)
            {
                RenderUnderdogBattles();
                return;
            }

            var builds = _profile?.FeaturedBuilds;
            int total = builds != null ? builds.Count : 0;
            if (_featuredEmptyText != null)
            {
                _featuredEmptyText.text = UiText.Get(UiTextIds.UI_RANKED_0151);
                _featuredEmptyText.gameObject.SetActive(total == 0);
            }

            int pageCount = total > 0 ? ((total + FeaturedCardsPerPage - 1) / FeaturedCardsPerPage) : 1;
            if (_featuredPageIndex >= pageCount) _featuredPageIndex = Math.Max(0, pageCount - 1);
            int startIdx = _featuredPageIndex * FeaturedCardsPerPage;

            if (_featuredPagerRoot != null)
            {
                _featuredPagerRoot.SetActive(total > FeaturedCardsPerPage);
                if (_featuredPageText != null) _featuredPageText.text = UiText.Format(UiTextIds.UI_RANKED_0158,_featuredPageIndex + 1,pageCount,total);
                if (_featuredPrevBtn != null) _featuredPrevBtn.interactable = _featuredPageIndex > 0;
                if (_featuredNextBtn != null) _featuredNextBtn.interactable = _featuredPageIndex + 1 < pageCount;
            }

            for (int i = 0; i < FeaturedCardsPerPage; i++)
            {
                var row = _featuredRows[i];
                if (row == null) continue;
                int dataIdx = startIdx + i;
                if (dataIdx >= total || builds[dataIdx] == null)
                {
                    row.BoundBuild = null;
                    row.BoundUnderdog = null;
                    row.Root.SetActive(false);
                    continue;
                }

                var b = builds[dataIdx];
                row.BoundBuild = b;
                row.BoundUnderdog = null;
                row.Root.SetActive(true);

                string playerLabel = !string.IsNullOrEmpty(b.FeaturedPlayerName)
                    ? b.FeaturedPlayerName
                    : (b.FeaturedPlayerId != 0UL ? UiText.Format(UiTextIds.UI_BATTLE_0228,b.FeaturedPlayerId) : UiText.Get(UiTextIds.UI_RANKED_0159));
                string scaleTag = b.FeaturedTeamSize >= 1u && b.FeaturedTeamSize <= 5u
                    ? $"{b.FeaturedTeamSize}V{b.FeaturedTeamSize}"
                    : UiText.Get(UiTextIds.UI_RANKED_0160);
                string winRate = RankedFormatting.FormatWinRatePercent(b.Wins, b.Appearances);
                row.TitleText.text = UiText.Format(UiTextIds.UI_RANKED_0161,dataIdx + 1,winRate,b.Wins,b.Appearances,RankedFormatting.FormatRating(b.FeaturedRatingCenti),scaleTag,playerLabel);

                string sealName = b.SeasonSealId != 0u
                    ? (SeasonSealTableManager.Instance?.FindById(b.SeasonSealId)?.Name ?? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0057,b.SeasonSealId))
                    : UiText.Get(UiTextIds.UI_RANKED_0162);
                string petName = b.StarterPetTableId != 0u
                    ? (PetTableManager.Instance?.FindById(b.StarterPetTableId)?.Name ?? UiText.Format(UiTextIds.GAME_CORELOOP_0389,b.StarterPetTableId))
                    : UiText.Get(UiTextIds.UI_RANKED_0163);
                row.LoadoutText.text = UiText.Format(UiTextIds.UI_RANKED_0164,sealName,petName);

                if (b.CoreSkillIds.Count > 0)
                {
                    var skillNames = new List<string>(b.CoreSkillIds.Count);
                    for (int s = 0; s < b.CoreSkillIds.Count && s < 4; s++)
                    {
                        uint sid = b.CoreSkillIds[s];
                        if (sid == 0u) continue;
                        string sn = SkillTableManager.Instance?.FindById(sid)?.Name;
                        skillNames.Add(string.IsNullOrWhiteSpace(sn) ? UiText.Format(UiTextIds.GAME_BATTLE_0169,sid) : sn);
                    }
                    row.SkillsText.text = skillNames.Count > 0
                        ? UiText.Get(UiTextIds.UI_RANKED_0165) + string.Join(" / ", skillNames)
                        : UiText.Get(UiTextIds.UI_RANKED_0166);
                }
                else
                {
                    row.SkillsText.text = UiText.Get(UiTextIds.UI_RANKED_0166);
                }

                row.ReplayBtn.interactable = b.FeaturedBattleId != 0UL;
                row.CopyBtn.interactable = b.SeasonSealId != 0u || b.StarterPetTableId != 0u;
            }
        }

        private void RenderUnderdogBattles()
        {
            var list = _profile?.UnderdogBattles;
            int total = list != null ? list.Count : 0;
            if (_featuredEmptyText != null)
            {
                _featuredEmptyText.text = UiText.Get(UiTextIds.GAME_UNDERDOG_RANKED_EMPTY);
                _featuredEmptyText.gameObject.SetActive(total == 0);
            }

            int pageCount = total > 0 ? ((total + FeaturedCardsPerPage - 1) / FeaturedCardsPerPage) : 1;
            if (_featuredPageIndex >= pageCount) _featuredPageIndex = Math.Max(0, pageCount - 1);
            int startIdx = _featuredPageIndex * FeaturedCardsPerPage;

            if (_featuredPagerRoot != null)
            {
                _featuredPagerRoot.SetActive(total > FeaturedCardsPerPage);
                if (_featuredPageText != null) _featuredPageText.text = UiText.Format(UiTextIds.UI_RANKED_0158, _featuredPageIndex + 1, pageCount, total);
                if (_featuredPrevBtn != null) _featuredPrevBtn.interactable = _featuredPageIndex > 0;
                if (_featuredNextBtn != null) _featuredNextBtn.interactable = _featuredPageIndex + 1 < pageCount;
            }

            for (int i = 0; i < FeaturedCardsPerPage; i++)
            {
                var row = _featuredRows[i];
                if (row == null) continue;
                int dataIdx = startIdx + i;
                if (dataIdx >= total || list[dataIdx] == null)
                {
                    row.BoundBuild = null;
                    row.BoundUnderdog = null;
                    row.Root.SetActive(false);
                    continue;
                }

                var u = list[dataIdx];
                row.BoundBuild = null;
                row.BoundUnderdog = u;
                row.Root.SetActive(true);

                string playerLabel = !string.IsNullOrEmpty(u.WinnerPlayerName)
                    ? u.WinnerPlayerName
                    : (u.WinnerPlayerId != 0UL ? UiText.Format(UiTextIds.UI_BATTLE_0228, u.WinnerPlayerId) : UiText.Get(UiTextIds.UI_RANKED_0159));
                uint size = u.TeamSize >= 1u && u.TeamSize <= 5u ? u.TeamSize : 1u;
                string head = UiText.Format(UiTextIds.GAME_UNDERDOG_RANKED_CARD_FMT, u.UnderdogDeficitPct, size, u.TotalRounds);
                row.TitleText.text = "#" + (dataIdx + 1).ToString(CultureInfo.InvariantCulture) + " " + head + " · " + playerLabel
                    + " (" + RankedFormatting.FormatRating(u.WinnerRatingCenti) + ")";

                string formationName = WuxingExpansionModels.FormationName(u.FormationId);
                string sealName = u.SeasonSealId != 0u
                    ? (SeasonSealTableManager.Instance?.FindById(u.SeasonSealId)?.Name ?? UiText.Format(UiTextIds.GAME_TRIALJOURNAL_0057, u.SeasonSealId))
                    : UiText.Get(UiTextIds.UI_RANKED_0162);
                string petName = u.StarterPetTableId != 0u
                    ? (PetTableManager.Instance?.FindById(u.StarterPetTableId)?.Name ?? UiText.Format(UiTextIds.GAME_CORELOOP_0389, u.StarterPetTableId))
                    : UiText.Get(UiTextIds.UI_RANKED_0163);
                row.LoadoutText.text = formationName + " · " + UiText.Format(UiTextIds.UI_RANKED_0164, sealName, petName);

                if (u.CoreSkillIds.Count > 0)
                {
                    var skillNames = new List<string>(u.CoreSkillIds.Count);
                    for (int s = 0; s < u.CoreSkillIds.Count && s < 4; s++)
                    {
                        uint sid = u.CoreSkillIds[s];
                        if (sid == 0u) continue;
                        string sn = SkillTableManager.Instance?.FindById(sid)?.Name;
                        skillNames.Add(string.IsNullOrWhiteSpace(sn) ? UiText.Format(UiTextIds.GAME_BATTLE_0169, sid) : sn);
                    }
                    row.SkillsText.text = skillNames.Count > 0
                        ? UiText.Get(UiTextIds.UI_RANKED_0165) + string.Join(" / ", skillNames)
                        : UiText.Get(UiTextIds.UI_RANKED_0166);
                }
                else
                {
                    row.SkillsText.text = UiText.Get(UiTextIds.UI_RANKED_0166);
                }

                row.ReplayBtn.interactable = u.BattleId != 0UL;
                row.CopyBtn.interactable = u.FormationId != 0u || u.SeasonSealId != 0u || u.StarterPetTableId != 0u;
            }
        }

        private static string FormatOpenTeamSizes(IReadOnlyList<uint> sizes)
        {
            if (sizes == null || sizes.Count == 0) return "1V1 / 3V3";
            var labels = new List<string>(sizes.Count);
            for (int i = 0; i < sizes.Count; i++) labels.Add($"{sizes[i]}V{sizes[i]}");
            return string.Join(" / ", labels);
        }

        private static string FormatSeasonWindow(ulong startMs, ulong endMs)
        {
            if (startMs == 0 || endMs == 0) return string.Empty;
            var start = DateTimeOffset.FromUnixTimeMilliseconds((long)startMs).ToLocalTime();
            var end = DateTimeOffset.FromUnixTimeMilliseconds((long)endMs).ToLocalTime();
            return $"{start:yyyy-MM-dd} ~ {end:MM-dd}";
        }
    }
}
