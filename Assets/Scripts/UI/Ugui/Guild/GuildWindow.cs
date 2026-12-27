using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Guildpb;
using MmorpgClient.Game.Guild;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Guild.GuildUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Guild
{
    public enum GuildPage { Overview, Members, Ranking, Donate, Activities, Shop }

    /// <summary>可交互原生帮会窗口；文字、成员、分页与表单全部由真实数据驱动。</summary>
    public sealed class GuildWindow
    {
        public event Action RefreshRequested;
        public event Action EconomyRecoveryRequested;
        public event Action<uint> RankRequested;
        public event Action<string> CreateRequested, AnnouncementRequested, RenameRequested;
        public event Action<uint, ulong> UnlockEmblemRequested;
        public event Action<uint> EquipEmblemRequested;
        // 申请制取代“加入”:排行页只发申请 / 撤回,入帮与否由帮主或长老审批。
        public event Action<ulong> ApplyRequested, CancelApplicationRequested, KickRequested, TransferRequested;
        public event Action<ulong, uint> RoleRequested;
        public event Action<ulong, bool> ReviewRequested;
        public event Action ApplicationsRequested;
        public event Action LeaveRequested, DisbandRequested;
        // 经济(B5):捐献页 / 商店页的读取与写操作,升级在总览。
        public event Action DonationsRequested, ShopRequested;
        public event Action<uint> DonateRequested, ShopBuyRequested;
        /// <summary>参数是确认框打开时的帮会等级(即玩家确认的"升至 Lv.N+1" 的 N),作为 expected_level 发出。</summary>
        public event Action<uint> UpgradeRequested;
        // 活动(B6a):读取只是"请求排队"(接到 GuildClient.QueueActivities,由 DrainQueued 在空闲帧发出),
        // 所以 Busy 时也会触发;写操作是点灯 / 领团圆礼,参数是视图里的 activity_id。
        public event Action ActivitiesRequested;
        public event Action<uint> LanternRequested, ReunionRequested;
        /// <summary>同道历练(B6b):发出邀请。参数是活动 id 与整支队伍(自己在首位,其余按点选顺序)。</summary>
        public event Action<uint, IReadOnlyList<ulong>> TrialRequested;
        /// <summary>
        /// 同道历练(B6b):应答邀请房间。参数是房间 id 与是否同意;发起人传 false 即取消邀请。
        /// 房间 id 是按钮 / 邀请框画出来那一刻看到的那个,不是点击那一刻视图里的。
        /// </summary>
        public event Action<ulong, bool> TrialInviteResponded;
        /// <summary>帮会全天帮战 V2 入口按钮点击事件。</summary>
        public event Action GuildWarRequested;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool ModalVisible => _modal != null && _modal.gameObject.activeSelf;
        /// <summary>申请视图是否正在显示；GuildClient.DrainQueued 据此决定重拉列表还是只刷角标。</summary>
        public bool ShowingApplications => IsVisible && Page == GuildPage.Members && _showApplications;
        /// <summary>活动页是否正在显示;GuildClient.DrainQueued 只在它为真时重拉活动视图。</summary>
        public bool ShowingActivities => IsVisible && Page == GuildPage.Activities;
        public GuildPage Page { get; private set; }
        public const int MembersPerPage = 5;
        public const int GoodsPerPage = 6;
        private readonly RectTransform _root, _body, _frame, _rail;
        private readonly TMP_Text _status, _summary;
        private readonly ScrollRect _statusScroll;
        private readonly CanvasGroup _frameInput;
        private readonly Button[] _tabs = new Button[6];
        private readonly Image[] _tabMarkers = new Image[6];
        private readonly Button _refresh;
        private readonly Button _openGuildWar;
        private RectTransform _modal;
        private GuildClient _client;
        private GuildWarOverviewSnapshot _warOverview;
        private GameObject _returnFocus, _modalReturnFocus;
        private int _memberPage;
        private bool _onlineOnly;
        private string _memberSearch = "";
        // 成员页的第二个视图(入帮申请审批)。换帮、换角都要清零,否则会带着上一个帮会的翻页进来。
        private bool _showApplications;
        private int _applicationPage;
        private ulong _guildId;
        // 商店页的分类(1 修行补给 / 2 帮会珍藏 / 3 节庆好礼)与翻页。换帮、换角都要复位。
        private int _shopCategory = 1, _shopPage;
        // 捐献页 / 商店页自动拉取的"已经拉过一次"标志:没有快照或快照过时时进页面只自动拉一次,
        // 失败了由玩家点刷新,不在每帧 Render 里反复重发。隔离期间清零,重连后允许再拉一次。
        private bool _autoDonations, _autoShop;
        // 活动页同理:一份缺失 / 过时的活动快照最多自动排一次重拉。
        private bool _autoActivities;
        // 活动页顶部的重置倒计时。Tick 每帧只改它的文字(不重建界面);正文重建时随 Clear 一起销毁。
        private TMP_Text _activityReset;
        // ── 同道历练(B6b)──
        public const int TrialMembersPerPage = 6;
        // 选人框的状态:按点选顺序记下的同道(不含自己)、翻页、可选人数范围(= 队伍人数范围各减去自己)。
        // 点选 / 翻页会重画选人框,这些要留着;从卡片上重新打开、关窗、换帮、换角时清空。
        private readonly List<ulong> _trialSelected = new List<ulong>();
        private int _trialPage, _trialMinOthers, _trialMaxOthers;
        private Button _trialConfirm;
        // 已经为它弹过邀请框的房间:同一个房间只自动弹一次(玩家按 Esc 关掉后不再反复弹,卡片上的"响应邀请"还在)。
        private ulong _inviteModalLobbyId;
        // 正开着的邀请框:它对应的房间(0 = 没开)、截止时刻、倒计时那行字和两个按钮。弹窗挂在 _root 上、不随 Render 重建,
        // 所以每次 Render 末尾由 SyncTrialModals 对一遍 —— 房间不再等我应答就关掉,请求在途时按钮置灰。
        private ulong _openInviteLobbyId, _openInviteExpireMs;
        private TMP_Text _inviteCountdown;
        private Button _inviteAccept, _inviteDecline;

        public GuildWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("GuildWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(0.010f, 0.036f, 0.030f, 0.86f); shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            // 1:1 原生 1932×814 整数像素渲染（右侧 17px 透明留白居中补偿 +8.5px），彻底消除 0.995x/1.327x 非整数重采样模糊
            _frame = QdaoUguiFactory.CreateCenteredRect("GuildFrame", _root, 1932, 814);
            _frame.anchoredPosition = new Vector2(8f, 0f);
            _frame.localScale = UnityEngine.Vector3.one;
            QdaoMaster1to1.AttachSafeFit(_frame, 1932f, 814f, 1915f, 814f);
            _frameInput = _frame.gameObject.AddComponent<CanvasGroup>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_frame);
            // 使用 TeamStyleCommon V2.1 模块化母壳拼装，彻底淘汰带黑底抠字与中秋兔灯的 guild_empty_shell。
            var shell = Art(_frame, "guild_empty_shell", 118, 44, 1696, 748);
            shell.name = "GuildShell";
            shell.type = shell.sprite != null && shell.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            shell.raycastTarget = false;
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(shell.rectTransform, 1696f, 748f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", _frame, (1932f - 520f) * 0.5f, -12f, 520f, 96f, plaqueSp, false).preserveAspect = true;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", _frame, 1794f, 78f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            var gTitle = FidelityLabel(_frame, "GuildTitle", UiText.Get(UiTextIds.UI_GUILD_0185), 836, 12, 260, 50, 36, Cream, align: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(gTitle, QdaoUiTypographyRole.Title);
            var innerCardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (innerCardSp != null)
            {
                var leftRailCard = QdaoUguiFactory.CreateImage("GuildLeftRailCard", _frame, 168f, 160f, 574f, 614f, innerCardSp, false);
                leftRailCard.type = Image.Type.Sliced;
                var rightBodyCard = QdaoUguiFactory.CreateImage("GuildRightBodyCard", _frame, 776f, 160f, 996f, 522f, innerCardSp, false);
                rightBodyCard.type = Image.Type.Sliced;
            }
            string[] titles = { UiText.Get(UiTextIds.UI_GUILD_0186), UiText.Get(UiTextIds.UI_GUILD_0187), UiText.Get(UiTextIds.UI_GUILD_0188), UiText.Get(UiTextIds.UI_GUILD_0189), UiText.Get(UiTextIds.UI_GUILD_0190), UiText.Get(UiTextIds.UI_GUILD_0191) };
            for (int i = 0; i < _tabs.Length; i++)
            {
                GuildPage page = (GuildPage)i;
                _tabs[i] = NamedButton(_frame, "GuildTab_" + page, titles[i],
                    190 + i * 264, 88, 257, 60, () => Show(page), key: "guild_tab_normal", fontSize: 28);
                _tabMarkers[i] = Line(_tabs[i].transform, "SelectedTabMarker", 110, 52, 37, 2);
                _tabMarkers[i].color = QdaoUguiTheme.Html("#E3C681");
            }
            _openGuildWar = GuildWarUiArt.ActionButton(_frame, "OpenGuildWar", UiText.Get(UiTextIds.GAME_GUILD_0261), 1524, 34, 204, 46,
                () => GuildWarRequested?.Invoke(), danger: true, fontSize: 22);
            _openGuildWar.gameObject.SetActive(false);
            var closeGuildBtn = NamedButton(_frame, "CloseGuild", "", 1742, -14, 108, 112, Hide, key: "guild_close");
            closeGuildBtn.GetComponent<Image>().preserveAspect = true;
            _rail = QdaoUguiFactory.CreateRect("GuildIdentity", _frame, 183, 171, 544, 595);
            _body = QdaoUguiFactory.CreateRect("GuildContent", _frame, 795, 175, 957, 503);
            FidelityLabel(_frame, "GuildContributionFooterLabel", UiText.Get(UiTextIds.UI_GUILD_0192), 798, 704, 315, 22, 17, Muted);
            _summary = FidelityLabel(_frame, "GuildMyContribution", "", 798, 728, 315, 34, 23, Ink);
            // Dedicated ivory gap: entries end at678; status ends703; contribution/actions start704.
            var statusViewport = QdaoUguiFactory.CreateRect("GuildRuntimeStatusViewport", _frame, 798, 678, 540, 25);
            var statusHit = statusViewport.gameObject.AddComponent<Image>();
            statusHit.color = new Color(1, 1, 1, .001f); statusHit.raycastTarget = true;
            statusViewport.gameObject.AddComponent<RectMask2D>();
            _status = FidelityLabel(statusViewport, "GuildRuntimeStatus", "", 0, 0, 540, 25, 16, Muted);
            _status.overflowMode = TextOverflowModes.Overflow;
            _status.raycastTarget = false;
            _statusScroll = statusViewport.gameObject.AddComponent<ScrollRect>();
            _statusScroll.viewport = statusViewport; _statusScroll.content = _status.rectTransform;
            _statusScroll.horizontal = true; _statusScroll.vertical = false;
            _statusScroll.movementType = ScrollRect.MovementType.Clamped;
            _statusScroll.scrollSensitivity = 36;
            NamedButton(_frame, "GuildFooterMembers", UiText.Get(UiTextIds.UI_GUILD_0193), 1122, 704, 229, 58, () => Show(GuildPage.Members), fontSize: 27);
            _refresh = NamedButton(_frame, "RefreshGuild", UiText.Get(UiTextIds.UI_GUILD_0194), 1365, 692, 414, 80, RefreshCurrentPage, true, fontSize: 33);
        }
        // Existing five page renderers retain their original coordinate system and
        // every real callback. Only their uniform presentation scale changes.
        private void ConfigureFidelityBody()
        {
            bool overview = Page == GuildPage.Overview && _client?.Info != null;
            float scale = overview ? 1f : 957f / 1508f;
            _body.localScale = new UnityEngine.Vector3(scale, scale, 1);
            _body.sizeDelta = overview ? new Vector2(957, 503) : new Vector2(1508, 610);
            _body.anchoredPosition = new Vector2(795, overview ? -175 : -197);
        }
        private ulong MyContributionTotal(GuildInfo info)
        {
            foreach (var member in info.Members) if (member.PlayerId == _client.PlayerId) return member.ContributionTotal;
            return 0;
        }
        private bool Busy => _client == null || _client.Busy || _client.RequiresReconnect;
        /// <summary>
        /// 右下角"刷新"只刷当前页的数据源;未入帮时捐献 / 商店页显示的是总览,刷的也是帮会快照
        /// (活动页未入帮时有自己的空态,刷的同样是帮会快照)。
        /// </summary>
        private void RefreshCurrentPage()
        {
            if (Busy) return;
            if (_client?.HasPendingEconomyWrite == true) { EconomyRecoveryRequested?.Invoke(); return; }
            bool inGuild = _client?.Info != null;
            if (Page == GuildPage.Ranking) RankRequested?.Invoke(_client?.Rank?.Page ?? 1);
            else if (Page == GuildPage.Donate && inGuild) DonationsRequested?.Invoke();
            else if (Page == GuildPage.Shop && inGuild) ShopRequested?.Invoke();
            else if (Page == GuildPage.Activities && inGuild) ActivitiesRequested?.Invoke();
            else RefreshRequested?.Invoke();
        }
        public void SetClient(GuildClient client)
        {
            ulong guildId = client?.Info?.GuildId ?? 0;
            if (_guildId != guildId)
            {
                CloseModal(); _memberPage = 0; _showApplications = false; _applicationPage = 0;
                _shopCategory = 1; _shopPage = 0; _autoDonations = _autoShop = _autoActivities = false;
                ResetTrialState();
            }
            _guildId = guildId; _client = client;
            if (IsVisible) Render();
        }
        /// <summary>历练的选人与"已弹过邀请框"都属于某一次打开、某一个帮会:关窗、换帮、换角时清掉。</summary>
        private void ResetTrialState() { _trialSelected.Clear(); _trialPage = 0; _inviteModalLobbyId = 0; }
        public void Show(GuildPage page = GuildPage.Overview)
        {
            bool opening = !IsVisible;
            if (opening) _returnFocus = EventSystem.current?.currentSelectedGameObject;
            CloseModal(); Page = page; _autoDonations = _autoShop = _autoActivities = false; _root.gameObject.SetActive(true); Render();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_tabs[(int)Page].gameObject);
            if (page == GuildPage.Ranking && _client?.Rank == null && !Busy) RankRequested?.Invoke(1);
        }
        public void Hide()
        {
            CloseModal(); ResetTrialState();
            bool wasVisible = IsVisible; _root.gameObject.SetActive(false);
            if (wasVisible && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_returnFocus != null && _returnFocus.activeInHierarchy ? _returnFocus : null);
            _returnFocus = null;
        }
        public void Back() { if (ModalVisible) CloseModal(); else Hide(); }
        public void SetWarOverview(GuildWarOverviewSnapshot warOverview)
        {
            _warOverview = warOverview;
            if (IsVisible && Page == GuildPage.Overview) Render();
        }
        public void ResetSession()
        {
            Hide(); _client = null; _warOverview = null; _guildId = 0;
            Page = GuildPage.Overview; _memberPage = 0; _onlineOnly = false; _memberSearch = "";
            _showApplications = false; _applicationPage = 0;
            _shopCategory = 1; _shopPage = 0; _autoDonations = _autoShop = _autoActivities = false;
            Clear(_body); Clear(_rail); _activityReset = null;
        }
        private void Render()
        {
            string focusName = null;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null && (selected.transform.IsChildOf(_body) || selected.transform.IsChildOf(_rail))) focusName = selected.name;
            Clear(_rail); Clear(_body); _activityReset = null;
            ConfigureFidelityBody();
            _status.text = _client?.Status ?? UiText.Get(UiTextIds.UI_GUILD_0195);
            // Preserve the complete authoritative message; long status is draggable/wheel-scrollable.
            _status.rectTransform.sizeDelta = new Vector2(Mathf.Max(540, _status.GetPreferredValues(_status.text).x + 8), 25);
            _statusScroll.horizontalNormalizedPosition = 0;
            _summary.text = _client?.Info == null ? UiText.Get(UiTextIds.UI_GUILD_0196) :
                GuildClient.FormatAmount(MyContributionBalance(_client.Info)) + " / " + GuildClient.FormatAmount(MyContributionTotal(_client.Info));
            _refresh.interactable = !Busy;
            if (_openGuildWar != null) _openGuildWar.gameObject.SetActive(_client?.Info != null);
            _refresh.GetComponentInChildren<TMP_Text>().text = _client?.HasPendingEconomyWrite == true ? UiText.Get(UiTextIds.UI_GUILD_0197) : UiText.Get(UiTextIds.UI_BATTLE_0456);
            for (int i = 0; i < _tabs.Length; i++)
            {
                bool active = i == (int)Page;
                _tabs[i].image.sprite = Load(active ? "guild_tab_selected" : "guild_tab_normal");
                var caption = _tabs[i].GetComponentInChildren<TMP_Text>();
                if (caption != null)
                {
                    caption.color = active ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk;
                    QdaoUguiTheme.ApplyTypography(caption, active ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
                }
                _tabMarkers[i].gameObject.SetActive(active);
            }
            RenderIdentity();
            switch (Page)
            {
                case GuildPage.Overview: RenderOverview(); break;
                case GuildPage.Members: RenderMembers(); break;
                case GuildPage.Ranking: RenderRanking(); break;
                case GuildPage.Donate: RenderDonate(); break;
                case GuildPage.Activities: RenderActivities(); break;
                case GuildPage.Shop: RenderShop(); break;
            }
            if (!string.IsNullOrEmpty(focusName) && EventSystem.current != null)
                foreach (var control in _frame.GetComponentsInChildren<Selectable>())
                    if (control.name == focusName && control.IsInteractable()) { EventSystem.current.SetSelectedGameObject(control.gameObject); break; }
            // 历练的两个弹窗不在正文区里:先把开着的对一遍(该关的关、按钮跟上 Busy),再看要不要弹邀请框。都不触发事件。
            SyncTrialModals();
            MaybeShowTrialInvite();
            // 必须是最后一行:事件会同步走到 Request → Changed → SetClient → Render,
            // 嵌套的那次重建要发生在本次构建(含焦点恢复)全部完成之后。
            MaybeAutoRequest();
        }
        /// <summary>
        /// 进捐献页 / 商店页时,没有快照或快照已过时(帮会等级 / 本人帮贡变了、过了日 / 周切点,
        /// 见 GuildClient.DonationsNeedReload)就自动拉一次;每次进入最多一次(见 _autoDonations 注释)。
        /// 推送已排队重拉本页时让给 DrainQueued:它排在帮会快照之后,自己再拉一次会把"已入账 / 已发放"文案盖掉。
        /// 活动页(B6a)同一套规则,区别只有两点:它的"拉取"是排队(ActivitiesRequested → GuildClient.QueueActivities),
        /// 所以 Busy 时也照排;过没过日切点 / 档期切点按服务端时钟估算(GuildClient.ActivityServerNowMs),不读本机墙钟。
        /// </summary>
        private void MaybeAutoRequest()
        {
            if (_client == null || _client.RequiresReconnect) { _autoDonations = _autoShop = _autoActivities = false; return; }
            ulong now = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            bool donationsDue = _client.DonationsNeedReload(now), shopDue = _client.ShopNeedsReload(now);
            bool activitiesDue = _client.ActivitiesNeedReload(_client.ActivityServerNowMs);
            // 拿到新鲜快照才复位:它日后再过时,停在本页也能再自动拉一次 —— 升级、帮贡变化伴随回包 / 推送,
            // 经 Changed → Render 走到这里;跨日 / 周切点没有任何事件,由 GuildUiRoot 每帧调的 Tick 走到这里。
            // 仍过时就不复位 —— 拉取失败、或本地时钟比服务端快时拉回来的照样"过时",复位会让每次 Render / Tick 都重发。
            if (!donationsDue) _autoDonations = false;
            if (!shopDue) _autoShop = false;
            if (!activitiesDue) _autoActivities = false;
            if (!IsVisible || _client.Info == null) return;
            if (Page == GuildPage.Activities)
            {
                // 打开窗口那一发 GetPlayerGuild 还在路上(Busy)时进活动页也要排上,否则页面会停在"正在读取"。
                // 推送 / 刷新键已经排过队就不再触发事件,但同样记作"拉过了"。
                if (activitiesDue && !_autoActivities)
                { _autoActivities = true; if (!_client.ActivitiesQueued) ActivitiesRequested?.Invoke(); }
                return;
            }
            if (_client.Busy) return;
            if (Page == GuildPage.Donate && donationsDue && !_autoDonations && !_client.DonationsQueued)
            { _autoDonations = true; DonationsRequested?.Invoke(); }
            else if (Page == GuildPage.Shop && shopDue && !_autoShop && !_client.ShopQueued)
            { _autoShop = true; ShopRequested?.Invoke(); }
        }
        /// <summary>
        /// 由 GuildUiRoot 每帧调用(排在 DrainQueued 之后)。停在捐献 / 商店页跨过 05:00 或周切点时,
        /// 服务端不推送、也没有回包,Render 不会发生,"今日 2/2" 与置灰的按钮会一直挂着;这里补判一次快照是否过时。
        /// 只做两次时间比较、不重建界面;不连发的约束(一份过时的快照最多自动拉一次)仍由 _autoDonations / _autoShop 保证。
        /// 活动页(B6a)同理:停在本页跨过 05:00 或某个活动的开始 / 结束时刻时自动排一次重拉;另外顺手把顶部的重置倒计时改成最新的(只改一行文字)。
        /// 同道历练(B6b):邀请房间到期同样没有推送,由这里(经 ActivitiesNeedReload)排一次重拉;邀请框里的倒计时也在这里走;
        /// 别的弹窗刚关掉(那不会触发 Render)而邀请还等着应答时,在这里补弹。
        /// </summary>
        public void Tick()
        {
            if (!IsVisible || Busy) return;
            if (Page == GuildPage.Activities)
            {
                if (_activityReset != null)
                {
                    string countdown = ActivityResetText();
                    if (_activityReset.text != countdown) _activityReset.text = countdown;
                }
                if (_inviteCountdown != null)
                {
                    string remaining = InviteCountdownText();
                    if (_inviteCountdown.text != remaining) _inviteCountdown.text = remaining;
                }
                MaybeShowTrialInvite();
            }
            else if (Page != GuildPage.Donate && Page != GuildPage.Shop) return;
            MaybeAutoRequest();
        }
        private void RenderIdentity()
        {
            var crest = Art(_rail, "guild_crest", 28, 1, 207, 188);
            crest.name = "GuildCrest";
            crest.type = Image.Type.Simple;
            crest.raycastTarget = false;
            var emblemInfo = _client?.Info;
            if (emblemInfo != null && emblemInfo.EmblemSkinId != 0u)
            {
                var emblemSprite = MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadGuildEmblem(emblemInfo.EmblemSkinId);
                if (emblemSprite != null)
                {
                    crest.sprite = emblemSprite;
                    crest.preserveAspect = true;
                }
            }
            // 若已拉取帮战 V2 战况，在帮旗旁叠挂动态灵脉镇守与本周功臣徽牌（不改变原帮会测试的既有控件坐标）。
            var honor = _warOverview?.BannerHonor;
            if (honor != null && (honor.OccupiedLeylineId != 0 || honor.WeeklyMvps.Count > 0))
            {
                string honorTag = honor.OccupiedLeylineId != 0
                    ? UiText.Get(UiTextIds.UI_GUILD_0198) + GuildWarText.LeylineName(honor.OccupiedLeylineId)
                    : UiText.Get(UiTextIds.UI_GUILD_0199);
                if (honor.WeeklyMvps.Count > 0) honorTag += " | " + string.Join("·", honor.WeeklyMvps);
                GuildWarUiArt.Art(_rail, "GuildBannerHonorBg", "tag_exclusive_bg", 16f, 146f, 232f, 34f);
                GuildWarUiArt.Label(_rail, "GuildBannerHonorText", honorTag, 22f, 148f, 220f, 30f, 15f,
                    GuildWarUiArt.LightText, align: TextAlignmentOptions.Center);
            }
            var info = _client?.Info;
            var name = FidelityLabel(_rail, "GuildName", info?.Name ?? UiText.Get(UiTextIds.UI_GUILD_0200), 268, 12, 258, 78, 37, Ink, true);
            name.enableAutoSizing = true; name.fontSizeMin = 20; name.fontSizeMax = 37;
            if (info == null)
            {
                FidelityLabel(_rail, "GuildNoMembership", UiText.Get(UiTextIds.UI_GUILD_0201), 20, 218, 492, 160, 27, Muted, true);
                NamedButton(_rail, "BrowseGuilds", UiText.Get(UiTextIds.UI_GUILD_0202), 135, 539, 260, 58, () => Show(GuildPage.Ranking), true, fontSize: 27);
                return;
            }
            Art(_rail, "guild_level_plate", 274, 74, 171, 55);
            FidelityLabel(_rail, "GuildLevel", UiText.Format(UiTextIds.UI_GUILD_0203, info.Level), 283, 79, 153, 44, 25, Ink, align: TextAlignmentOptions.Center);
            if (_client.IsLeader)
            {
                NamedButton(_rail, "RenameGuild", UiText.Get(UiTextIds.UI_GUILD_0204), 453, 81, 74, 42, ShowRename, enabled: !Busy, fontSize: 21);
                NamedButton(_rail, "CustomizeGuildEmblem", UiText.Get(UiTextIds.UI_GUILD_0205), 16, 108, 74, 38, ShowGuildEmblemModal, enabled: !Busy, fontSize: 19);
            }
            if (_client.IsOfficerOrLeader)
                NamedButton(_rail, "UpgradeGuild", info.UpgradeCostFunds == 0 ? UiText.Get(UiTextIds.GAME_CORELOOP_0271) : UiText.Get(UiTextIds.UI_GUILD_0206), 265, 139, 115, 40,
                    ShowUpgrade, enabled: _client.CanUpgrade && !Busy, fontSize: 22);
            if (_client.CanEditAnnouncement)
                NamedButton(_rail, "EditGuildAnnouncement", UiText.Get(UiTextIds.UI_GUILD_0207), 391, 139, 134, 40, ShowAnnouncement, enabled: !Busy, fontSize: 21);
            string leader = string.IsNullOrWhiteSpace(info.LeaderName) ? info.LeaderId.ToString() : info.LeaderName;
            string[] labels = { UiText.Get(UiTextIds.UI_GUILD_0208), UiText.Get(UiTextIds.UI_GUILD_0209), UiText.Get(UiTextIds.GAME_TOURNAMENT_0104), UiText.Get(UiTextIds.UI_GUILD_0210) };
            string[] values = { leader, info.GuildId.ToString(), info.Members.Count + " / " + info.MaxMembers, GuildClient.FormatAmount(info.Funds) };
            for (int i = 0; i < labels.Length; i++)
            {
                float y = 181 + i * 38;
                FidelityLabel(_rail, "GuildDetailLabel_" + i, labels[i], 19, y, 200, 34, 23, Muted);
                string[] originalLabel={"detail-leader","detail-id","detail-members","detail-funds"};
                ExactArt(_rail,originalLabel[i],22,181+i*38,i==3?119:112,36);
                FidelityLabel(_rail, "GuildDetailValue_" + i, values[i], 241, y, 283, 34, 23, Ink);
                if (i == 2) _rail.Find("GuildDetailValue_" + i).name = "GuildMemberCount";
                if (i == 3) _rail.Find("GuildDetailValue_" + i).name = "GuildFunds";
                Line(_rail, "GuildDetailRule_" + i, 15, y + 34, 511, 1);
            }
            FidelityLabel(_rail, "GuildUpgradeFundsLabel", UiText.Get(UiTextIds.UI_GUILD_0211), 16, 340, 119, 31, 21, Ink);
            Art(_rail, "guild_progress_track", 135, 338, 392, 37);
            double ratio = info.UpgradeCostFunds == 0 ? 1 : Math.Min(1d, (double)info.Funds / info.UpgradeCostFunds);
            if (ratio > 0) Art(_rail, "guild_progress_fill", 147, 346, (float)(368 * ratio), 21);
            var upgradeFundsText = FidelityLabel(_rail, "GuildUpgradeFundsValue", info.UpgradeCostFunds == 0 ? UiText.Get(UiTextIds.GAME_CORELOOP_0271) :
                GuildClient.FormatAmount(info.Funds) + " / " + GuildClient.FormatAmount(info.UpgradeCostFunds), 149, 343, 365, 27, 17,
                Ink, align: TextAlignmentOptions.Center);
            if (ratio > 0)
            {
                // Keep identical full text geometry; only the actual green fill reveals ivory glyphs.
                var filledClip = QdaoUguiFactory.CreateRect("GuildUpgradeFundsFilledClip", _rail, 147, 346, (float)(368 * ratio), 21);
                filledClip.gameObject.AddComponent<RectMask2D>();
                var filledText = FidelityLabel(filledClip, "GuildUpgradeFundsFilledValue", upgradeFundsText.text,
                    2, -3, 365, 27, 17, Cream, align: TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyTypographyAuto(filledText);
                filledText.fontStyle = upgradeFundsText.fontStyle;
            }
            Art(_rail, "guild_announcement", -2, 388, 546, 144);
            FidelityLabel(_rail, "GuildAnnouncementHeading", UiText.Get(UiTextIds.UI_GUILD_0212), 37, 396, 471, 36, 26, Jade);
            ExactArt(_rail,"announcement-heading",39,400,125,33);
            FidelityLabel(_rail, "GuildAnnouncementExcerpt", string.IsNullOrWhiteSpace(info.Announcement) ? UiText.Get(UiTextIds.UI_GUILD_0213) : info.Announcement,
                39, 438, 466, 78, 23, Ink, true);
            NamedButton(_rail, "GuildMembersEntry", UiText.Get(UiTextIds.UI_GUILD_0214), 0, 540, 146, 58, () => Show(GuildPage.Members), fontSize: 25);
            NamedButton(_rail, "ReadGuildAnnouncement", UiText.Get(UiTextIds.UI_GUILD_0215), 158, 539, 229, 58, ShowReadAnnouncement, fontSize: 26);
            NamedButton(_rail, "LeaveOrDisbandGuild", _client.IsLeader ? UiText.Get(UiTextIds.UI_GUILD_0216) : UiText.Get(UiTextIds.UI_GUILD_0217), 398, 540, 145, 58,
                () => Confirm(_client.IsLeader ? UiText.Get(UiTextIds.UI_GUILD_0218) : UiText.Get(UiTextIds.UI_GUILD_0219),
                    _client.IsLeader ? UiText.Get(UiTextIds.UI_GUILD_0220) : UiText.Get(UiTextIds.UI_GUILD_0221),
                    () => { if (_client.IsLeader) DisbandRequested?.Invoke(); else LeaveRequested?.Invoke(); }), enabled: !Busy, fontSize: 22);
        }
        private void RenderOverview()
        {
            var info = _client?.Info;
            if (info == null)
            {
                Heading(_body, UiText.Get(UiTextIds.UI_GUILD_0222), 24, 56, 1100, 88, 54);
                Text(_body, _client?.HasLoaded == true ? UiText.Get(UiTextIds.UI_GUILD_0223)
                    : _client?.RequiresReconnect == true ? GuildClient.RecoveryMessage : UiText.Get(UiTextIds.UI_GUILD_0224), 24, 178, 1090, 140, 32, Muted, true);
                Art(_body, "lantern", 1250, 54, 154, 275, true);
                NamedButton(_body, "OpenGuildRanking", UiText.Get(UiTextIds.UI_GUILD_0202), 24, 354, 350, 88, () => Show(GuildPage.Ranking), true);
                NamedButton(_body, "OpenCreateGuild", UiText.Get(UiTextIds.UI_GUILD_0225), 412, 354, 350, 88, ShowCreate,
                    enabled: _client?.HasLoaded == true && !Busy);
                Line(_body, "EmptyStateRule", 24, 504, 1460);
                // MyApplications 为 null 只表示“还没拉过”,不能当成“没有申请”:此时仍显示原文案。
                var pending = _client?.MyApplications;
                Text(_body, pending != null && pending.Count > 0
                    ? UiText.Get(UiTextIds.UI_GUILD_0226) + pending.Count + UiText.Get(UiTextIds.UI_GUILD_0227)
                    : UiText.Get(UiTextIds.UI_GUILD_0228), 24, 532, 1460, 55, 28, Muted);
                return;
            }
            FidelityLabel(_body, "GuildOverviewMembersTitle", UiText.Get(UiTextIds.UI_GUILD_0187), 10, 0, 440, 41, 30, Jade);
            ExactArt(_body,"members-heading",9,-4,149,42);
            int online = 0;
            foreach (var member in info.Members) if (member.Online) online++;
            FidelityLabel(_body, "GuildOverviewOnlineLabel", UiText.Get(UiTextIds.UI_GUILD_0229), 776, 2, 92, 36, 23, Muted, align: TextAlignmentOptions.MidlineRight);
            ExactArt(_body,"online-heading",799,1,65,35);
            FidelityLabel(_body,"GuildOnlineFraction",online+"/"+info.Members.Count,875,0,72,36,25,Ink,align:TextAlignmentOptions.MidlineRight);
            FidelityLabel(_body, "GuildOnlineCount", online + UiText.Get(UiTextIds.UI_GUILD_0230), 753, 4, 95, 36, 25, Color.clear, align: TextAlignmentOptions.MidlineRight);
            FidelityLabel(_body, "GuildOverviewOnlineTotal", " / " + info.Members.Count, 848, 4, 99, 36, 25, Color.clear);
            ExactArt(_body,"table-header",-1,42,957,40);
            FidelityLabel(_body, "GuildOverviewMemberColumn", UiText.Get(UiTextIds.GAME_TOURNAMENT_0104), 142, 43, 180, 36, 22, Muted);
            FidelityLabel(_body,"GuildOverviewLevelColumn",UiText.Get(UiTextIds.UI_GUILD_0231),329,43,90,36,22,Muted,align:TextAlignmentOptions.Center);
            FidelityLabel(_body, "GuildOverviewRoleColumn", UiText.Get(UiTextIds.UI_GUILD_0232), 490, 43, 110, 36, 22, Muted);
            FidelityLabel(_body, "GuildOverviewContributionColumn", UiText.Get(UiTextIds.UI_GUILD_0233), 655, 43, 165, 36, 22, Muted);
            FidelityLabel(_body, "GuildOverviewOnlineColumn", UiText.Get(UiTextIds.UI_GUILD_0234), 829, 43, 116, 36, 22, Muted);
            var members = new List<GuildMember>(info.Members);
            members.Sort((a,b) => { int rank = b.Role.CompareTo(a.Role); return rank != 0 ? rank : a.PlayerId.CompareTo(b.PlayerId); });
            for (int i = 0; i < Math.Min(5, members.Count); i++)
            {
                var member = members[i]; float[] sourceRowY={81,136,193,249,305};float[] sourceRowHeight={55,57,56,56,58};
                float y=sourceRowY[i];
                bool self = member.PlayerId == _client.PlayerId;
                ExactArt(_body,self?"row-self":"row-normal",0,y,957,sourceRowHeight[i]);
                // No character appearance is present in GuildMember; use approved default portraits.
                float[] sourcePortraitY={83,136,192,250,306};
                Art(_body, "guild_portrait_" + (i + 1), 60, sourcePortraitY[i], 63, 58, true);
                if (self) Art(_body, "guild_self_mark", 13, y + 11, 36, 36, true);
                FidelityLabel(_body, "GuildOverviewMemberName_" + i, MemberDisplayName(member), 142, y + 6, 200, 43, 27, Ink);
                // GuildMember currently has no level field: retain the approved column without inventing example levels.
                FidelityLabel(_body,"GuildOverviewMemberLevel_"+i,"—",329,y+6,90,43,26,Muted,align:TextAlignmentOptions.Center);
                FidelityLabel(_body, "GuildOverviewMemberRole_" + i, RoleName(member.Role), 490, y + 6, 118, 43, 27, Ink);
                FidelityLabel(_body, "GuildOverviewMemberContribution_" + i, GuildClient.FormatAmount(member.ContributionTotal), 665, y + 6, 155, 43, 26, Ink);
                var dot = QdaoUguiFactory.CreateImage("GuildOnlineDot_" + i, _body, 829, y + 23, 16, 16,
                    QdaoUguiTheme.LoadSprite(QdaoUguiTheme.StatusDotSpritePath));
                dot.color = QdaoUguiTheme.Html(member.Online ? "#409951" : "#928772");
                FidelityLabel(_body, "GuildOverviewMemberOnline_" + i, member.Online ? UiText.Get(UiTextIds.UI_GUILD_0229) : UiText.Get(UiTextIds.UI_GUILD_0235), 859, y + 6, 91, 43, 24, member.Online ? Ink : Muted);
            }
            if (members.Count == 0) FidelityLabel(_body, "GuildOverviewNoMembers", UiText.Get(UiTextIds.UI_GUILD_0236), 70, 151, 810, 78, 30, Muted, align: TextAlignmentOptions.Center);
            FidelityOverviewEntry("GuildOverviewDonate", UiText.Get(UiTextIds.UI_GUILD_0189), "guild_entry_donate", GuildPage.Donate, 0, 218);
            FidelityOverviewEntry("GuildOverviewRanking", UiText.Get(UiTextIds.UI_GUILD_0188), "guild_entry_scroll", GuildPage.Ranking, 231, 220);
            FidelityOverviewEntry("GuildOverviewActivities", UiText.Get(UiTextIds.UI_GUILD_0190), "guild_entry_activity", GuildPage.Activities, 469, 219);
            FidelityOverviewEntry("GuildOverviewShop", UiText.Get(UiTextIds.UI_GUILD_0191), "guild_entry_shop", GuildPage.Shop, 701, 245);
        }
        private void FidelityOverviewEntry(string name, string label, string key, GuildPage page, float x, float width)
        {
            float sourceX=page==GuildPage.Donate?0:page==GuildPage.Ranking?242:page==GuildPage.Activities?484:726;
            width=page==GuildPage.Shop?230:228;
            var cardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            var button = QdaoUguiFactory.CreateArtButton(name, _body, sourceX, 377, width, 122, cardSp, out var image);
            image.type = cardSp != null && cardSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.color = Color.white;
            TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(button);
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() => Show(page));
            string iconKey = page == GuildPage.Donate ? "pill"
                : page == GuildPage.Ranking ? "scroll"
                : page == GuildPage.Activities ? "lantern"
                : "furnace";
            var ic = QdaoUguiFactory.CreateImage(name + "Icon", button.transform, (width - 62f) * 0.5f, 12f, 62f, 62f, GuildSprite(iconKey), false);
            ic.preserveAspect = true;
            FidelityLabel(button.transform, name + "Caption", label, 12, 80, width - 24, 34, 23, Ink, align: TextAlignmentOptions.Center);
        }
        private void OverviewMetric(string name, string label, string value, float x, int valueFontSize = 43)
        {
            if (x > 0) Line(_body, name + "Divider", x - 24, 127, 1.5f, 95);
            Text(_body, label, x, 118, 350, 46, 30, Muted);
            var text = Text(_body, value, x, 164, 350, 64, valueFontSize);
            // 帮贡 / 资金涨到七八位数时一格放不下:只在超宽时往下缩,下限仍是 Text() 的 30 号。
            text.enableAutoSizing = true; text.fontSizeMin = 30; text.fontSizeMax = valueFontSize;
            text.name = name;
        }
        private void OverviewEntry(string name, string label, string icon, GuildPage page, float x)
        {
            var button = NamedButton(_body, name, "", x, 533, 292, 75, () => Show(page));
            GuildIcon(button.transform, icon, 14, 11, 54);
            var caption = Text(button.transform, label, 80, 0, 199, 75, 32, alignment: TextAlignmentOptions.Center);
            QdaoUguiTypography.ApplyButton(caption);
        }
        private void RenderMembers()
        {
            var info = _client?.Info;
            if (info == null) { RenderOverview(); return; }
            // 身份被降为帮众后申请视图立刻失效(服务端也会拒),自动落回成员列表。
            bool applications = _showApplications && _client.IsOfficerOrLeader;
            RenderMemberToolbar(info, applications);
            if (applications) RenderApplications();
            else RenderMemberList(info);
        }
        private void RenderMemberToolbar(GuildInfo info, bool applications)
        {
            NamedButton(_body, "OnlineGuildMembers", _onlineOnly ? UiText.Get(UiTextIds.UI_GUILD_0237) : UiText.Get(UiTextIds.UI_GUILD_0238), 0, 0, 295, 66,
                () => { _onlineOnly = !_onlineOnly; _memberPage = 0; Render(); }, _onlineOnly, fontSize: 27);
            // Text() 会把字号抬到至少 30(保 1280 缩放下可读),传 26 也不会变小;8 个字约 240 宽,
            // 所以标签从 230 放宽到 260,输入框右移 30、收窄 30,右缘 1026 不动。
            Text(_body, UiText.Get(UiTextIds.UI_GUILD_0239), 316, 3, 260, 58, 27, Muted);
            var search = Input(_body, "GuildMemberSearch", 586, 0, 440, 66, UiText.Get(UiTextIds.UI_GUILD_0240), 20);
            search.SetTextWithoutNotify(_memberSearch);
            NamedButton(_body, "SearchGuildMembers", UiText.Get(UiTextIds.UI_GUILD_0241), 1040, 0, 196, 66,
                () => { _memberSearch = search.text.Trim(); _memberPage = 0; Render(); }, fontSize: 27);
            if (!_client.IsOfficerOrLeader) return;
            // 角标数字来自 GetPlayerGuild / 写响应带回的快照;收到 ApplicationReceived 推送且列表不可见时,
            // GuildClient.DrainQueued 会改发一次 Refresh 让这个数字自己更新(§17.3)。
            NamedButton(_body, "GuildApplicationsToggle",
                applications ? UiText.Get(UiTextIds.UI_GUILD_0242) : UiText.Get(UiTextIds.UI_GUILD_0243) + info.PendingApplicationCount, 1252, 0, 256, 66,
                () =>
                {
                    _showApplications = !_showApplications;
                    if (_showApplications) _applicationPage = 0;
                    Render();
                    // 切进申请视图才拉列表:关着窗口或只看成员时不该占用唯一的在途请求位。
                    if (_showApplications) ApplicationsRequested?.Invoke();
                }, enabled: !Busy, fontSize: 27);
        }
        private void RenderMemberList(GuildInfo info)
        {
            var members = new List<GuildMember>();
            string query = SearchKey(_memberSearch);
            foreach (var member in info.Members)
                if ((!_onlineOnly || member.Online) && (query.Length == 0 || MatchesMemberSearch(member, query)))
                    members.Add(member);
            members.Sort((a, b) => { int role = b.Role.CompareTo(a.Role); return role != 0 ? role : a.PlayerId.CompareTo(b.PlayerId); });
            int pages = Math.Max(1, (members.Count + MembersPerPage - 1) / MembersPerPage);
            _memberPage = Math.Max(0, Math.Min(_memberPage, pages - 1));
            if (members.Count == 0)
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0244), 30, 210, 1400, 100, 38, Muted, alignment: TextAlignmentOptions.Center);
            for (int i = 0; i < MembersPerPage && _memberPage * MembersPerPage + i < members.Count; i++)
            {
                var member = members[_memberPage * MembersPerPage + i];
                float y = 86 + i * 86;
                ulong id = member.PlayerId;
                // 确认框与列表用同一份文案;空名兜底规则只在 MemberDisplayName 一处。
                string display = MemberDisplayName(member);
                GuildField(_body, "GuildListRow", 0, y, 1508, 78);
                Text(_body, display + (id == _client.PlayerId ? UiText.Get(UiTextIds.UI_GUILD_0245) : ""), 90, y + 12, 420, 56, 29);
                Text(_body, RoleName(member.Role), 524, y + 12, 150, 56, 29, Gold);
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0246) + member.ContributionTotal, 686, y + 12, 260, 56, 28, Muted);
                Text(_body, member.Online ? UiText.Get(UiTextIds.UI_GUILD_0229) : UiText.Get(UiTextIds.UI_GUILD_0235), 958, y + 10, 120, 56, 28, member.Online ? Ink : Muted);
                if (_client.CanAssignRoles && id != _client.PlayerId)
                {
                    if (member.Role == GuildRoles.Member)
                        NamedButton(_body, "GuildMemberPromote_" + id, UiText.Get(UiTextIds.UI_GUILD_0247), 1096, y + 9, 128, 60,
                            () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0248), UiText.Format(UiTextIds.UI_GUILD_0249, display, info.OfficerCount, info.MaxOfficers),
                                () => RoleRequested?.Invoke(id, GuildRoles.Officer)),
                            enabled: !Busy && info.OfficerCount < info.MaxOfficers, fontSize: 26);
                    else if (member.Role == GuildRoles.Officer)
                        NamedButton(_body, "GuildMemberDemote_" + id, UiText.Get(UiTextIds.UI_GUILD_0251), 1096, y + 9, 128, 60,
                            () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0252), display + UiText.Get(UiTextIds.UI_GUILD_0253),
                                () => RoleRequested?.Invoke(id, GuildRoles.Member)),
                            enabled: !Busy, fontSize: 26);
                    NamedButton(_body, "GuildMemberTransfer_" + id, UiText.Get(UiTextIds.UI_GUILD_0254), 1232, y + 9, 128, 60,
                        () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0255), UiText.Get(UiTextIds.UI_GUILD_0256) + display + UiText.Get(UiTextIds.UI_GUILD_0257),
                            () => TransferRequested?.Invoke(id)), enabled: !Busy, fontSize: 26);
                }
                // 服务端仍按 MySQL 里的职位复核;这里只是提前收起点不动的按钮。
                if (_client.CanKick(member))
                    NamedButton(_body, "GuildMemberKick_" + id, UiText.Get(UiTextIds.UI_GUILD_0258), 1368, y + 9, 128, 60,
                        () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0259), display + UiText.Get(UiTextIds.UI_GUILD_0260), () => KickRequested?.Invoke(id)),
                        enabled: !Busy, fontSize: 26);
            }
            // 按钮不出现或点不动时要说清原因,别让玩家以为界面坏了。三种情形互斥,只会出现一条。
            string hint = _client.CanAssignRoles && info.OfficerCount >= info.MaxOfficers
                ? UiText.Get(UiTextIds.UI_GUILD_0261) + info.OfficerCount + "/" + info.MaxOfficers + UiText.Get(UiTextIds.UI_GUILD_0262)
                : _client.IsOfficerOrLeader && !_client.CanAssignRoles
                    ? UiText.Get(UiTextIds.UI_GUILD_0263)
                    : !_client.IsOfficerOrLeader ? UiText.Get(UiTextIds.UI_GUILD_0264) : null;
            if (hint != null) Text(_body, hint, 0, 545, 800, 64, 28, Muted).name = "GuildMemberActionHint";
            Pager(_body, "Members", _memberPage + 1, pages, delta => { _memberPage += delta; Render(); }, true);
        }
        /// <summary>成员页的第二个视图：本帮待审入帮申请，仅长老 / 帮主可见。</summary>
        private void RenderApplications()
        {
            var applicants = _client.Applicants;
            int count = applicants?.Count ?? 0;
            if (applicants == null)
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0265), 30, 210, 1400, 100, 38, Muted, alignment: TextAlignmentOptions.Center);
            else if (count == 0)
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0266), 30, 210, 1400, 100, 38, Muted, alignment: TextAlignmentOptions.Center);
            int pages = Math.Max(1, (count + MembersPerPage - 1) / MembersPerPage);
            _applicationPage = Math.Max(0, Math.Min(_applicationPage, pages - 1));
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            for (int i = 0; i < MembersPerPage && _applicationPage * MembersPerPage + i < count; i++)
            {
                var applicant = applicants[_applicationPage * MembersPerPage + i];
                float y = 86 + i * 86;
                ulong id = applicant.PlayerId;
                GuildField(_body, "GuildListRow", 0, y, 1508, 78);
                Text(_body, MemberDisplayName(id, applicant.Name), 90, y + 12, 520, 56, 29);
                Text(_body, applicant.Online ? UiText.Get(UiTextIds.UI_GUILD_0229) : UiText.Get(UiTextIds.UI_GUILD_0235), 630, y + 12, 140, 56, 28, applicant.Online ? Ink : Muted);
                // expire_ms 是服务端时钟,本地时钟有偏差也只影响这一行的展示;服务端过期判定与它无关。
                // 不足一小时按 1 小时显示,避免出现“剩余 0 小时”。
                Text(_body, UiText.Get(UiTextIds.GAME_AFKPASS_0014) + Math.Max(1, (int)Math.Ceiling(((long)applicant.ExpireMs - nowMs) / 3600000.0)) + UiText.Get(UiTextIds.UI_GUILD_0267),
                    790, y + 12, 280, 56, 28, Muted);
                // 审批可反复进行(拒绝后对方还能再申请),不加确认框。
                NamedButton(_body, "GuildApplicationReject_" + id, UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE), 1100, y + 7, 190, 64,
                    () => ReviewRequested?.Invoke(id, false), enabled: !Busy, fontSize: 27);
                NamedButton(_body, "GuildApplicationApprove_" + id, UiText.Get(UiTextIds.UI_GUILD_0268), 1306, y + 7, 190, 64,
                    () => ReviewRequested?.Invoke(id, true), true, !Busy, fontSize: 27);
            }
            Pager(_body, "Applications", _applicationPage + 1, pages, delta => { _applicationPage += delta; Render(); }, true);
        }
        private void RenderRanking()
        {
            var rank = _client?.Rank;
            Heading(_body, UiText.Get(UiTextIds.UI_GUILD_0269), 16, 0, 1440, 68, 39);
            if (rank == null || rank.Entries.Count == 0)
                Text(_body, _client?.RequiresReconnect == true ? GuildClient.RecoveryMessage : Busy ? UiText.Get(UiTextIds.UI_GUILD_0270) : UiText.Get(UiTextIds.UI_GUILD_0271), 22, 240, 1440, 120, 34, Muted,
                    alignment: TextAlignmentOptions.Center);
            if (rank != null)
                for (int i = 0; i < rank.Entries.Count && i < 5; i++)
                {
                    var entry = rank.Entries[i];
                    float y = 86 + i * 86;
                    GuildField(_body, "GuildListRow", 0, y, 1508, 78);
                    Text(_body, entry.Rank.ToString("D2"), 38, y + 12, 96, 56, 31, Gold);
                    Text(_body, entry.Name, 135, y + 12, 530, 56, 31);
                    Text(_body, "Lv." + entry.Level + " · " + entry.MemberCount + UiText.Get(UiTextIds.UI_GUILD_0272), 690, y + 12, 320, 56, 28, Muted);
                    Text(_body, UiText.Get(UiTextIds.UI_GUILD_0273) + entry.Score, 1020, y + 12, 260, 56, 26, Muted);
                    ulong id = entry.GuildId; string name = entry.Name;
                    // MyApplications 未加载时 HasApplied 恒为 false,按钮先显示“申请”;Browse 的回调已经
                    // 排队拉本人申请(§17.4),下一帧 DrainQueued 拉回来后这里会自己换成“撤回申请”。
                    bool applied = _client?.HasApplied(id) == true;
                    Action click;
                    if (applied)
                        click = () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0274), UiText.Get(UiTextIds.UI_GUILD_0275) + name + UiText.Get(UiTextIds.UI_GUILD_0276),
                            () => CancelApplicationRequested?.Invoke(id));
                    else
                        click = () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0277), UiText.Get(UiTextIds.UI_GUILD_0275) + name + UiText.Get(UiTextIds.UI_GUILD_0278),
                            () => ApplyRequested?.Invoke(id));
                    NamedButton(_body, "ApplyGuild_" + id,
                        _client?.Info?.GuildId == id ? UiText.Get(UiTextIds.UI_GUILD_0279) : applied ? UiText.Get(UiTextIds.UI_GUILD_0280) : UiText.Get(UiTextIds.UI_GUILD_0281),
                        1280, y + 7, 210, 64, click,
                        true, enabled: _client?.HasLoaded == true && _client.Info == null && !Busy, fontSize: 27);
                }
            int page = (int)(rank?.Page ?? 1), pageSize = (int)Math.Max(1, rank?.PageSize ?? 5);
            int pages = Math.Max(1, (int)(((rank?.TotalCount ?? 0) + (uint)pageSize - 1) / (uint)pageSize));
            Pager(_body, "Ranking", page, pages, delta => RankRequested?.Invoke((uint)Math.Max(1, page + delta)), !Busy);
        }
        // ── 捐献(B5,服务端 05-economy.md §5.35.1)──────────────────────────
        // 几何沿用"三面板":银两 / 灵石 / 建设物资。GuildUiArt.Text 把字号抬到至少 30,所以每个选项只排两行:
        // 第一行 名称:花费 + 右侧本周次数,第二行 帮贡与资金;完整数字写在确认框里。
        // 单行正文框高一律 ≥ 46:QdaoBody(Noto)30 号一行要 (74.24+18.432)×30/64 ≈ 43.4,框比它矮时
        // CreateText 默认的 Ellipsis 在第一个字就判溢出,整行一个字都不出(同 TeamWindow.Label 的注释)。
        private void RenderDonate()
        {
            var info = _client?.Info;
            if (info == null) { RenderOverview(); return; }
            Heading(_body, UiText.Get(UiTextIds.UI_GUILD_0189), 12, 0, 1450, 64, 42);
            Text(_body, UiText.Get(UiTextIds.UI_GUILD_0282), 12, 80, 1450, 58, 30, Muted);
            var donations = _client.Donations;
            string[] titles = { UiText.Get(UiTextIds.UI_GUILD_0283), UiText.Get(UiTextIds.UI_GUILD_0284), UiText.Get(UiTextIds.UI_GUILD_0285) };
            string[] icons = { "furnace", "crest", "scroll" };
            for (int i = 0; i < 3; i++)
            {
                float x = i * 512;
                GuildField(_body, "GuildDonatePanel_" + i, x, 166, 484, 395);
                GuildIcon(_body, icons[i], x + 24, 186, 72);
                Heading(_body, titles[i], x + 110, 186, 350, 72, 34);
                if (i == 2)
                {
                    // 道具捐献放 v1.1(契约 §0-1);按钮名沿用旧的 GuildUnavailable_Donate_2,离线截图与测试都认它。
                    Text(_body, UiText.Get(UiTextIds.UI_GUILD_0286), x + 34, 270, 416, 120, 28, Muted, true);
                    NamedButton(_body, "GuildUnavailable_Donate_2", UiText.Get(UiTextIds.UI_GAMEPLAY_0298), x + 66, 484, 352, 64, null, enabled: false, fontSize: 28);
                    continue;
                }
                if (donations != null) RenderDonateOptions(donations, (uint)i, x);
            }
            string footer;
            // 隔离(请求超时,待重新登录)时没有请求在途,不能写"读取中";判断顺序同排行页、总览空态。
            if (donations == null)
                footer = _client.RequiresReconnect ? GuildClient.RecoveryMessage
                    : _client.Busy ? UiText.Get(UiTextIds.UI_GUILD_0287) : UiText.Get(UiTextIds.UI_GUILD_0288);
            // 带上第一笔的暂时原因,不许诺"自动入账":结算中的单也可能以未成功 / 撤销收尾(余额不足未落盘时多半如此),
            // 写法与状态栏同一口径(GuildClient.DonationPendingReasonText)。
            else if (donations.PendingDonations.Count > 0)
                footer = donations.PendingDonations.Count + UiText.Get(UiTextIds.GAME_GUILD_0042)
                    + GuildClient.DonationPendingReasonText(donations.PendingDonations[0].ReasonTipId);
            else if (donations.RecentResults.Count > 0)
                footer = UiText.Get(UiTextIds.UI_GUILD_0289) + GuildClient.DonationResultText(donations.RecentResults[0]);
            else
                footer = UiText.Get(UiTextIds.UI_GUILD_0290) + GuildClient.FormatAmount(donations.ContributionBalance)
                    + UiText.Get(UiTextIds.UI_GUILD_0291) + GuildClient.FormatAmount(donations.ContributionTotal) + UiText.Get(UiTextIds.UI_GUILD_0292) + GuildClient.FormatAmount(info.Funds);
            // 与 RenderUnavailable 的页脚同几何:底边 610 正好贴到正文区底部。
            FooterText(footer, 14, 564, 1480, 46).name = "GuildDonateFooter";
        }
        /// <summary>一个货币面板里的选项(服务端按 donate_id 升序下发,同货币 ≤ 2 行由配表启动校验保证)。</summary>
        private void RenderDonateOptions(GetGuildDonateOptionsResponse donations, uint currencyType, float x)
        {
            var options = new List<GuildDonateOptionView>();
            foreach (var option in donations.Options)
                if (option.CurrencyType == currencyType && options.Count < 2) options.Add(option);
            if (options.Count == 0 && currencyType == 1u)
            {
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0293), x + 34, 270, 416, 120, 28, Muted, true);
                return;
            }
            string currency = CurrencyName(currencyType);
            for (int j = 0; j < options.Count; j++)
            {
                var option = options[j];
                // 两行各 46 高、行距 48;第二个选项底边 262+106+48+46 = 462,不压 484 的按钮。
                float y0 = 262 + j * 106;
                Text(_body, UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, option.Name, GuildClient.FormatAmount(option.CostAmount)), x + 24, y0, 300, 46, 30);
                Text(_body, option.Unlocked ? UiText.Get(UiTextIds.UI_GUILD_0294) + option.UsedThisWeek + "/" + option.WeeklyLimit : UiText.Format(UiTextIds.UI_GUILD_0295, option.MinGuildLevel),
                    x + 310, y0, 150, 46, 30, option.Unlocked ? Muted : Gold, alignment: TextAlignmentOptions.MidlineRight);
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0296) + option.ContributionGain + UiText.Get(UiTextIds.UI_GUILD_0297) + GuildClient.FormatAmount(option.FundsGain),
                    x + 24, y0 + 48, 436, 46, 30, Muted);
                uint id = option.DonateId;
                string description = UiText.Format(UiTextIds.UI_GUILD_0298, option.Name, GuildClient.FormatAmount(option.CostAmount), currency,
                    option.ContributionGain, GuildClient.FormatAmount(option.FundsGain));
                // 一个选项独占宽按钮;两个并排时标签用选项全名,不按字数截:各语种的货币前缀长短不同。
                string label = options.Count == 1 ? UiText.Get(UiTextIds.UI_GUILD_0300) : option.Name;
                bool enabled = option.Unlocked && option.UsedThisWeek < option.WeeklyLimit && !Busy;
                float bx = options.Count == 1 ? x + 66 : x + 24 + j * 224, bw = options.Count == 1 ? 352 : 212;
                NamedButton(_body, "GuildDonate_" + id, label, bx, 484, bw, 64,
                    () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0301), description, () => DonateRequested?.Invoke(id)), true, enabled, fontSize: 28);
            }
        }
        /// <summary>与服务端 CurrencyType 同序,契约 §0-1 的叫法。</summary>
        public static string CurrencyName(uint currencyType) => MmorpgClient.Game.Common.CurrencyLabels.Name(currencyType);

        // ── 商店(B5,§5.35.2)────────────────────────────────────────────────
        private void RenderShop()
        {
            var info = _client?.Info;
            if (info == null) { RenderOverview(); return; }
            var shop = _client.Shop;
            string[] categories = { UiText.Get(UiTextIds.UI_GUILD_0302), UiText.Get(UiTextIds.UI_GUILD_0303), UiText.Get(UiTextIds.UI_GUILD_0304) };
            for (int c = 1; c <= categories.Length; c++)
            {
                int category = c;
                NamedButton(_body, "GuildShopCategory_" + c, categories[c - 1], (c - 1) * 315, 0, 295, 66,
                    () => { _shopCategory = category; _shopPage = 0; Render(); }, c == _shopCategory, fontSize: 27);
            }
            // 余额以商店快照(MySQL 直读)为准;还没拉到时先显示帮会快照里的,免得这一格空着。
            ulong balance = shop?.ContributionBalance ?? MyContributionBalance(info);
            Text(_body, UiText.Get(UiTextIds.UI_GUILD_0290) + GuildClient.FormatAmount(balance), 960, 3, 548, 58, 30, Gold,
                alignment: TextAlignmentOptions.MidlineRight).name = "GuildShopBalance";
            if (shop == null)
            {
                // 同捐献页:隔离时没有请求在途,提示重新登录而不是"读取中"。
                Text(_body, _client.RequiresReconnect ? GuildClient.RecoveryMessage
                    : _client.Busy ? UiText.Get(UiTextIds.UI_GUILD_0305) : UiText.Get(UiTextIds.UI_GUILD_0306), 30, 210, 1400, 100, 38, Muted,
                    alignment: TextAlignmentOptions.Center).name = "GuildShopPlaceholder";
                return;
            }
            // 服务端已按 category、goods_id 排好序,这里只按分类筛。
            var goods = new List<GuildShopGoodsView>();
            foreach (var item in shop.Goods) if (item.Category == _shopCategory) goods.Add(item);
            int pages = Math.Max(1, (goods.Count + GoodsPerPage - 1) / GoodsPerPage);
            _shopPage = Math.Max(0, Math.Min(_shopPage, pages - 1));
            if (goods.Count == 0)
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0307), 30, 210, 1400, 100, 38, Muted, alignment: TextAlignmentOptions.Center);
            string icon = _shopCategory == 1 ? "pill" : _shopCategory == 2 ? "talisman" : "scroll";
            for (int k = 0; k < GoodsPerPage && _shopPage * GoodsPerPage + k < goods.Count; k++)
            {
                var item = goods[_shopPage * GoodsPerPage + k];
                float x = k % 3 * 512, y = 86 + k / 3 * 230;
                uint id = item.GoodsId;
                GuildField(_body, "GuildShopCard_" + id, x, y, 484, 218);
                GuildIcon(_body, icon, x + 20, y + 20, 72);
                if (IsGuildWarExclusiveGoods(id))
                {
                    GuildWarUiArt.Art(_body, "GuildShopWarTag_" + id, "tag_exclusive_bg", x + 332f, y + 8f, 140f, 34f);
                    GuildWarUiArt.Label(_body, "GuildShopWarTagText_" + id, UiText.Get(UiTextIds.UI_GUILD_0172), x + 336f, y + 10f, 132f, 30f, 17f,
                        GuildWarUiArt.LightText, align: TextAlignmentOptions.Center);
                }
                // 单行正文框高 ≥ 46(见 RenderDonate 上方注释)。纵向 8..56 / 56..102 / 102..148 / 154..200,
                // 底边 200 < 卡高 218;帮贡与限购两行右缘 x+290,不压 x+300 起的兑换键。
                Text(_body, item.Name, x + 108, y + 8, 356, 48, 30);
                Text(_body, UiText.Get(UiTextIds.UI_GAMEPLAY_1051) + item.ItemCount, x + 108, y + 56, 356, 46, 30, Muted);
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0308) + GuildClient.FormatAmount(item.CostContribution), x + 20, y + 102, 270, 46, 30, Gold);
                Text(_body, ShopLimitText(item), x + 20, y + 154, 270, 46, 30, Muted);
                bool enabled = item.Unlocked && (item.LimitPeriod == 0 || item.UsedCount < item.LimitCount)
                    && balance >= item.CostContribution && !Busy;
                string name = item.Name; ulong cost = item.CostContribution; uint count = item.ItemCount;
                // 本期每次 1 份;多份兑换(max_buy_count)留给后续的数量选择器。
                NamedButton(_body, "GuildShopBuy_" + id, UiText.Get(UiTextIds.UI_GAMEPLAY_0588), x + 300, y + 146, 164, 58,
                    () => Confirm(UiText.Get(UiTextIds.UI_GUILD_0309), UiText.Format(UiTextIds.UI_GUILD_0310, GuildClient.FormatAmount(cost), name, count),
                        () => ShopBuyRequested?.Invoke(id)), true, enabled, fontSize: 27);
            }
            Pager(_body, "Shop", _shopPage + 1, pages, delta => { _shopPage += delta; Render(); }, true);
            string footer = shop.PendingOrders.Count > 0
                ? UiText.Get(UiTextIds.UI_GUILD_0312) + shop.PendingOrders.Count + UiText.Get(UiTextIds.UI_GUILD_0313) + GuildClient.AssetReasonText(shop.PendingOrders[0].ReasonTipId)
                : shop.RecentOrders.Count > 0 ? UiText.Get(UiTextIds.GAME_GUILD_0054) + ShopFooterResultText(shop.RecentOrders[0]) : "";
            FooterText(footer, 0, 545, 800, 64).name = "GuildShopFooter";
        }
        /// <summary>
        /// 商店页脚的"最近一单"。页脚宽 800(右侧 820 起是翻页键),30 号字一行只放得下约 26 个汉字,
        /// 而"兑换失败，帮贡与限购已退回：" + 原因、部分发放的整句加上前缀都超过 800,会被省略号截掉关键的尾巴。
        /// 这两种只写结论;完整文案(含拒绝原因)由 GuildClient.RefreshShop 在没有待发放时写进底部状态栏。
        /// 设计 §5.35.2 按 26 号字写的是 ShopResultText 全文,GuildUiArt.Text 把字号抬到 30 后放不下。
        /// </summary>
        public static string ShopFooterResultText(GuildShopOrderView order)
        {
            if (order?.Status == GuildAssetOrderStatus.Rejected) return UiText.Get(UiTextIds.UI_GUILD_0314);
            if (order?.Status == GuildAssetOrderStatus.AppliedPartial) return UiText.Get(UiTextIds.UI_GUILD_0315);
            return GuildClient.ShopResultText(order);
        }
        /// <summary>限购文案:未解锁先说等级,再按周期说用量。</summary>
        private static bool IsGuildWarExclusiveGoods(uint goodsId) =>
            goodsId == 105u || goodsId == 205u || goodsId == 206u || goodsId == 304u || goodsId == 305u;

        public static string ShopLimitText(GuildShopGoodsView item)
        {
            if (!item.Unlocked) return UiText.Format(UiTextIds.UI_GUILD_0316, item.RequiredGuildLevel);
            return item.LimitPeriod switch
            {
                0 => UiText.Get(UiTextIds.UI_GUILD_0317),
                1 => UiText.Get(UiTextIds.UI_GUILD_0318) + item.UsedCount + "/" + item.LimitCount,
                2 => UiText.Get(UiTextIds.UI_GUILD_0294) + item.UsedCount + "/" + item.LimitCount,
                3 => UiText.Get(UiTextIds.UI_GUILD_0319) + item.UsedCount + "/" + item.LimitCount,
                _ => UiText.Get(UiTextIds.UI_GAMEPLAY_1053) + item.UsedCount + "/" + item.LimitCount,
            };
        }
        // ── 活动(B6a,服务端 06-activities.md §6.38)──────────────────────────
        // 三张卡片固定对应 灯会 / 团圆 / 历练(type 1 / 2 / 3);内容全部来自 GetGuildActivities 的视图,客户端不加载配表。
        // 设计稿按 24–27 号字排的格子,GuildUiArt.Text 会把字号抬到至少 30,这里按 30 号重排:
        //   · 单行正文框高 46(一行约 43.4,见 RenderDonate 上方注释);状态行 324 宽、进度行 424 宽,文案都控制在框宽以内;
        //   · 424 宽一行只有约 14 个汉字,奖励给三行(框高 138,三行约 130.3)、"我的状态"给两行(框高 94,两行约 86.9);
        //   · 为腾出奖励的第三行,重置提示从标题下方挪到标题行右侧(右对齐),卡片上移到 64;
        //   · 纵向:卡片 64..560,名称 82..138,状态 138..184,进度 190..236,奖励 238..376,我的状态 378..472,
        //     按钮 482..546,页脚 564..610(正好贴到正文区底部,与捐献页页脚同几何)。
        //   · 历练卡片(B6b)没有多余的一行可用:有在途状态时"我的状态"的第二行写它的短结论(TrialLine,最长 9 个汉字),
        //     完整的一句(带人名的原因)写在底部状态栏。按钮字号是 32 加粗,352 宽的按钮文字区 316,标签都在 6 个汉字以内。
        private static readonly UiLocalizationCache<string[]> __ActivityTitlesLocCache = new UiLocalizationCache<string[]>(() => new string[] { UiText.Get(UiTextIds.UI_GUILD_0320), UiText.Get(UiTextIds.UI_GUILD_0321), UiText.Get(UiTextIds.UI_GUILD_0322) });
        private static string[] ActivityTitles => __ActivityTitlesLocCache.Value;
        private static readonly string[] ActivityIcons = { "lantern", "crest", "sword" };

        private void RenderActivities()
        {
            Heading(_body, UiText.Get(UiTextIds.UI_GUILD_0190), 12, 0, 480, 56, 40);
            var info = _client?.Info;
            if (info == null)
            {
                // 未入帮有自己的空态(不像捐献 / 商店那样落回总览):活动是吸引人入帮的理由,这里直接给"寻找帮会"。
                // 还没读到帮会状态、或已隔离时不能说"加入帮会后…":判断顺序同总览空态。
                Text(_body, _client?.HasLoaded == true ? UiText.Get(UiTextIds.GAME_GUILD_0082)
                    : _client?.RequiresReconnect == true ? GuildClient.RecoveryMessage : UiText.Get(UiTextIds.UI_GUILD_0224),
                    12, 166, 1450, 58, 30, Muted).name = "GuildActivityPlaceholder";
                NamedButton(_body, "BrowseGuildsFromActivities", UiText.Get(UiTextIds.UI_GUILD_0202), 12, 240, 350, 76, () => Show(GuildPage.Ranking), true);
                return;
            }
            var activities = _client.Activities;
            if (activities == null)
            {
                // 同捐献 / 商店页:隔离时没有请求在途,提示重新登录而不是"读取中"。
                // "读取中" = 请求在途、已排队,或本次进页的自动排队还没发生(它在 Render 的最后一行);
                // 自动拉过却仍没有快照(服务端拒绝)时请玩家点刷新,原因在状态栏。
                bool loading = _client.Busy || _client.ActivitiesQueued || !_autoActivities;
                Text(_body, _client.RequiresReconnect ? GuildClient.RecoveryMessage
                    : loading ? UiText.Get(UiTextIds.UI_GUILD_0323) : UiText.Get(UiTextIds.UI_GUILD_0324), 30, 210, 1400, 100, 38, Muted,
                    alignment: TextAlignmentOptions.Center).name = "GuildActivityPlaceholder";
                return;
            }
            _activityReset = Text(_body, ActivityResetText(), 500, 5, 1008, 46, 30, Muted, alignment: TextAlignmentOptions.MidlineRight);
            _activityReset.name = "GuildActivityReset";
            for (int i = 0; i < 3; i++)
                RenderActivityCard(FindActivity(activities, (GuildActivityType)(i + 1)), i, info);
            Text(_body, UiText.Get(UiTextIds.UI_GUILD_0325), 14, 564, 1480, 46, 30, Muted).name = "GuildActivityFooter";
        }

        /// <summary>第 index 张卡片(type = index + 1)。view 为 null = 服务端没下发这种活动(配表没有可见行)。</summary>
        private void RenderActivityCard(GuildActivityView view, int index, GuildInfo info)
        {
            float x = index * 512;
            GuildField(_body, "GuildActivityPanel_" + index, x, 64, 484, 496);
            GuildIcon(_body, ActivityIcons[index], x + 24, 80, 96);
            Heading(_body, string.IsNullOrWhiteSpace(view?.Name) ? ActivityTitles[index] : view.Name, x + 136, 82, 324, 56, 34)
                .name = "GuildActivityName_" + index;
            // 按钮名用类型号(1..3),不用 activity_id:换档期后 id 会变,测试与截图脚本认的是"哪一种活动"。
            string actionName = "GuildActivityAction_" + (index + 1);
            if (view == null)
            {
                Text(_body, UiText.Get(UiTextIds.UI_GUILD_0326), x + 136, 138, 324, 46, 30, Muted).name = "GuildActivityState_" + index;
                NamedButton(_body, actionName, UiText.Get(UiTextIds.UI_GUILD_0326), x + 66, 482, 352, 64, null, enabled: false, fontSize: 28);
                return;
            }
            Text(_body, ActivityStateText(view, info.Level), x + 136, 138, 348, 46, 30, Muted).name = "GuildActivityState_" + index;
            Text(_body, ActivityProgressText(view), x + 30, 190, 424, 46, 30).name = "GuildActivityProgress_" + index;
            Text(_body, ActivityRewardText(view), x + 30, 238, 424, 138, 30, Muted, true).name = "GuildActivityReward_" + index;
            // 历练有在途状态(对局进行中 / 邀请房间)时,"我的状态"第二行让给它:第一行只写今日次数,物品待发放的说明暂时不写
            // (两行的框放不下三样;房间散掉、记录过期后那一行自己回来)。
            string mine = ActivityMineText(view);
            string trialLine = view.Type == GuildActivityType.Trial ? TrialLine(view, _client.PlayerId) : null;
            if (trialLine != null) mine = ActivityUsageText(view) + "\n" + trialLine;
            Text(_body, mine, x + 30, 378, 424, 94, 30, wrap: true).name = "GuildActivityMine_" + index;

            // blocked_tip_id == 0 = 本人现在可参与(服务端按 未开放 > 帮会等级 > 入帮时长 > 今日次数 > 团圆人数 的顺序给第一个不满足项)。
            // 这里只决定按钮可不可点与标签,服务端在事务里仍会完整复核。
            uint id = view.ActivityId;
            bool open = view.BlockedTipId == 0;
            string label;
            Action click = null;
            switch (view.Type)
            {
                case GuildActivityType.Lantern:
                    label = open ? UiText.Get(UiTextIds.UI_GUILD_0327) : ActivityBlockedLabel(view, UiText.Get(UiTextIds.UI_GUILD_0328));
                    if (open) click = () => LanternRequested?.Invoke(id);
                    break;
                case GuildActivityType.Reunion:
                    label = open ? UiText.Get(UiTextIds.UI_GUILD_0329) : ActivityBlockedLabel(view, UiText.Get(UiTextIds.UI_GUILD_0330));
                    if (open) click = () => ReunionRequested?.Invoke(id);
                    break;
                default:
                    TrialButton(view, out label, out click);
                    break;
            }
            NamedButton(_body, actionName, label, x + 66, 482, 352, 64, click, click != null, click != null && !Busy, fontSize: 28);
        }

        // ── 同道历练(B6b,06 §6.38)──────────────────────────────────────────
        // 邀请确认制:发起人在选人框里挑同道 → 服务端建一个待确认的房间并推给被选中的人 → 每人在邀请框里同意 / 婉拒
        // → 全员同意的那一下开战(战斗界面接管,本窗口随之关闭)。房间状态全在历练视图的 trial_lobby 里,这里只照着画。

        /// <summary>
        /// 历练按钮,按顺序取第一条:
        ///   ① 本人有进行中的历练对局 → "历练进行中"(不可点);
        ///   ② 房间等待确认、本人是发起人 → "取消邀请";
        ///   ③ 房间等待确认、本人被邀请还没应答 → "响应邀请"(打开邀请框);
        ///   ④ 房间等待确认、本人已同意 → "等待同道";全员已同意、正在开战 → "正在开战"(都不可点);
        ///   ⑤ 其余 → 可参与时"组队历练"(打开选人框),否则写不可参与的原因。
        /// ①–④ 先于 blocked_tip_id:被邀请的成员即使今日次数已满也能应答(随队,胜利不再得奖),发起人任何时候都能取消。
        /// </summary>
        private void TrialButton(GuildActivityView view, out string label, out Action click)
        {
            click = null;
            ulong me = _client.PlayerId;
            GuildTrialLobbyView lobby = view.TrialLobby;
            if (view.MyTrialBattleId != 0) { label = UiText.Get(UiTextIds.UI_GUILD_0331); return; }
            if (lobby != null && lobby.State == GuildTrialLobbyState.Pending && lobby.MemberPlayerIds.Contains(me))
            {
                // 锁定画出按钮这一刻看到的房间:点下去时视图里的房间可能已经换了一个。
                ulong lobbyId = lobby.LobbyId;
                if (lobby.InitiatorPlayerId == me) { label = UiText.Get(UiTextIds.UI_GUILD_0332); click = () => TrialInviteResponded?.Invoke(lobbyId, false); }
                else if (!lobby.AcceptedPlayerIds.Contains(me)) { label = UiText.Get(UiTextIds.UI_GUILD_0333); click = () => ShowTrialInvite(view); }
                else label = UiText.Get(UiTextIds.UI_GUILD_0334);
                return;
            }
            if (lobby != null && lobby.State == GuildTrialLobbyState.Launching) { label = UiText.Get(UiTextIds.UI_GUILD_0335); return; }
            if (view.BlockedTipId != 0) { label = ActivityBlockedLabel(view, UiText.Get(UiTextIds.UI_GUILD_0336)); return; }
            label = UiText.Get(UiTextIds.UI_GUILD_0337);
            click = () => { _trialSelected.Clear(); _trialPage = 0; ShowTrialPicker(view); };
        }

        /// <summary>这个房间是否正等着 me 应答(判断只有一份,在 GuildClient.AwaitsTrialResponse)。</summary>
        private static bool AwaitsResponse(GuildTrialLobbyView lobby, ulong me) => GuildClient.AwaitsTrialResponse(lobby, me);

        /// <summary>
        /// 历练卡片"我的状态"的第二行:在途状态的短结论;没有在途的(没有对局、没有房间)返回 null。
        /// 一行只有 424 宽(约 14 个汉字),写不下带人名的完整原因 —— 完整的一句在底部状态栏
        /// (GuildClient.LobbyEndText,活动视图每次重拉都会写),这里只写结论。
        /// </summary>
        public static string TrialLine(GuildActivityView view, ulong me)
        {
            if (view.MyTrialBattleId != 0) return UiText.Get(UiTextIds.UI_GUILD_0331);
            GuildTrialLobbyView lobby = view.TrialLobby;
            if (lobby == null) return null;
            switch (lobby.State)
            {
                case GuildTrialLobbyState.Pending:
                    return AwaitsResponse(lobby, me) ? UiText.Get(UiTextIds.UI_GUILD_0338)
                        : UiText.Get(UiTextIds.UI_GUILD_0339) + lobby.AcceptedPlayerIds.Count + "/" + lobby.MemberPlayerIds.Count;
                case GuildTrialLobbyState.Launching: return UiText.Get(UiTextIds.UI_GUILD_0340);
                case GuildTrialLobbyState.Launched: return UiText.Get(UiTextIds.UI_GUILD_0341);
                case GuildTrialLobbyState.Ended: return TrialEndLabel(lobby);
                default: return null;
            }
        }

        /// <summary>房间解散原因的短结论(服务端 proto 列出的六种 end_tip_id;不认识的写"邀请已结束")。</summary>
        private static string TrialEndLabel(GuildTrialLobbyView lobby)
        {
            switch (lobby.EndTipId)
            {
                case (uint)guild_error.KGuildTrialInviteDeclined:
                    // 参数是婉拒者的编号;他就是发起人时是"取消"。
                    return lobby.EndParameters.Count > 0
                        && lobby.EndParameters[0] == lobby.InitiatorPlayerId.ToString(CultureInfo.InvariantCulture) ? UiText.Get(UiTextIds.UI_GUILD_0342) : UiText.Get(UiTextIds.UI_GUILD_0343);
                case (uint)guild_error.KGuildTrialInviteExpired: return UiText.Get(UiTextIds.UI_GUILD_0344);
                case (uint)guild_error.KGuildTrialTeamInvalid: return UiText.Get(UiTextIds.UI_GUILD_0345);
                case (uint)guild_error.KGuildTrialServiceBusy: return UiText.Get(UiTextIds.UI_GUILD_0346);
                case (uint)guild_error.KGuildActivityAlreadyClaimed: return UiText.Get(UiTextIds.UI_GUILD_0347);
                case (uint)guild_error.KGuildActivityNotOpen: return UiText.Get(UiTextIds.UI_GUILD_0348);
                default: return UiText.Get(UiTextIds.UI_GUILD_0349);
            }
        }

        private GuildActivityView CurrentTrial()
        {
            var activities = _client?.Activities;
            return activities == null ? null : FindActivity(activities, GuildActivityType.Trial);
        }

        /// <summary>
        /// 轮到弹邀请框时弹出:正在看活动页、房间等着本人应答、这个房间还没弹过、没有别的弹窗挡着。
        /// Render 末尾与 Tick 都会调(别的弹窗关掉不触发 Render)。已隔离(待重新登录)时不弹:应答发不出去。
        /// 按服务端时钟估算已到期的也不弹:重拉已经排上,回来多半是"已过期"。
        /// </summary>
        private void MaybeShowTrialInvite()
        {
            if (!ShowingActivities || ModalVisible || _client == null || _client.RequiresReconnect || _client.Info == null) return;
            GuildActivityView trial = CurrentTrial();
            GuildTrialLobbyView lobby = trial?.TrialLobby;
            if (!AwaitsResponse(lobby, _client.PlayerId) || lobby.LobbyId == _inviteModalLobbyId) return;
            ulong now = _client.ActivityServerNowMs;
            if (lobby.ExpireAtMs != 0 && now != 0 && now >= lobby.ExpireAtMs) return;
            ShowTrialInvite(trial);
        }

        /// <summary>
        /// 邀请框:谁邀请、队伍几人、还剩多久,同意 / 婉拒。从卡片的"响应邀请"打开,或由 MaybeShowTrialInvite 自动弹出。
        /// 两个按钮带的是打开这一刻的房间 id:弹窗开着时视图可能被推送刷新,甚至换成另一个房间,
        /// 玩家同意的只能是他在这个框里看到的那一个(过期了由服务端回"邀请已失效")。
        /// 今日次数已满的人也能随队,只是胜利不再得奖 —— 这一句要在同意之前说清。
        /// </summary>
        private void ShowTrialInvite(GuildActivityView view)
        {
            GuildTrialLobbyView lobby = view?.TrialLobby;
            if (_client == null || !AwaitsResponse(lobby, _client.PlayerId)) return;
            ulong lobbyId = lobby.LobbyId;
            string description = _client.MemberDisplayName(lobby.InitiatorPlayerId) + UiText.Get(UiTextIds.UI_GUILD_0350)
                + lobby.MemberPlayerIds.Count + UiText.Get(UiTextIds.UI_GUILD_0351);
            if (view.DailyLimit > 0 && view.MyUsedCount >= view.DailyLimit) description += UiText.Get(UiTextIds.UI_GUILD_0352);
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0353), description);
            _inviteModalLobbyId = lobbyId; _openInviteLobbyId = lobbyId; _openInviteExpireMs = lobby.ExpireAtMs;
            _inviteCountdown = Text(frame, InviteCountdownText(), 66, 270, 968, 46, 30, Muted);
            _inviteCountdown.name = "GuildTrialInviteCountdown";
            _inviteDecline = NamedButton(frame, "DeclineGuildTrial", UiText.Get(UiTextIds.UI_GUILD_0354), 66, 460, 300, 82,
                () => RespondToInvite(lobbyId, false), enabled: !Busy);
            _inviteAccept = NamedButton(frame, "AcceptGuildTrial", UiText.Get(UiTextIds.UI_GUILD_0268), 692, 460, 340, 82,
                () => RespondToInvite(lobbyId, true), true, !Busy);
            // 不给默认焦点:这个框会自己弹出来,玩家手上正按着的回车 / 空格不该替他同意或婉拒(婉拒会解散整个房间)。
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void RespondToInvite(ulong lobbyId, bool accept)
        {
            // 唯一的请求位被占着(推送触发的重拉还在路上)时,这一下会被 GuildClient 静默丢掉:不关弹窗,等按钮恢复再点。
            if (Busy) return;
            CloseModal();
            TrialInviteResponded?.Invoke(lobbyId, accept);
        }

        /// <summary>
        /// 邀请框里的倒计时。剩余时间 = 房间的 expire_at_ms − 估算的服务端当前时刻(同重置倒计时,不读本机墙钟),
        /// 秒数向上取整。到点后服务端不推送:Tick 会排一次重拉,回来的视图不再等本人应答,SyncTrialModals 随即关掉这个框。
        /// </summary>
        private string InviteCountdownText()
        {
            ulong now = _client?.ActivityServerNowMs ?? 0;
            if (_openInviteExpireMs == 0 || now == 0) return UiText.Get(UiTextIds.UI_GUILD_0355);
            if (now >= _openInviteExpireMs) return UiText.Get(UiTextIds.UI_GUILD_0356);
            return UiText.Get(UiTextIds.UI_GUILD_0357) + (_openInviteExpireMs - now + 999) / 1000 + UiText.Get(UiTextIds.UI_GUILD_0358);
        }

        /// <summary>
        /// 弹窗不随 Render 重建,开着的历练弹窗在每次 Render 末尾对一遍:
        ///   · 邀请框:视图里已经不是"这个房间等我应答"(过期、被取消、别人婉拒、已开战、换了房间、快照没了)或已隔离 → 关掉,
        ///     卡片与状态栏会说明原因;还在等 → 按钮跟着 Busy 置灰 / 恢复(请求在途时点了会被静默丢掉)。
        ///   · 选人框:"发出邀请"跟着 Busy 与已选人数。
        /// </summary>
        private void SyncTrialModals()
        {
            if (_openInviteLobbyId != 0)
            {
                GuildTrialLobbyView lobby = CurrentTrial()?.TrialLobby;
                if (_client == null || _client.RequiresReconnect || lobby == null || lobby.LobbyId != _openInviteLobbyId
                    || !AwaitsResponse(lobby, _client.PlayerId)) CloseModal();
                else
                {
                    if (_inviteAccept != null) _inviteAccept.interactable = !Busy;
                    if (_inviteDecline != null) _inviteDecline.interactable = !Busy;
                }
            }
            if (_trialConfirm != null) _trialConfirm.interactable = TrialSelectionValid() && !Busy;
        }

        private bool TrialSelectionValid() => _trialSelected.Count >= _trialMinOthers && _trialSelected.Count <= _trialMaxOthers;

        /// <summary>可邀请的同道:帮会快照里在线、且不是自己的成员,按编号升序。在线与否以服务端建房时的核对为准。</summary>
        private List<GuildMember> TrialCandidates(GuildInfo info)
        {
            var candidates = new List<GuildMember>();
            foreach (var member in info.Members)
                if (member.Online && member.PlayerId != _client.PlayerId) candidates.Add(member);
            candidates.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            return candidates;
        }

        /// <summary>把已选名单收敛到"仍是候选、且不超过上限";返回 true = 有人被去掉了。</summary>
        private bool PruneTrialSelection(List<GuildMember> candidates)
        {
            int before = _trialSelected.Count;
            for (int i = _trialSelected.Count - 1; i >= 0; i--)
            {
                bool present = false;
                foreach (var member in candidates) if (member.PlayerId == _trialSelected[i]) { present = true; break; }
                if (!present) _trialSelected.RemoveAt(i);
            }
            while (_trialSelected.Count > _trialMaxOthers) _trialSelected.RemoveAt(_trialSelected.Count - 1);
            return _trialSelected.Count != before;
        }

        /// <summary>
        /// 选人框:从在线同道里点选,自己必在队中(不出现在列表里,发出时排在首位)。每页 6 人、两列三行;
        /// 已选的用主按钮底色标出,选满后再点别人不生效(先点掉一个)。点选与翻页都重画整个框。
        /// 可选人数 = 视图的 team_size_min / max 各减去自己;框开着的这段时间按打开时的活动 id 与人数范围算。
        /// </summary>
        private void ShowTrialPicker(GuildActivityView view)
        {
            var info = _client?.Info;
            if (info == null || view == null) return;
            // team_size 是 uint:先收到 int 范围内再减,0 - 1 不能绕成 42 亿。
            _trialMinOthers = Math.Max(0, (int)Math.Min(view.TeamSizeMin, 64u) - 1);
            _trialMaxOthers = Math.Max(_trialMinOthers, (int)Math.Min(view.TeamSizeMax, 64u) - 1);
            var candidates = TrialCandidates(info);
            PruneTrialSelection(candidates);
            int pages = Math.Max(1, (candidates.Count + TrialMembersPerPage - 1) / TrialMembersPerPage);
            _trialPage = Math.Max(0, Math.Min(_trialPage, pages - 1));
            string range = _trialMinOthers == _trialMaxOthers ? _trialMaxOthers.ToString() : _trialMinOthers + "–" + _trialMaxOthers;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0322), UiText.Format(UiTextIds.UI_GUILD_0359, range, _trialSelected.Count)
                + (pages > 1 ? UiText.Get(UiTextIds.UI_GUILD_0362) + (_trialPage + 1) + "/" + pages + UiText.Get(UiTextIds.UI_GUILD_0363) : ""));
            if (candidates.Count == 0)
                Text(frame, UiText.Get(UiTextIds.UI_GUILD_0364), 66, 260, 968, 60, 30, Muted).name = "GuildTrialPickerEmpty";
            for (int k = 0; k < TrialMembersPerPage && _trialPage * TrialMembersPerPage + k < candidates.Count; k++)
            {
                var member = candidates[_trialPage * TrialMembersPerPage + k];
                ulong id = member.PlayerId;
                string label = MemberDisplayName(member);
                // 两列各 478 宽(列距 490,右缘 1034 与说明文字对齐),按钮文字框 = 478 − 36 = 442。
                var button = NamedButton(frame, "GuildTrialMember_" + id, label,
                    66 + k % 2 * 490, 250 + k / 2 * 66, 478, 58,
                    () => { ToggleTrialMember(id); ShowTrialPicker(view); }, _trialSelected.Contains(id), fontSize: 30);
                var caption = button.GetComponentInChildren<TMP_Text>();
                // 名字最长 12 个字,按钮的加粗 32 号放得下(约 411)。取名失败时的兜底"道友 · 编号"要宽得多,而且按钮字是伪粗体,
                // 每个字另加 0.07em 字距:存量 snowflake 号是 18–19 位,加粗后缩到 30 号仍有约 449 / 468 宽,编号尾巴会被
                // 省略号截掉 —— 尾巴恰恰是区分两位无名成员的部分。所以兜底名改用正文字重(不加粗):30 号下 19 位约 420、
                // ulong 上限的 20 位约 436.5,都在 442 以内。显示名与原名不同即走了兜底(规则本身只在 GuildClient.DisplayName)。
                if (label != member.Name) QdaoUguiTypography.ApplyBody(caption);
                // 只在超宽时往下缩,下限仍是正文的 30 号。
                caption.enableAutoSizing = true; caption.fontSizeMin = 30; caption.fontSizeMax = caption.fontSize;
            }
            NamedButton(frame, "GuildTrialPrevious", UiText.Get(UiTextIds.UI_GUILD_0365), 390, 470, 130, 60,
                () => { _trialPage--; ShowTrialPicker(view); }, enabled: _trialPage > 0, fontSize: 30);
            NamedButton(frame, "GuildTrialNext", UiText.Get(UiTextIds.UI_GUILD_0366), 540, 470, 130, 60,
                () => { _trialPage++; ShowTrialPicker(view); }, enabled: _trialPage < pages - 1, fontSize: 30);
            NamedButton(frame, "CancelGuildTrial", UiText.Get(UiTextIds.COMMON_CANCEL), 66, 460, 300, 82,
                () => { _trialSelected.Clear(); _trialPage = 0; CloseModal(); });
            _trialConfirm = NamedButton(frame, "ConfirmGuildTrial", UiText.Get(UiTextIds.UI_GUILD_0367), 692, 460, 340, 82,
                () => ConfirmTrial(view), true, TrialSelectionValid() && !Busy);
        }

        private void ToggleTrialMember(ulong id)
        {
            if (_trialSelected.Remove(id)) return;
            // 已选满:忽略这一下(要换人先点掉一个),不悄悄挤掉先选的。
            if (_trialSelected.Count < _trialMaxOthers) _trialSelected.Add(id);
        }

        private void ConfirmTrial(GuildActivityView view)
        {
            var info = _client?.Info;
            // 请求位被占着时这一下会被静默丢掉:留着选人框和已选的人,等按钮恢复。
            if (Busy || info == null) return;
            // 框开着时成员快照可能换过(有人下线 / 离帮):先按最新的名单筛一遍,人少了就重画给玩家看,不替他发一份他没看过的名单。
            if (PruneTrialSelection(TrialCandidates(info)) || !TrialSelectionValid()) { ShowTrialPicker(view); return; }
            var members = new List<ulong>(_trialSelected.Count + 1) { _client.PlayerId };
            members.AddRange(_trialSelected);
            uint activityId = view.ActivityId;
            _trialSelected.Clear(); _trialPage = 0;
            CloseModal();
            TrialRequested?.Invoke(activityId, members);
        }

        private static GuildActivityView FindActivity(GetGuildActivitiesResponse activities, GuildActivityType type)
        {
            // 服务端保证每种类型至多一条;不按下标取,少一种类型时后面的卡片不会错位。
            foreach (var view in activities.Activities) if (view.Type == type) return view;
            return null;
        }

        /// <summary>
        /// 标题行右侧的重置提示。倒计时 = next_reset_ms − 估算的服务端当前时刻(视图的 server_time_ms + 收到后流逝的时间),
        /// 不信本机墙钟;分钟向上取整,避免刚拉到时显示成少一分钟。视图没带时刻(样例)就只写规则。
        /// </summary>
        private string ActivityResetText()
        {
            ulong reset = _client?.ActivityNextResetMs ?? 0, now = _client?.ActivityServerNowMs ?? 0;
            if (reset == 0 || now == 0) return UiText.Get(UiTextIds.UI_GUILD_0368);
            if (now >= reset) return UiText.Get(UiTextIds.UI_GUILD_0369);
            ulong minutes = (reset - now + 59999) / 60000;
            return UiText.Format(UiTextIds.UI_GUILD_0370, minutes / 60, minutes % 60);
        }

        /// <summary>
        /// 开放状态一行(324 宽)。设计稿的"进行中 · 至 {end} · 需帮会 N 级"在 30 号字下放不进一行,所以二选一:
        /// 帮会等级不够时写等级要求(玩家此刻最该知道的),否则写档期。时间按 UTC+8 显示。
        /// </summary>
        public static string ActivityStateText(GuildActivityView view, uint guildLevel)
        {
            switch (view.State)
            {
                case GuildActivityState.Open:
                    bool always = view.StartAtMs == 0 && view.EndAtMs == 0; // 0 / 0 = 常开(仅开发配表)
                    if (view.MinGuildLevel > guildLevel)
                        return (always ? UiText.Get(UiTextIds.UI_GUILD_0372) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121)) + UiText.Format(UiTextIds.UI_GUILD_0373, view.MinGuildLevel);
                    return always ? UiText.Get(UiTextIds.UI_GUILD_0372) : view.EndAtMs == 0 ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121) : UiText.Format(UiTextIds.UI_GUILD_0375, ActivityTime(view.EndAtMs));
                case GuildActivityState.Upcoming:
                    return view.StartAtMs == 0 ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120) : ActivityTime(view.StartAtMs) + UiText.Get(UiTextIds.UI_GUILD_0377);
                case GuildActivityState.Ended: return UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125);
                default: return UiText.Get(UiTextIds.UI_GUILD_0378);
            }
        }
        // DateTimeOffset 只到公元 9999 年末(UTC 上限 253402300799999 毫秒),而这里要先加 8 小时再格式化:ToOffset 是在
        // 时刻上加偏移,越过 9999 年末同样抛 ArgumentOutOfRangeException。所以上限按"加完偏移仍在范围内"算,比 UTC 上限早 8 小时。
        // 配表填错(比如把秒当毫秒再乘了一次)、或用"9999-12-31 23:59:59"表示长期开放时,不让界面抛异常(那会让活动页画到一半)。
        private const int ActivityDisplayOffsetHours = 8;
        private const ulong MaxDisplayableUnixMs = 253402300799999 - ActivityDisplayOffsetHours * 3600000L;
        private static string ActivityTime(ulong unixMs) => unixMs > MaxDisplayableUnixMs ? "--" :
            DateTimeOffset.FromUnixTimeMilliseconds((long)unixMs).ToOffset(TimeSpan.FromHours(ActivityDisplayOffsetHours))
                .ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

        /// <summary>进度一行:灯会 = 本档期点灯人次;团圆 = 锁存前的合格在线人数;历练 = 今日已计资金的胜场。</summary>
        public static string ActivityProgressText(GuildActivityView view) => view.Type switch
        {
            GuildActivityType.Lantern => UiText.Get(UiTextIds.UI_GUILD_0379) + view.Progress + " / " + view.GuildThreshold,
            GuildActivityType.Reunion => view.ThresholdReached ? UiText.Get(UiTextIds.UI_GUILD_0380) : UiText.Get(UiTextIds.UI_GUILD_0381) + view.Progress + " / " + view.GuildThreshold,
            _ => UiText.Get(UiTextIds.UI_GUILD_0382) + view.Progress + " / " + view.GuildThreshold,
        };

        /// <summary>
        /// 奖励(三行以内)。"帮会资金已入库"写在这里而不是进度行(设计稿拼在进度后面,30 号字下一行放不下)。
        /// 物品按编号查本地物品表显示名字;三行放不下更多,最多列两种,其余写"等 N 种"。
        /// </summary>
        public static string ActivityRewardText(GuildActivityView view)
        {
            var text = new StringBuilder(UiText.Get(UiTextIds.UI_GUILD_0296)).Append(GuildClient.FormatAmount(view.PersonalContribution));
            if (view.GuildFunds > 0)
            {
                string funds = GuildClient.FormatAmount(view.GuildFunds);
                if (view.Type == GuildActivityType.Trial) text.Append(UiText.Get(UiTextIds.UI_GUILD_0383)).Append(funds);
                else if (view.FundsGranted) text.Append(UiText.Get(UiTextIds.UI_GUILD_0384)).Append(funds).Append(UiText.Get(UiTextIds.UI_GUILD_0385));
                else text.Append(UiText.Get(UiTextIds.UI_GUILD_0386)).Append(funds);
            }
            if (view.RewardItems.Count > 0)
            {
                text.Append(UiText.Get(UiTextIds.UI_GUILD_0387));
                for (int i = 0; i < view.RewardItems.Count && i < 2; i++)
                {
                    if (i > 0) text.Append(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR));
                    text.Append(SpiritShopModels.ResolveItemName(view.RewardItems[i].ItemId)).Append('×').Append(view.RewardItems[i].Count);
                }
                if (view.RewardItems.Count > 2) text.Append(UiText.Format(UiTextIds.UI_GUILD_0388, view.RewardItems.Count));
            }
            return text.ToString();
        }

        /// <summary>
        /// 我的状态两行:今日次数,后面跟物品奖励的去向。待发放与"上次发放失败"同时存在时只写待发放 ——
        /// 两段都写在最长的原因下超过两行,而待发放是玩家现在能处理的(腾背包)。
        /// </summary>
        public static string ActivityMineText(GuildActivityView view)
        {
            string text = ActivityUsageText(view);
            if (view.MyPendingRewardCount > 0)
                return text + " · " + GuildClient.AssetReasonText(view.MyPendingReasonTipId) + "(" + view.MyPendingRewardCount + ")";
            return view.MyLastRewardRejectTipId != 0 ? text + UiText.Get(UiTextIds.UI_GUILD_0390) : text;
        }

        /// <summary>本人今日已参与(得奖)次数 / 每日上限。</summary>
        public static string ActivityUsageText(GuildActivityView view) => UiText.Get(UiTextIds.UI_GUILD_0318) + view.MyUsedCount + " / " + view.DailyLimit;

        /// <summary>不可参与时的按钮标签(按钮一律不可点)。claimed = 该活动"今日次数已用完"的说法。</summary>
        public static string ActivityBlockedLabel(GuildActivityView view, string claimed)
        {
            switch (view.BlockedTipId)
            {
                case (uint)guild_error.KGuildActivityAlreadyClaimed: return claimed;
                case (uint)guild_error.KGuildActivityNotOpen:
                    return view.State == GuildActivityState.Upcoming ? UiText.Get(UiTextIds.UI_GUILD_0391) : view.State == GuildActivityState.Ended ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125) : UiText.Get(UiTextIds.UI_GUILD_0378);
                case (uint)guild_error.KGuildActivityLevelTooLow: return UiText.Get(UiTextIds.UI_GUILD_0392);
                case (uint)guild_error.KGuildActivityJoinTooRecent: return UiText.Get(UiTextIds.UI_GUILD_0393);
                case (uint)guild_error.KGuildActivityThresholdNotReached: return UiText.Get(UiTextIds.UI_GUILD_0394);
                default: return UiText.Get(UiTextIds.UI_GUILD_0395);
            }
        }

        private ulong MyContributionBalance(GuildInfo info)
        {
            foreach (var member in info.Members) if (member.PlayerId == _client.PlayerId) return member.ContributionBalance;
            return 0;
        }
        /// <summary>
        /// 页脚一行:超宽时以省略号收尾,不压到右侧的翻页键。省略号只是兜底 —— 两页页脚的文案都按 30 号字控制在框宽以内
        /// (EconomyFootersFitWithoutEllipsis 逐个原因码核对);商店页脚只写结论的那几种,全文见状态栏(ShopFooterResultText)。
        /// </summary>
        private TextMeshProUGUI FooterText(string value, float x, float y, float w, float h)
        {
            var text = Text(_body, value, x, y, w, h, 30, Muted);
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }
        private void ShowUpgrade()
        {
            var info = _client?.Info;
            if (Busy || info == null || !_client.CanUpgrade) return;
            // 文案按打开这一刻的等级写死,确认时也带这一刻的等级:确认框开着时推送可能把快照刷成新等级
            // (别的长老先升了),按点确认那一刻的等级发会按下一级的花费再扣一次(GuildClient.Upgrade 注释)。
            uint level = info.Level;
            Confirm(UiText.Get(UiTextIds.UI_GUILD_0396), UiText.Format(UiTextIds.UI_GUILD_0397, GuildClient.FormatAmount(info.UpgradeCostFunds), GuildClient.FormatAmount(info.Funds), level + 1),
                () => UpgradeRequested?.Invoke(level));
        }
        private void RenderUnavailable(string title, string subtitle, string[] titles, string[] descriptions)
        {
            Heading(_body, title, 12, 0, 1450, 64, 42);
            Text(_body, subtitle, 12, 80, 1450, 58, 30, Muted);
            for (int i = 0; i < 3; i++)
            {
                float x = i * 512;
                GuildField(_body, "GuildUnavailablePanel_" + i, x, 166, 484, 395);
                string[] icons = Page == GuildPage.Donate ? new[] { "furnace", "crest", "scroll" } :
                    Page == GuildPage.Activities ? new[] { "lantern", "crest", "sword" } : new[] { "pill", "talisman", "scroll" };
                GuildIcon(_body, icons[i], x + 186, 190, 112);
                Heading(_body, titles[i], x + 30, 299, 424, 66, 36, alignment: TextAlignmentOptions.Center);
                Text(_body, descriptions[i], x + 34, 377, 416, 94, 28, Muted, true);
                NamedButton(_body, "GuildUnavailable_" + Page + "_" + i, UiText.Get(UiTextIds.UI_GAMEPLAY_0298), x + 66, 484, 352, 64, null,
                    enabled: false, fontSize: 28);
            }
            Text(_body, UiText.Get(UiTextIds.UI_GUILD_0401), 14, 564, 1480, 46, 30, Muted);
        }
        private void Pager(UnityEngine.Transform parent, string prefix, int page, int pages, Action<int> changed, bool enabled)
        {
            NamedButton(parent, prefix + "Previous", UiText.Get(UiTextIds.UI_CORELOOP_0296), 820, 545, 210, 64, () => changed(-1), enabled: enabled && page > 1, fontSize: 27);
            Text(parent, page + " / " + pages, 1046, 545, 212, 64, 29, Muted, alignment: TextAlignmentOptions.Center);
            NamedButton(parent, prefix + "Next", UiText.Get(UiTextIds.UI_CORELOOP_0297), 1274, 545, 234, 64, () => changed(1), enabled: enabled && page < pages, fontSize: 27);
        }
        private void ShowCreate()
        {
            if (Busy || _client?.HasLoaded != true || _client.Info != null) return;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0225), UiText.Get(UiTextIds.UI_GUILD_0402));
            Heading(frame, UiText.Get(UiTextIds.UI_GUILD_0403), 66, 212, 970, 54, 30);
            var input = Input(frame, "NewGuildName", 66, 280, 968, 82, UiText.Get(UiTextIds.UI_GUILD_0404), GuildClient.MaxNameLength);
            var submit = NamedButton(frame, "ConfirmCreateGuild", UiText.Get(UiTextIds.UI_GUILD_0405), 692, 460, 340, 82,
                () => { string name = input.text.Trim(); if (name.Length == 0) return; CloseModal(); CreateRequested?.Invoke(name); },
                true, enabled: false);
            input.onValueChanged.AddListener(value => submit.interactable = value.Trim().Length > 0);
            NamedButton(frame, "CancelCreateGuild", UiText.Get(UiTextIds.COMMON_CANCEL), 66, 460, 300, 82, CloseModal);
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
        }
        private void ShowGuildEmblemModal()
        {
            if (Busy || _client?.IsLeader != true || _client.Info == null) return;
            var info = _client.Info;
            bool allowIap = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0406), UiText.Get(UiTextIds.UI_GUILD_0407));
            ulong bits = info.UnlockedEmblemBits;
            for (uint id = 1u; id <= 6u; id++)
            {
                uint capturedId = id;
                // 价格随帮会快照下发；没给或 0 = 当前不卖，只能佩戴已解锁的。
                ulong price = id <= (uint)info.EmblemPriceDiamond.Count ? info.EmblemPriceDiamond[(int)(id - 1u)] : 0ul;
                bool canBuy = allowIap && price != 0ul;
                bool unlocked = (bits & (1ul << (int)(id - 1u))) != 0ul;
                bool equipped = info.EmblemSkinId == id;
                float col = (id - 1u) % 3u;
                float row = (id - 1u) / 3u;
                float cx = 66f + col * 324f;
                float cy = 196f + row * 124f;
                var iconSprite = MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadGuildEmblem(id);
                var icon = QdaoUguiFactory.CreateImage($"GuildEmblemPreview_{id}", frame, cx, cy, 88f, 88f, iconSprite);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                string btnText = equipped ? UiText.Get(UiTextIds.UI_GUILD_0408) : unlocked ? UiText.Get(UiTextIds.UI_GUILD_0409) : UiText.Format(UiTextIds.UI_GUILD_0410,price);
                bool canClick = !equipped && (unlocked || canBuy);
                if (unlocked || canBuy)
                {
                    NamedButton(frame, $"GuildEmblemAction_{id}", btnText, cx + 96f, cy + 16f, 206f, 56f,
                        () =>
                        {
                            CloseModal();
                            if (unlocked) EquipEmblemRequested?.Invoke(capturedId);
                            else UnlockEmblemRequested?.Invoke(capturedId, price);
                        }, primary: !unlocked, enabled: canClick, fontSize: 20);
                }
                else
                {
                    Text(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0298), cx + 96f, cy + 26f, 200f, 36f, 20, Muted);
                }
            }
            if (info.EmblemSkinId != 0u)
                NamedButton(frame, "ResetDefaultGuildEmblem", UiText.Get(UiTextIds.UI_GUILD_0411), 66, 460, 300, 82,
                    () => { CloseModal(); EquipEmblemRequested?.Invoke(0u); });
            NamedButton(frame, "CloseGuildEmblemModal", UiText.Get(UiTextIds.COMMON_CLOSE), 692, 460, 340, 82, CloseModal, true);
        }

        private void ShowRename()
        {
            if (Busy || _client?.IsLeader != true || _client.Info == null) return;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0412), UiText.Get(UiTextIds.UI_GUILD_0413));
            Heading(frame, UiText.Get(UiTextIds.UI_GUILD_0414), 66, 212, 970, 54, 30);
            var input = Input(frame, "RenameGuildName", 66, 280, 968, 82, UiText.Get(UiTextIds.UI_GUILD_0415), GuildClient.MaxNameLength);
            var submit = NamedButton(frame, "ConfirmRenameGuild", UiText.Get(UiTextIds.UI_ATTRIBUTE_0119), 692, 460, 340, 82,
                () => { string name = input.text.Trim(); if (name.Length == 0) return; CloseModal(); RenameRequested?.Invoke(name); },
                true, enabled: false);
            input.onValueChanged.AddListener(value => submit.interactable = value.Trim().Length > 0);
            NamedButton(frame, "CancelRenameGuild", UiText.Get(UiTextIds.COMMON_CANCEL), 66, 460, 300, 82, CloseModal);
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
        }
        private void ShowReadAnnouncement()
        {
            if (_client?.Info == null) return;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0212), UiText.Get(UiTextIds.UI_GUILD_0416));
            var input = Input(frame, "ReadOnlyGuildAnnouncement", 66, 228, 968, 196, "", 0);
            input.lineType = TMP_InputField.LineType.MultiLineNewline;
            input.readOnly = true;
            input.textComponent.textWrappingMode = TextWrappingModes.Normal;
            input.textComponent.alignment = TextAlignmentOptions.TopLeft;
            input.SetTextWithoutNotify(string.IsNullOrWhiteSpace(_client.Info.Announcement) ? UiText.Get(UiTextIds.UI_GUILD_0417) : _client.Info.Announcement);
            var close = NamedButton(frame, "CloseReadGuildAnnouncement", UiText.Get(UiTextIds.UI_BATTLE_0143), 692, 460, 340, 82, CloseModal, true);
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
        }
        private void ShowAnnouncement()
        {
            if (Busy || _client?.CanEditAnnouncement != true) return;
            var frame = Modal(UiText.Get(UiTextIds.UI_GUILD_0418), UiText.Get(UiTextIds.UI_GUILD_0419) + GuildClient.MaxAnnouncementChars + UiText.Get(UiTextIds.UI_GUILD_0420));
            Heading(frame, UiText.Get(UiTextIds.UI_GUILD_0421), 66, 192, 968, 48, 29);
            var input = Input(frame, "GuildAnnouncementInput", 66, 247, 968, 176, UiText.Get(UiTextIds.UI_GUILD_0422), GuildClient.MaxAnnouncementChars);
            input.lineType = TMP_InputField.LineType.MultiLineNewline;
            input.textComponent.textWrappingMode = TextWrappingModes.Normal;
            input.textComponent.alignment = TextAlignmentOptions.TopLeft;
            input.SetTextWithoutNotify(_client.Info.Announcement);
            NamedButton(frame, "SaveGuildAnnouncement", UiText.Get(UiTextIds.UI_GUILD_0423), 692, 460, 340, 82,
                () => { string text = input.text; CloseModal(); AnnouncementRequested?.Invoke(text); }, true);
            NamedButton(frame, "CancelGuildAnnouncement", UiText.Get(UiTextIds.COMMON_CANCEL), 66, 460, 300, 82, CloseModal);
            EventSystem.current?.SetSelectedGameObject(input.gameObject);
        }
        private void Confirm(string title, string description, Action action)
        {
            if (Busy) return;
            var frame = Modal(title, description);
            Text(frame, UiText.Get(UiTextIds.UI_GUILD_0424), 66, 270, 968, 96, 31, Muted, true);
            var cancel = NamedButton(frame, "CancelGuildAction", UiText.Get(UiTextIds.COMMON_CANCEL), 66, 460, 300, 82, CloseModal);
            EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
            NamedButton(frame, "ConfirmGuildAction", UiText.Get(UiTextIds.UI_CORELOOP_0287), 692, 460, 340, 82,
                () => { CloseModal(); action?.Invoke(); }, true);
        }
        private RectTransform Modal(string title, string description)
        {
            CloseModal(); _modalReturnFocus = EventSystem.current?.currentSelectedGameObject;
            _frameInput.interactable = false;
            _modal = QdaoUguiFactory.CreateStretch("GuildModal", _root, Vector4.zero);
            var dim = _modal.gameObject.AddComponent<Image>();
            dim.color = new Color(.03f, .10f, .08f, .74f); dim.raycastTarget = true;
            var frame = QdaoUguiFactory.CreateCenteredRect("GuildModalFrame", _modal, 1100, 610);
            QdaoWindowShellV3.CreatePaperCard(frame, "GuildModalPaper", 0, 0, 1100, 610, Cream, raycast: true);
            Tweening.UiInteractiveFeedback.AttachPopupReveal(frame);
            Heading(frame, title, 66, 50, 960, 72, 42);
            Text(frame, description, 66, 140, 968, 106, 29, Muted, true);
            return frame;
        }
        private void CloseModal()
        {
            if (_modal == null) return;
            _modal.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(_modal.gameObject);
            else UnityEngine.Object.DestroyImmediate(_modal.gameObject);
            _modal = null;
            // 历练两个弹窗留在外面的引用随弹窗一起作废(所有弹窗都从这里关)。
            _openInviteLobbyId = 0; _openInviteExpireMs = 0; _inviteCountdown = null;
            _inviteAccept = null; _inviteDecline = null; _trialConfirm = null;
            _frameInput.interactable = true;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_modalReturnFocus != null && _modalReturnFocus.activeInHierarchy ? _modalReturnFocus : null);
            _modalReturnFocus = null;
        }
        private static Sprite GuildSprite(string key) => Load(key);
        private static void GuildField(UnityEngine.Transform parent, string name, float x, float y, float width, float height)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, GuildSprite("stat_field"));
            image.type = Image.Type.Sliced;
        }
        private static void GuildIcon(UnityEngine.Transform parent, string key, float x, float y, float size)
        {
            QdaoUguiFactory.CreateImage("GuildIcon_" + key, parent, x, y, size, size, GuildSprite(key)).preserveAspect = true;
        }
        private static TMP_InputField Input(UnityEngine.Transform parent, string name, float x, float y, float w, float h, string placeholder, int max)
        {
            var input = QdaoUguiFactory.CreateInputField(name, parent, x, y, w, h, placeholder, max, GuildSprite("stat_field"));
            var background = input.GetComponent<Image>();
            if (background.sprite.border.sqrMagnitude > 0) background.type = Image.Type.Sliced;
            float verticalInset = h >= 120 ? 20 : 10;
            input.textViewport.offsetMin = new Vector2(32, verticalInset);
            input.textViewport.offsetMax = new Vector2(-32, -verticalInset);
            QdaoUguiTypography.ApplyBody(input.textComponent);
            input.textComponent.fontSize = 30; input.textComponent.richText = false;
            input.textComponent.color = Ink;
            if (input.placeholder is TMP_Text hint)
            {
                QdaoUguiTypography.ApplyBody(hint);
                hint.fontSize = 30; hint.richText = false; hint.color = Muted;
            }
            return input;
        }
        private static Image ExactArt(UnityEngine.Transform parent, string key, float x, float y, float w, float h)
        {
            string teamKey = key switch
            {
                "table-header" or "row-self" => "win_card_selected_9slice",
                "row-normal" => "win_card_9slice",
                _ => null
            };
            if (teamKey != null)
            {
                var teamSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/" + teamKey);
                if (teamSp != null)
                {
                    var card = QdaoUguiFactory.CreateImage("Exact_" + key, parent, x, y, w, h, teamSp);
                    card.type = teamSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    card.color = Color.white;
                    card.raycastTarget = false;
                    return card;
                }
            }
            var image = QdaoUguiFactory.CreateImage("Exact_" + key, parent, x, y, w, h,
                QdaoUguiTheme.RequireSprite("UI/Ugui/GuildExact20261017/" + key));
            image.type = Image.Type.Simple;
            image.raycastTarget = false;
            // Hide legacy black-background text cutouts ("帮会公告" etc.) so native LXGWWenKaiLite typography shines cleanly
            image.color = Color.clear;
            return image;
        }

        private static Button NamedButton(UnityEngine.Transform parent, string name, string label, float x, float y, float w, float h,
            Action action, bool primary = false, bool enabled = true, string key = null, float fontSize = 30)
        {
            var button = Button(parent, label, x, y, w, h, action, primary, enabled, key, fontSize);
            button.name = name; return button;
        }
        // 2(副帮主)不启用,与 GuildRoles.Rank 一致落到默认的“帮众”。
        public static string RoleName(uint role) => role switch { 1 => UiText.Get(UiTextIds.UI_GUILD_0425), 3 => UiText.Get(UiTextIds.UI_GUILD_0208), _ => UiText.Get(UiTextIds.UI_GUILD_0426) };

        /// <summary>
        /// 帮会里显示一个角色:有名字显示名字,空名或纯空白回落“道友 · 编号”。
        /// 成员行、申请行、确认框与历练的选人 / 邀请框都走这里,别处不要再内联一份兜底。
        /// 规则本身只有一份,在 GuildClient.DisplayName(状态栏的历练文案也要用,规则放在 Game 层,界面层转调)。
        /// </summary>
        public static string MemberDisplayName(ulong playerId, string name) => GuildClient.DisplayName(playerId, name);
        public static string MemberDisplayName(GuildMember member) => MemberDisplayName(member.PlayerId, member.Name);

        /// <summary>
        /// 成员查找同时匹配名字与编号。名字按服务端 playername 的 norm 口径比较(NFKC → 去首尾空白 → 转小写,
        /// 名字全服唯一也是按这个口径),所以 “alice”“ＡＬＩＣＥ” 都能找到 “Alice”,全角数字也能查编号。
        /// </summary>
        private static bool MatchesMemberSearch(GuildMember member, string query) =>
            member.PlayerId.ToString().Contains(query)
            || (!string.IsNullOrWhiteSpace(member.Name) && SearchKey(member.Name).Contains(query));
        private static string SearchKey(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string normalized;
            // TMP 输入框截断可能切开代理对,孤立代理会让 Normalize 抛 ArgumentException;查找词退回原文,不让界面崩。
            try { normalized = text.Normalize(NormalizationForm.FormKC); }
            catch (ArgumentException) { normalized = text; }
            return normalized.Trim().ToLowerInvariant();
        }
    }
}
