using System;
using System.Collections.Generic;
using MmorpgClient.Game.Rank;
using MmorpgClient.World.Tianyong;
using Rankpb;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Rank
{
    /// <summary>
    /// 论剑榜窗口(服务端 docs/design/leaderboard-system.md §4.6):一页 5 行 + 固定在列表下方的"我的名次" + 翻页。
    /// 窗口只渲染 <see cref="RankClient"/> 的快照、发出翻页 / 刷新意图;请求、代次与隔离都在 RankClient 里。
    /// 名字补全失败时服务端名字留空(fail-open,§4.3),这里回落成"道友 · 编号",与帮会成员列表同一口径。
    /// 名次只精确到回包的 rank_limit 名(2026-11-11):排在其后的本人 / 附近条目显示「{rank_limit}+」,翻页也只到这一名。
    /// 按模式分榜(2026-11-12,服务端 global-match-hierarchical-pools.md §8 R5):标题右侧三个页签切换三张评分榜,
    /// 选中哪张由 RankClient.SelectedBoardType 决定,窗口只发 <see cref="BoardSelected"/>。
    /// 页签的形态、位置、文字与选中态没有设计稿,沿用本窗口已有的 tab_normal / tab_selected 素材,待设计确认后按稿还原。
    /// </summary>
    public sealed class RankWindow
    {
        public const int RowCount = (int)RankClient.PageSize;
        /// <summary>"我的附近"取本人前后各几名:正好排满一页。</summary>
        public const uint AroundRadius = (RankClient.PageSize - 1) / 2;
        /// <summary>
        /// 模式页签,从左到右。默认榜(PVP_TEAM,客户端「匹配 PVP」入口排的就是它)放最前;
        /// 1V1 / 5V5 是另外两条评分轨道,客户端暂无排队入口。
        /// </summary>
        private static readonly UiLocalizationCache<IReadOnlyList<(uint BoardType, string Label)>> __BoardTabsLocCache = new UiLocalizationCache<IReadOnlyList<(uint BoardType, string Label)>>(() => new[]
        {
            ((uint)RankBoardType.MatchPvpTeam, UiText.Get(UiTextIds.UI_RANK_0002)),
            ((uint)RankBoardType.Match1V1, "PVP 1v1"),
            ((uint)RankBoardType.Match5V5, "PVP 5v5"),
        });
        public static IReadOnlyList<(uint BoardType, string Label)> BoardTabs => __BoardTabsLocCache.Value;
        private const float TabX = 56, TabY = 76, TabWidth = 176, TabHeight = 54, TabGap = 12;

        public event Action<uint> PageRequested;
        public event Action RefreshRequested;
        public event Action AroundRequested;
        /// <summary>点了某个模式页签(参数是 board_type);是否切换、切换后读什么由 RankClient 决定。</summary>
        public event Action<uint> BoardSelected;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        private readonly RectTransform _root, _frame, _list;
        private readonly Image _shellImg, _listBg, _selfBg;
        private readonly TMP_Text _status, _pageLabel, _selfRank, _selfName, _selfRating, _heading, _subtitle;
        private readonly TMP_Text _colRankHead, _colNameHead, _colRatingHead;
        private readonly Button _previous, _next, _refresh, _around, _closeBtn;
        private readonly Button[] _boardTabs = new Button[BoardTabs.Count];
        private readonly Viewport.PortraitLayoutSnapshot _portraitSnapshot = new Viewport.PortraitLayoutSnapshot();
        private bool _isPortraitLayout;
        private RankClient _client;

        public RankWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("RankWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .10f, .08f, .68f);
            shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("RankFrame", _root, 1640, 924);
            _frame = frame;
            QdaoMaster1to1.AttachSafeFit(frame, 1913f, 1020f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, 1640f, 924f, QdaoWindowShellKind.ArenaScroll, 1020f,
                UiText.Get(UiTextIds.UI_RANK_0003), Hide,
                shellObjectName: "RankShellV3",
                titleObjectName: "RankTitleText",
                closeButtonName: "CloseRank",
                titleFontMax: 42f, titleFontMin: 24f);
            if (shell.Mounted)
            {
                _shellImg = shell.ShellImage;
                _heading = shell.TitleText;
                _closeBtn = shell.CloseButton;
            }
            else
            {
                _shellImg = Art(frame, "main_frame", 0, 0, 1640, 924);
                Art(frame, "title_plate", 62, -21, 480, 114);
                _heading = Text(frame, UiText.Get(UiTextIds.UI_RANK_0003), 100, -7, 400, 84, 49, Cream, alignment: TextAlignmentOptions.Center);
                var close = Button(frame, "", 1516, 28, 76, 76, Hide, key: "close");
                close.name = "CloseRank";
                _closeBtn = close;
            }
            for (int i = 0; i < BoardTabs.Count; i++)
            {
                uint boardType = BoardTabs[i].BoardType;
                var tab = Button(frame, BoardTabs[i].Label, TabX + i * (TabWidth + TabGap), TabY, TabWidth, TabHeight,
                    () => BoardSelected?.Invoke(boardType), key: "tab_normal", fontSize: 25);
                tab.name = TabName(boardType);
                _boardTabs[i] = tab;
            }
            // 页签与副标题统一排入居中翠玉匾下方宣纸顶栏，零重叠
            _subtitle = Text(frame, UiText.Get(UiTextIds.UI_RANK_0004), 640, 82, 920, 44, 24, Muted, alignment: TextAlignmentOptions.MidlineRight);

            _listBg = QdaoWindowShellV3.CreatePaperCard(frame, "RankListBg", 56f, 140f, 1528f, 560f, new Color(0.96f, 0.93f, 0.85f, 0.94f));
            _colRankHead = Text(frame, UiText.Get(UiTextIds.UI_RANK_0005), 96, 156, 140, 46, 27, Gold);
            _colNameHead = Text(frame, UiText.Get(UiTextIds.UI_RANK_0006), 260, 156, 560, 46, 27, Gold);
            _colRatingHead = Text(frame, UiText.Get(UiTextIds.UI_RANK_0007), 1120, 156, 340, 46, 27, Gold);
            _list = QdaoUguiFactory.CreateRect("RankRows", frame, 76, 210, 1488, 470);

            _selfBg = QdaoWindowShellV3.CreatePaperCard(frame, "RankSelfBg", 56f, 716f, 1528f, 96f, new Color(0.96f, 0.93f, 0.85f, 0.94f));
            _selfRank = Text(frame, "", 96, 736, 160, 56, 30, Gold);
            _selfName = Text(frame, "", 260, 736, 560, 56, 30);
            _selfRating = Text(frame, "", 1120, 736, 340, 56, 30, Muted);

            _status = Text(frame, "", 76, 826, 470, 62, 24, Muted);
            _refresh = Button(frame, UiText.Get(UiTextIds.UI_RANK_0008), 560, 824, 190, 66, () => RefreshRequested?.Invoke(), fontSize: 27);
            _refresh.name = "RankRefresh";
            _around = Button(frame, UiText.Get(UiTextIds.UI_RANKED_0081), 760, 824, 190, 66, () => AroundRequested?.Invoke(), fontSize: 27);
            _around.name = "RankAround";
            _previous = Button(frame, UiText.Get(UiTextIds.UI_CORELOOP_0296), 970, 824, 190, 66, () => RequestPage(-1), fontSize: 27);
            _previous.name = "RankPrevious";
            _pageLabel = Text(frame, "1 / 1", 1170, 824, 170, 66, 28, Muted, alignment: TextAlignmentOptions.Center);
            _next = Button(frame, UiText.Get(UiTextIds.UI_CORELOOP_0297), 1350, 824, 190, 66, () => RequestPage(1), fontSize: 27);
            _next.name = "RankNext";
        }

        public void Show(RankClient client)
        {
            _client = client;
            _root.gameObject.SetActive(true);
            Render();
        }

        public void Hide() => _root.gameObject.SetActive(false);

        /// <summary>按 RankClient 的当前快照重画(由 RankUiRoot 在 Changed 时调用)。</summary>
        public void Render()
        {
            Clear(_list);
            var page = _client?.Page;
            var around = _client?.Around;
            var entries = around?.Entries ?? page?.Entries;
            bool busy = _client?.Waiting == true || _client?.RequiresReconnect == true;
            ulong me = _client?.PlayerId ?? 0;
            ulong rankLimit = _client?.RankLimit ?? 0;
            if (entries != null)
            {
                float rowW = _isPortraitLayout ? 860f : 1488f;
                float rowH = _isPortraitLayout ? 104f : 84f;
                float rowPitch = _isPortraitLayout ? 118f : 94f;
                float nameW = _isPortraitLayout ? 410f : 560f;
                float ratingX = _isPortraitLayout ? 592f : 1044f;
                float ratingW = _isPortraitLayout ? 248f : 340f;
                float textYOffset = _isPortraitLayout ? 24f : 14f;
                for (int i = 0; i < entries.Count && i < RowCount; i++)
                {
                    var entry = entries[i];
                    float y = i * rowPitch;
                    bool mine = entry.EntityId == me && me != 0;
                    var row = Art(_list, mine ? "tab_selected" : "tab_normal", 0, y, rowW, rowH);
                    // 上限之后的条目名次都是 0,按编号起名,不撞名。
                    row.name = entry.BeyondRankLimit ? "RankRow_Beyond_" + entry.EntityId : "RankRow_" + entry.Rank;
                    var ink = mine ? Cream : Ink;
                    Text(_list, RankClient.FormatRowRank(entry, rankLimit), 20, y + textYOffset, 150, 56, 30, mine ? Cream : Gold);
                    Text(_list, DisplayName(entry), 176, y + textYOffset, nameW, 56, 30, ink);
                    Text(_list, RankClient.FormatRating(entry.Score), ratingX, y + textYOffset, ratingW, 56, 29, ink);
                }
            }
            RenderSelf(around?.Self ?? page?.Self, rankLimit);
            uint current = _client?.CurrentPage ?? 1;
            ulong pages = _client?.PageCount ?? 1UL;
            _pageLabel.text = around != null ? UiText.Get(UiTextIds.UI_RANKED_0081) : current + " / " + pages;
            _heading.text = page?.State == RankGenerationState.RankGenerationSealed ? UiText.Get(UiTextIds.UI_RANK_0009) : UiText.Get(UiTextIds.UI_RANK_0003);
            _previous.interactable = !busy && page != null && current > 1;
            _next.interactable = !busy && page != null && current < pages && current < uint.MaxValue;
            _refresh.interactable = !busy;
            _around.interactable = !busy;
            // 请求在途时也能切榜(只保留最后一次切换);结果未知、等重连时切了也读不了,一并禁用。
            RenderTabs(_client?.SelectedBoardType ?? RankClient.DefaultBoardType, _client != null && !_client.RequiresReconnect);
            _status.text = _client?.Status ?? "";
        }

        /// <summary>页签按钮的对象名,测试与界面验收按它找按钮。</summary>
        public static string TabName(uint boardType) => "RankBoard_" + boardType;

        private void RenderTabs(uint selected, bool enabled)
        {
            for (int i = 0; i < _boardTabs.Length; i++)
            {
                bool active = BoardTabs[i].BoardType == selected;
                var tab = _boardTabs[i];
                tab.image.sprite = Load(active ? "tab_selected" : "tab_normal");
                var label = tab.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.color = active ? Cream : Ink;
                tab.interactable = enabled;
            }
        }

        /// <summary>服务端名字留空(补全失败 / 未登记)时回落成"道友 · 编号",不显示空行。</summary>
        public static string DisplayName(RankEntry entry) =>
            string.IsNullOrWhiteSpace(entry.Name) ? UiText.Get(UiTextIds.GAME_GUILD_0118) + entry.EntityId : entry.Name;

        private void RenderSelf(RankEntry self, ulong rankLimit)
        {
            // 不在榜上:没有 self,或名次为 0 而又不是「排在精确名次上限之后」。
            if (self == null || (self.Rank == 0 && !self.BeyondRankLimit))
            {
                _selfRank.text = UiText.Get(UiTextIds.UI_RANK_0010);
                _selfName.text = _client?.Page == null && _client?.Around == null ? "" : UiText.Get(UiTextIds.UI_RANKED_0079);
                _selfRating.text = "";
                return;
            }
            _selfRank.text = RankClient.FormatSelfRank(self, rankLimit);
            _selfName.text = DisplayName(self);
            _selfRating.text = RankClient.FormatRating(self.Score);
        }

        private void RequestPage(int delta)
        {
            if (_client == null || _client.Waiting) return;
            long target = (long)_client.CurrentPage + delta;
            if (target < 1 || (ulong)target > _client.PageCount || target > uint.MaxValue) return;
            PageRequested?.Invoke((uint)target);
        }

        public void ApplyViewportLayout(Viewport.ViewportSnapshot snapshot)
        {
            if (_frame == null) return;
            bool wasPortrait = _isPortraitLayout;
            _isPortraitLayout = snapshot.IsPortrait;
            var fit = _frame.GetComponent<QdaoMaster1to1Fit>();

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                fit?.Configure(1913f, 1020f);
                if (wasPortrait && IsVisible) Render();
                return;
            }

            const float fw = 988f;
            const float fh = 1320f;
            _portraitSnapshot.PlaceCentered(_frame, fw, fh);
            fit?.Configure(fw, fh);

            if (_shellImg != null)
            {
                var shellRt = _shellImg.rectTransform;
                _portraitSnapshot.PlaceTopLeft(shellRt, 0f, 0f, fw, fh);
                var grain = shellRt.Find("PaperGrainOverlay") as RectTransform;
                if (grain != null) _portraitSnapshot.PlaceTopLeft(grain, 18f, 18f, fw - 36f, fh - 36f);
                var well = shellRt.Find("InnerChamberWell") as RectTransform;
                if (well != null) _portraitSnapshot.PlaceTopLeft(well, 22f, 34f, fw - 44f, fh - 58f);
                var mtn = shellRt.Find("BottomMountain") as RectTransform;
                if (mtn != null) _portraitSnapshot.PlaceTopLeft(mtn, 24f, fh - 72f, fw - 48f, 62f);
                var br = shellRt.Find("BlossomBR") as RectTransform;
                if (br != null) _portraitSnapshot.PlaceTopLeft(br, fw - 151f, fh - 165f, 172f, 170f);
                var bl = shellRt.Find("BlossomBL") as RectTransform;
                if (bl != null) _portraitSnapshot.PlaceTopLeft(bl, -20f, fh - 187f, 157f, 192f);
                var plaque = shellRt.Find("TitlePlaque") as RectTransform;
                if (plaque != null) _portraitSnapshot.PlaceTopLeft(plaque, (fw - 540f) * 0.5f, -58f, 540f, 100f);
                var trTassel = shellRt.Find("CloseTassel") as RectTransform;
                if (trTassel != null) _portraitSnapshot.PlaceTopLeft(trTassel, fw - 20f, 35f, 62f, 142f);
            }
            if (_heading != null)
                _portraitSnapshot.PlaceTopLeft(_heading.rectTransform, (fw - 380f) * 0.5f, -24f, 380f, 48f);
            if (_closeBtn != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_closeBtn.transform, fw - 84f, -48f, 104f, 108f);

            float tabGap = 14f;
            float tabW = Mathf.Floor((fw - 96f - tabGap * (_boardTabs.Length - 1)) / _boardTabs.Length);
            for (int i = 0; i < _boardTabs.Length; i++)
            {
                if (_boardTabs[i] != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_boardTabs[i].transform, 48f + i * (tabW + tabGap), 66f, tabW, 60f);
            }
            if (_subtitle != null)
                _portraitSnapshot.PlaceTopLeft(_subtitle.rectTransform, 48f, 134f, fw - 96f, 36f);

            if (_listBg != null)
                _portraitSnapshot.PlaceTopLeft(_listBg.rectTransform, 48f, 178f, fw - 96f, 700f);
            if (_colRankHead != null) _portraitSnapshot.PlaceTopLeft(_colRankHead.rectTransform, 84f, 194f, 130f, 44f);
            if (_colNameHead != null) _portraitSnapshot.PlaceTopLeft(_colNameHead.rectTransform, 240f, 194f, 380f, 44f);
            if (_colRatingHead != null) _portraitSnapshot.PlaceTopLeft(_colRatingHead.rectTransform, 656f, 194f, 240f, 44f);
            if (_list != null) _portraitSnapshot.PlaceTopLeft(_list, 64f, 248f, fw - 128f, 610f);

            if (_selfBg != null)
                _portraitSnapshot.PlaceTopLeft(_selfBg.rectTransform, 48f, 896f, fw - 96f, 100f);
            if (_selfRank != null) _portraitSnapshot.PlaceTopLeft(_selfRank.rectTransform, 84f, 918f, 140f, 56f);
            if (_selfName != null) _portraitSnapshot.PlaceTopLeft(_selfName.rectTransform, 240f, 918f, 390f, 56f);
            if (_selfRating != null) _portraitSnapshot.PlaceTopLeft(_selfRating.rectTransform, 656f, 918f, 240f, 56f);

            if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, 56f, 1012f, fw - 112f, 44f);
            if (_refresh != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_refresh.transform, 56f, 1068f, 424f, 70f);
            if (_around != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_around.transform, 508f, 1068f, 424f, 70f);
            if (_previous != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_previous.transform, 56f, 1152f, 260f, 72f);
            if (_pageLabel != null) _portraitSnapshot.PlaceTopLeft(_pageLabel.rectTransform, 328f, 1152f, 332f, 72f);
            if (_next != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_next.transform, 672f, 1152f, 260f, 72f);

            if (IsVisible) Render();
        }
    }
}
