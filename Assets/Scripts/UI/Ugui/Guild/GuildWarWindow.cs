using System;
using System.Collections.Generic;
using System.Globalization;
using Guildpb;
using MmorpgClient.Game.Guild;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Guild.GuildWarUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Guild
{
    public enum GuildWarPage { Main, Garrison, Bounty, Logs, Settlement, FieldHud }

    /// <summary>
    /// 帮会全天帮战 V2 交互式 UGUI 窗口（零匹配池 0 秒直打、三灵脉、五槽守旗、固定三档追杀令、结算连战与非阻断预警横幅）：
    /// - 严格绑定 GuildWarClient 不可变快照与权威服务端时间锚，绝不私自计算奖励或胜负；
    /// - 整窗按 1932×814 等比缩放并预留安全区与小游戏胶囊边距，无 Hover 依赖；
    /// - 所有事件监听随窗口销毁清理，无线程/阻塞等待。
    /// </summary>
    public sealed class GuildWarWindow
    {
        public RectTransform Root => _root;
        public RectTransform AlertRoot => _alertRoot;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool ModalVisible => _modal != null && _modal.gameObject.activeSelf;
        public GuildWarPage Page { get; private set; } = GuildWarPage.Main;

        public event Action<ulong> WatchBattleRequested;
        /// <summary>回到本人还没打完的那一局。不能走观战:人在局里,服务端一定拒绝。</summary>
        public event Action ReturnToBattleRequested;
        public event Action<ulong> ReplayBattleRequested;
        public event Action<uint, ulong> TravelToSceneRequested;
        public event Action OpenGuildShopRequested;
        public event Action BackToGuildRequested;

        private readonly RectTransform _root;
        private readonly RectTransform _frame;
        private readonly Image _panelBg;
        private readonly RectTransform _body;
        private readonly TMP_Text _titleLabel;
        private readonly TMP_Text _statusLabel;
        private readonly Button[] _navTabs = new Button[6];
        private readonly RectTransform _alertRoot;

        private RectTransform _modal;
        private GuildWarClient _client;
        private ulong _myGuildId;
        private bool _isOfficerOrLeader;
        private bool _showGarrisonTargets;
        private int _bountyTab; // 0=本帮追杀令, 1=全区江湖榜, 2=帮会仇敌录
        // 一局结算可能连着推几条播报(连胜捷报、灵脉易主、追杀令结案):后到的排队逐条展示,不盖掉正在展示的那条。
        private const int MaxQueuedAlerts = 4;
        private const float AlertDisplaySeconds = 6f;
        private readonly Queue<GuildWarAlertSnapshot> _queuedAlerts = new Queue<GuildWarAlertSnapshot>();
        private GuildWarAlertSnapshot _activeAlert;
        private float _alertHideAtUnscaledSec;
        private GuildWarBountyTier _selectedBountyTier = GuildWarBountyTier.NormalSilver;
        private bool _selectedBountyPublic = true;

        public GuildWarWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("GuildWarWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var backdrop = _root.gameObject.AddComponent<Image>();
            backdrop.color = DeepBackdrop;
            backdrop.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();

            _frame = QdaoUguiFactory.CreateCenteredRect("GuildWarFrame", _root, PanelWidth, PanelHeight);
            QdaoMaster1to1.AttachSafeFit(_frame, PanelWidth, PanelHeight);

            _panelBg = Art(_frame, "GuildWarPanelBg", "panel_02_guild_war_main", 0f, 0f, PanelWidth, PanelHeight);
            _panelBg.raycastTarget = false;
            _panelBg.color = Color.clear;
            var teamShellSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_frame_9slice");
            if (teamShellSp != null)
            {
                var teamShell = QdaoUguiFactory.CreateImage("GuildWarTeamShell", _frame, 108f, 36f, 1716f, 758f, teamShellSp, false);
                teamShell.type = teamShellSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(teamShell.rectTransform, 1716f, 758f);
                var innerCardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
                if (innerCardSp != null)
                {
                    var bodyCard = QdaoUguiFactory.CreateImage("GuildWarInnerCard", _frame, 140f, 146f, 1652f, 594f, innerCardSp, false);
                    bodyCard.type = Image.Type.Sliced;
                }
                var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
                if (plaqueSp != null)
                    QdaoUguiFactory.CreateImage("TeamTitlePlaque", _frame, (PanelWidth - 520f) * 0.5f, -14f, 520f, 96f, plaqueSp, false).preserveAspect = true;
                var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
                if (closeTasselSp != null)
                    QdaoUguiFactory.CreateImage("CloseTassel", _frame, 1802f, 72f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            }

            _titleLabel = Label(_frame, "GuildWarTitle", UiText.Get(UiTextIds.UI_GUILD_0041), 746f, 8f, 440f, 50f, 36f, LightText, align: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(_titleLabel, QdaoUiTypographyRole.Title);

            string[] navTitles = { UiText.Get(UiTextIds.UI_GUILD_0042), UiText.Get(UiTextIds.UI_GUILD_0043), UiText.Get(UiTextIds.UI_GUILD_0044), UiText.Get(UiTextIds.UI_GUILD_0045), UiText.Get(UiTextIds.UI_GUILD_0046), UiText.Get(UiTextIds.UI_GUILD_0047) };
            for (int i = 0; i < _navTabs.Length; i++)
            {
                GuildWarPage target = (GuildWarPage)i;
                _navTabs[i] = ActionButton(_frame, "GuildWarTab_" + target, navTitles[i],
                    176f + i * 246f, 86f, 232f, 52f, () => ShowPage(target), primary: i == 0, fontSize: 23f);
            }

            ActionButton(_frame, "GuildWarBackToGuild", UiText.Get(UiTextIds.UI_GUILD_0048), 1664f, 86f, 136f, 52f,
                () => { Hide(); BackToGuildRequested?.Invoke(); }, fontSize: 20f);
            var gwCloseSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (gwCloseSp != null)
            {
                var gwClose = QdaoUguiFactory.CreateArtButton("GuildWarClose", _frame, 1752f, -18f, 108f, 112f, gwCloseSp, out var gwcImg);
                gwcImg.preserveAspect = true;
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(gwClose);
                gwClose.onClick.AddListener(Hide);
            }
            else
            {
                ActionButton(_frame, "GuildWarClose", UiText.Get(UiTextIds.COMMON_CLOSE), 1776f, 22f, 110f, 54f, Hide, fontSize: 22f);
            }

            _body = QdaoUguiFactory.CreateRect("GuildWarBody", _frame, 148f, 152f, 1636f, 588f);
            _statusLabel = Label(_frame, "GuildWarStatus", "", 156f, 754f, 1280f, 38f, 21f, LabelBrown);
            ActionButton(_frame, "GuildWarRefresh", UiText.Get(UiTextIds.UI_GUILD_0049), 1592f, 744f, 192f, 48f,
                () => _client?.RefreshOverview(), primary: true, fontSize: 22f);

            // 非阻断顶部预警横幅挂在父容器顶层，关闭主窗仍可展示踢馆/追兵预警
            _alertRoot = QdaoUguiFactory.CreateRect("GuildWarAlertOverlay", parent, 440f, 18f, 1680f, 120f);
            _alertRoot.gameObject.SetActive(false);
        }

        public void SetContext(GuildWarClient client, ulong myGuildId, bool isOfficerOrLeader)
        {
            if (_client != null)
            {
                _client.Changed -= Render;
                _client.AlertReceived -= ShowAlertBanner;
                _client.SettlementOpened -= OnSettlementOpened;
                _client.TargetAlreadyInBattle -= ShowConflictSpectateModal;
            }
            _client = client;
            _myGuildId = myGuildId;
            _isOfficerOrLeader = isOfficerOrLeader;
            if (_client != null)
            {
                _client.Changed += Render;
                _client.AlertReceived += ShowAlertBanner;
                _client.SettlementOpened += OnSettlementOpened;
                _client.TargetAlreadyInBattle += ShowConflictSpectateModal;
            }
            Render();
        }

        public void Show(GuildWarPage page = GuildWarPage.Main)
        {
            Page = page;
            _root.gameObject.SetActive(true);
            Render();
            // 没拉过,或窗口关着期间来过帮战变动推送(OverviewStale):打开时重拉,不显示旧总览。
            if (_client != null && (_client.Overview == null || _client.OverviewStale) && !_client.OverviewLoading)
                _client.RefreshOverview();
        }

        public void ShowPage(GuildWarPage page)
        {
            Page = page;
            CloseModal();
            Render();
        }

        public void Hide()
        {
            CloseModal();
            if (_root != null) _root.gameObject.SetActive(false);
        }

        /// <summary>收起当前横幅(点忽略、点横幅上的动作或到时);有排队的就接着展示下一条。</summary>
        public void DismissAlert()
        {
            _activeAlert = null;
            _alertHideAtUnscaledSec = 0f;
            if (_queuedAlerts.Count > 0)
            {
                RenderAlertBanner(_queuedAlerts.Dequeue());
                return;
            }
            if (_alertRoot != null) _alertRoot.gameObject.SetActive(false);
        }

        /// <summary>清掉当前横幅与全部排队的播报(换角色、窗口销毁):旧角色的播报不留给新角色看。</summary>
        public void ClearAlerts()
        {
            _queuedAlerts.Clear();
            DismissAlert();
        }

        public void Tick(float unscaledTimeSec)
        {
            if (_activeAlert != null && _alertHideAtUnscaledSec > 0f && unscaledTimeSec >= _alertHideAtUnscaledSec)
                DismissAlert();
        }

        public void Dispose()
        {
            if (_client != null)
            {
                _client.Changed -= Render;
                _client.AlertReceived -= ShowAlertBanner;
                _client.SettlementOpened -= OnSettlementOpened;
                _client.TargetAlreadyInBattle -= ShowConflictSpectateModal;
                _client = null;
            }
            Hide();
            ClearAlerts();
        }

        private void OnSettlementOpened(GuildWarBattleSettlementSnapshot _)
        {
            Show(GuildWarPage.Settlement);
        }

        public void ShowAlertBanner(GuildWarAlertSnapshot alert)
        {
            if (alert == null || _alertRoot == null) return;
            if (_activeAlert != null)
            {
                // 积压超过上限丢最早排队的那条:横幅只是提醒,总览与状态栏照样刷到最新局面。
                if (_queuedAlerts.Count >= MaxQueuedAlerts) _queuedAlerts.Dequeue();
                _queuedAlerts.Enqueue(alert);
                return;
            }
            RenderAlertBanner(alert);
        }

        private void RenderAlertBanner(GuildWarAlertSnapshot alert)
        {
            _activeAlert = alert;
            _alertHideAtUnscaledSec = Time.unscaledTime + AlertDisplaySeconds;
            GuildUiArt.Clear(_alertRoot);
            bool isFeudOrStreak = alert.Kind == GuildWarAlertKind.FeudChallenge
                || alert.Kind == GuildWarAlertKind.FeudStarted
                || alert.Kind == GuildWarAlertKind.FeudEnded
                || alert.Kind == GuildWarAlertKind.StreakBounty;
            Image bg;
            if (isFeudOrStreak)
            {
                string fallback = alert.Kind == GuildWarAlertKind.StreakBounty ? "alert_banner_bounty" : "alert_banner_siege";
                bg = ArtOrFallback(_alertRoot, "AlertBg", "alert_banner_feud", fallback, 0f, 0f, 1680f, 120f);
            }
            else
            {
                string bannerKey = IsBountyAlert(alert.Kind) ? "alert_banner_bounty" : "alert_banner_siege";
                bg = Art(_alertRoot, "AlertBg", bannerKey, 0f, 0f, 1680f, 120f);
            }
            bg.raycastTarget = false;
            Label(_alertRoot, "AlertText", GuildWarText.FormatAlert(alert), 130f, 24f, 1116f, 72f, 26f, LightText, wrap: true);
            if (alert.Kind == GuildWarAlertKind.LeylineUnderSiege)
            {
                // 踢馆预警只发给守方帮。自家灵脉打不了(服务端以同帮拒绝),驰援就是去现场迎战。
                ActionButton(_alertRoot, "AlertActionSiege", UiText.Get(UiTextIds.UI_GUILD_0050), 1262f, 32f, 168f, 56f,
                    () => { DismissAlert(); TravelToSceneRequested?.Invoke(alert.SceneConfigId, RecommendedSceneId(alert.LeylineId)); },
                    danger: true, enabled: alert.SceneConfigId != 0, fontSize: 22f);
            }
            else if (IsBountyAlert(alert.Kind))
            {
                ActionButton(_alertRoot, "AlertActionBounty", UiText.Get(UiTextIds.UI_GUILD_0051), 1262f, 32f, 168f, 56f,
                    () => { DismissAlert(); Show(GuildWarPage.Bounty); }, primary: true, fontSize: 22f);
            }
            else if (alert.Kind == GuildWarAlertKind.FeudChallenge || alert.Kind == GuildWarAlertKind.FeudStarted || alert.Kind == GuildWarAlertKind.FeudEnded)
            {
                ActionButton(_alertRoot, "AlertActionFeud", UiText.Get(UiTextIds.UI_GUILD_0052), 1262f, 32f, 168f, 56f,
                    () => { DismissAlert(); Show(GuildWarPage.Main); }, danger: alert.Kind != GuildWarAlertKind.FeudEnded, primary: alert.Kind == GuildWarAlertKind.FeudEnded, fontSize: 22f);
            }
            else if (alert.Kind == GuildWarAlertKind.StreakBounty)
            {
                ActionButton(_alertRoot, "AlertActionStreak", alert.RewardSilver == 0 ? UiText.Get(UiTextIds.UI_GUILD_0053) : UiText.Get(UiTextIds.UI_GUILD_0054), 1262f, 32f, 168f, 56f,
                    () => { DismissAlert(); Show(GuildWarPage.Main); }, danger: alert.RewardSilver == 0, primary: alert.RewardSilver > 0, fontSize: 22f);
            }
            ActionButton(_alertRoot, "AlertDismiss", UiText.Get(UiTextIds.UI_GUILD_0055), 1444f, 32f, 116f, 56f, DismissAlert, fontSize: 21f);
            _alertRoot.gameObject.SetActive(true);
        }

        /// <summary>追杀令一类的播报(追兵逼近、结案、反杀):用追杀横幅底图,带「查看追杀」。</summary>
        private static bool IsBountyAlert(GuildWarAlertKind kind) =>
            kind == GuildWarAlertKind.PursuerEnteredMap
            || kind == GuildWarAlertKind.BountyResolved
            || kind == GuildWarAlertKind.BountyCounterKill;

        public void ShowConflictSpectateModal(ulong offenderBattleId)
        {
            if (offenderBattleId == 0) return;
            if (!IsVisible) Show(GuildWarPage.Main); // 从野外动作条开战时窗口关着,弹窗挂在窗口里,不先打开就看不见
            CloseModal();
            var frame = OpenModal(UiText.Get(UiTextIds.UI_GUILD_0056), UiText.Get(UiTextIds.UI_GUILD_0057));
            Art(frame, "ConflictSwords", "badge_spectate_swords", 480f, 180f, 120f, 120f, true);
            Label(frame, "ConflictBattleId", UiText.Get(UiTextIds.UI_GUILD_0058) + offenderBattleId.ToString(CultureInfo.InvariantCulture),
                80f, 316f, 920f, 40f, 24f, LabelBrown, align: TextAlignmentOptions.Center);
            ActionButton(frame, "ConflictWatchNow", UiText.Get(UiTextIds.UI_GUILD_0026), 160f, 392f, 320f, 68f,
                () => { CloseModal(); WatchBattleRequested?.Invoke(offenderBattleId); }, primary: true, fontSize: 26f);
            ActionButton(frame, "ConflictSwitchTarget", UiText.Get(UiTextIds.UI_GUILD_0059), 600f, 392f, 320f, 68f,
                () => { CloseModal(); _client?.RefreshOverview(); }, fontSize: 26f);
        }

        public void Render()
        {
            if (_body == null || _root == null) return;
            GuildUiArt.Clear(_body);

            string panelKey = Page switch
            {
                GuildWarPage.Garrison => "panel_03_garrison_and_conflict",
                GuildWarPage.Bounty => "panel_04_bounty_hunt",
                GuildWarPage.Logs => "panel_05_bounty_post_and_logs",
                GuildWarPage.Settlement => "panel_06_war_settlement",
                GuildWarPage.FieldHud => "panel_08_field_hud",
                _ => "panel_02_guild_war_main",
            };
            _panelBg.sprite = Load(panelKey);
            _titleLabel.text = Page switch
            {
                GuildWarPage.Garrison => UiText.Get(UiTextIds.UI_GUILD_0060),
                GuildWarPage.Bounty => UiText.Get(UiTextIds.UI_GUILD_0061),
                GuildWarPage.Logs => UiText.Get(UiTextIds.UI_GUILD_0062),
                GuildWarPage.Settlement => UiText.Get(UiTextIds.UI_GUILD_0063),
                GuildWarPage.FieldHud => UiText.Get(UiTextIds.UI_GUILD_0064),
                _ => UiText.Get(UiTextIds.UI_GUILD_0041),
            };
            _statusLabel.text = _client?.Status ?? UiText.Get(UiTextIds.UI_GUILD_0065);

            for (int i = 0; i < _navTabs.Length; i++)
            {
                bool active = (int)Page == i;
                var img = _navTabs[i].GetComponent<Image>();
                if (img != null) img.sprite = GuildUiArt.Load(active ? "button_primary" : "button_secondary");
                var cap = _navTabs[i].GetComponentInChildren<TMP_Text>();
                if (cap != null) cap.color = active ? LightText : BodyInk;
            }

            if (_client == null)
            {
                Label(_body, "GuildWarNoClient", UiText.Get(UiTextIds.UI_GUILD_0066), 40f, 220f, 1540f, 80f, 28f, LabelBrown, align: TextAlignmentOptions.Center);
                return;
            }

            switch (Page)
            {
                case GuildWarPage.Main: RenderMain(); break;
                case GuildWarPage.Garrison: RenderGarrison(); break;
                case GuildWarPage.Bounty: RenderBounty(); break;
                case GuildWarPage.Logs: RenderLogs(); break;
                case GuildWarPage.Settlement: RenderSettlement(); break;
                case GuildWarPage.FieldHud: RenderFieldHud(); break;
            }
        }

        private void RenderMain()
        {
            var ov = _client.Overview;
            if (ov == null)
            {
                Card(_body, "GuildWarEmptyCard", 280f, 120f, 1076f, 310f);
                Art(_body, "GuildWarEmptyFlag", "banner_guild_flag", 320f, 146f, 160f, 240f, true);
                string heading = _client.FeatureUnavailable ? UiText.Get(UiTextIds.UI_GUILD_0067) : _client.OverviewLoading ? UiText.Get(UiTextIds.GAME_GUILD_0208) : UiText.Get(UiTextIds.UI_GUILD_0068);
                string desc = !string.IsNullOrEmpty(_client.LastError)
                    ? _client.LastError
                    : UiText.Get(UiTextIds.UI_GUILD_0069);
                Label(_body, "GuildWarEmptyTitle", heading, 510f, 164f, 780f, 44f, 30f, TitleJade);
                Label(_body, "GuildWarEmptyDesc", desc, 510f, 220f, 780f, 108f, 22f, BodyInk, wrap: true);
                ActionButton(_body, "GuildWarEmptyRetry", UiText.Get(UiTextIds.UI_GUILD_0070), 510f, 344f, 240f, 56f,
                    () => _client.RefreshOverview(), primary: true, enabled: !_client.OverviewLoading, fontSize: 23f);
                ActionButton(_body, "GuildWarOpenShopFromEmpty", UiText.Get(UiTextIds.UI_GUILD_0071), 776f, 344f, 240f, 56f,
                    () => { Hide(); OpenGuildShopRequested?.Invoke(); }, fontSize: 23f);
                return;
            }

            ulong nowMs = _client.EstimatedServerNowMs;
            bool busy = _client.ActionInFlight || _client.OverviewLoading;

            // ── 顶栏：周战功四档宝箱 + 灵脉分红 + 战意/挂牌开关 ──
            Card(_body, "TopProgressCard", 0f, 0f, 1636f, 132f);
            var stance = ov.MyStance;
            ulong myMerit = stance?.MyWeeklyMerit ?? 0UL;
            Label(_body, "WeeklyMeritHeading", UiText.Format(UiTextIds.UI_GUILD_0072,myMerit), 20f, 10f, 660f, 32f, 22f, TitleJade);
            for (int i = 0; i < Math.Min(4, ov.Milestones.Count); i++)
            {
                var m = ov.Milestones[i];
                float cx = 20f + i * 168f;
                var chestBtn = QdaoUguiFactory.CreateArtButton("MilestoneChest_" + m.MilestoneId, _body,
                    cx, 44f, 68f, 68f, Load(ChestKey(m.Claimed, m.Claimable)), out var chestImg);
                chestImg.preserveAspect = true;
                chestBtn.interactable = !busy && m.Claimable && !m.Claimed;
                uint mid = m.MilestoneId;
                chestBtn.onClick.AddListener(() => _client.ClaimMilestone(mid));
                string st = m.Claimed ? UiText.Get(UiTextIds.UI_GUILD_0073) : m.Claimable ? UiText.Get(UiTextIds.UI_GUILD_0074) : m.RequiredMerit.ToString(CultureInfo.InvariantCulture);
                Label(_body, "MilestoneLabel_" + m.MilestoneId, st, cx + 70f, 52f, 92f, 52f, 20f, m.Claimable && !m.Claimed ? CrimsonText : LabelBrown, wrap: true);
            }

            var div = ov.Dividend;
            uint divClaimable = div?.ClaimableCount ?? 0u;
            ActionButton(_body, "ClaimDividendBtn",
                UiText.Format(UiTextIds.UI_GUILD_0075,divClaimable,div?.ClaimedThisWeek ?? 0,div?.WeeklyCap ?? 12),
                708f, 20f, 304f, 48f, () => _client.ClaimDividend(),
                primary: divClaimable > 0, enabled: !busy && divClaimable > 0, fontSize: 20f);
            Label(_body, "GuildContributionLabel",
                UiText.Format(UiTextIds.UI_GUILD_0076,ov.ContributionBalance,div?.GuildProducedThisWeek ?? 0,div?.GuildWeeklyCap ?? 24),
                708f, 78f, 330f, 32f, 19f, LabelBrown);

            bool peace = stance?.PeaceMode ?? false;
            Art(_body, "MyStanceBadge", peace ? "badge_stance_peace" : "badge_stance_war", 1044f, 20f, 84f, 84f, true);
            string peaceBtnText = peace
                ? UiText.Get(UiTextIds.UI_GUILD_0077)
                : stance != null && stance.PeaceReadyAtMs > nowMs
                    ? UiText.Get(UiTextIds.UI_GUILD_0078) + GuildWarText.FormatCountdown(stance.PeaceReadyAtMs, nowMs)
                    : UiText.Get(UiTextIds.UI_GUILD_0079);
            ActionButton(_body, "TogglePeaceBtn", peaceBtnText, 1140f, 16f, 228f, 46f,
                () => _client.SetPeaceMode(!peace), enabled: !busy, fontSize: 20f);

            bool openChallenge = stance?.OpenChallenge ?? false;
            ActionButton(_body, "ToggleOpenChallengeBtn", openChallenge ? UiText.Get(UiTextIds.UI_GUILD_0080) : UiText.Get(UiTextIds.UI_GUILD_0081),
                1140f, 70f, 228f, 46f, () => _client.SetOpenChallenge(!openChallenge),
                primary: openChallenge, enabled: !busy, fontSize: 20f);

            uint myStreak = stance?.MyStreak ?? 0u;
            if (myStreak >= 3)
                Art(_body, "MyStreakBadge", StreakBadgeKey(myStreak), 1384f, 20f, 84f, 84f, true);
            Label(_body, "MyStreakText", myStreak > 0 ? UiText.Format(UiTextIds.UI_GUILD_0082,myStreak) : UiText.Get(UiTextIds.UI_GUILD_0083), 1474f, 24f, 150f, 36f, 21f, TitleJade);
            if (ov.ActiveBattleId != 0)
            {
                ActionButton(_body, "ResumeActiveWarBtn", UiText.Get(UiTextIds.UI_GUILD_0084), 1388f, 68f, 232f, 46f,
                    () => ReturnToBattleRequested?.Invoke(), danger: true, fontSize: 20f);
            }

            // ── 中栏：三座灵脉卡（名字与所在地图由服务端下发的灵脉决定） ──
            for (int i = 0; i < Math.Min(3, ov.Leylines.Count); i++)
            {
                var ley = ov.Leylines[i];
                float lx = i * 552f;
                Card(_body, "LeylineCard_" + ley.LeylineId, lx, 146f, 532f, 216f);
                Art(_body, "LeylineBg_" + ley.LeylineId, LeylineBackgroundKey(ley.LeylineId), lx + 8f, 154f, 516f, 110f);
                if (ley.ShieldUntilMs > nowMs)
                    Art(_body, "LeylineShield_" + ley.LeylineId, "leyline_shield_overlay", lx + 8f, 154f, 516f, 110f);
                bool isGold = ley.IsGoldLeyline || (ov.GoldLeylineId != 0 && ley.LeylineId == ov.GoldLeylineId);
                bool ownerIsRival = ley.OwnerGuildId != 0 && IsRivalGuild(ov.BannerHonor, ley.OwnerGuildId);
                if (isGold)
                    Art(_body, "LeylineGoldBadge_" + ley.LeylineId, "badge_gold_leyline", lx + 466f, 158f, 52f, 52f, true);
                if (ownerIsRival)
                    Art(_body, "LeylineRivalBadge_" + ley.LeylineId, "badge_rival_guild", lx + (isGold ? 410f : 466f), 158f, 52f, 52f, true);
                float titleW = isGold && ownerIsRival ? 386f : (isGold || ownerIsRival) ? 442f : 496f;
                string tagText = isGold ? UiText.Get(UiTextIds.UI_GUILD_0085) : ley.UnderSiege ? UiText.Get(UiTextIds.UI_GUILD_0086) : ley.ActiveBattleCount > 0 ? UiText.Format(UiTextIds.UI_GUILD_0087,ley.ActiveBattleCount) : UiText.Get(UiTextIds.UI_GUILD_0088);
                Label(_body, "LeylineName_" + ley.LeylineId,
                    GuildWarText.LeylineName(ley.LeylineId) + " · " + tagText,
                    lx + 18f, 160f, titleW, 34f, 23f, LightText);
                string ownerText = ley.IsUnclaimed ? UiText.Get(UiTextIds.UI_GUILD_0089) : UiText.Get(UiTextIds.UI_GUILD_0090) + ley.OwnerGuildName + UiText.Format(UiTextIds.UI_GUILD_0091,ley.GarrisonCount) + (ownerIsRival ? UiText.Get(UiTextIds.UI_GUILD_0092) : string.Empty);
                Label(_body, "LeylineOwner_" + ley.LeylineId, ownerText, lx + 18f, 198f, titleW, 30f, 21f, LightText);

                // 旗势进度条（横向三段拉伸）
                Art(_body, "LeylineHpTrack_" + ley.LeylineId, "bar_banner_hp_track", lx + 18f, 272f, 326f, 26f);
                bool ally = _myGuildId != 0 && ley.OwnerGuildId == _myGuildId;
                float fillW = Mathf.Max(36f, 326f * ley.HpRatio);
                if (ley.BannerHp > 0)
                    Art(_body, "LeylineHpFill_" + ley.LeylineId, ally ? "bar_banner_hp_fill_ally" : "bar_banner_hp_fill_enemy",
                        lx + 18f, 272f, fillW, 26f);
                string hpText = ley.ShieldUntilMs > nowMs
                    ? UiText.Format(UiTextIds.UI_BATTLE_0039,GuildWarText.FormatCountdown(ley.ShieldUntilMs, nowMs))
                    : $"{ley.BannerHp}/{ley.BannerMaxHp}";
                Label(_body, "LeylineHpText_" + ley.LeylineId, hpText, lx + 354f, 269f, 164f, 32f, 20f, BodyInk);

                uint lid = ley.LeylineId;
                uint sceneConf = ley.SceneConfigId;
                ulong recSceneId = ley.RecommendedSceneId;
                ulong watchId = ley.FeaturedWatchBattleId;
                bool canOfferFeud = _isOfficerOrLeader && !ally && !ley.IsUnclaimed && ov.ActiveFeud == null;
                if (canOfferFeud)
                {
                    ulong ownerGid = ley.OwnerGuildId;
                    bool feudReady = !busy && ov.NextFeudIssueAtMs <= nowMs;
                    ActionButton(_body, "AttackLeyline_" + lid, UiText.Get(UiTextIds.UI_GUILD_0035),
                        lx + 14f, 308f, 132f, 44f, () => _client.StartLeylineSiege(lid),
                        danger: true, enabled: !busy, fontSize: 19f);
                    ActionButton(_body, "WatchLeyline_" + lid, watchId != 0 ? UiText.Get(UiTextIds.GAME_BATTLE_0179) : UiText.Get(UiTextIds.UI_GUILD_0093),
                        lx + 152f, 308f, 104f, 44f, () => WatchBattleRequested?.Invoke(watchId),
                        enabled: watchId != 0, fontSize: 19f);
                    ActionButton(_body, "TravelLeyline_" + lid, UiText.Get(UiTextIds.UI_GUILD_0094),
                        lx + 262f, 308f, 122f, 44f, () => TravelToSceneRequested?.Invoke(sceneConf, recSceneId),
                        enabled: sceneConf != 0, fontSize: 19f);
                    ActionButton(_body, "IssueFeudLeyline_" + lid,
                        ov.NextFeudIssueAtMs > nowMs ? UiText.Get(UiTextIds.UI_GUILD_0095) : UiText.Get(UiTextIds.UI_GUILD_0096),
                        lx + 390f, 308f, 128f, 44f, () => _client.IssueFeud(ownerGid),
                        primary: feudReady, enabled: feudReady, fontSize: 19f);
                }
                else if (ally)
                {
                    // 自家灵脉打不了,驰援就是去现场。
                    ActionButton(_body, "TravelLeyline_" + lid, UiText.Get(UiTextIds.UI_GUILD_0034),
                        lx + 18f, 308f, 322f, 44f, () => TravelToSceneRequested?.Invoke(sceneConf, recSceneId),
                        primary: true, enabled: sceneConf != 0, fontSize: 20f);
                    ActionButton(_body, "WatchLeyline_" + lid, watchId != 0 ? UiText.Get(UiTextIds.GAME_BATTLE_0179) : UiText.Get(UiTextIds.UI_GUILD_0093),
                        lx + 350f, 308f, 164f, 44f, () => WatchBattleRequested?.Invoke(watchId),
                        enabled: watchId != 0, fontSize: 20f);
                }
                else
                {
                    ActionButton(_body, "AttackLeyline_" + lid, UiText.Get(UiTextIds.UI_GUILD_0035),
                        lx + 18f, 308f, 166f, 44f, () => _client.StartLeylineSiege(lid),
                        danger: true, enabled: !busy, fontSize: 20f);
                    ActionButton(_body, "WatchLeyline_" + lid, watchId != 0 ? UiText.Get(UiTextIds.GAME_BATTLE_0179) : UiText.Get(UiTextIds.UI_GUILD_0093),
                        lx + 194f, 308f, 146f, 44f, () => WatchBattleRequested?.Invoke(watchId),
                        enabled: watchId != 0, fontSize: 20f);
                    ActionButton(_body, "TravelLeyline_" + lid, UiText.Get(UiTextIds.UI_GUILD_0094),
                        lx + 350f, 308f, 164f, 44f, () => TravelToSceneRequested?.Invoke(sceneConf, recSceneId),
                        enabled: sceneConf != 0, fontSize: 20f);
                }
            }

            // ── 底栏：宿敌约战实况条（有活跃/待应战书时展示）+ 连胜悬赏 + 在线活人/守旗阵目标切换 + 0 秒一键快速开战 ──
            Card(_body, "TargetsCard", 0f, 376f, 1272f, 212f);
            var feud = ov.ActiveFeud;
            bool hasFeudStrip = feud != null && (feud.Status == GuildWarFeudStatus.Pending || feud.Status == GuildWarFeudStatus.Active);
            if (hasFeudStrip)
            {
                Card(_body, "ActiveFeudStripBg", 14f, 382f, 1244f, 46f, PaperFill);
                ArtOrFallback(_body, "ActiveFeudBadge", "badge_feud_edict", "badge_rival_guild", 20f, 385f, 40f, 40f, true);
                if (feud.Status == GuildWarFeudStatus.Pending)
                {
                    bool iAmTarget = _myGuildId != 0 && feud.TargetGuildId == _myGuildId;
                    string pendingText = iAmTarget
                        ? UiText.Format(UiTextIds.UI_GUILD_0097,feud.IssuerGuildName,GuildWarText.FormatCountdown(feud.AcceptDeadlineMs, nowMs))
                        : UiText.Format(UiTextIds.UI_GUILD_0098,feud.TargetGuildName,GuildWarText.FormatCountdown(feud.AcceptDeadlineMs, nowMs));
                    Label(_body, "ActiveFeudText", pendingText, 68f, 388f, 880f, 34f, 19f, CrimsonText);
                    ulong fid = feud.FeudId;
                    if (_isOfficerOrLeader && iAmTarget)
                    {
                        ActionButton(_body, "AcceptFeudBtn", UiText.Get(UiTextIds.UI_GUILD_0099), 960f, 385f, 138f, 40f,
                            () => _client.RespondFeud(fid, true), danger: true, enabled: !busy, fontSize: 19f);
                        ActionButton(_body, "DeclineFeudBtn", UiText.Get(UiTextIds.UI_GUILD_0100), 1106f, 385f, 138f, 40f,
                            () => _client.RespondFeud(fid, false), enabled: !busy, fontSize: 19f);
                    }
                    else if (_isOfficerOrLeader && _myGuildId != 0 && feud.IssuerGuildId == _myGuildId)
                    {
                        ActionButton(_body, "CancelFeudBtn", UiText.Get(UiTextIds.UI_GUILD_0101), 1090f, 385f, 154f, 40f,
                            () => _client.RespondFeud(fid, false), enabled: !busy, fontSize: 19f);
                    }
                }
                else
                {
                    string activeText = UiText.Format(UiTextIds.UI_GUILD_0102,feud.IssuerGuildName,feud.IssuerWins,feud.TargetWins,feud.TargetGuildName)
                        + UiText.Format(UiTextIds.UI_GUILD_0103,feud.IssuerMerit,feud.TargetMerit,GuildWarText.FormatCountdown(feud.EndsAtMs, nowMs));
                    Label(_body, "ActiveFeudText", activeText, 68f, 388f, 996f, 34f, 19f, CrimsonText);
                    ActionButton(_body, "FeudFightNowBtn", UiText.Get(UiTextIds.UI_GUILD_0104), 1078f, 385f, 166f, 40f,
                        () => _client.StartFeudBattle(), danger: true, enabled: !busy, fontSize: 19f);
                }
            }

            float tabsY = hasFeudStrip ? 434f : 388f;
            float rowsStartY = hasFeudStrip ? 482f : 440f;
            int maxTargetRows = hasFeudStrip ? 2 : 3;

            ActionButton(_body, "TargetsTabLive", UiText.Format(UiTextIds.UI_GUILD_0105,ov.LiveTargets.Count),
                16f, tabsY, 256f, 42f, () => { _showGarrisonTargets = false; Render(); },
                primary: !_showGarrisonTargets, fontSize: 20f);
            ActionButton(_body, "TargetsTabGarrison", UiText.Format(UiTextIds.UI_GUILD_0106,ov.GarrisonSlots.Count),
                284f, tabsY, 240f, 42f, () => { _showGarrisonTargets = true; Render(); },
                primary: _showGarrisonTargets, fontSize: 20f);

            if (ov.StreakBounties.Count > 0)
            {
                var top = ov.StreakBounties[0];
                Art(_body, "TopStreakBadge", StreakBadgeKey(top.Streak), 540f, tabsY - 2f, 46f, 46f, true);
                Label(_body, "TopStreakText",
                    UiText.Format(UiTextIds.UI_GUILD_0107,top.GuildName,top.PlayerName,top.Streak,top.BonusContribution,top.BonusSilver),
                    594f, tabsY + 4f, 660f, 34f, 19f, CrimsonText);
            }

            if (!_showGarrisonTargets)
            {
                if (ov.LiveTargets.Count == 0)
                {
                    Label(_body, "NoLiveTargets", UiText.Get(UiTextIds.UI_GUILD_0108),
                        24f, rowsStartY + 18f, 1220f, 52f, 22f, LabelBrown);
                }
                else
                {
                    for (int i = 0; i < Math.Min(maxTargetRows, ov.LiveTargets.Count); i++)
                    {
                        var t = ov.LiveTargets[i];
                        float ry = rowsStartY + i * 48f;
                        bool rival = t.IsRivalGuild || IsRivalGuild(ov.BannerHonor, t.GuildId);
                        if (rival)
                            Art(_body, "LiveTargetRivalBadge_" + i, "badge_rival_guild", 24f, ry + 4f, 34f, 34f, true);
                        string rowText = UiText.Format(UiTextIds.UI_GUILD_0109,t.GuildName,t.PlayerName,t.PartySize == 0 ? (object)"?" : t.PartySize) // 0 = 服务端没读到
                            + (t.Streak >= 3 ? UiText.Format(UiTextIds.UI_GUILD_0110,t.Streak) : string.Empty)
                            + (rival ? UiText.Get(UiTextIds.UI_GUILD_0111) : string.Empty);
                        Label(_body, "LiveTargetRow_" + i, rowText, rival ? 64f : 24f, ry + 4f, rival ? 940f : 980f, 38f, 21f, BodyInk);
                        if (t.InBattle && t.BattleId != 0)
                        {
                            ulong bid = t.BattleId;
                            ActionButton(_body, "WatchLive_" + i, UiText.Get(UiTextIds.GAME_BATTLE_0179), 1044f, ry, 206f, 42f,
                                () => WatchBattleRequested?.Invoke(bid), fontSize: 20f);
                        }
                        else
                        {
                            ulong tid = t.PlayerId;
                            uint lid = t.LeylineId;
                            ActionButton(_body, "FightLive_" + i, UiText.Get(UiTextIds.UI_GUILD_0028), 1044f, ry, 206f, 42f,
                                () => _client.StartLivePvpBattle(tid, lid), danger: true, enabled: !busy, fontSize: 20f);
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < Math.Min(maxTargetRows, ov.GarrisonSlots.Count); i++)
                {
                    var g = ov.GarrisonSlots[i];
                    float ry = rowsStartY + i * 48f;
                    Label(_body, "GarrisonPreview_" + i,
                        UiText.Format(UiTextIds.UI_GUILD_0112,g.SlotIndex,g.PlayerName,g.Level,g.PetName),
                        24f, ry + 4f, 1220f, 38f, 21f, BodyInk);
                }
                if (ov.GarrisonSlots.Count == 0)
                    Label(_body, "NoGarrisonPreview", UiText.Get(UiTextIds.UI_GUILD_0113), 24f, rowsStartY + 18f, 1220f, 48f, 22f, LabelBrown);
            }

            // 右下：0 秒一键快速开战（无匹配池）+ 上场约战荣光摘要 + 帮会商店直达
            Card(_body, "QuickActionCard", 1288f, 376f, 348f, 212f);
            bool hasFeudResult = ov.LastFinishedFeud != null;
            string quickHint = hasFeudResult ? GuildWarText.FormatFeudResult(ov.LastFinishedFeud) : UiText.Get(UiTextIds.UI_GUILD_0114);
            Label(_body, "QuickActionHint", quickHint,
                1308f, 390f, 308f, 64f, 18f, hasFeudResult ? TitleJade : LabelBrown, wrap: true);
            ActionButton(_body, "QuickBattleBtn", UiText.Get(UiTextIds.UI_GUILD_0115), 1308f, 464f, 308f, 62f,
                () => _client.StartQuickBattle(ov.GoldLeylineId), danger: true, enabled: !busy, fontSize: 26f);
            ActionButton(_body, "WarToShopBtn", UiText.Get(UiTextIds.UI_GUILD_0116), 1308f, 534f, 308f, 42f,
                () => { Hide(); OpenGuildShopRequested?.Invoke(); }, fontSize: 20f);
        }

        private void RenderGarrison()
        {
            var ov = _client.Overview;
            bool busy = _client.ActionInFlight || _client.OverviewLoading;
            Card(_body, "GarrisonHeaderCard", 0f, 0f, 1636f, 92f);
            Label(_body, "GarrisonHeaderTitle", UiText.Get(UiTextIds.UI_GUILD_0117),
                24f, 24f, 1080f, 42f, 24f, TitleJade);
            ActionButton(_body, "RegisterMyGarrisonBtn", UiText.Get(UiTextIds.UI_GUILD_0118), 1140f, 18f, 300f, 56f,
                () => _client.RegisterMyGarrison(), primary: true, enabled: !busy, fontSize: 22f);
            ActionButton(_body, "RemoveMyGarrisonBtn", UiText.Get(UiTextIds.UI_GUILD_0119), 1456f, 18f, 156f, 56f,
                () => _client.RemoveGarrison(0UL), enabled: !busy, fontSize: 21f);

            var slots = ov?.GarrisonSlots;
            for (int i = 0; i < 5; i++)
            {
                float ry = 108f + i * 94f;
                Card(_body, "GarrisonSlotCard_" + i, 0f, ry, 1636f, 82f);
                GuildWarGarrisonSlotSnapshot slot = slots != null && i < slots.Count ? slots[i] : null;
                if (slot == null)
                {
                    Label(_body, "GarrisonEmpty_" + i, UiText.Format(UiTextIds.UI_GUILD_0120,i + 1),
                        28f, ry + 22f, 1200f, 38f, 22f, LabelBrown);
                    continue;
                }
                Label(_body, "GarrisonSlotText_" + i,
                    UiText.Format(UiTextIds.UI_GUILD_0121,slot.SlotIndex,slot.PlayerName,slot.Level,slot.PetName),
                    28f, ry + 22f, 1080f, 38f, 23f, BodyInk);
                if (_isOfficerOrLeader)
                {
                    ulong pid = slot.PlayerId;
                    ActionButton(_body, "PromoteGarrison_" + i, UiText.Get(UiTextIds.UI_GUILD_0122), 1220f, ry + 18f, 176f, 46f,
                        () => _client.PromoteGarrison(pid), primary: true, enabled: !busy, fontSize: 21f);
                    ActionButton(_body, "KickGarrison_" + i, UiText.Get(UiTextIds.UI_GUILD_0123), 1412f, ry + 18f, 196f, 46f,
                        () => _client.RemoveGarrison(pid), danger: true, enabled: !busy, fontSize: 21f);
                }
            }
        }

        private void RenderBounty()
        {
            var ov = _client.Overview;
            bool busy = _client.ActionInFlight || _client.OverviewLoading;
            ulong nowMs = _client.EstimatedServerNowMs;

            string[] subTabs = { UiText.Get(UiTextIds.UI_GUILD_0124), UiText.Get(UiTextIds.UI_GUILD_0125), UiText.Get(UiTextIds.UI_GUILD_0126) };
            for (int i = 0; i < subTabs.Length; i++)
            {
                int idx = i;
                ActionButton(_body, "BountySubTab_" + i, subTabs[i], i * 268f, 0f, 252f, 48f,
                    () => { _bountyTab = idx; Render(); }, primary: _bountyTab == i, fontSize: 22f);
            }
            var stance = ov?.MyStance;
            Label(_body, "BountyDailyInfo",
                UiText.Format(UiTextIds.UI_GUILD_0127,stance?.MyBountyPayoutsToday ?? 0,stance?.MyBountyPayoutLimit ?? 5,ov?.PublicBountyUsedToday ?? 0,ov?.PublicBountyDailyLimit ?? 2),
                830f, 8f, 800f, 36f, 21f, LabelBrown, align: TextAlignmentOptions.MidlineRight);

            if (_bountyTab == 2)
            {
                var enemies = ov?.Enemies;
                if (enemies == null || enemies.Count == 0)
                {
                    Label(_body, "NoEnemiesLabel", UiText.Get(UiTextIds.UI_GUILD_0128), 24f, 160f, 1580f, 48f, 24f, LabelBrown, align: TextAlignmentOptions.Center);
                    return;
                }
                for (int i = 0; i < Math.Min(5, enemies.Count); i++)
                {
                    var e = enemies[i];
                    float ry = 64f + i * 102f;
                    Card(_body, "EnemyRow_" + i, 0f, ry, 1636f, 90f);
                    bool canFeudEnemy = _isOfficerOrLeader && ov != null && ov.ActiveFeud == null && e.GuildId != 0 && e.GuildId != _myGuildId;
                    Label(_body, "EnemyInfo_" + i,
                        UiText.Format(UiTextIds.UI_GUILD_0129,e.GuildName,e.PlayerName,e.VictimName,GuildWarText.BattleKindLabel(e.BattleKind)),
                        24f, ry + 24f, canFeudEnemy ? 1120f : 1280f, 42f, 23f, BodyInk);
                    if (canFeudEnemy)
                    {
                        ulong enemyGid = e.GuildId;
                        bool feudReady = !busy && ov.NextFeudIssueAtMs <= nowMs;
                        ActionButton(_body, "IssueFeudEnemy_" + i,
                            ov.NextFeudIssueAtMs > nowMs ? UiText.Get(UiTextIds.UI_GUILD_0130) : UiText.Get(UiTextIds.UI_GUILD_0131),
                            1164f, ry + 20f, 174f, 50f,
                            () => _client.IssueFeud(enemyGid),
                            primary: feudReady, enabled: feudReady, fontSize: 21f);
                    }
                    ulong targetPid = e.PlayerId;
                    string targetName = e.PlayerName;
                    ActionButton(_body, "PostBountyForEnemy_" + i, e.CanPostBounty ? UiText.Get(UiTextIds.UI_GUILD_0132) : UiText.Get(UiTextIds.UI_GUILD_0133),
                        1350f, ry + 20f, 256f, 50f,
                        () => OpenPostBountyModal(targetPid, targetName),
                        danger: e.CanPostBounty, enabled: !busy && e.CanPostBounty, fontSize: 22f);
                }
                return;
            }

            var filtered = new List<GuildWarBountySnapshot>();
            if (ov != null)
            {
                for (int i = 0; i < ov.Bounties.Count; i++)
                {
                    var b = ov.Bounties[i];
                    if (_bountyTab == 0 && _myGuildId != 0 && b.IssuerGuildId != _myGuildId) continue;
                    if (_bountyTab == 1 && !b.PublicBoard) continue;
                    filtered.Add(b);
                }
            }
            if (filtered.Count == 0)
            {
                Label(_body, "NoBountiesLabel", UiText.Get(UiTextIds.UI_GUILD_0134), 24f, 160f, 1580f, 48f, 24f, LabelBrown, align: TextAlignmentOptions.Center);
                return;
            }
            for (int i = 0; i < Math.Min(4, filtered.Count); i++)
            {
                var b = filtered[i];
                float ry = 64f + i * 128f;
                Card(_body, "BountyRow_" + i, 0f, ry, 1636f, 114f);
                Art(_body, "BountyBadge_" + i, "badge_bounty_target", 18f, ry + 17f, 80f, 80f, true);
                string locText = !b.TargetOnline ? UiText.Get(UiTextIds.UI_GUILD_0135)
                    : b.TargetInSafeZone ? UiText.Get(UiTextIds.UI_GUILD_0136)
                    : b.LastSceneConfigId != 0 ? UiText.Format(UiTextIds.UI_GUILD_0137,GuildWarText.SceneName(b.LastSceneConfigId),b.LastChannelNo) : UiText.Get(UiTextIds.UI_GUILD_0138);
                Label(_body, "BountyTitle_" + i,
                    UiText.Format(UiTextIds.UI_GUILD_0139,b.TargetGuildName,b.TargetName,GuildWarText.BountyStatusLabel(b.Status),b.RewardSilver,b.IssuerGuildName),
                    114f, ry + 14f, 1060f, 38f, 23f, TitleJade);
                Label(_body, "BountySub_" + i,
                    UiText.Format(UiTextIds.UI_GUILD_0140,locText,b.CounterKills,b.CounterKillsToTear,GuildWarText.FormatCountdown(b.ExpiresAtMs, nowMs)),
                    114f, ry + 58f, 1080f, 38f, 20f, LabelBrown);

                ulong bid = b.BountyId;
                ulong tid = b.TargetPlayerId;
                uint trackSceneConf = b.LastSceneConfigId;
                ulong trackSceneId = b.LastSceneId;
                bool canTravel = b.TargetOnline && !b.TargetInSafeZone && trackSceneConf != 0;
                bool trackCooldown = b.NextTrackAtMs > nowMs;
                ActionButton(_body, "TrackBounty_" + i,
                    trackCooldown ? UiText.Get(UiTextIds.UI_GUILD_0141) + GuildWarText.FormatCountdown(b.NextTrackAtMs, nowMs) : UiText.Get(UiTextIds.UI_GUILD_0142),
                    1084f, ry + 32f, 168f, 50f, () => _client.TrackBounty(bid),
                    primary: !trackCooldown, enabled: !busy && !trackCooldown, fontSize: 19f);
                ActionButton(_body, "TravelBounty_" + i, UiText.Get(UiTextIds.UI_GUILD_0143),
                    1262f, ry + 32f, 164f, 50f, () => TravelToSceneRequested?.Invoke(trackSceneConf, trackSceneId),
                    primary: canTravel, enabled: canTravel, fontSize: 19f);
                ActionButton(_body, "AttackBounty_" + i, UiText.Get(UiTextIds.UI_GUILD_0144),
                    1436f, ry + 32f, 176f, 50f, () => _client.StartBountyBattle(bid, tid),
                    danger: true, enabled: !busy && b.CanDirectAttack, fontSize: 20f);
            }
        }

        private void RenderLogs()
        {
            var logs = _client.Overview?.RecentLogs;
            if (logs == null || logs.Count == 0)
            {
                Label(_body, "NoLogsLabel", UiText.Get(UiTextIds.UI_GUILD_0145), 24f, 200f, 1580f, 48f, 24f, LabelBrown, align: TextAlignmentOptions.Center);
                return;
            }
            for (int i = 0; i < Math.Min(6, logs.Count); i++)
            {
                var log = logs[i];
                float ry = i * 96f;
                Card(_body, "WarLogRow_" + i, 0f, ry, 1636f, 84f);
                string deltaText = log.BannerHpDelta != 0 ? UiText.Format(UiTextIds.UI_GUILD_0146,(log.BannerHpDelta > 0 ? "+" : ""),log.BannerHpDelta) : UiText.Get(UiTextIds.UI_GUILD_0147);
                Label(_body, "WarLogText_" + i,
                    UiText.Format(UiTextIds.UI_GUILD_0148,GuildWarText.BattleKindLabel(log.WarBattleKind),log.AttackerGuildName,log.AttackerSummary,log.DefenderGuildName,log.DefenderSummary,log.Rounds,deltaText),
                    24f, ry + 22f, 1340f, 40f, 21f, BodyInk);
                if (log.SelfParticipated && log.BattleId != 0)
                {
                    ulong bid = log.BattleId;
                    ActionButton(_body, "ReplayLog_" + i, UiText.Get(UiTextIds.UI_BATTLE_0225), 1396f, ry + 18f, 216f, 48f,
                        () => ReplayBattleRequested?.Invoke(bid), primary: true, fontSize: 21f);
                }
            }
        }

        private void RenderSettlement()
        {
            var s = _client.ActiveSettlement;
            if (s == null)
            {
                Label(_body, "NoSettlementLabel", UiText.Get(UiTextIds.UI_GUILD_0149),
                    24f, 220f, 1580f, 56f, 24f, LabelBrown, align: TextAlignmentOptions.Center);
                return;
            }

            Card(_body, "SettlementMainCard", 120f, 18f, 1396f, 548f);
            string outcomeText = s.ViewerWon ? UiText.Get(UiTextIds.GAME_BATTLE_0144) : s.ViewerLost ? UiText.Get(UiTextIds.UI_GUILD_0150) : s.Outcome == 3 ? UiText.Get(UiTextIds.GAME_BATTLE_0143) : UiText.Get(UiTextIds.UI_GUILD_0151);
            Label(_body, "SettlementTitle",
                UiText.Format(UiTextIds.UI_BATTLE_0103,outcomeText,GuildWarText.BattleKindLabel(s.WarBattleKind),s.Rounds) + (s.Settled ? "" : UiText.Get(UiTextIds.UI_GUILD_0152)),
                160f, 40f, 1316f, 52f, 34f, s.ViewerWon ? TitleJade : CrimsonText, align: TextAlignmentOptions.Center);

            if (s.BountyOutcomeTag != 0)
            {
                string jackpot = s.BountyOutcomeTag switch
                {
                    1 => UiText.Format(UiTextIds.UI_GUILD_0153,s.BountyJackpotContribution,s.BountyJackpotSilver),
                    2 => UiText.Format(UiTextIds.UI_GUILD_0154,s.BountyJackpotSilver),
                    3 => UiText.Format(UiTextIds.UI_GUILD_0155,s.BountyJackpotSilver),
                    4 => UiText.Format(UiTextIds.UI_GUILD_0156,s.BountyJackpotSilver),
                    5 => UiText.Format(UiTextIds.UI_GUILD_0157,s.BountyJackpotContribution,s.BountyJackpotSilver),
                    _ => string.Empty,
                };
                if (!string.IsNullOrEmpty(jackpot))
                {
                    Art(_body, "SettlementJackpotBg", "tag_exclusive_bg", 200f, 102f, 1236f, 52f);
                    Label(_body, "SettlementJackpotText", jackpot, 220f, 106f, 1196f, 44f, 24f, LightText, align: TextAlignmentOptions.Center);
                }
            }

            // 材料由 scene 结算:没收到本局 BattleEndS2C(断线重登后查看等)就不显示这一行,不显示一个猜出来的 +0。
            string matLine = !s.HasMaterialFacts
                ? string.Empty
                : s.MaterialPvpLossIneligible
                    ? UiText.Get(UiTextIds.UI_GUILD_0158)
                    : UiText.Format(UiTextIds.UI_GUILD_0159,s.MaterialUnitsAdded,s.MaterialTradableAdded);
            string gainLine = UiText.Format(UiTextIds.UI_GUILD_0160,s.ContributionGain,s.SilverGain,s.GuildFundsGain,s.MeritGain,s.StreakAfter);
            string leyLine = s.LeylineId == 0
                ? UiText.Get(UiTextIds.UI_GUILD_0161)
                : s.BannerShielded
                    ? UiText.Format(UiTextIds.UI_GUILD_0162,GuildWarText.LeylineName(s.LeylineId))
                    : UiText.Format(UiTextIds.UI_GUILD_0163,GuildWarText.LeylineName(s.LeylineId),s.BannerHpBefore,s.BannerHpAfter);
            string diminishLine = s.DiminishPercent < 100
                ? UiText.Format(UiTextIds.UI_GUILD_0164,s.DiminishPercent)
                : (s.GoldLeylineBonus ? UiText.Get(UiTextIds.UI_GUILD_0165) : "")
                  + (s.FeudBonus ? UiText.Get(UiTextIds.UI_GUILD_0166) : (s.RivalryBonus ? UiText.Get(UiTextIds.UI_GUILD_0167) : ""));

            Label(_body, "SettlementMatLine", matLine, 180f, 178f, 1276f, 44f, 23f, BodyInk);
            Label(_body, "SettlementGainLine", gainLine, 180f, 236f, 1276f, 44f, 23f, BodyInk);
            Label(_body, "SettlementLeyLine", leyLine, 180f, 294f, 1276f, 44f, 23f, TitleJade);
            if (!string.IsNullOrEmpty(diminishLine))
                Label(_body, "SettlementDiminishLine", diminishLine, 180f, 352f, 1276f, 44f, 21f, CrimsonText);
            if (s.SilverOverWeeklyCap > 0)
                Label(_body, "SettlementSilverCapLine", UiText.Format(UiTextIds.UI_GUILD_0427, s.SilverOverWeeklyCap), 180f, 410f, 1276f, 44f, 21f, CrimsonText);

            ActionButton(_body, "SettlementContinueWar", UiText.Get(UiTextIds.UI_GUILD_0168), 180f, 466f, 340f, 64f,
                () => _client.StartQuickBattle(s.LeylineId), danger: true, enabled: !_client.ActionInFlight, fontSize: 25f);
            if (s.CanPostBounty && s.BountyCandidatePlayerId != 0)
            {
                ulong candId = s.BountyCandidatePlayerId;
                string candName = s.BountyCandidateName;
                ActionButton(_body, "SettlementPostBounty", UiText.Get(UiTextIds.UI_GUILD_0169), 550f, 466f, 280f, 64f,
                    () => OpenPostBountyModal(candId, candName), primary: true, fontSize: 24f);
            }
            ActionButton(_body, "SettlementOpenShop", UiText.Get(UiTextIds.UI_GUILD_0170), 860f, 466f, 260f, 64f,
                () => { Hide(); OpenGuildShopRequested?.Invoke(); }, fontSize: 23f);
            ActionButton(_body, "SettlementBackMain", UiText.Get(UiTextIds.UI_GUILD_0171), 1150f, 466f, 280f, 64f,
                () => ShowPage(GuildWarPage.Main), fontSize: 23f);
        }

        private void RenderFieldHud()
        {
            var ov = _client.Overview;
            var stance = ov?.MyStance;
            bool peace = stance?.PeaceMode ?? false;

            Card(_body, "FieldHudSummaryCard", 0f, 0f, 1636f, 146f);
            Art(_body, "FieldHudFlag", "banner_guild_flag", 24f, 12f, 84f, 122f, true);
            Art(_body, "FieldHudStance", peace ? "badge_stance_peace" : "badge_stance_war", 128f, 24f, 96f, 96f, true);
            Art(_body, "FieldHudFrenzy", "badge_frenzy_round12", 240f, 24f, 96f, 96f, true);
            Art(_body, "FieldHudTagBg", "tag_exclusive_bg", 356f, 22f, 180f, 46f);
            Label(_body, "FieldHudTagText", UiText.Get(UiTextIds.UI_GUILD_0172), 364f, 24f, 164f, 42f, 21f, LightText, align: TextAlignmentOptions.Center);
            Label(_body, "FieldHudRules",
                UiText.Get(UiTextIds.UI_GUILD_0173),
                356f, 76f, 1240f, 54f, 21f, BodyInk, wrap: true);

            var targets = _client.FieldTargets;
            if (targets == null || targets.Count == 0)
            {
                Label(_body, "NoFieldTargets", UiText.Get(UiTextIds.UI_GUILD_0174),
                    24f, 240f, 1580f, 52f, 23f, LabelBrown, align: TextAlignmentOptions.Center);
                return;
            }
            for (int i = 0; i < Math.Min(4, targets.Count); i++)
            {
                var t = targets[i];
                float ry = 166f + i * 102f;
                Card(_body, "FieldTargetRow_" + i, 0f, ry, 1636f, 88f);
                if (t.ActiveBountyId != 0) Art(_body, "FieldBountyMark_" + i, "badge_bounty_target", 16f, ry + 12f, 64f, 64f, true);
                else if (t.InBattle) Art(_body, "FieldFightMark_" + i, "badge_spectate_swords", 16f, ry + 12f, 64f, 64f, true);
                else if (t.Streak >= 3) Art(_body, "FieldStreakMark_" + i, StreakBadgeKey(t.Streak), 16f, ry + 12f, 64f, 64f, true);

                if (t.IsRivalGuild)
                    Art(_body, "FieldRivalBadge_" + i, "badge_rival_guild", 1288f, ry + 18f, 52f, 52f, true);

                Label(_body, "FieldTargetText_" + i,
                    (t.GuildId == 0 ? string.Empty : $"[{t.GuildName}] ") + t.PlayerName
                    + (t.PeaceMode ? UiText.Get(UiTextIds.UI_GUILD_0175) : UiText.Get(UiTextIds.UI_GUILD_0176))
                    + (t.IsRivalGuild ? UiText.Get(UiTextIds.UI_GUILD_0177) : string.Empty)
                    + (t.ActiveBountyId != 0 ? UiText.Format(UiTextIds.UI_GUILD_0178,t.ActiveBountyRewardSilver) : ""),
                    96f, ry + 22f, t.IsRivalGuild ? 1176f : 1236f, 42f, 23f, BodyInk);

                if (t.InBattle && t.BattleId != 0)
                {
                    ulong bid = t.BattleId;
                    ActionButton(_body, "FieldWatchBtn_" + i, UiText.Get(UiTextIds.UI_GUILD_0026), 1360f, ry + 18f, 240f, 52f,
                        () => WatchBattleRequested?.Invoke(bid), primary: true, fontSize: 22f);
                }
                else
                {
                    ulong pid = t.PlayerId;
                    ulong bountyId = t.ActiveBountyId;
                    ActionButton(_body, "FieldAttackBtn_" + i, bountyId != 0 ? UiText.Get(UiTextIds.UI_GUILD_0027) : UiText.Get(UiTextIds.UI_GUILD_0179),
                        1360f, ry + 18f, 240f, 52f, () => _client.AttackFieldPlayer(pid, bountyId),
                        danger: true, enabled: t.CanAttackNow && !_client.ActionInFlight, fontSize: 22f);
                }
            }
        }

        private void OpenPostBountyModal(ulong targetPlayerId, string targetName)
        {
            CloseModal();
            var frame = OpenModal(UiText.Get(UiTextIds.UI_GUILD_0180) + targetName,
                GuildWarText.BountyRulesText());

            GuildWarBountyTier[] tiers =
            {
                GuildWarBountyTier.NormalSilver,
                GuildWarBountyTier.HeavySilver,
                GuildWarBountyTier.GuildPublic,
            };
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                bool allowed = tier != GuildWarBountyTier.GuildPublic || _isOfficerOrLeader;
                ActionButton(frame, "BountyTier_" + tier, GuildWarText.BountyTierLabel(tier),
                    80f, 184f + i * 64f, 920f, 52f,
                    () => { _selectedBountyTier = tier; OpenPostBountyModal(targetPlayerId, targetName); },
                    primary: _selectedBountyTier == tier, enabled: allowed, fontSize: 22f);
            }

            ActionButton(frame, "ToggleBountyPublic", _selectedBountyPublic ? UiText.Get(UiTextIds.UI_GUILD_0182) : UiText.Get(UiTextIds.UI_GUILD_0183),
                80f, 386f, 480f, 50f,
                () => { _selectedBountyPublic = !_selectedBountyPublic; OpenPostBountyModal(targetPlayerId, targetName); },
                primary: _selectedBountyPublic, fontSize: 21f);

            ActionButton(frame, "ConfirmPostBounty", UiText.Get(UiTextIds.UI_GUILD_0184), 620f, 460f, 360f, 64f,
                () => { CloseModal(); _client?.PostBounty(targetPlayerId, _selectedBountyTier, _selectedBountyPublic); },
                danger: true, fontSize: 25f);
            ActionButton(frame, "CancelPostBounty", UiText.Get(UiTextIds.COMMON_CANCEL), 80f, 460f, 240f, 64f, CloseModal, fontSize: 24f);
        }

        private RectTransform OpenModal(string title, string subtitle)
        {
            CloseModal();
            _modal = QdaoUguiFactory.CreateStretch("GuildWarModal", _root, Vector4.zero);
            var dim = _modal.gameObject.AddComponent<Image>();
            dim.color = DeepBackdrop;
            dim.raycastTarget = true;
            var frame = QdaoUguiFactory.CreateCenteredRect("GuildWarModalFrame", _modal, 1080f, 560f);
            Card(frame, "GuildWarModalBg", 0f, 0f, 1080f, 560f, PaperFill);
            Label(frame, "GuildWarModalTitle", title, 64f, 30f, 952f, 50f, 34f, TitleJade);
            Label(frame, "GuildWarModalSub", subtitle, 64f, 92f, 952f, 76f, 21f, LabelBrown, wrap: true);
            return frame;
        }

        private void CloseModal()
        {
            if (_modal == null) return;
            _modal.gameObject.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(_modal.gameObject);
            else UnityEngine.Object.DestroyImmediate(_modal.gameObject);
            _modal = null;
        }

        /// <summary>灵脉所在图里推荐去的那条线;总览还没拉到就给 0,由服务端分配。</summary>
        private ulong RecommendedSceneId(uint leylineId)
        {
            var leylines = _client?.Overview?.Leylines;
            if (leylines == null) return 0UL;
            foreach (var leyline in leylines)
                if (leyline.LeylineId == leylineId) return leyline.RecommendedSceneId;
            return 0UL;
        }

        private static bool IsRivalGuild(GuildWarBannerHonorSnapshot honor, ulong guildId)
        {
            if (honor == null || guildId == 0 || honor.RivalGuildIds == null) return false;
            for (int i = 0; i < honor.RivalGuildIds.Count; i++)
                if (honor.RivalGuildIds[i] == guildId) return true;
            return false;
        }
    }
}
