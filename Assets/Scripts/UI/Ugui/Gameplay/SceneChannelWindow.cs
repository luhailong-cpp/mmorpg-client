using System;
using System.Collections.Generic;
using System.Text;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 线路面板一次渲染要用的全部数据。只是一份快照:窗口不持有网络对象,
    /// 宿主在数据层每次变化后整份重给(<see cref="SceneChannelUiRoot.BuildView"/>)。
    /// 默认值(全空)渲染成「线路信息尚未就绪」。
    /// </summary>
    public struct SceneChannelPanelView
    {
        /// <summary>当前地图的线路,按线号升序;null 视为空。</summary>
        public IReadOnlyList<SceneChannelLine> Lines;
        /// <summary>
        /// 判定「能不能切」的全部状态。逐行用 <see cref="SceneChannelModels.Evaluate"/> 算,
        /// 与数据层发请求前的校验是同一条规则,界面不另写一套。
        /// </summary>
        public SceneChannelSwitchContext Context;
        /// <summary>列线尚无结论(在等回包,或因最小间隔排着队)。</summary>
        public bool Loading;
        /// <summary>在途切线的目标;不在途为 0。</summary>
        public ulong SwitchTargetSceneId;
        /// <summary>数据层的状态行(切线进度 / 结论、列线失败、本地拒绝);"" = 没有要说的。</summary>
        public string Status;
        /// <summary><see cref="Status"/> 是不是一条失败 / 不可用提示。</summary>
        public bool StatusIsError;
    }

    /// <summary>
    /// 线路面板:列出当前地图的分线,选中线路并确认后发出「切到这条线」的意图。
    /// 只读数据 + 意图事件:不碰网络,不做本地假成功;一行能不能点完全由传入的视图决定,
    /// 点击时按同一条规则再核一遍(两次渲染之间冷却倒计时可能已经走完或刚开始)。
    /// 版式(设计面 2560×1080,左上原点):居中纸面主框,线路区三列 × 八行,超过二十四条分页。
    /// </summary>
    public sealed class SceneChannelWindow
    {
        public const int Columns = 3;
        public const int RowsPerColumn = 8;
        public const int LinesPerPage = Columns * RowsPerColumn;

        // 测试与离线截图按名字找控件。
        public const string LineButtonPrefix = "SceneChannelLine_";
        public const string LoadLabelPrefix = "SceneChannelLoad_";
        public const string ConfirmButtonName = "SceneChannelConfirm";
        public const string RefreshButtonName = "SceneChannelRefresh";
        public const string CloseButtonName = "SceneChannelClose";
        public const string PreviousPageButtonName = "SceneChannelPreviousPage";
        public const string NextPageButtonName = "SceneChannelNextPage";
        public const string CurrentTagName = "SceneChannelCurrentTag";
        public const string EmptyLabelName = "SceneChannelEmpty";

        public static string TitleText => UiText.Get(UiTextIds.UI_GAMEPLAY_1085);
        public static string CurrentTagText => UiText.Get(UiTextIds.GAME_SOCIAL_0050);
        public static string SwitchingRowText => UiText.Get(UiTextIds.UI_GAMEPLAY_0643);
        public static string LoadingText => UiText.Get(UiTextIds.UI_GAMEPLAY_1086);
        public static string NoDirectoryText => UiText.Get(UiTextIds.UI_GAMEPLAY_1087);
        public static string SingleLineHint => UiText.Get(UiTextIds.UI_GAMEPLAY_1088);
        public static string PickHint => UiText.Get(UiTextIds.UI_GAMEPLAY_1089);
        public static string RefreshText => UiText.Get(UiTextIds.UI_BATTLE_0456);
        public static string RefreshingText => UiText.Get(UiTextIds.UI_GAMEPLAY_1090);

        private const float FrameWidth = 1931, FrameHeight = 814;
        private const float ListX = 363, ListY = 159;
        private const float RowWidth = 393, RowHeight = 60, RowPitch = 62.5f, ColumnGap = 14;
        private const float ListWidth = RowWidth * Columns + ColumnGap * (Columns - 1);
        private const float ListHeight = RowPitch * (RowsPerColumn - 1) + RowHeight;
        private const float FooterY = 695;

        // 流畅 / 繁忙 / 爆满三色与选服界面一致:QdaoServerSelectView 的 DotSmooth / DotBusy / DotFull
        // (那边是 private,这里复制数值);回收中 / 暂不可用 / 未知用灰色。
        private static readonly Color LoadSmooth = QdaoUguiTheme.Html("#3F9B4E");
        private static readonly Color LoadBusy = QdaoUguiTheme.Html("#D98E1B");
        private static readonly Color LoadFull = QdaoUguiTheme.Html("#C23B22");
        private static readonly Color LoadOff = QdaoUguiTheme.Html("#7F7A70");
        // 与背包 / 任务窗的错误行同色(GameplayWindow)。
        private static readonly Color ErrorInk = QdaoUguiTheme.Html("#9A442D");

        public event Action<ulong> SwitchRequested;
        public event Action RefreshRequested;
        public event Action Closed;

        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        /// <summary>当前页(从 0 起);每次渲染按总页数收拢。</summary>
        public int PageIndex { get; private set; }
        public int PageCount { get; private set; } = 1;
        /// <summary>底部状态行此刻显示的文字。</summary>
        public string StatusText => _status.text;
        /// <summary>底部状态行此刻是不是按失败提示着色。</summary>
        public bool StatusIsError { get; private set; }

        private readonly RectTransform _root, _frame, _list;
        private readonly TMP_Text _current, _status, _pageLabel, _refreshLabel;
        private readonly Button _previous, _next, _refresh, _confirm, _cancelBtn;
        private readonly Viewport.PortraitLayoutSnapshot _portraitSnapshot = new Viewport.PortraitLayoutSnapshot();
        private bool _isPortraitLayout;
        private ulong _selectedSceneId;
        private SceneChannelPanelView _view;
        // 列表区上一次画出来的内容的指纹(见 DescribeList);null = 还没画过。指纹没变就不重建行。
        private string _listKey;
        // 状态行上一次显示的冷却秒数:倒计时每帧喂进来,只有整秒变了才重写文字。
        private int _cooldownSecondsShown;

        public SceneChannelWindow(UnityEngine.Transform parent)
        {
            _root=QdaoUguiFactory.CreateStretch("SceneChannelWindow",parent,Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade=_root.gameObject.AddComponent<Image>();shade.color=new Color(.025f,.10f,.08f,.68f);shade.raycastTarget=true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame=QdaoUguiFactory.CreateCenteredRect("SceneChannelFrame",_root,FrameWidth,FrameHeight);
            _frame = frame;
            QdaoMaster1to1.AttachSafeFit(frame,FrameWidth,FrameHeight,1352f,FrameHeight);
            var shell = FidelityArt(frame,"scene_skin",305,101,1312,646);
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(shell.rectTransform, 1312f, 646f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
            {
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", frame, (FrameWidth - 620f) * 0.5f, 20f, 620f, 114f, plaqueSp, false).preserveAspect = true;
                var scTitle = Text(frame, TitleText, (FrameWidth - 420f) * 0.5f, 57f, 420f, 50f, 37f, Cream, alignment: TextAlignmentOptions.Center);
                scTitle.name = "SceneChannelTitleText";
                QdaoUguiTheme.ApplyTypography(scTitle, QdaoUiTypographyRole.Title);
            }
            var innerCardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (innerCardSp != null)
            {
                var linesCard = QdaoUguiFactory.CreateImage("SceneChannelInnerCard", frame, 352f, 152f, 1226f, 500f, innerCardSp, false);
                linesCard.type = Image.Type.Sliced;
            }
            QdaoUguiFactory.CreateImage("SceneChannelFooterRule", frame, 360f, 656f, 1210f, 1.5f, null, false).color = TeamStyle.QdaoTeamWindowShell.HairlineGold;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", frame, 1608f, 130f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                var topClose = QdaoUguiFactory.CreateArtButton("SceneChannelTopClose", frame, 1562, 42, 108, 112, closeSp, out var cImg);
                cImg.preserveAspect = true;
                topClose.onClick.AddListener(Hide);
            }
            else
            {
                var topClose=QdaoUguiFactory.CreateHitButton("SceneChannelTopClose",frame,1547,30,86,86);topClose.onClick.AddListener(Hide);
            }
            _current=Text(frame,"",600,112,730,40,26,Ink,alignment:TextAlignmentOptions.Center);_current.name="SceneChannelCurrent";
            _list=QdaoUguiFactory.CreateRect("SceneChannelLines",frame,ListX,ListY,ListWidth,ListHeight);
            _status=Text(frame,"",375,660,1180,29,20,Muted,alignment:TextAlignmentOptions.Center);_status.name="SceneChannelStatus";
            _previous=FidelityButton(frame,UiText.Get(UiTextIds.UI_CORELOOP_0296),375,FooterY,90,45,()=>MovePage(-1),false,17);_previous.name=PreviousPageButtonName;
            _pageLabel=Text(frame,"",468,FooterY,100,45,23,Muted,alignment:TextAlignmentOptions.Center);_pageLabel.name="SceneChannelPage";
            _next=FidelityButton(frame,UiText.Get(UiTextIds.UI_CORELOOP_0297),570,FooterY,90,45,()=>MovePage(1),false,17);_next.name=NextPageButtonName;
            // 透明去底后的 scene_skin 底栏按钮为空底，使用透明控件切片与原生中文文案。
            var close=FidelityButton(frame,UiText.Get(UiTextIds.COMMON_CANCEL),673,686,263,69,Hide,false,32);close.name=CloseButtonName;
            _cancelBtn = close;
            _confirm=FidelityButton(frame,UiText.Get(UiTextIds.UI_CORELOOP_0287),989,686,270,69,ConfirmSelection,true,32);_confirm.name=ConfirmButtonName;
            var confirmColors=_confirm.colors;confirmColors.disabledColor=new Color(.72f,.72f,.68f,.82f);_confirm.colors=confirmColors;
            _refresh=FidelityButton(frame,"",1350,695,154,45,null,false,21);_refresh.name=RefreshButtonName;
            var unusedLabel=_refresh.GetComponentInChildren<TMP_Text>();if(unusedLabel!=null)unusedLabel.enabled=false;
            _refresh.onClick.AddListener(()=>{if(CanRefresh)RefreshRequested?.Invoke();});
            _refreshLabel=Text(_refresh.transform,RefreshText,6,0,142,45,21,Ink,alignment:TextAlignmentOptions.Center);
            Pagination(_previous,_next,_pageLabel,0,1);
        }

        /// <summary>
        /// 换一份视图;只在窗口可见时重画,隐藏时只记下,下次 <see cref="Show"/> 再画。
        /// 重画时底栏(状态行、刷新、翻页)每次都更新,行按钮只在列表区的内容真的变了时才重建。
        /// </summary>
        public void SetView(SceneChannelPanelView view)
        {
            _view = view;
            if (IsVisible) Render();
        }

        /// <summary>
        /// 宿主每帧喂进来的本地冷却剩余秒数。倒计时走动不会让数据层发变化通知,状态行的秒数靠它刷新;
        /// 只有「在不在冷却」翻转时才整份重画(各行的可点状态跟着变),平时最多改一行文字。
        /// </summary>
        public void SetCooldown(float remainingSeconds)
        {
            bool wasCooling = _view.Context.CooldownRemainingSeconds > 0f;
            bool cooling = remainingSeconds > 0f;   // 非数按不在冷却算
            _view.Context.CooldownRemainingSeconds = cooling ? remainingSeconds : 0f;
            if (!IsVisible) return;
            if (wasCooling != cooling) Render();
            else if (cooling && SceneChannelModels.CooldownSecondsCeil(remainingSeconds) != _cooldownSecondsShown)
                RefreshStatus();
        }

        /// <summary>打开面板;从关着到打开时翻到当前线所在的那一页。</summary>
        public void Show()
        {
            if (!IsVisible) { PageIndex = PageOfCurrentLine(); _selectedSceneId = 0; }
            _root.gameObject.SetActive(true);
            Render();
        }

        public void Hide()
        {
            if (!IsVisible) return;
            _root.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        // ── 文案(纯函数,测试直接调)────────────────────────────────────────

        /// <summary>
        /// 底部状态行。自上而下第一条命中:
        ///  1. 切线在途 → 数据层的进度文字;
        ///  2. 整张面板置灰的原因里,宿主或服务端此刻给出的那几条(战斗 / 传送 / 队伍成员 / 服务端关闭 / 冷却)
        ///     → 对应说明(冷却带剩余秒数)。它们是此刻的事实,排在留着的上一条提示之前;
        ///  3. 数据层留着的失败提示(切线失败、该线已满、线路获取不到 …);
        ///  4. 尚未就绪 → 列表空着时不重复说(列表区的占位文字已经说明),否则给一句说明;
        ///  5. 数据层留着的其它文字(已切换到 N线);
        ///  6. 默认提示。
        /// </summary>
        public static string DescribeStatus(SceneChannelPanelView view, out bool isError)
        {
            isError = false;
            var context = view.Context;
            string status = view.Status ?? "";
            int lineCount = view.Lines?.Count ?? 0;
            if (context.SwitchPending)
            {
                if (status.Length == 0) return SceneChannelModels.DescribeBlock(SceneChannelBlockReason.Switching);
                isError = view.StatusIsError;
                return status;
            }
            var global = SceneChannelModels.EvaluateGlobal(context);
            switch (global)
            {
                case SceneChannelBlockReason.InBattle:
                case SceneChannelBlockReason.Travelling:
                case SceneChannelBlockReason.TeamMember:
                case SceneChannelBlockReason.SwitchDisabled:
                case SceneChannelBlockReason.CoolingDown:
                    return SceneChannelModels.DescribeBlock(global, context.CooldownRemainingSeconds);
            }
            if (status.Length != 0 && view.StatusIsError)
            {
                isError = true;
                return status;
            }
            if (global == SceneChannelBlockReason.NotReady)
                return lineCount == 0 ? "" : SceneChannelModels.DescribeBlock(SceneChannelBlockReason.NotReady);
            if (status.Length != 0) return status;
            return lineCount <= 1 ? SingleLineHint : PickHint;
        }

        /// <summary>没有任何线路可列时,列表区中央的占位文字。</summary>
        public static string DescribeEmpty(SceneChannelPanelView view)
        {
            if (view.Loading) return LoadingText;
            if (!view.Context.Connected) return SceneChannelModels.DescribeBlock(SceneChannelBlockReason.NotReady);
            // 服务端答复里没有目录(副本 / 镜像 / 目录未发布),或这次没取到(失败原因在状态行)。
            return NoDirectoryText;
        }

        // ── 渲染 ────────────────────────────────────────────────────────────

        private bool CanRefresh => _view.Context.Connected && !_view.Loading && !_view.Context.SwitchPending;

        private int PageOfCurrentLine()
        {
            var lines = _view.Lines;
            if (lines == null) return 0;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i] != null && lines[i].IsCurrent) return i / LinesPerPage;
            return 0;
        }

        private void MovePage(int delta)
        {
            PageIndex += delta;
            Render();
        }

        private void Render()
        {
            var lines = _view.Lines ?? SceneChannelModels.NoLines;
            var context = _view.Context;
            uint current = SceneChannelModels.CurrentChannelNo(lines);
            _current.text = !context.HasDirectory ? ""
                : UiText.Get(UiTextIds.UI_GAMEPLAY_1091) + (current != 0 ? SceneChannelModels.LineName(current) : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0087));

            PageCount = Math.Max(1, (lines.Count + LinesPerPage - 1) / LinesPerPage);
            PageIndex = Mathf.Clamp(PageIndex, 0, PageCount - 1);
            Pagination(_previous, _next, _pageLabel, PageIndex, PageCount);

            // 面板开着时每 5 秒刷新一次目录,每次刷新数据层发两次变化通知(发出请求、目录到达),多数时候变的只是
            // 底栏的「刷新 / 获取中…」和状态行。行按钮若跟着销毁重建,按下与抬起之间撞上的那次点击就丢了
            // (uGUI 要求按下和抬起落在同一个对象上),悬停高亮也会闪。所以列表区的内容没变就不动它。
            string listKey = DescribeList(lines, context);
            if (listKey != _listKey)
            {
                _listKey = listKey;
                Clear(_list);
                if (lines.Count == 0)
                {
                    float listW = _isPortraitLayout ? 860f : ListWidth;
                    float listH = _isPortraitLayout ? 912f : ListHeight;
                    var empty = Text(_list, DescribeEmpty(_view), 0, (listH - 80) / 2, listW, 80, 34, Muted,
                        alignment: TextAlignmentOptions.Center);
                    empty.name = EmptyLabelName;
                }
                else
                {
                    int start = PageIndex * LinesPerPage;
                    int count = Math.Min(LinesPerPage, lines.Count - start);
                    for (int slot = 0; slot < count; slot++)
                        if (lines[start + slot] != null) BuildRow(lines[start + slot], slot, context);
                }
            }

            _confirm.interactable = SceneChannelModels.Evaluate(SceneChannelModels.FindLine(_view.Lines, _selectedSceneId), context) == SceneChannelBlockReason.None;
            _refresh.interactable = CanRefresh;
            _refreshLabel.text = _view.Loading ? RefreshingText : RefreshText;
            RefreshStatus();
        }

        /// <summary>
        /// 列表区此刻该画成什么样的指纹:没有线路时是占位文字;否则是页码加当前页每一行的
        /// (scene_id、线号、状态、是否所在线、能不能点、是不是切线目标)—— <see cref="BuildRow"/> 用到的输入都在里面
        /// (给 BuildRow 加新的输入时这里要跟着加)。人数不显示,所以不算。两次渲染指纹相同就不必重建行。
        /// </summary>
        private string DescribeList(IReadOnlyList<SceneChannelLine> lines, SceneChannelSwitchContext context)
        {
            // 占位文字是中文句子,下面的行指纹以数字开头,两者不会相等。
            if (lines.Count == 0) return DescribeEmpty(_view);
            int start = PageIndex * LinesPerPage;
            int count = Math.Min(LinesPerPage, lines.Count - start);
            var key = new StringBuilder(24 * count + 8);
            key.Append(PageIndex).Append(':').Append(_selectedSceneId);
            for (int slot = 0; slot < count; slot++)
            {
                var line = lines[start + slot];
                key.Append('|');
                if (line == null) continue;
                key.Append(line.SceneId).Append(',').Append(line.ChannelNo).Append(',').Append((int)line.Load)
                    .Append(line.IsCurrent ? 'c' : '-')
                    .Append(IsSelectable(line, context) ? 's' : '-')
                    .Append(IsSwitchTarget(line, context) ? 't' : '-');
            }
            return key.ToString();
        }

        private static bool IsSelectable(SceneChannelLine line, SceneChannelSwitchContext context) =>
            SceneChannelModels.Evaluate(line, context) == SceneChannelBlockReason.None;

        private bool IsSwitchTarget(SceneChannelLine line, SceneChannelSwitchContext context) =>
            context.SwitchPending && line.SceneId == _view.SwitchTargetSceneId;

        private void BuildRow(SceneChannelLine line, int slot, SceneChannelSwitchContext context)
        {
            bool selectable = IsSelectable(line, context);
            bool switching = IsSwitchTarget(line, context);
            ulong sceneId = line.SceneId;
            int cols = _isPortraitLayout ? 2 : Columns;
            float rowW = _isPortraitLayout ? 420f : RowWidth;
            float rowH = _isPortraitLayout ? 64f : RowHeight;
            float rowPitch = _isPortraitLayout ? 74f : RowPitch;
            float x = _isPortraitLayout
                ? (slot % 2) * 440f
                : (slot % Columns == 0 ? 0 : slot % Columns == 1 ? 412 : 813);
            float y = (slot / cols) * rowPitch;
            var button=FidelityButton(_list,SceneChannelModels.LineName(line.ChannelNo),x,y,rowW,rowH,
                ()=>SelectLine(sceneId),line.IsCurrent || sceneId==_selectedSceneId,27,selectable,true);
            button.name = LineButtonPrefix + line.ChannelNo;
            // 行比底图原稿(高 114)矮:按高度等比缩小九宫格的边(只有中段横向拉伸),两端的云头和对勾才不会被压扁。
            // 做法同 QdaoRefreshArt.Skin。缩小后两端纹饰各占约 48,行内文字从 64 起排。
            var art = (Image)button.targetGraphic;
            art.pixelsPerUnitMultiplier = 1f;

            // 工厂给的是居中的按钮文字;行里左边放线名、右边放状态,把它挪到左侧。
            var name = button.GetComponentInChildren<TMP_Text>(true);
            name.rectTransform.anchoredPosition = new Vector2(82, 0);
            name.rectTransform.sizeDelta = new Vector2(170, rowH);
            name.alignment = TextAlignmentOptions.MidlineLeft;
            if (line.IsCurrent)
            {
                // 所在线不可点,但要醒目:不让「不可用」的灰色盖在选中态底图上。
                var colors = button.colors;
                colors.disabledColor = Color.white;
                button.colors = colors;
                float badgeX = rowW - 62f;
                float checkX = rowW - 80f;
                var semanticTag=Text(button.transform, CurrentTagText, badgeX, -9, 73, 43, 18, Cream);semanticTag.name=CurrentTagName;semanticTag.enabled=false;
                FidelityArt(button.transform,"current_badge",badgeX,-9,73,43);
                FidelityArt(button.transform,"current_check",checkX,13,35,34);
            }
            else if (!selectable)
            {
                name.color = Muted;
            }

            // 状态:色点 + 文字。选中态底图是深玉色,绿字压在上面看不清,所在线的状态字改用米白,颜色留给色点。
            Color loadColor = LoadColor(line.Load);
            var load = Text(button.transform, switching ? SwitchingRowText : SceneChannelModels.LoadText(line.Load),
                rowW - 173f, 0, 92, rowH, 21, line.IsCurrent || sceneId==_selectedSceneId ? Cream : switching ? Gold : loadColor);
            load.name = LoadLabelPrefix + line.ChannelNo;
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
                fit?.Configure(FrameWidth, FrameHeight, 1352f, FrameHeight);
                if (wasPortrait)
                {
                    _listKey = null;
                    if (IsVisible) Render();
                }
                return;
            }

            const float fw = 988f;
            const float fh = 1440f;
            _portraitSnapshot.PlaceCentered(_frame, fw, fh);
            fit?.Configure(fw, fh);

            var shellBg = _frame.Find("scene_skin") as RectTransform;
            if (shellBg != null)
            {
                _portraitSnapshot.PlaceTopLeft(shellBg, 16f, 44f, fw - 32f, fh - 60f);
                var well = shellBg.Find("InnerChamberWell") as RectTransform;
                if (well != null) _portraitSnapshot.PlaceTopLeft(well, 18f, 28f, fw - 68f, fh - 108f);
                var grain = shellBg.Find("PaperGrainOverlay") as RectTransform;
                if (grain != null) _portraitSnapshot.PlaceTopLeft(grain, 16f, 16f, fw - 64f, fh - 92f);
            }
            var plaque = _frame.Find("TeamTitlePlaque") as RectTransform;
            if (plaque != null) _portraitSnapshot.PlaceTopLeft(plaque, (fw - 540f) * 0.5f, -14f, 540f, 100f);
            var titleTxt = _frame.Find("SceneChannelTitleText") as RectTransform;
            if (titleTxt != null) _portraitSnapshot.PlaceTopLeft(titleTxt, (fw - 380f) * 0.5f, 18f, 380f, 46f);
            var topClose = _frame.Find("SceneChannelTopClose") as RectTransform;
            if (topClose != null) _portraitSnapshot.PlaceTopLeft(topClose, fw - 96f, -4f, 104f, 108f);
            var tassel = _frame.Find("CloseTassel") as RectTransform;
            if (tassel != null) _portraitSnapshot.PlaceTopLeft(tassel, fw - 36f, 80f, 62f, 142f);

            if (_current != null) _portraitSnapshot.PlaceTopLeft(_current.rectTransform, 64f, 92f, fw - 128f, 40f);
            var innerCard = _frame.Find("SceneChannelInnerCard") as RectTransform;
            if (innerCard != null) _portraitSnapshot.PlaceTopLeft(innerCard, 48f, 140f, fw - 96f, 956f);
            if (_list != null) _portraitSnapshot.PlaceTopLeft(_list, 64f, 160f, 860f, 912f);

            var rule = _frame.Find("SceneChannelFooterRule") as RectTransform;
            if (rule != null) _portraitSnapshot.PlaceTopLeft(rule, 56f, 1110f, fw - 112f, 1.5f);
            if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, 64f, 1120f, fw - 128f, 38f);

            if (_previous != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_previous.transform, 64f, 1170f, 148f, 62f);
            if (_pageLabel != null) _portraitSnapshot.PlaceTopLeft(_pageLabel.rectTransform, 224f, 1170f, 160f, 62f);
            if (_next != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_next.transform, 396f, 1170f, 148f, 62f);
            if (_refresh != null)
            {
                _portraitSnapshot.PlaceTopLeft((RectTransform)_refresh.transform, fw - 264f, 1170f, 200f, 62f);
                if (_refreshLabel != null) _portraitSnapshot.PlaceTopLeft(_refreshLabel.rectTransform, 8f, 0f, 184f, 62f);
            }

            if (_cancelBtn != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_cancelBtn.transform, 64f, 1252f, 360f, 80f);
            if (_confirm != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_confirm.transform, 448f, 1252f, 476f, 80f);

            if (!wasPortrait)
            {
                _listKey = null;
                if (IsVisible) Render();
            }
        }

        private const string FidelityResourceRoot="UI/Ugui/SceneSelectV1/Fidelity20261016/";
        private static Sprite FidelitySprite(string key)
        {
            if (key == "scene_skin")
            {
                var ts = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_frame_9slice");
                if (ts != null) return ts;
            }
            return QdaoUguiTheme.RequireSprite(FidelityResourceRoot + key);
        }
        private static Image FidelityArt(UnityEngine.Transform parent,string key,float x,float y,float w,float h)
        {
            var sp = FidelitySprite(key);
            var img = QdaoUguiFactory.CreateImage(key,parent,x,y,w,h,sp);
            if (sp != null && sp.border.sqrMagnitude > 0f)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f;
            }
            return img;
        }
        private static Button FidelityButton(UnityEngine.Transform parent,string value,float x,float y,float w,float h,
            Action click,bool selected=false,float fontSize=26,bool enabled=true,bool row=false)
        {
            var sp = FidelitySprite(row ? (selected ? "row_selected" : "row_normal") : (selected ? "button_primary" : "button_secondary"));
            var button=QdaoUguiFactory.CreateArtButton(value,parent,x,y,w,h,sp,out var image);
            image.type = sp != null && sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 1f;
            button.interactable=enabled;var colors=button.colors;colors.disabledColor=Color.white;button.colors=colors;button.navigation=new Navigation{mode=Navigation.Mode.Automatic};
            button.onClick.AddListener(()=>click?.Invoke());
            Text(button.transform,value,16,0,w-32,h,fontSize,selected?Cream:Ink,alignment:TextAlignmentOptions.Center);
            return button;
        }

        private void SelectLine(ulong sceneId)
        {
            if (SceneChannelModels.Evaluate(SceneChannelModels.FindLine(_view.Lines, sceneId), _view.Context) != SceneChannelBlockReason.None) return;
            _selectedSceneId=sceneId;
            Render();
        }

        private void ConfirmSelection()
        {
            ulong sceneId=_selectedSceneId;
            _selectedSceneId=0;
            RequestSwitch(sceneId);
            if(IsVisible)Render();
        }

        private void RequestSwitch(ulong sceneId)
        {
            // 点击时按当前视图再核一遍:这条线可能已不在列表里,或刚进入冷却。
            var line = SceneChannelModels.FindLine(_view.Lines, sceneId);
            if (SceneChannelModels.Evaluate(line, _view.Context) != SceneChannelBlockReason.None) return;
            SwitchRequested?.Invoke(sceneId);
        }

        private void RefreshStatus()
        {
            string text = DescribeStatus(_view, out bool isError);
            StatusIsError = isError;
            _status.text = text;
            _status.color = isError ? ErrorInk : Muted;
            _cooldownSecondsShown = SceneChannelModels.CooldownSecondsCeil(_view.Context.CooldownRemainingSeconds);
        }

        private static Color LoadColor(SceneChannelLoad load)
        {
            switch (load)
            {
                case SceneChannelLoad.Smooth: return LoadSmooth;
                case SceneChannelLoad.Busy: return LoadBusy;
                case SceneChannelLoad.Full: return LoadFull;
                default: return LoadOff;
            }
        }

        // 写法同 TeamWindow.Pagination:只有一页时翻页控件整组隐藏。
        private static void Pagination(Button previous, Button next, TMP_Text label, int page, int pages)
        {
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;
            previous.gameObject.SetActive(pages > 1);
            next.gameObject.SetActive(pages > 1);
            label.gameObject.SetActive(pages > 1);
            label.text = (page + 1) + " / " + pages;
        }
    }
}

