using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.CoreLoop;
using MmorpgClient.UI.Ugui.Tweening;
using MmorpgClient.World;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 全屏回合战斗屏(问道式,纯 UGUI,turn-battle-presentation.md §3/§4):
    ///   - 舞台:BattleStage 槽位(上敌下我、两排交错、近大远小)+ BattleUnitView 图片单位;
    ///   - 演出:TurnResult 到达 → TurnPlan.Build → BattlePresenter/BattleSequencer 逐拍播放
    ///     (冲刺/施法/受击/飘字/特效/暴击顿帧震屏/死亡),播完全量应用 state(Ack 由 BattleUiRoot 调);
    ///   - HUD:左上回合数(翻数)+ 战斗记录;顶部行动预告条;右上自己与队友卡片;
    ///     右下命令环(攻击/法术/防御/道具/捕捉/逃跑/自动;自动战斗中换成 角色/宠物/取消自动);
    ///   - 目标选择:点单位(BattleUnitView 点击区)高亮,确认后 SubmitAction;
    ///   - 回合倒计时:环形 + 数字(action_deadline_ms);已提交显示「等待其他玩家…」;
    ///   - 观战只读模式(OpenSpectate):隐藏命令环,顶部显示观众数;回合播放复用 CoPlayTurn
    ///     (观战流无 AckTurnPlayed 契约,Ack 与否由 BattleUiRoot 按模式区分);
    ///   - 观战抢占/断线:AbortPlayback → BattlePresenter.Abort 复位所有 tween/飘字/特效;
    ///   - 战斗直连(turn-based §22 D74,直连是战斗唯一通路):出手按钮按 BattleClient.IsBattleChannelReady 置灰,
    ///     顶部横幅显示「正在连接战斗服务器…」/「无法连接战斗服务器」+「重新连接」;状态每帧轮询
    ///     BattleClient(唯一事实源),不在本类另存一份连接状态。
    /// 对 BattleUiRoot 的公开接口与旧版保持一致。
    /// </summary>
    public sealed class BattleScreen
    {
        private enum PendingKind { None, Attack, Skill, Item, Capture, RecallPet }

        // ── HUD 固定控件矩形(设计坐标,y 向下;BattleUiLayout 用它们断言任何分辨率下都在屏内) ──
        public const float RoundCounterX = 40f;
        public const float RoundCounterY = 20f;
        public static readonly Rect LogButtonRect = new Rect(356f, 28f, 170f, 54f);
        public static readonly Rect SpectateChatButtonRect = new Rect(40f, 504f, 220f, 56f);
        public static readonly Rect TimerRect = new Rect((QdaoUguiTheme.DesignWidth - 90f) * 0.5f, 24f, 90f, 90f);
        public static readonly Rect StopWatchRect = new Rect(2300f, 980f, 220f, 64f);
        // 战报回放控制条(只在 _replay 模式可见,贴在 HudBottomBand 之下,与目标确认条同带且互斥)
        public static readonly Rect ReplayPrevRect = new Rect(660f, BattleStage.HudBottomBand, 136f, 56f);
        public static readonly Rect ReplayPauseRect = new Rect(808f, BattleStage.HudBottomBand, 120f, 56f);
        public static readonly Rect ReplayNextRect = new Rect(940f, BattleStage.HudBottomBand, 136f, 56f);
        public static readonly Rect ReplaySpeedRect = new Rect(1088f, BattleStage.HudBottomBand, 120f, 56f);
        public static readonly Rect ReplaySkipRect = new Rect(1220f, BattleStage.HudBottomBand, 136f, 56f);
        public static readonly Rect ReplayJumpInputRect = new Rect(1380f, BattleStage.HudBottomBand, 110f, 56f);
        public static readonly Rect ReplayJumpRect = new Rect(1500f, BattleStage.HudBottomBand, 110f, 56f);
        public static readonly Rect ReplayStatsRect = new Rect(1628f, BattleStage.HudBottomBand, 160f, 56f);
        /// <summary>
        /// 目标提示/确认/取消条:贴在 BattleStage.HudBottomBand(992,按视频我方玩家排 slot0 脚底 948.6 + 名字 40 定)之下,
        /// 不压我方后排;高 56 → 底边 1048,再往下 1048..1080 是底部提示文字(HintRect)。
        /// </summary>
        public static readonly Rect TargetHintRect = new Rect(724f, BattleStage.HudBottomBand + 4f, 560f, 48f);
        public static readonly Rect ConfirmRect = new Rect(1310f, BattleStage.HudBottomBand, 240f, 56f);
        public static readonly Rect CancelRect = new Rect(1570f, BattleStage.HudBottomBand, 240f, 56f);
        /// <summary>底部提示文字(确认/取消条底边 1048 之下,贴屏底)。</summary>
        public static readonly Rect HintRect = new Rect(680f, 1048f, 1200f, 32f);
        /// <summary>左列「未行动」文字(相位文字之下)。</summary>
        public static readonly Rect PendingTextRect = new Rect(40f, 136f, 700f, 30f);
        /// <summary>
        /// 战斗直连提示横幅:放在全局 toast 带(<see cref="BattleUiRoot.ToastRect"/>,y 150..206)之下,
        /// 左端让开左列(战斗记录面板 / 未行动,x ≤ 760)——toast 层在战斗层之上,两者同位会叠字,
        /// 恰在最需要看清连接状态时两段都看不清。失败文案约 40 个汉字,22 号字放得下。
        /// 会压住敌方后排头顶一小段,只在连不上 / 久连不上时出现,提示优先于舞台。
        /// </summary>
        public static readonly Rect ChannelBannerRect = new Rect(780f, 214f, 1120f, 56f);
        /// <summary>
        /// 「重新连接」:横幅右侧,同样在 toast 带之下;在计时环(y ≤ 114)之下,在右上角色卡(x ≥ 2190)之左。
        /// </summary>
        public static readonly Rect ReconnectRect = new Rect(1916f, 210f, 200f, 64f);

        /// <summary>
        /// 直连判定连不上时横幅的文案(客户端本地字符串,服务端没有对应消息)。客户端分不清是本机网络的问题还是战斗服故障,
        /// 两种结局都要说到(同 <see cref="BattleClient.BattleChannelFailedText"/>):前者由服务端代为出手,后者本局会被作废。
        /// 横幅宽 1088、字号 22、超出按省略号截断:文案不得比 46 个全角字更长(现 36 字)。
        /// </summary>
        public static string ChannelFailedBannerText => UiText.Get(UiTextIds.UI_BATTLE_0168);
        /// <summary>直连已判定连不上、轮到本人出手时底部提示的文案。</summary>
        public static string ChannelFailedHintText => UiText.Get(UiTextIds.UI_BATTLE_0169);
        /// <summary>直连握手中 / 断线恢复中超过宽限期时横幅的文案。</summary>
        public static string ChannelConnectingBannerText => UiText.Get(UiTextIds.UI_BATTLE_0170);
        /// <summary>最后一回合已播完、已出胜负,等 scene 结算包期间的相位文案。</summary>
        public static string BattleSettlingPhaseText => UiText.Get(UiTextIds.UI_BATTLE_0171);
        /// <summary>直连已判定连不上时左上相位文字(链路不会自己恢复,不能再说「等待」)。</summary>
        public static string ChannelFailedPhaseText => UiText.Get(UiTextIds.UI_BATTLE_0172);

        private readonly BattleUiRoot _owner;
        private readonly RectTransform _root;

        // 层(兄弟顺序即绘制顺序)
        private readonly RectTransform _world;        // 舞台/特效/名牌/数字的共同父节点(震屏整体位移)
        private readonly RectTransform _stageRoot;    // 单位
        private readonly RectTransform _fxLayer;      // 特效
        private readonly RectTransform _plateLayer;   // 名牌(名字/血蓝条/buff 行):立绘与特效之上,不被遮
        private readonly RectTransform _numberLayer;  // 伤害数字
        private readonly RectTransform _overlayLayer; // 入场云层 / 出生光环
        private readonly RectTransform _hudRoot;      // HUD

        // HUD
        private readonly BattleRoundCounter _roundCounter;
        private readonly RectTransform _tacticalPuzzleBadgeRoot;
        private readonly TMP_Text _tacticalPuzzleBadgeText;
        private readonly BattleLogPanel _logPanel;
        private readonly BattleSpectateChatPanel _spectateChatPanel;
        private readonly BattleActionOrderBar _orderBar;
        private readonly BattlePartyCards _partyCards;
        private readonly BattleCommandRing _commandRing;
        private readonly TMP_Text _phaseText;
        private readonly TMP_Text _pendingText;
        private readonly RectTransform _timerRoot;
        private readonly Image _timerRing;
        private readonly TMP_Text _timerText;
        private float _safeTopOffsetDesign = -1f;
        public static readonly Rect SurrenderButtonRect = new Rect(40f, 576f, 220f, 56f);
        public static readonly Rect SummonButtonRect = new Rect(40f, 652f, 220f, 64f);
        public static readonly Rect SummonDrawerRect = new Rect(760f, 690f, 1040f, 270f);
        public static readonly Rect PrepPanelRect = new Rect(300f, 680f, 1960f, 370f);
        private readonly UiTextButton _surrenderButton;
        private readonly UiTextButton _summonButton;
        private readonly RectTransform _summonDrawer;
        private readonly UiTextButton _summonConfirmButton;
        private readonly PrepPetSlotView[] _summonPetSlots = new PrepPetSlotView[5];
        private readonly ulong[] _summonPetIds = new ulong[5];
        private ulong _summonSelectedPetId;
        private ulong _summonTrackedBattleId;
        private bool _summonEverAvailable;
        private bool _summonRequestPending;
        private readonly RectTransform _surrenderConfirmStrip;
        private readonly TMP_Text _surrenderConfirmText;
        private readonly RectTransform _surrenderVoteStrip;
        private readonly TMP_Text _surrenderVoteText;
        private readonly UiTextButton _surrenderAgreeButton;
        private readonly UiTextButton _surrenderRejectButton;
        private readonly UiTextButton _quickParryButton;
        private bool _surrenderRequestPending;

        // 观战 / 回放只读模式
        private readonly TMP_Text _spectateText;
        private readonly UiTextButton _stopWatchButton;
        private readonly UiTextButton _replayPrevButton;
        private readonly UiTextButton _replayPauseButton;
        private readonly UiTextButton _replayNextButton;
        private readonly UiTextButton _replaySpeedButton;
        private readonly UiTextButton _replaySkipButton;
        private readonly RectTransform _replayJumpInputPlate;
        private readonly TMP_InputField _replayJumpInput;
        private readonly UiTextButton _replayJumpButton;
        private readonly UiTextButton _replayStatsButton;
        private readonly BattleReplayOverlay _replayOverlay;

        // 目标选择 / 确认
        private readonly TMP_Text _targetHintText;
        private readonly UiTextButton _confirmButton;
        private readonly UiTextButton _cancelButton;

        // 技能子面板
        private readonly RectTransform _skillPanel;
        private readonly RectTransform _skillViewport;
        private readonly RectTransform _skillContent;
        private readonly UnityEngine.UI.ScrollRect _skillScroll;
        private readonly TMP_Text _skillEmptyText;
        private readonly TMP_Text _petSkillLimitText;
        private readonly List<GameObject> _skillPanelRows = new(); // 分组头、技能键、只读被动行,每次重建前销毁
        private readonly BattleSkillDetailCard _skillDetailCard;
        private bool _skillDetailSuspendedByChannel;
        private const float SkillPanelTitleBottom = 72f;  // 标题下沿;宝宝「三类合计 1 招」提示从这里起
        private const float SkillPanelListBottom = 376f;  // 技能列表视口下沿(面板高 400)
        private const float SkillPanelRowPitch = 100f;    // 技能键 / 只读行的行距

        // 战斗道具背包 1:1 弹窗（独立 1920×1080 scale=1.000 窗口画布，接入 BattleStateS2C.SelfItems，支持对友方角色与友方灵宠直接使用或战场点选）
        private readonly GameObject _itemBagModalCanvas;
        private readonly BattleItemBagPanel _itemBagPanel;
        private uint _pvpItemsUsedThisBattle;

        // 底部提示
        private readonly TMP_Text _hintText;

        // 论剑 V3 战前 15 秒明牌变阵浮层（精确对齐 d129182 帮会原图返修版 [300, 680, 1960, 370] 与 RankedV3GuildFidelity 切片）
        private sealed class PrepSealSlotView
        {
            public UiTextButton Button;
            public Image Icon;
            public Image FallbackPlaque;
            public TMP_Text FallbackGlyph;
            public TMP_Text NameText;
            public TMP_Text TagText;
            public TMP_Text SelectedStamp;
        }

        private sealed class PrepPetSlotView
        {
            public UiTextButton Button;
            public Image Portrait;
            public Image FallbackPlaque;
            public TMP_Text FallbackGlyph;
            public TMP_Text NameText;
            public TMP_Text LevelText;
            public TMP_Text StatsText;
            public TMP_Text SelectedCheck;
        }

        private readonly RectTransform _prepPanel;
        private readonly CanvasGroup _prepCanvasGroup;
        private readonly TMP_Text _prepTitleText;
        private readonly TMP_Text _prepCountdownText;
        private readonly Image _prepCountdownFillImg;
        private readonly RectTransform _prepCountdownFill;
        private readonly TMP_Text _prepTeamReadyText;
        private readonly Image[] _prepReadyDots = new Image[5];
        private readonly TMP_Text _prepEnemySummaryText;
        private readonly RectTransform _prepRivalryTagRoot;
        private readonly TMP_Text _prepRivalryTagText;
        private readonly bool _prepRivalryHasArt;
        private readonly RectTransform _prepTeamContent;
        private readonly UnityEngine.UI.ScrollRect _prepTeamScroll;
        private readonly List<GameObject> _prepTeamChips = new();
        private readonly HashSet<ulong> _expandedPrepTeamIds = new();
        private readonly TMP_Text _prepLockHintText;
        private readonly TMP_Text _prepSealEmptyText;
        private readonly TMP_Text _prepPetEmptyText;
        private readonly PrepSealSlotView[] _prepSealSlots = new PrepSealSlotView[4];
        private readonly uint[] _prepSealIds = new uint[4];
        private readonly PrepPetSlotView[] _prepPetSlots = new PrepPetSlotView[6];
        private readonly ulong[] _prepPetIds = new ulong[6];
        private readonly UiTextButton _prepLockButton;
        private readonly RectTransform _spectatorPrepBanner;
        private readonly TMP_Text _spectatorPrepText;
        private BattlePrepState _prepState;
        private bool _prepRequestPending;
        private bool _prepPanelWasVisible;
        private bool _prepExpiredShown;
        private float _prepPulseOriginTime;

        // 战前每方 3 禁 + 1 保浮层（位于 _prepPanel 上方，复用全部 13 枚 BattlePrepSkillBan V1+V2 切片）
        private sealed class PrepBanSlotView
        {
            public Image Frame;
            public Image SkillIcon;
            public Image Stamp;
            public TMP_Text NameText;
        }

        private sealed class BanRevealSlotView
        {
            public Image Frame;
            public Image Icon;
            public Image Overlay;
            public TMP_Text NameText;
        }

        private readonly RectTransform _prepBanPanel;
        private readonly TMP_Text _prepBanTitleText;
        private readonly TMP_Text _prepBanCountText;
        private readonly UiTextButton _prepBanModeButton;
        private readonly UiTextButton _prepBanClearButton;
        private readonly PrepBanSlotView[] _prepBanSlots = new PrepBanSlotView[3];
        private readonly PrepBanSlotView _prepProtectSlot;
        private readonly RectTransform _prepProtectSlotRoot;
        private readonly UiTextButton[] _prepBanTabs = new UiTextButton[4];
        private readonly RectTransform _prepBanContent;
        private readonly UnityEngine.UI.ScrollRect _prepBanScroll;
        private readonly List<GameObject> _prepBanCards = new();
        private int _prepBanTabIndex;
        private bool _prepProtectMode;
        private ulong _prepBanPrefilledBattleId;

        // 战斗/观战/回放顶部双方禁招浮条（battle_ban_strip_bg，点击展开完整技能名与护招/破禁详情）
        private readonly RectTransform _banStripRoot;
        private readonly TMP_Text _banStripCenterText;
        private readonly Image[] _banStripIconsA = new Image[3];
        private readonly Image[] _banStripStampsA = new Image[3];
        private readonly Image[] _banStripIconsB = new Image[3];
        private readonly Image[] _banStripStampsB = new Image[3];
        private readonly RectTransform _banStripDetailRoot;
        private readonly TMP_Text _banStripDetailText;
        private bool _banStripDetailExpanded;

        // 战前禁选 V2：第 1 回合开局 2.2 秒「双方禁招与护招亮牌揭示」横幅（battle_ban_reveal_banner_bg 880×200）
        private readonly RectTransform _banRevealRoot;
        private readonly CanvasGroup _banRevealCanvasGroup;
        private readonly TMP_Text _banRevealTitleText;
        private readonly TMP_Text _banRevealCenterText;
        private readonly BanRevealSlotView[] _banRevealLeftSlots = new BanRevealSlotView[4];
        private readonly BanRevealSlotView[] _banRevealRightSlots = new BanRevealSlotView[4];
        private ulong _banRevealShownBattleId;

        // 单位状态详情小卡（触控/点击单位打开，消费 BattleUnitStatusInspector 只读投影）
        private readonly RectTransform _statusPopup;
        private readonly TMP_Text _statusPopupTitle;
        private readonly TMP_Text _statusHealth;
        private readonly TMP_Text _statusMana;
        private readonly TMP_Text _statusShield;
        private readonly TMP_Text _statusCharge;
        private readonly RectTransform _statusBuffContent;
        private readonly ScrollRect _statusScroll;
        private readonly List<(RectTransform Root, TMP_Text Source, TMP_Text Rounds, TMP_Text Effect)> _statusBuffRows = new();
        private ulong _inspectedActorId;

        // 战斗直连提示(turn-based §22 D74)
        private readonly Image _channelBanner;
        private readonly TMP_Text _channelBannerText;
        private readonly UiTextButton _reconnectButton;
        private BattleChannelBanner _bannerShown = BattleChannelBanner.Hidden;
        private bool _channelReadyShown = true;   // 命令环上次刷新时看到的直连就绪值(变化即重刷)
        private bool _channelFailedShown;         // 同上,「已判定连不上」(底部提示文案随之切换)
        private float _notReadySince = -1f;       // 本次连续未就绪的起点(realtimeSinceStartup);-1 = 就绪

        // 单位
        private readonly List<BattleUnitView> _views = new();
        private readonly Dictionary<ulong, BattleUnitView> _viewById = new();
        private readonly Dictionary<ulong, string> _coreTelegraphTargetLabels = new(); // 预告目标 → 头顶短字角标
        private ulong _coreProtectedGuardActorId;
        private ulong _festivalTelegraphTargetId;
        private string _festivalTelegraphLabel;
        private readonly BattlePresenter _presenter;

        private BattleStateS2C _state;
        private ulong _myId;
        private ulong _actingId;
        private readonly HashSet<ulong> _submittedActors = new();
        private uint _myTeam;
        private uint _lastRound;
        private ulong _deadlineMs;
        private long _deadlineStartMs;
        private long _roundEndStartMs;   // 「回合结束」阶段的开始时刻;0 = 没有(终局)
        private ulong _resyncedExpiredDeadlineMs;
        private readonly BattleServerClock _serverClock = new BattleServerClock();
        private TurnPlan _pacedPlan;     // 正对着服务端时间表播的回合;战报回放和终局回合原速播,为空
        private bool _roundEndShown;
        private BattlePhase _phase = BattlePhase.None;
        private PendingKind _pending = PendingKind.None;
        private uint _pendingSkillId;
        private uint _pendingItemId;
        private ulong _selectedTargetId;
        private bool _submitted => IsSubmitted(_actingId);
        private bool _playing;
        private bool _playDone = true;
        private bool _spectate;
        private bool _replay;
        private uint _observerCount;
        private eBattleOutcome _shownOutcome = eBattleOutcome.BattleOutcomeOngoing;
        // 论剑 V4 队内快捷战术标点浮条与连胜势旗标（多人同队对局可见，缺图时安全回退程序底色）
        private RectTransform _pingBarRoot;
        private bool _hasPingBarArt;
        private readonly UiTextButton[] _pingKindButtons = new UiTextButton[4];
        private UiTextButton _pingMuteButton;
        private TMP_Text _pingArmedHint;
        private BattlePingKind _armedPingKind = BattlePingKind.BattlePingUnspecified;
        private RectTransform _winStreakBanner;
        private TMP_Text _winStreakBannerText;
        // B2 擂台/会武入场与胜利演出横幅（battle_banner_entrance_01..03，纯视觉零数值）
        private RectTransform _showcaseBannerRoot;
        private Image _showcaseBannerBg;
        private TMP_Text _showcaseBannerText;
        private float _showcaseBannerHideAt;

        private bool IsReadOnly => _spectate || _replay;

        public bool IsOpen => _root != null && _root.gameObject.activeSelf;
        /// <summary>本回合的动作还没播完、结果还没落到屏上;之后等「回合结束」走完的那几秒不算。</summary>
        public bool IsPresentingTurn { get; private set; }
        public uint MyTeamIndex => _myTeam;
        /// <summary>
        /// 屏上正显示的权威状态(最近一次 <see cref="ApplyState"/> 的入参对象)。BattleUiRoot 按引用
        /// 与 BattleClient.State 比较,发现直连就绪补拉带来的新状态(turn-based §22 D74)。
        /// </summary>
        internal BattleStateS2C CurrentState => _state;
        /// <summary>演出层(BattleUiRoot 结算/测试可用)。</summary>
        public BattlePresenter Presenter => _presenter;

        // Read the existing rendered objects; acceptance must never manufacture a second view.
        internal bool TryGetAppearanceView(ulong actorId, out BattleUnitView view, out Image portrait)
        {
            portrait = null;
            view = null;
            if (!IsOpen || !_viewById.TryGetValue(actorId, out view)) return false;
            var card = _hudRoot.Find("PartyCards/Card_" + actorId + "/Portrait");
            if (card != null) portrait = card.GetComponent<Image>();
            return view.Root != null && view.Root.gameObject.activeInHierarchy && portrait != null &&
                portrait.isActiveAndEnabled;
        }

        public BattleScreen(BattleUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;
            _root = QdaoUguiFactory.CreateRect("BattleScreen", parent,
                0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);

            // 舞台/特效/数字层各自嵌套 Canvas:单位呼吸、冲刺、飘字只重建各自子画布,HUD 静态批次不动;
            // 舞台层自带 GraphicRaycaster(嵌套 Canvas 的图形只由本画布的 raycaster 命中,单位点击区在此)
            _world = CreateLayer("World", nestedCanvas: false, raycaster: false);
            _stageRoot = CreateLayer("Stage", nestedCanvas: true, raycaster: true, parent: _world);
            _fxLayer = CreateLayer("Fx", nestedCanvas: true, raycaster: false, parent: _world);
            _plateLayer = CreateLayer("Plates", nestedCanvas: true, raycaster: true, parent: _world);
            _numberLayer = CreateLayer("Numbers", nestedCanvas: true, raycaster: false, parent: _world);
            _overlayLayer = CreateLayer("Overlay", nestedCanvas: false, raycaster: false);
            _hudRoot = CreateLayer("Hud", nestedCanvas: false, raycaster: false);

            _presenter = new BattlePresenter(owner, _stageRoot, _fxLayer, _numberLayer, _overlayLayer,
                id => _viewById.TryGetValue(id, out var v) ? v : null, () => _views, ResolveName, _world);
            _presenter.OnFinished += () => _playDone = true;
            _presenter.OnAborted += () => _playDone = true;
            _presenter.OnBeatStarted += OnBeatStarted;
            _presenter.OnLog += line => _logPanel.Append(line);
            _presenter.OnHealthChanged += (id, hp) => _partyCards.SetHealth(id, hp);
            _presenter.OnManaChanged += (id, mp) => _partyCards.SetMana(id, mp);

            // ── 左上:回合 + 战斗记录 + 相位/未行动(左列,避开顶部预告条与敌方后排的头顶条) ──
            _roundCounter = new BattleRoundCounter(_hudRoot, RoundCounterX, RoundCounterY);
            _tacticalPuzzleBadgeRoot = QdaoUguiFactory.CreateRect("TacticalPuzzleBadge", _hudRoot,
                RoundCounterX + BattleRoundCounter.Width + 14f, RoundCounterY + 4f, 440f, 62f);
            var puzzleBg = _tacticalPuzzleBadgeRoot.gameObject.AddComponent<Image>();
            puzzleBg.color = new Color(0.11f, 0.27f, 0.21f, 0.90f);
            puzzleBg.raycastTarget = false;
            var puzzleIcon = QdaoUguiFactory.CreateImage("Icon", _tacticalPuzzleBadgeRoot, 8f, 7f, 48f, 48f,
                Resources.Load<Sprite>("UI/Ugui/TacticalPuzzleV1/hud_entry_puzzle"));
            puzzleIcon.preserveAspect = true;
            puzzleIcon.raycastTarget = false;
            _tacticalPuzzleBadgeText = QdaoUguiFactory.CreateText("Text", _tacticalPuzzleBadgeRoot, 62f, 0f, 368f, 62f,
                string.Empty, 19f, QdaoUguiTheme.Cream, TextAlignmentOptions.MidlineLeft);
            _tacticalPuzzleBadgeText.richText = false;
            _tacticalPuzzleBadgeText.overflowMode = TextOverflowModes.Ellipsis;
            _tacticalPuzzleBadgeText.raycastTarget = false;
            _tacticalPuzzleBadgeRoot.gameObject.SetActive(false);
            _logPanel = new BattleLogPanel(_hudRoot, LogButtonRect.x, LogButtonRect.y);
            _spectateChatPanel = new BattleSpectateChatPanel(_hudRoot, msg => _owner?.ShowToast(msg));
            _phaseText = QdaoUguiFactory.CreateText("Phase", _hudRoot, 40f, 98f, 620f, 36f,
                string.Empty, 24f, BattleUiStyle.WarnText, TextAlignmentOptions.MidlineLeft);
            _pendingText = QdaoUguiFactory.CreateText("Pending", _hudRoot,
                PendingTextRect.x, PendingTextRect.y, PendingTextRect.width, PendingTextRect.height,
                string.Empty, 18f, QdaoUguiTheme.StatusCream, TextAlignmentOptions.MidlineLeft);
            _pendingText.overflowMode = TextOverflowModes.Ellipsis;

            // ── 顶部:行动预告条,从中央倒计时两侧依次排开 ──
            _orderBar = new BattleActionOrderBar(_hudRoot);

            // ── 顶部中央:回合剩余秒数 + 计时环,共用服务端行动截止时间 ──
            _timerRoot = QdaoUguiFactory.CreateRect("ActionTimer", _hudRoot, TimerRect.x, TimerRect.y, TimerRect.width, TimerRect.height);
            var timerBg = BattleUiWidgets.CreatePanel("TimerBg", _timerRoot, 0f, 0f, TimerRect.width, TimerRect.height, BattleUiStyle.PanelBg, false);
            BattleRoundCounter.ApplyNineSlice(timerBg, "panel_9slice");
            _timerRing = QdaoUguiFactory.CreateImage("TimerRing", _timerRoot, 0f, 0f, TimerRect.width, TimerRect.height, BattleArtCatalog.RingSprite);
            _timerRing.type = Image.Type.Filled;
            _timerRing.fillMethod = Image.FillMethod.Radial360;
            _timerRing.fillOrigin = (int)Image.Origin360.Top;
            _timerRing.fillClockwise = false;
            _timerRing.color = BattleUiStyle.WarnText;
            _timerRing.raycastTarget = false;
            _timerText = QdaoUguiFactory.CreateText("TimerText", _timerRoot, 0f, 10f, TimerRect.width, 48f,
                string.Empty, 36f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _timerText.fontStyle = FontStyles.Bold;
            QdaoUguiFactory.CreateText("SecondsUnit", _timerRoot, 0f, 54f, TimerRect.width, 24f,
                UiText.Get(UiTextIds.UI_BATTLE_0173), 18f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _timerRoot.gameObject.SetActive(false);

            // ── 右上:角色卡 ──
            _partyCards = new BattlePartyCards(_hudRoot);

            // ── 右下:命令环 ──
            _commandRing = new BattleCommandRing(_hudRoot, OnCommand, OnAutoCommand);

            // ── 目标选择 / 确认条(HudBottomBand 之下,我方后排脚下名字之外) ──
            _targetHintText = QdaoUguiFactory.CreateText("TargetHint", _hudRoot, TargetHintRect.x, TargetHintRect.y, TargetHintRect.width, TargetHintRect.height,
                string.Empty, 22f, BattleUiStyle.WarnText);
            _confirmButton = BattleUiWidgets.CreateTextButton("ConfirmAction", _hudRoot, ConfirmRect.x, ConfirmRect.y, ConfirmRect.width, ConfirmRect.height,
                UiText.Get(UiTextIds.UI_BATTLE_0029), 24f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_confirmButton.Plate, "button_9slice");
            _confirmButton.Button.onClick.AddListener(OnConfirmClicked);
            _cancelButton = BattleUiWidgets.CreateTextButton("CancelAction", _hudRoot, CancelRect.x, CancelRect.y, CancelRect.width, CancelRect.height,
                UiText.Get(UiTextIds.COMMON_CANCEL), 24f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_cancelButton.Plate, "button_9slice");
            _cancelButton.Button.onClick.AddListener(OnCancelActionClicked);

            // ── 技能子面板 ──
            var skillBg = BattleUiWidgets.CreatePanel("SkillPanel", _hudRoot,
                830f, 380f, 900f, 400f, BattleUiStyle.PanelBgLight);
            BattleRoundCounter.ApplyNineSlice(skillBg, "panel_9slice");
            _skillPanel = (RectTransform)skillBg.transform;
            QdaoUguiFactory.CreateText("SkillTitle", _skillPanel, 24f, 12f, 400f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0174), 28f, QdaoUguiTheme.Cream);
            var skillClose = BattleUiWidgets.CreateTextButton("SkillClose", _skillPanel, 826f, 8f, 58f, 58f,
                "×", 26f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            skillClose.Button.onClick.AddListener(CloseSkillPanel);
            _skillEmptyText = QdaoUguiFactory.CreateText("SkillEmpty", _skillPanel, 24f, 70f, 852f, 40f,
                UiText.Get(UiTextIds.UI_BATTLE_0175), 24f, QdaoUguiTheme.Cream);
            _petSkillLimitText = QdaoUguiFactory.CreateText("PetSkillLimit", _skillPanel,
                24f, SkillPanelTitleBottom, 852f, 29f, UiText.Get(UiTextIds.UI_BATTLE_0177), 19f,
                QdaoUguiTheme.StatusCream, TextAlignmentOptions.Center);
            _petSkillLimitText.gameObject.SetActive(false);
            _skillViewport = QdaoUguiFactory.CreateRect("SkillViewport", _skillPanel, 24f, 76f, 852f, 300f);
            var skillViewportImage = _skillViewport.gameObject.AddComponent<Image>();
            skillViewportImage.color = new Color(0f, 0f, 0f, 0.001f);
            skillViewportImage.raycastTarget = true;
            _skillViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            _skillContent = QdaoUguiFactory.CreateRect("SkillContent", _skillViewport, 0f, 0f, 852f, 300f);
            _skillScroll = _skillViewport.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _skillScroll.viewport = _skillViewport;
            _skillScroll.content = _skillContent;
            _skillScroll.horizontal = false;
            _skillScroll.vertical = true;
            _skillScroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            _skillScroll.scrollSensitivity = 60f;

            _hintText = QdaoUguiFactory.CreateText("Hint", _hudRoot, HintRect.x, HintRect.y, HintRect.width, HintRect.height,
                string.Empty, 22f, QdaoUguiTheme.StatusCream, TextAlignmentOptions.Center);

            // ── 观战 / 回放头部与退出键(左列第三行 + 右下退出) ──
            _spectateText = QdaoUguiFactory.CreateText("SpectateInfo", _hudRoot, 40f, 170f, 620f, 40f,
                string.Empty, 24f, QdaoUguiTheme.Cream);
            _stopWatchButton = BattleUiWidgets.CreateTextButton("StopWatch", _hudRoot, StopWatchRect.x, StopWatchRect.y, StopWatchRect.width, StopWatchRect.height,
                UiText.Get(UiTextIds.UI_BATTLE_0021), 24f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_stopWatchButton.Plate, "button_9slice");
            _stopWatchButton.Button.onClick.AddListener(() =>
            {
                if (_replay) _owner?.RequestExitReplay();
                else _owner?.RequestStopSpectate();
            });
            _spectateText.gameObject.SetActive(false);
            _stopWatchButton.SetVisible(false);

            // ── 战报回放控制条(仅 _replay 模式可见) ──
            _replayPrevButton = CreateReplayButton("ReplayPrev", ReplayPrevRect, UiText.Get(UiTextIds.UI_BATTLE_0182), BattleUiStyle.ButtonPlate, () => _owner?.RequestReplayPrevRound());
            _replayPauseButton = CreateReplayButton("ReplayPause", ReplayPauseRect, UiText.Get(UiTextIds.UI_BATTLE_0183), BattleUiStyle.ButtonPlateAccent, () => _owner?.RequestReplayTogglePause());
            _replayNextButton = CreateReplayButton("ReplayNext", ReplayNextRect, UiText.Get(UiTextIds.UI_BATTLE_0184), BattleUiStyle.ButtonPlate, () => _owner?.RequestReplayNextRound());
            _replaySpeedButton = CreateReplayButton("ReplaySpeed", ReplaySpeedRect, "1x", BattleUiStyle.ButtonPlate, () => _owner?.RequestReplayCycleSpeed());
            _replaySkipButton = CreateReplayButton("ReplaySkip", ReplaySkipRect, UiText.Get(UiTextIds.UI_BATTLE_0185), BattleUiStyle.ButtonPlate, () => _owner?.RequestReplaySkip());
            var jumpPlate = BattleUiWidgets.CreatePanel("ReplayJumpPlate", _hudRoot,
                ReplayJumpInputRect.x, ReplayJumpInputRect.y, ReplayJumpInputRect.width, ReplayJumpInputRect.height, BattleUiStyle.PanelBgLight);
            _replayJumpInputPlate = (RectTransform)jumpPlate.transform;
            _replayJumpInput = QdaoUguiFactory.CreateInputField("ReplayJumpInput", _replayJumpInputPlate,
                0f, 0f, ReplayJumpInputRect.width, ReplayJumpInputRect.height, UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0059), 4);
            _replayJumpInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            _replayJumpButton = CreateReplayButton("ReplayJump", ReplayJumpRect, UiText.Get(UiTextIds.UI_BATTLE_0186), BattleUiStyle.ButtonPlate, OnReplayJumpClicked);
            _replayStatsButton = CreateReplayButton("ReplayStats", ReplayStatsRect, UiText.Get(UiTextIds.UI_BATTLE_0187), BattleUiStyle.ButtonPlateAccent, () => _replayOverlay?.ToggleStats());
            var statsIconSprite = BattleReportUiArt.TryLoad(BattleReportUiArt.IconStatsChart);
            if (statsIconSprite != null)
            {
                var statsIcon = QdaoUguiFactory.CreateImage("StatsIcon", _replayStatsButton.Rect, 10f, 12f, 32f, 32f, statsIconSprite, raycastTarget: false);
                statsIcon.preserveAspect = true;
                _replayStatsButton.Label.rectTransform.offsetMin = new Vector2(36f, 0f);
            }
            _replayOverlay = new BattleReplayOverlay(_hudRoot, round => _owner?.RequestReplayJumpRound(round));
            SetReplayControlsVisible(false);

            // ── 战斗直连提示横幅 + 重新连接(顶部预告条之下;默认隐藏,Tick 按 BattleClient 状态切档) ──
            _channelBanner = BattleUiWidgets.CreatePanel("ChannelBanner", _hudRoot,
                ChannelBannerRect.x, ChannelBannerRect.y, ChannelBannerRect.width, ChannelBannerRect.height,
                BattleUiStyle.PanelBg, raycastTarget: false);
            _channelBannerText = QdaoUguiFactory.CreateText("ChannelBannerText", _channelBanner.transform,
                16f, 0f, ChannelBannerRect.width - 32f, ChannelBannerRect.height,
                string.Empty, 22f, BattleUiStyle.WarnText, TextAlignmentOptions.Center);
            _channelBannerText.overflowMode = TextOverflowModes.Ellipsis;
            _reconnectButton = BattleUiWidgets.CreateTextButton("ChannelReconnect", _hudRoot,
                ReconnectRect.x, ReconnectRect.y, ReconnectRect.width, ReconnectRect.height,
                UiText.Get(UiTextIds.UI_BATTLE_0030), 24f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_reconnectButton.Plate, "button_9slice");
            _reconnectButton.Button.onClick.AddListener(OnReconnectClicked);
            _channelBanner.gameObject.SetActive(false);
            _reconnectButton.SetVisible(false);

            // ── PVP 延迟投降入口与确认/表决浮条（ranked-play-v2-ui-20261125 宣纸金框切片，左侧布局远离技能环与胶囊） + 首领试炼 V2 一键化劲防御 ──
            _surrenderButton = BattleUiWidgets.CreateTextButton("SurrenderBtn", _hudRoot,
                SurrenderButtonRect.x, SurrenderButtonRect.y, SurrenderButtonRect.width, SurrenderButtonRect.height,
                UiText.Get(UiTextIds.UI_BATTLE_0188), 21f, BattleUiStyle.ButtonPlate, SeasonEconomyUiArt.BattleArenaInk);
            var surrenderBtnSprite = SeasonEconomyUiArt.LoadBattleArenaControl("surrender-button-base");
            if (surrenderBtnSprite != null)
            {
                SeasonEconomyUiArt.ApplyFixedControlSprite(_surrenderButton.Plate, surrenderBtnSprite, SeasonEconomyUiArt.BattleArenaPaper);
                _surrenderButton.Label.color = SeasonEconomyUiArt.BattleArenaInk;
                _surrenderButton.Label.fontStyle = FontStyles.Bold;
            }
            else
            {
                BattleRoundCounter.ApplyNineSlice(_surrenderButton.Plate, "button_9slice");
                _surrenderButton.Label.color = BattleUiStyle.ButtonText;
            }
            _surrenderButton.Button.onClick.AddListener(OnSurrenderClicked);
            _surrenderButton.SetVisible(false);

            var voteStripSprite = SeasonEconomyUiArt.LoadBattleArenaControl("surrender-vote-strip-base");
            var primaryBtnSprite = SeasonEconomyUiArt.LoadBattleArenaAsset("guild_button_primary");
            var secondaryBtnSprite = SeasonEconomyUiArt.LoadBattleArenaAsset("guild_button_secondary");

            var confirmBg = BattleUiWidgets.CreatePanel("SurrenderConfirmStrip", _hudRoot, 280f, 480f, 880f, 92f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: false);
            if (voteStripSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(confirmBg, voteStripSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(confirmBg, "panel_9slice");
            _surrenderConfirmStrip = confirmBg.rectTransform;
            _surrenderConfirmText = QdaoUguiFactory.CreateText("ConfirmText", _surrenderConfirmStrip, 34f, 16f, 520f, 60f,
                string.Empty, 20f, voteStripSprite != null ? SeasonEconomyUiArt.BattleArenaInk : QdaoUguiTheme.Cream, TextAlignmentOptions.MidlineLeft);
            _surrenderConfirmText.fontStyle = FontStyles.Bold;
            _surrenderConfirmText.textWrappingMode = TextWrappingModes.Normal;
            _surrenderConfirmText.enableAutoSizing = true;
            _surrenderConfirmText.fontSizeMin = 15f;
            _surrenderConfirmText.fontSizeMax = 20f;
            _surrenderConfirmText.raycastTarget = false;
            var confirmYes = BattleUiWidgets.CreateTextButton("SurrenderConfirmYes", _surrenderConfirmStrip, 566f, 18f, 140f, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0189), 20f, BattleUiStyle.ButtonPlateAccent, SeasonEconomyUiArt.GoldText);
            if (primaryBtnSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(confirmYes.Plate, primaryBtnSprite, SeasonEconomyUiArt.BattleArenaJade);
            else BattleRoundCounter.ApplyNineSlice(confirmYes.Plate, "button_9slice");
            confirmYes.Button.onClick.AddListener(OnConfirmSurrenderClicked);
            var confirmNo = BattleUiWidgets.CreateTextButton("SurrenderConfirmNo", _surrenderConfirmStrip, 718f, 18f, 134f, 56f,
                UiText.Get(UiTextIds.COMMON_CANCEL), 20f, BattleUiStyle.ButtonPlate, secondaryBtnSprite != null ? SeasonEconomyUiArt.BattleArenaInk : BattleUiStyle.ButtonText);
            if (secondaryBtnSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(confirmNo.Plate, secondaryBtnSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(confirmNo.Plate, "button_9slice");
            confirmNo.Button.onClick.AddListener(() => _surrenderConfirmStrip.gameObject.SetActive(false));
            _surrenderConfirmStrip.gameObject.SetActive(false);

            var voteBg = BattleUiWidgets.CreatePanel("SurrenderVoteStrip", _hudRoot, 280f, 480f, 940f, 92f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: false);
            if (voteStripSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(voteBg, voteStripSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(voteBg, "panel_9slice");
            _surrenderVoteStrip = voteBg.rectTransform;
            _surrenderVoteText = QdaoUguiFactory.CreateText("VoteText", _surrenderVoteStrip, 34f, 14f, 568f, 64f,
                string.Empty, 20f, voteStripSprite != null ? SeasonEconomyUiArt.BattleArenaInk : QdaoUguiTheme.Cream, TextAlignmentOptions.MidlineLeft);
            _surrenderVoteText.fontStyle = FontStyles.Bold;
            _surrenderVoteText.textWrappingMode = TextWrappingModes.Normal;
            _surrenderVoteText.enableAutoSizing = true;
            _surrenderVoteText.fontSizeMin = 14f;
            _surrenderVoteText.fontSizeMax = 20f;
            _surrenderVoteText.raycastTarget = false;
            _surrenderAgreeButton = BattleUiWidgets.CreateTextButton("SurrenderAgree", _surrenderVoteStrip, 614f, 18f, 146f, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0190), 20f, BattleUiStyle.ButtonPlateAccent, SeasonEconomyUiArt.GoldText);
            if (primaryBtnSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(_surrenderAgreeButton.Plate, primaryBtnSprite, SeasonEconomyUiArt.BattleArenaJade);
            else BattleRoundCounter.ApplyNineSlice(_surrenderAgreeButton.Plate, "button_9slice");
            _surrenderAgreeButton.Button.onClick.AddListener(() => SendSurrenderVote(true));
            _surrenderRejectButton = BattleUiWidgets.CreateTextButton("SurrenderReject", _surrenderVoteStrip, 770f, 18f, 142f, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0191), 20f, BattleUiStyle.ButtonPlate, secondaryBtnSprite != null ? SeasonEconomyUiArt.BattleArenaInk : BattleUiStyle.ButtonText);
            if (secondaryBtnSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(_surrenderRejectButton.Plate, secondaryBtnSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(_surrenderRejectButton.Plate, "button_9slice");
            _surrenderRejectButton.Button.onClick.AddListener(() => SendSurrenderVote(false));
            _surrenderVoteStrip.gameObject.SetActive(false);

            _quickParryButton = BattleUiWidgets.CreateTextButton("QuickParryBtn", _hudRoot, 1660f, 926f, 320f, 54f,
                UiText.Get(UiTextIds.UI_BATTLE_0192), 22f, BattleUiStyle.ButtonPlateAccent, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(_quickParryButton.Plate, "button_9slice");
            var quickParrySprite = CoreLoopUiArt.LoadV2("badge_quick_parry");
            if (quickParrySprite != null)
            {
                var icon = QdaoUguiFactory.CreateImage("QuickParryBadge", _quickParryButton.Rect,
                    14f, 13f, 28f, 28f, quickParrySprite, false);
                icon.preserveAspect = true;
                var label = _quickParryButton.Label;
                label.rectTransform.anchoredPosition = new Vector2(50f, 0f);
                label.rectTransform.sizeDelta = new Vector2(258f, 54f);
                label.enableAutoSizing = true;
                label.fontSizeMin = 16f;
                label.fontSizeMax = 22f;
            }
            _quickParryButton.Button.onClick.AddListener(OnQuickParryClicked);
            _quickParryButton.SetVisible(false);

            // ── 论剑 V3 战前 15 秒明牌变阵浮层（d129182 帮会原图风格返修版：[300, 680, 1960, 370]，太极青玉标题牌 + 深玉底米白字选中态 + 三态帮会锁定键）──
            var prepShellSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-shell");
            var prepBg = BattleUiWidgets.CreatePanel("TacticalPrepPanel", _hudRoot,
                PrepPanelRect.x, PrepPanelRect.y, PrepPanelRect.width, PrepPanelRect.height,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: false);
            if (prepShellSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(prepBg, prepShellSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(prepBg, "panel_9slice");
            _prepPanel = prepBg.rectTransform;
            _prepCanvasGroup = _prepPanel.gameObject.AddComponent<CanvasGroup>();
            Color prepInk = QdaoUguiTheme.Html("#142F21");
            Color prepSubInk = QdaoUguiTheme.Html("#363B2C");
            Color prepNoteInk = QdaoUguiTheme.Html("#71583B");
            Color prepJade = QdaoUguiTheme.Html("#235E42");

            // 顶中太极青玉标题牌 [680, 0, 600, 92]
            var plaqueSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-title-plaque");
            var titlePlaque = QdaoUguiFactory.CreateImage("PrepTitlePlaque", _prepPanel, 680f, 0f, 600f, 92f, plaqueSprite, false);
            if (plaqueSprite != null)
            {
                titlePlaque.type = Image.Type.Simple;
                titlePlaque.color = Color.white;
            }
            else
            {
                titlePlaque.color = SeasonEconomyUiArt.BattleArenaJade;
            }
            _prepTitleText = QdaoUguiFactory.CreateText("PrepTitle", _prepPanel, 680f, 26f, 600f, 58f,
                UiText.Get(UiTextIds.UI_BATTLE_0193), 42f, QdaoUguiTheme.Html("#FFF4D6"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(_prepTitleText);
            _prepTitleText.fontStyle = FontStyles.Bold;
            _prepTitleText.fontWeight = FontWeight.Bold;
            _prepTitleText.characterSpacing = 3f;
            _prepTitleText.raycastTarget = false;

            // 左上双行提示 [34, 54, 610, 48]
            var prepHintMain = QdaoUguiFactory.CreateText("PrepSubtitle", _prepPanel, 34f, 52f, 610f, 28f,
                UiText.Get(UiTextIds.UI_BATTLE_0194), 24f, prepSubInk, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyTypographyAuto(prepHintMain);
            prepHintMain.raycastTarget = false;
            var prepHintSub = QdaoUguiFactory.CreateText("PrepSubtitleNote", _prepPanel, 34f, 80f, 610f, 24f,
                UiText.Get(UiTextIds.UI_BATTLE_0195), 18f, prepNoteInk, TextAlignmentOptions.MidlineLeft);
            prepHintSub.raycastTarget = false;

            // 右上沙漏倒计时 [1450, 46, 180, 50]
            var clockRing = QdaoUguiFactory.CreateImage("PrepClockRing", _prepPanel, 1450f, 50f, 40f, 40f, null, false);
            clockRing.color = QdaoUguiTheme.Html("#BD9D60");
            var clockInner = QdaoUguiFactory.CreateImage("PrepClockInner", clockRing.transform, 2f, 2f, 36f, 36f, null, false);
            clockInner.color = QdaoUguiTheme.Html("#FFF8E7");
            var sandglassSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("countdown-sandglass");
            var sandglassImg = QdaoUguiFactory.CreateImage("PrepSandglass", clockRing.transform, 7.5f, 5.5f, 25f, 29f, sandglassSprite, false);
            sandglassImg.preserveAspect = true;
            sandglassImg.gameObject.SetActive(sandglassSprite != null);

            _prepCountdownText = QdaoUguiFactory.CreateText("PrepCountdown", _prepPanel, 1494f, 46f, 136f, 44f,
                UiText.Get(UiTextIds.UI_BATTLE_0196), 34f, prepJade, TextAlignmentOptions.Center);
            _prepCountdownText.fontStyle = FontStyles.Bold;
            _prepCountdownText.raycastTarget = false;
            var prepTrack = QdaoUguiFactory.CreateImage("PrepCountdownTrack", _prepPanel, 1498f, 92f, 126f, 4f, null, false);
            prepTrack.color = QdaoUguiTheme.Html("#D7CCB4");
            _prepCountdownFillImg = QdaoUguiFactory.CreateImage("PrepCountdownFill", prepTrack.transform, 0f, 0f, 126f, 4f, null, false);
            _prepCountdownFillImg.color = QdaoUguiTheme.Html("#528567");
            _prepCountdownFill = _prepCountdownFillImg.rectTransform;

            // 右上分隔线 + 本队已锁定 X/N + 5 枚竖丸状态点 [1650, 52, 274, 44]
            var readyDivider = QdaoUguiFactory.CreateImage("PrepReadyDivider", _prepPanel, 1646f, 54f, 1f, 38f, null, false);
            readyDivider.color = QdaoUguiTheme.Html("#C9B58A");
            _prepTeamReadyText = QdaoUguiFactory.CreateText("PrepTeamReadyCount", _prepPanel, 1656f, 52f, 192f, 42f,
                UiText.Get(UiTextIds.UI_BATTLE_0197), 23f, QdaoUguiTheme.Html("#364E32"), TextAlignmentOptions.MidlineRight);
            QdaoUguiTheme.ApplyTypographyAuto(_prepTeamReadyText);
            _prepTeamReadyText.fontStyle = FontStyles.Bold;
            _prepTeamReadyText.raycastTarget = false;
            for (int i = 0; i < _prepReadyDots.Length; i++)
            {
                var dot = QdaoUguiFactory.CreateImage($"PrepReadyDot_{i}", _prepPanel, 1854f + i * 15f, 65f, 11f, 16f, null, false);
                dot.color = QdaoUguiTheme.Html("#E3D6B7");
                dot.gameObject.SetActive(false);
                _prepReadyDots[i] = dot;
            }

            // 第一排：临场赛季印（y=110, h=64）
            var sealLbl = QdaoUguiFactory.CreateText("PrepSealLabel", _prepPanel, 30f, 112f, 126f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0198), 27f, prepInk, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(sealLbl);
            sealLbl.fontStyle = FontStyles.Bold;
            sealLbl.fontWeight = FontWeight.Bold;
            sealLbl.raycastTarget = false;
            var sealSubLbl = QdaoUguiFactory.CreateText("PrepSealSubLabel", _prepPanel, 30f, 146f, 126f, 24f,
                UiText.Get(UiTextIds.UI_BATTLE_0199), 19f, QdaoUguiTheme.Html("#77613F"), TextAlignmentOptions.Center);
            sealSubLbl.raycastTarget = false;

            _prepSealEmptyText = QdaoUguiFactory.CreateText("PrepSealEmpty", _prepPanel, 168f, 110f, 1752f, 64f,
                UiText.Get(UiTextIds.UI_BATTLE_0200), 24f, QdaoUguiTheme.Html("#6D5735"), TextAlignmentOptions.Center);
            _prepSealEmptyText.raycastTarget = false;
            _prepSealEmptyText.gameObject.SetActive(false);
            var sealNormalSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-seal-normal");
            for (int i = 0; i < _prepSealSlots.Length; i++)
            {
                int slotIdx = i;
                var btn = BattleUiWidgets.CreateTextButton($"PrepSeal_{i}", _prepPanel,
                    168f + i * 438f, 110f, 426f, 64f, string.Empty, 22f, SeasonEconomyUiArt.BattleArenaPaper, prepInk);
                btn.Label.gameObject.SetActive(false);
                SeasonEconomyUiArt.ApplyFixedControlSprite(btn.Plate, sealNormalSprite, SeasonEconomyUiArt.BattleArenaPaper);
                var iconRing = QdaoUguiFactory.CreateImage("SealIconRing", btn.Rect, 15f, 7f, 50f, 50f, null, false);
                iconRing.color = QdaoUguiTheme.Html("#FFF7E4");
                var icon = QdaoUguiFactory.CreateImage("SealIcon", iconRing.transform, 1f, 1f, 48f, 48f, null, false);
                icon.preserveAspect = true;
                var plaque = QdaoUguiFactory.CreateImage("SealPlaque", btn.Rect, 15f, 7f, 50f, 50f, null, false);
                plaque.color = QdaoUguiTheme.Html("#F4ECD9");
                var glyph = QdaoUguiFactory.CreateText("SealGlyph", plaque.transform, 0f, 0f, 50f, 50f,
                    UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0053), 24f, QdaoUguiTheme.Html("#8C764B"), TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyTypographyAuto(glyph);
                glyph.fontStyle = FontStyles.Bold;
                glyph.raycastTarget = false;
                var nameTxt = QdaoUguiFactory.CreateText("SealName", btn.Rect, 76f, 14f, 160f, 36f,
                    string.Empty, 29f, QdaoUguiTheme.Html("#172D20"), TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyTypographyAuto(nameTxt);
                nameTxt.fontStyle = FontStyles.Bold;
                nameTxt.fontWeight = FontWeight.Bold;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.raycastTarget = false;
                var tagTxt = QdaoUguiFactory.CreateText("SealTag", btn.Rect, 240f, 19f, 112f, 26f,
                    string.Empty, 20f, QdaoUguiTheme.Html("#6E5134"), TextAlignmentOptions.MidlineRight);
                tagTxt.overflowMode = TextOverflowModes.Ellipsis;
                tagTxt.raycastTarget = false;
                var stampTxt = QdaoUguiFactory.CreateText("SealSelectedStamp", btn.Rect, 358f, 17f, 54f, 28f,
                    UiText.Get(UiTextIds.UI_BATTLE_0201), 18f, QdaoUguiTheme.Html("#FFF3D9"), TextAlignmentOptions.MidlineRight);
                QdaoUguiTheme.ApplyTypographyAuto(stampTxt);
                stampTxt.fontStyle = FontStyles.Bold;
                stampTxt.raycastTarget = false;
                stampTxt.gameObject.SetActive(false);
                btn.Button.onClick.AddListener(() => OnPrepSealClicked(slotIdx));
                btn.SetVisible(false);
                _prepSealSlots[i] = new PrepSealSlotView
                {
                    Button = btn, Icon = icon, FallbackPlaque = plaque, FallbackGlyph = glyph,
                    NameText = nameTxt, TagText = tagTxt, SelectedStamp = stampTxt,
                };
            }

            // 第二排：临场首发宠（y=184, h=86）
            var petLbl = QdaoUguiFactory.CreateText("PrepPetLabel", _prepPanel, 30f, 192f, 126f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0202), 27f, prepInk, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(petLbl);
            petLbl.fontStyle = FontStyles.Bold;
            petLbl.fontWeight = FontWeight.Bold;
            petLbl.raycastTarget = false;
            var petSubLbl = QdaoUguiFactory.CreateText("PrepPetSubLabel", _prepPanel, 30f, 228f, 126f, 24f,
                UiText.Get(UiTextIds.UI_BATTLE_0203), 19f, QdaoUguiTheme.Html("#77613F"), TextAlignmentOptions.Center);
            petSubLbl.raycastTarget = false;

            _prepPetEmptyText = QdaoUguiFactory.CreateText("PrepPetEmpty", _prepPanel, 168f, 184f, 1752f, 86f,
                UiText.Get(UiTextIds.UI_BATTLE_0204), 25f, QdaoUguiTheme.Html("#6F5938"), TextAlignmentOptions.MidlineLeft);
            _prepPetEmptyText.raycastTarget = false;
            var petNormalSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-pet-normal");
            for (int i = 0; i < _prepPetSlots.Length; i++)
            {
                int slotIdx = i;
                var btn = BattleUiWidgets.CreateTextButton($"PrepPet_{i}", _prepPanel,
                    168f + i * 294f, 184f, 282f, 86f, string.Empty, 20f, SeasonEconomyUiArt.BattleArenaPaper, prepInk);
                btn.Label.gameObject.SetActive(false);
                SeasonEconomyUiArt.ApplyFixedControlSprite(btn.Plate, petNormalSprite, SeasonEconomyUiArt.BattleArenaPaper);
                var portraitFrame = QdaoUguiFactory.CreateImage("PetPortraitFrame", btn.Rect, 13f, 10f, 66f, 66f, null, false);
                portraitFrame.color = QdaoUguiTheme.Html("#C5A25B");
                var portraitInner = QdaoUguiFactory.CreateImage("PetPortraitInner", portraitFrame.transform, 2f, 2f, 62f, 62f, null, false);
                portraitInner.color = QdaoUguiTheme.Html("#F6EDDA");
                var portrait = QdaoUguiFactory.CreateImage("PetPortrait", portraitInner.transform, 0f, 0f, 62f, 62f, null, false);
                portrait.preserveAspect = true;
                var plaque = QdaoUguiFactory.CreateImage("PetPlaque", portraitInner.transform, 0f, 0f, 62f, 62f, null, false);
                plaque.color = QdaoUguiTheme.Html("#F4ECD9");
                var glyph = QdaoUguiFactory.CreateText("PetGlyph", plaque.transform, 0f, 0f, 62f, 62f,
                    UiText.Get(UiTextIds.UI_BATTLE_0205), 28f, QdaoUguiTheme.Html("#8C764B"), TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyTypographyAuto(glyph);
                glyph.fontStyle = FontStyles.Bold;
                glyph.raycastTarget = false;
                var nameTxt = QdaoUguiFactory.CreateText("PetName", btn.Rect, 90f, 8f, 158f, 32f,
                    string.Empty, 27f, QdaoUguiTheme.Html("#173522"), TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyTypographyAuto(nameTxt);
                nameTxt.fontStyle = FontStyles.Bold;
                nameTxt.fontWeight = FontWeight.Bold;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.raycastTarget = false;
                var lvlTxt = QdaoUguiFactory.CreateText("PetLevel", btn.Rect, 91f, 37f, 150f, 20f,
                    string.Empty, 17f, QdaoUguiTheme.Html("#765C3E"), TextAlignmentOptions.MidlineLeft);
                lvlTxt.raycastTarget = false;
                var statsTxt = QdaoUguiFactory.CreateText("PetStats", btn.Rect, 90f, 57f, 182f, 24f,
                    string.Empty, 21f, QdaoUguiTheme.Html("#182C20"), TextAlignmentOptions.MidlineLeft);
                statsTxt.overflowMode = TextOverflowModes.Ellipsis;
                statsTxt.raycastTarget = false;
                var checkTxt = QdaoUguiFactory.CreateText("PetSelectedCheck", btn.Rect, 250f, 8f, 22f, 22f,
                    "✓", 19f, QdaoUguiTheme.Html("#FFF4D4"), TextAlignmentOptions.Center);
                checkTxt.fontStyle = FontStyles.Bold;
                checkTxt.raycastTarget = false;
                checkTxt.gameObject.SetActive(false);
                btn.Button.onClick.AddListener(() => OnPrepPetClicked(slotIdx));
                btn.SetVisible(false);
                _prepPetSlots[i] = new PrepPetSlotView
                {
                    Button = btn, Portrait = portrait, FallbackPlaque = plaque, FallbackGlyph = glyph,
                    NameText = nameTxt, LevelText = lvlTxt, StatsText = statsTxt, SelectedCheck = checkTxt,
                };
            }

            // 底部分隔金线 + 敌方初阵 + 己方协同横向条（紧贴内金边之上）
            var coordRule = QdaoUguiFactory.CreateImage("PrepCoordDivider", _prepPanel, 31f, 274f, 1518f, 1f, null, false);
            coordRule.color = QdaoUguiTheme.Html("#CBB68C");

            var enemyLbl = QdaoUguiFactory.CreateText("PrepEnemyLabel", _prepPanel, 31f, 275f, 114f, 26f,
                UiText.Get(UiTextIds.UI_BATTLE_0206), 24f, QdaoUguiTheme.Html("#163C27"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(enemyLbl);
            enemyLbl.fontStyle = FontStyles.Bold;
            enemyLbl.fontWeight = FontWeight.Bold;
            enemyLbl.raycastTarget = false;
            _prepEnemySummaryText = QdaoUguiFactory.CreateText("PrepEnemySummary", _prepPanel, 168f, 275f, 1380f, 26f,
                string.Empty, 22f, QdaoUguiTheme.Html("#3E412C"), TextAlignmentOptions.MidlineLeft);
            _prepEnemySummaryText.overflowMode = TextOverflowModes.Ellipsis;
            _prepEnemySummaryText.raycastTarget = false;

            // 论剑 V6 战前宿敌标签（260×44，位于敌方初阵栏右侧，仅本人视角展示，左图标井 x=12..54，右侧文字安全区 x=61..247）
            var rivalryBg = BattleUiWidgets.CreatePanel("PrepRivalryTag", _prepPanel, 1288f, 256f, 260f, 44f,
                SeasonEconomyUiArt.BattleArenaAmber, raycastTarget: false);
            var rivalryTagSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("rivalry_prep_tag");
            _prepRivalryHasArt = rivalryTagSprite != null;
            if (_prepRivalryHasArt) SeasonEconomyUiArt.ApplyFixedControlSprite(rivalryBg, rivalryTagSprite, SeasonEconomyUiArt.BattleArenaAmber);
            else BattleRoundCounter.ApplyNineSlice(rivalryBg, "panel_9slice");
            _prepRivalryTagRoot = rivalryBg.rectTransform;
            var rivalryIconSprite = SeasonEconomyUiArt.LoadRankedPlayV6Asset("icon_rivalry_crossed");
            if (rivalryIconSprite != null)
            {
                float iconX = _prepRivalryHasArt ? 14f : 10f;
                float iconY = _prepRivalryHasArt ? 7f : 8f;
                float iconSize = _prepRivalryHasArt ? 30f : 28f;
                var rIcon = QdaoUguiFactory.CreateImage("Icon", _prepRivalryTagRoot, iconX, iconY, iconSize, iconSize, rivalryIconSprite, false);
                rIcon.preserveAspect = true;
                rIcon.color = Color.white;
            }
            float rivalryTextX = _prepRivalryHasArt ? 61f : (rivalryIconSprite != null ? 42f : 12f);
            float rivalryTextW = _prepRivalryHasArt ? 186f : (252f - rivalryTextX);
            _prepRivalryTagText = QdaoUguiFactory.CreateText("PrepRivalryTagText", _prepRivalryTagRoot,
                rivalryTextX, 2f, rivalryTextW, 40f, string.Empty, 16f,
                _prepRivalryHasArt ? SeasonEconomyUiArt.BattleArenaInk : QdaoUguiTheme.Cream, TextAlignmentOptions.MidlineLeft);
            _prepRivalryTagText.fontStyle = FontStyles.Bold;
            _prepRivalryTagText.enableAutoSizing = true;
            _prepRivalryTagText.fontSizeMin = 11f;
            _prepRivalryTagText.fontSizeMax = 16f;
            _prepRivalryTagText.overflowMode = TextOverflowModes.Ellipsis;
            _prepRivalryTagText.raycastTarget = false;
            _prepRivalryTagRoot.gameObject.SetActive(false);

            var teamLbl = QdaoUguiFactory.CreateText("PrepTeamLabel", _prepPanel, 31f, 304f, 114f, 44f,
                UiText.Get(UiTextIds.UI_BATTLE_0207), 24f, QdaoUguiTheme.Html("#163C27"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(teamLbl);
            teamLbl.fontStyle = FontStyles.Bold;
            teamLbl.fontWeight = FontWeight.Bold;
            teamLbl.raycastTarget = false;
            var teamViewport = QdaoUguiFactory.CreateRect("PrepTeamScroll", _prepPanel, 168f, 300f, 1380f, 52f);
            var teamViewportImg = teamViewport.gameObject.AddComponent<Image>();
            teamViewportImg.color = new Color(0f, 0f, 0f, 0.001f);
            teamViewportImg.raycastTarget = true;
            teamViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            _prepTeamContent = QdaoUguiFactory.CreateRect("PrepTeamContent", teamViewport, 0f, 0f, 1380f, 52f);
            _prepTeamScroll = teamViewport.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _prepTeamScroll.viewport = teamViewport;
            _prepTeamScroll.content = _prepTeamContent;
            _prepTeamScroll.horizontal = true;
            _prepTeamScroll.vertical = false;
            _prepTeamScroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;

            // 右下锁定提示 + 三态帮会锁定主按钮 [1580, 294, 352, 62]
            _prepLockHintText = QdaoUguiFactory.CreateText("PrepLockHint", _prepPanel, 1580f, 271f, 352f, 23f,
                UiText.Get(UiTextIds.UI_BATTLE_0208), 19f, QdaoUguiTheme.Html("#735A36"), TextAlignmentOptions.Center);
            _prepLockHintText.raycastTarget = false;

            var lockNormalSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("lock-button-normal") ?? primaryBtnSprite;
            _prepLockButton = BattleUiWidgets.CreateTextButton("PrepLockBtn", _prepPanel, 1580f, 294f, 352f, 62f,
                UiText.Get(UiTextIds.UI_BATTLE_0209), 32f, SeasonEconomyUiArt.BattleArenaJade, QdaoUguiTheme.Html("#FFF3D4"));
            if (lockNormalSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(_prepLockButton.Plate, lockNormalSprite, SeasonEconomyUiArt.BattleArenaJade);
            else BattleRoundCounter.ApplyNineSlice(_prepLockButton.Plate, "button_9slice");
            QdaoUguiTheme.ApplyTypographyAuto(_prepLockButton.Label);
            _prepLockButton.Label.fontStyle = FontStyles.Bold;
            _prepLockButton.Label.fontWeight = FontWeight.Bold;
            _prepLockButton.Button.onClick.AddListener(OnPrepLockClicked);
            _prepPanel.gameObject.SetActive(false);

            // 战前每方 3 禁 + 1 保浮层 [300, 248, 1960, 420]（紧贴变阵主面板上方，使用 BattlePrepSkillBan V1+V2 无字切片）
            var prepBanBg = BattleUiWidgets.CreatePanel("PrepBanPanel", _hudRoot, 300f, 248f, 1960f, 420f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: true);
            BattleRoundCounter.ApplyNineSlice(prepBanBg, "panel_9slice");
            _prepBanPanel = prepBanBg.rectTransform;

            _prepBanTitleText = QdaoUguiFactory.CreateText("PrepBanTitle", _prepBanPanel, 28f, 16f, 540f, 34f,
                UiText.Get(UiTextIds.UI_BATTLE_0210), 25f, QdaoUguiTheme.Html("#173F28"), TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyTypographyAuto(_prepBanTitleText);
            _prepBanTitleText.fontStyle = FontStyles.Bold;
            _prepBanTitleText.raycastTarget = false;

            _prepBanCountText = QdaoUguiFactory.CreateText("PrepBanCount", _prepBanPanel, 28f, 52f, 540f, 26f,
                UiText.Get(UiTextIds.UI_BATTLE_0211), 19f, QdaoUguiTheme.Html("#6E5434"), TextAlignmentOptions.MidlineLeft);
            _prepBanCountText.raycastTarget = false;

            var emptySlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_empty");
            var stampSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
            var emptyProtectSlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_empty");
            var protectBadgeSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_protected_badge");
            for (int i = 0; i < _prepBanSlots.Length; i++)
            {
                float sx = 580f + i * 86f;
                var slotRoot = QdaoUguiFactory.CreateRect($"PrepBanSlot_{i}", _prepBanPanel, sx, 12f, 72f, 92f);
                var icon = QdaoUguiFactory.CreateImage("SkillIcon", slotRoot, 15f, 15f, 42f, 42f, null, false);
                icon.preserveAspect = true;
                icon.gameObject.SetActive(false);
                var frame = QdaoUguiFactory.CreateImage("SlotFrame", slotRoot, 0f, 0f, 72f, 72f, emptySlotSprite, false);
                frame.type = Image.Type.Simple;
                frame.color = emptySlotSprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJadeLight;
                var stamp = QdaoUguiFactory.CreateImage("Stamp", slotRoot, 46f, 46f, 24f, 24f, stampSprite, false);
                stamp.preserveAspect = true;
                stamp.gameObject.SetActive(false);
                var nameTxt = QdaoUguiFactory.CreateText("SlotName", slotRoot, -4f, 72f, 80f, 20f,
                    string.Empty, 13f, QdaoUguiTheme.Html("#172D20"), TextAlignmentOptions.Center);
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
                nameTxt.raycastTarget = false;
                _prepBanSlots[i] = new PrepBanSlotView { Frame = frame, SkillIcon = icon, Stamp = stamp, NameText = nameTxt };
            }

            // V2 护招单槽（x=852, y=12, 72×72；中央透明孔径按 96->72 映射为 [16.5,19.5,39,39]，点击切换禁招/护招点选模式）
            _prepProtectSlotRoot = QdaoUguiFactory.CreateRect("PrepProtectSlot", _prepBanPanel, 852f, 12f, 72f, 92f);
            var protHit = _prepProtectSlotRoot.gameObject.AddComponent<Image>();
            protHit.color = new Color(0f, 0f, 0f, 0.001f);
            protHit.raycastTarget = true;
            var protBtn = _prepProtectSlotRoot.gameObject.AddComponent<UnityEngine.UI.Button>();
            protBtn.transition = UnityEngine.UI.Selectable.Transition.None;
            protBtn.onClick.AddListener(TogglePrepProtectMode);
            var protIcon = QdaoUguiFactory.CreateImage("SkillIcon", _prepProtectSlotRoot, 16.5f, 19.5f, 39f, 39f, null, false);
            protIcon.preserveAspect = true;
            protIcon.gameObject.SetActive(false);
            var protFrame = QdaoUguiFactory.CreateImage("SlotFrame", _prepProtectSlotRoot, 0f, 0f, 72f, 72f, emptyProtectSlotSprite, false);
            protFrame.type = Image.Type.Simple;
            protFrame.color = emptyProtectSlotSprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJade;
            var protStamp = QdaoUguiFactory.CreateImage("ProtectBadge", _prepProtectSlotRoot, 46f, 46f, 24f, 24f, protectBadgeSprite, false);
            protStamp.preserveAspect = true;
            protStamp.gameObject.SetActive(false);
            var protName = QdaoUguiFactory.CreateText("SlotName", _prepProtectSlotRoot, -4f, 72f, 80f, 20f,
                UiText.Get(UiTextIds.UI_BATTLE_0212), 13f, QdaoUguiTheme.Html("#1B5A3A"), TextAlignmentOptions.Center);
            protName.overflowMode = TextOverflowModes.Ellipsis;
            protName.textWrappingMode = TextWrappingModes.NoWrap;
            protName.raycastTarget = false;
            _prepProtectSlot = new PrepBanSlotView { Frame = protFrame, SkillIcon = protIcon, Stamp = protStamp, NameText = protName };

            var tabInactiveSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_tab_inactive");
            for (int i = 0; i < _prepBanTabs.Length; i++)
            {
                int tabIdx = i;
                var tabBtn = BattleUiWidgets.CreateTextButton($"PrepBanTab_{i}", _prepBanPanel,
                    950f + i * 144f, 26f, 136f, 42f, BattleSkillBanModels.CategoryTabLabels[i], 21f,
                    SeasonEconomyUiArt.BattleArenaPaper, QdaoUguiTheme.Html("#172D20"));
                SeasonEconomyUiArt.ApplySlicedControlSprite(tabBtn.Plate, tabInactiveSprite, SeasonEconomyUiArt.BattleArenaPaper);
                QdaoUguiTheme.ApplyTypographyAuto(tabBtn.Label);
                tabBtn.Label.fontStyle = FontStyles.Bold;
                tabBtn.Button.onClick.AddListener(() => { _prepBanTabIndex = tabIdx; RefreshPrepBanUi(); });
                _prepBanTabs[i] = tabBtn;
            }

            _prepBanModeButton = BattleUiWidgets.CreateTextButton("PrepBanModeBtn", _prepBanPanel,
                1544f, 26f, 196f, 42f, UiText.Get(UiTextIds.UI_BATTLE_0213), 19f,
                SeasonEconomyUiArt.BattleArenaPaper, QdaoUguiTheme.Html("#173F28"));
            BattleRoundCounter.ApplyNineSlice(_prepBanModeButton.Plate, "button_9slice");
            QdaoUguiTheme.ApplyTypographyAuto(_prepBanModeButton.Label);
            _prepBanModeButton.Label.fontStyle = FontStyles.Bold;
            _prepBanModeButton.Button.onClick.AddListener(TogglePrepProtectMode);

            _prepBanClearButton = BattleUiWidgets.CreateTextButton("PrepBanClearBtn", _prepBanPanel,
                1754f, 26f, 178f, 42f, UiText.Get(UiTextIds.UI_BATTLE_0214), 20f,
                SeasonEconomyUiArt.BattleArenaPaper, QdaoUguiTheme.Html("#8E3B28"));
            BattleRoundCounter.ApplyNineSlice(_prepBanClearButton.Plate, "button_9slice");
            QdaoUguiTheme.ApplyTypographyAuto(_prepBanClearButton.Label);
            _prepBanClearButton.Label.fontStyle = FontStyles.Bold;
            _prepBanClearButton.Button.onClick.AddListener(OnPrepBanClearClicked);

            var banDivider = QdaoUguiFactory.CreateImage("PrepBanDivider", _prepBanPanel, 24f, 102f, 1912f, 1f, null, false);
            banDivider.color = QdaoUguiTheme.Html("#CBB68C");

            var banViewport = QdaoUguiFactory.CreateRect("PrepBanViewport", _prepBanPanel, 24f, 108f, 1912f, 300f);
            var banVpImg = banViewport.gameObject.AddComponent<Image>();
            banVpImg.color = new Color(0f, 0f, 0f, 0.001f);
            banVpImg.raycastTarget = true;
            banViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            _prepBanContent = QdaoUguiFactory.CreateRect("PrepBanContent", banViewport, 0f, 0f, 1912f, 300f);
            _prepBanScroll = banViewport.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _prepBanScroll.viewport = banViewport;
            _prepBanScroll.content = _prepBanContent;
            _prepBanScroll.horizontal = false;
            _prepBanScroll.vertical = true;
            _prepBanScroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            _prepBanScroll.scrollSensitivity = 48f;
            _prepBanPanel.gameObject.SetActive(false);

            // 战斗 / 观战 / 回放顶部双方禁招浮条（560×56，battle_ban_strip_bg 九宫格，点击展开完整技能名）
            var banStripSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("battle_ban_strip_bg");
            var banStripImg = BattleUiWidgets.CreatePanel("BattleBanStrip", _hudRoot,
                (QdaoUguiTheme.DesignWidth - 560f) * 0.5f, 118f, 560f, 56f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: true);
            SeasonEconomyUiArt.ApplySlicedControlSprite(banStripImg, banStripSprite, SeasonEconomyUiArt.BattleArenaPaper);
            _banStripRoot = banStripImg.rectTransform;
            var banStripBtn = _banStripRoot.gameObject.AddComponent<UnityEngine.UI.Button>();
            banStripBtn.transition = UnityEngine.UI.Selectable.Transition.None;
            banStripBtn.onClick.AddListener(() =>
            {
                _banStripDetailExpanded = !_banStripDetailExpanded;
                if (_banStripDetailRoot != null) _banStripDetailRoot.gameObject.SetActive(_banStripDetailExpanded);
            });
            _banStripCenterText = QdaoUguiFactory.CreateText("BanStripCenter", _banStripRoot, 236f, 0f, 88f, 56f,
                UiText.Get(UiTextIds.UI_BATTLE_0215), 19f, QdaoUguiTheme.Html("#FFF3D9"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(_banStripCenterText);
            _banStripCenterText.fontStyle = FontStyles.Bold;
            _banStripCenterText.raycastTarget = false;
            float[] teamAX = { 48f, 100f, 152f };
            float[] teamBX = { 376f, 428f, 480f };
            for (int i = 0; i < 3; i++)
            {
                var iconA = QdaoUguiFactory.CreateImage($"BanA_{i}", _banStripRoot, teamAX[i], 12f, 32f, 32f, null, false);
                iconA.preserveAspect = true;
                iconA.gameObject.SetActive(false);
                var stA = QdaoUguiFactory.CreateImage($"BanAStamp_{i}", iconA.transform, 0f, 0f, 32f, 32f, stampSprite, false);
                stA.preserveAspect = true;
                stA.gameObject.SetActive(false);
                _banStripIconsA[i] = iconA;
                _banStripStampsA[i] = stA;

                var iconB = QdaoUguiFactory.CreateImage($"BanB_{i}", _banStripRoot, teamBX[i], 12f, 32f, 32f, null, false);
                iconB.preserveAspect = true;
                iconB.gameObject.SetActive(false);
                var stB = QdaoUguiFactory.CreateImage($"BanBStamp_{i}", iconB.transform, 0f, 0f, 32f, 32f, stampSprite, false);
                stB.preserveAspect = true;
                stB.gameObject.SetActive(false);
                _banStripIconsB[i] = iconB;
                _banStripStampsB[i] = stB;
            }
            var banDetailBg = BattleUiWidgets.CreatePanel("BattleBanStripDetail", _hudRoot,
                (QdaoUguiTheme.DesignWidth - 820f) * 0.5f, 178f, 820f, 82f,
                BattleUiStyle.PanelBg, raycastTarget: false);
            BattleRoundCounter.ApplyNineSlice(banDetailBg, "panel_9slice");
            _banStripDetailRoot = banDetailBg.rectTransform;
            _banStripDetailText = QdaoUguiFactory.CreateText("BanStripDetailText", _banStripDetailRoot,
                16f, 8f, 788f, 66f, string.Empty, 18f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _banStripDetailText.raycastTarget = false;
            _banStripRoot.gameObject.SetActive(false);
            _banStripDetailRoot.gameObject.SetActive(false);

            // 战前禁选 V2：第 1 回合开局 2.2 秒「双方禁招与护招亮牌揭示」横幅（880×200，居中 y=64，严格按 integration.md 坐标叠放）
            var revealBgSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("battle_ban_reveal_banner_bg");
            var revealBg = BattleUiWidgets.CreatePanel("BattleBanRevealBanner", _hudRoot,
                (QdaoUguiTheme.DesignWidth - 880f) * 0.5f, 64f, 880f, 200f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: false);
            SeasonEconomyUiArt.ApplySlicedControlSprite(revealBg, revealBgSprite, SeasonEconomyUiArt.BattleArenaPaper);
            _banRevealRoot = revealBg.rectTransform;
            _banRevealCanvasGroup = _banRevealRoot.gameObject.AddComponent<CanvasGroup>();
            _banRevealCanvasGroup.interactable = false;
            _banRevealCanvasGroup.blocksRaycasts = false;

            _banRevealTitleText = QdaoUguiFactory.CreateText("BanRevealTitle", _banRevealRoot,
                180f, 5f, 520f, 44f, UiText.Get(UiTextIds.UI_BATTLE_0216), 24f, QdaoUguiTheme.Html("#173F28"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(_banRevealTitleText);
            _banRevealTitleText.fontStyle = FontStyles.Bold;
            _banRevealTitleText.raycastTarget = false;

            _banRevealCenterText = QdaoUguiFactory.CreateText("BanRevealCenter", _banRevealRoot,
                360f, 55f, 160f, 125f, UiText.Get(UiTextIds.UI_BATTLE_0217), 20f, QdaoUguiTheme.Html("#6E4826"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(_banRevealCenterText);
            _banRevealCenterText.fontStyle = FontStyles.Bold;
            _banRevealCenterText.raycastTarget = false;

            float[] leftRevealX = { 48f, 124f, 200f, 276f };
            float[] rightRevealX = { 540f, 616f, 692f, 768f };
            for (int i = 0; i < 4; i++)
            {
                _banRevealLeftSlots[i] = CreateBanRevealSlot(_banRevealRoot, $"RevealA_{i}", leftRevealX[i], i == 3,
                    emptySlotSprite, emptyProtectSlotSprite, stampSprite, protectBadgeSprite);
                _banRevealRightSlots[i] = CreateBanRevealSlot(_banRevealRoot, $"RevealB_{i}", rightRevealX[i], i == 3,
                    emptySlotSprite, emptyProtectSlotSprite, stampSprite, protectBadgeSprite);
            }
            _banRevealRoot.gameObject.SetActive(false);

            // 观战者战前明牌变阵顶部专属只读提示（帮会页签风，零按钮、零 raycast、绝不透出任何私密选择）
            var specBannerSprite = SeasonEconomyUiArt.LoadBattleArenaAsset("guild_tab_normal")
                ?? SeasonEconomyUiArt.LoadBattleArenaControl("round-counter-base");
            var specBanner = BattleUiWidgets.CreatePanel("SpectatorPrepBanner", _hudRoot, 920f, 122f, 720f, 66f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: false);
            if (specBannerSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(specBanner, specBannerSprite, SeasonEconomyUiArt.BattleArenaPaper);
            else BattleRoundCounter.ApplyNineSlice(specBanner, "panel_9slice");
            _spectatorPrepBanner = specBanner.rectTransform;
            _spectatorPrepText = QdaoUguiFactory.CreateText("SpectatorPrepText", _spectatorPrepBanner, 20f, 0f, 680f, 66f,
                UiText.Get(UiTextIds.UI_BATTLE_0218), 30f, QdaoUguiTheme.Html("#173F28"), TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypographyAuto(_spectatorPrepText);
            _spectatorPrepText.fontStyle = FontStyles.Bold;
            _spectatorPrepText.fontWeight = FontWeight.Bold;
            _spectatorPrepText.raycastTarget = false;
            _spectatorPrepBanner.gameObject.SetActive(false);

            // 论剑 V4 队内快捷战术标点浮条（[40, 868, 420, 84]，420×84 九宫格 32/23/32/23 碧玉浮条 + 4 枚 96×96 无字图标，缺图安全回退）
            var pingBarBg = BattleUiWidgets.CreatePanel("TacticalPingBar", _hudRoot, 40f, 868f, 420f, 84f,
                SeasonEconomyUiArt.BattleArenaPaper, raycastTarget: true);
            var pingBarSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset("ping_bar_base");
            _hasPingBarArt = pingBarSprite != null;
            if (_hasPingBarArt)
            {
                SeasonEconomyUiArt.ApplyFixedControlSprite(pingBarBg, pingBarSprite, SeasonEconomyUiArt.BattleArenaPaper);
                if (pingBarSprite.border != Vector4.zero) pingBarBg.type = Image.Type.Sliced;
            }
            else BattleRoundCounter.ApplyNineSlice(pingBarBg, "panel_9slice");
            _pingBarRoot = pingBarBg.rectTransform;
            var pingKinds = new[]
            {
                BattlePingKind.BattlePingFocus,
                BattlePingKind.BattlePingControl,
                BattlePingKind.BattlePingProtect,
                BattlePingKind.BattlePingDispel,
            };
            for (int i = 0; i < pingKinds.Length; i++)
            {
                var capturedKind = pingKinds[i];
                float btnX = _hasPingBarArt ? (32f + i * 72f) : (12f + i * 78f);
                float btnY = _hasPingBarArt ? 10f : 12f;
                float btnW = _hasPingBarArt ? 68f : 72f;
                float btnH = _hasPingBarArt ? 64f : 60f;
                var btn = BattleUiWidgets.CreateTextButton($"PingBtn_{i}", _pingBarRoot,
                    btnX, btnY, btnW, btnH, RankedFormatting.PingDisplayName(capturedKind), 20f,
                    _hasPingBarArt ? Color.clear : SeasonEconomyUiArt.BattleArenaJade, QdaoUguiTheme.Cream);
                var iconSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset(RankedFormatting.PingAssetKey(capturedKind));
                if (iconSprite != null)
                {
                    var iconImg = QdaoUguiFactory.CreateImage("Icon", btn.Rect, (btnW - 42f) * 0.5f, 2f, 42f, 42f, iconSprite, false);
                    iconImg.preserveAspect = true;
                    iconImg.color = Color.white;
                    btn.Label.rectTransform.anchoredPosition = new Vector2(0f, -44f);
                    btn.Label.rectTransform.sizeDelta = new Vector2(btnW, 20f);
                    btn.Label.fontSize = 14f;
                    btn.Label.fontStyle = FontStyles.Bold;
                }
                btn.Button.onClick.AddListener(() => OnPingButtonClicked(capturedKind));
                _pingKindButtons[i] = btn;
            }
            _pingMuteButton = BattleUiWidgets.CreateTextButton("PingMuteBtn", _pingBarRoot,
                _hasPingBarArt ? 320f : 332f, _hasPingBarArt ? 14f : 12f,
                _hasPingBarArt ? 66f : 76f, _hasPingBarArt ? 56f : 60f,
                UiText.Get(UiTextIds.UI_BATTLE_0219), _hasPingBarArt ? 16f : 18f,
                _hasPingBarArt ? SeasonEconomyUiArt.BattleArenaPaper : SeasonEconomyUiArt.BattleArenaDisabled,
                _hasPingBarArt ? SeasonEconomyUiArt.BattleArenaInk : QdaoUguiTheme.Cream);
            _pingMuteButton.Label.fontStyle = FontStyles.Bold;
            _pingMuteButton.Button.onClick.AddListener(OnPingMuteClicked);
            _pingArmedHint = QdaoUguiFactory.CreateText("PingArmedHint", _pingBarRoot, 0f, -26f, 420f, 24f,
                string.Empty, 17f, SeasonEconomyUiArt.BattleArenaAmber, TextAlignmentOptions.MidlineLeft);
            _pingArmedHint.fontStyle = FontStyles.Bold;
            _pingArmedHint.raycastTarget = false;
            _pingArmedHint.gameObject.SetActive(false);
            _pingBarRoot.gameObject.SetActive(false);

            // 论剑 V4 连胜势旗标（原尺寸 320×64，置于记录键右侧、倒计时环左侧，避让顶栏与胶囊安全区）
            var streakBg = BattleUiWidgets.CreatePanel("WinStreakBanner", _hudRoot, 548f, 24f, 320f, 64f,
                SeasonEconomyUiArt.BattleArenaAmber, raycastTarget: false);
            var streakSprite = SeasonEconomyUiArt.LoadRankedPlayV4Asset("streak_banner_base");
            if (streakSprite != null) SeasonEconomyUiArt.ApplyFixedControlSprite(streakBg, streakSprite, SeasonEconomyUiArt.BattleArenaAmber);
            else BattleRoundCounter.ApplyNineSlice(streakBg, "panel_9slice");
            _winStreakBanner = streakBg.rectTransform;
            _winStreakBannerText = QdaoUguiFactory.CreateText("WinStreakBannerText", _winStreakBanner,
                16f, 0f, 288f, 64f, string.Empty, 22f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _winStreakBannerText.fontStyle = FontStyles.Bold;
            _winStreakBannerText.enableAutoSizing = true;
            _winStreakBannerText.fontSizeMin = 17f;
            _winStreakBannerText.fontSizeMax = 22f;
            _winStreakBannerText.raycastTarget = false;
            _winStreakBanner.gameObject.SetActive(false);

            // B2 擂台/会武入场与胜利演出横幅（720×220，中间留白叠放角色名与入场/凯旋文案）
            var scBanner = QdaoUguiFactory.CreateImage("ShowcaseEntranceBanner", _hudRoot,
                (QdaoUguiTheme.DesignWidth - 720f) * 0.5f, 126f, 720f, 140f, null);
            scBanner.raycastTarget = false;
            _showcaseBannerRoot = scBanner.rectTransform;
            _showcaseBannerBg = scBanner;
            _showcaseBannerText = QdaoUguiFactory.CreateText("ShowcaseEntranceBannerText", _showcaseBannerRoot,
                96f, 18f, 528f, 104f, string.Empty, 30f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
            _showcaseBannerText.fontStyle = FontStyles.Bold;
            _showcaseBannerText.enableAutoSizing = true;
            _showcaseBannerText.fontSizeMin = 20f;
            _showcaseBannerText.fontSizeMax = 30f;
            _showcaseBannerText.raycastTarget = false;
            _showcaseBannerRoot.gameObject.SetActive(false);

            BattleFidelityArt.ApplyHud(_hudRoot);
            _skillDetailCard = new BattleSkillDetailCard(_hudRoot, OnCancelActionClicked, OnSkillPicked);
            _itemBagModalCanvas = _owner != null
                ? QdaoMaster1to1.CreateWindowCanvas(_owner.transform, "BattleItemBagModalCanvas", 201, _ => _itemBagPanel?.ApplyOrientation())
                : null;
            _itemBagPanel = new BattleItemBagPanel(
                _itemBagModalCanvas != null ? _itemBagModalCanvas.transform : _hudRoot,
                OnItemUseConfirmedFromBag,
                OnItemPickOnFieldRequested);
            _statusPopup = QdaoUguiFactory.CreateStretch("UnitStatusPopup", _hudRoot, Vector4.zero);
            var statusDismiss = QdaoUguiFactory.CreateHitButton("DismissStatus", _statusPopup,
                0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            statusDismiss.onClick.AddListener(HideUnitStatusPopup);
            const float cardWidth = 760f;
            const float cardHeight = 540f;
            var statusCard = BattleUiWidgets.CreatePanel("StatusCard", _statusPopup,
                (QdaoUguiTheme.DesignWidth - cardWidth) / 2f, (QdaoUguiTheme.DesignHeight - cardHeight) / 2f,
                cardWidth, cardHeight, Color.white, true);
            var teamFrameSp = BattleFidelityArt.LoadTeam("win_frame_9slice");
            if (teamFrameSp != null)
            {
                statusCard.sprite = teamFrameSp;
                statusCard.type = teamFrameSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                statusCard.color = Color.white;
                var grainSp = BattleFidelityArt.LoadTeam("win_paper_grain_tile");
                if (grainSp != null)
                {
                    var grainImg = QdaoUguiFactory.CreateImage("StatusGrain", statusCard.transform,
                        16f, 16f, cardWidth - 32f, cardHeight - 32f, grainSp, false);
                    grainImg.type = Image.Type.Tiled;
                }
            }
            else
            {
                SeasonEconomyUiArt.ApplyFixedControlSprite(statusCard,
                    Resources.Load<Sprite>("UI/Ugui/NewPlayReview/Controls/card"), SeasonEconomyUiArt.BattleArenaPaper);
                if (statusCard.sprite != null && statusCard.sprite.border != Vector4.zero)
                    statusCard.type = Image.Type.Sliced;
            }
            var statusPlaqueSp = BattleFidelityArt.LoadTeam("win_title_plaque");
            var statusHeading = BattleUiWidgets.CreatePanel("StatusHeading", statusCard.transform,
                160f, -44f, 440f, 82f, Color.white, false);
            if (statusPlaqueSp != null)
            {
                statusHeading.sprite = statusPlaqueSp;
                statusHeading.type = Image.Type.Simple;
                statusHeading.preserveAspect = true;
            }
            else
            {
                SeasonEconomyUiArt.ApplyFixedControlSprite(statusHeading,
                    SeasonEconomyUiArt.LoadGuildFidelityAsset("guild_button_primary"), SeasonEconomyUiArt.BattleArenaJade);
            }
            _statusPopupTitle = QdaoUguiFactory.CreateText("UnitStatusTitle", statusHeading.transform,
                56f, 18f, 328f, 48f, string.Empty, 32f, BattleFidelityArt.Ivory, TextAlignmentOptions.Center);
            _statusPopupTitle.richText = false;
            _statusPopupTitle.fontStyle = FontStyles.Normal;
            _statusPopupTitle.enableAutoSizing = true;
            _statusPopupTitle.fontSizeMin = 22f;
            _statusPopupTitle.fontSizeMax = 32f;
            QdaoUguiTheme.ApplyTypography(_statusPopupTitle, QdaoUiTypographyRole.Title);
            var statusClose = BattleUiWidgets.CreateTextButton("UnitStatusClose", statusCard.transform,
                cardWidth - 64f, -38f, 88f, 92f, "×", 32f, Color.white, BattleFidelityArt.Ivory);
            var closeArt = BattleFidelityArt.LoadTeam("win_close_btn") ?? SeasonEconomyUiArt.LoadGuildFidelityAsset("guild_close");
            if (closeArt != null)
            {
                statusClose.Plate.sprite = closeArt;
                statusClose.Plate.type = Image.Type.Simple;
                statusClose.Plate.preserveAspect = true;
                statusClose.Plate.color = Color.white;
                statusClose.Label.gameObject.SetActive(false);
            }
            statusClose.Button.onClick.AddListener(HideUnitStatusPopup);

            _statusHealth = CreateStatusField(statusCard.transform, UiText.Get(UiTextIds.UI_ATTRIBUTE_0096), 80f);
            _statusMana = CreateStatusField(statusCard.transform, UiText.Get(UiTextIds.UI_ATTRIBUTE_0097), 118f);
            _statusShield = CreateStatusField(statusCard.transform, UiText.Get(UiTextIds.UI_BATTLE_0220), 156f);
            _statusCharge = CreateStatusField(statusCard.transform, UiText.Get(UiTextIds.UI_BATTLE_0221), 194f);
            var statusTableHead = BattleUiWidgets.CreatePanel("StatusTableHead", statusCard.transform,
                24f, 244f, 712f, 44f, Color.white, false);
            var statusHeadSp = BattleFidelityArt.LoadTeam("win_section_header") ?? SeasonEconomyUiArt.LoadGuildFidelityAsset("guild_table_header");
            if (statusHeadSp != null)
            {
                statusTableHead.sprite = statusHeadSp;
                statusTableHead.type = statusHeadSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                statusTableHead.color = Color.white;
            }
            var headInk = BattleFidelityArt.LoadTeam("win_section_header") != null ? BattleFidelityArt.Ivory : QdaoUguiTheme.Html("#5A3C26");
            QdaoUguiFactory.CreateText("SourceHeading", statusTableHead.transform,
                19f, 0f, 231f, 44f, UiText.Get(UiTextIds.UI_BATTLE_0222), 24f, headInk);
            QdaoUguiFactory.CreateText("RoundsHeading", statusTableHead.transform,
                260f, 0f, 224f, 44f, UiText.Get(UiTextIds.UI_BATTLE_0223), 24f, headInk, TextAlignmentOptions.Center);
            QdaoUguiFactory.CreateText("EffectHeading", statusTableHead.transform,
                500f, 0f, 202f, 44f, UiText.Get(UiTextIds.UI_BATTLE_0224), 24f, headInk);
            var viewport = BattleUiWidgets.CreatePanel("StatusViewport", statusCard.transform,
                24f, 288f, 712f, 227f, Color.clear, true).rectTransform;
            viewport.gameObject.AddComponent<RectMask2D>();
            _statusBuffContent = QdaoUguiFactory.CreateRect("UnitStatusBody", viewport, 0f, 0f, 712f, 227f);
            _statusScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _statusScroll.viewport = viewport;
            _statusScroll.content = _statusBuffContent;
            _statusScroll.horizontal = false;
            _statusScroll.movementType = ScrollRect.MovementType.Clamped;
            _statusScroll.scrollSensitivity = 48f;
            _statusPopup.gameObject.SetActive(false);

            _skillPanel.gameObject.SetActive(false);
            _itemBagPanel?.Hide();
            _root.gameObject.SetActive(false);
        }

        private static TMP_Text CreateStatusField(UnityEngine.Transform parent, string label, float y)
        {
            Color ink = QdaoUguiTheme.Html("#17382A");
            QdaoUguiFactory.CreateText(label, parent, 43f, y, 135f, 38f, label, 27f, QdaoUguiTheme.Html("#614328"));
            BattleUiWidgets.CreatePanel("StatusDivider", parent, 43f, y + 36f, 671f, 1f,
                QdaoUguiTheme.Html("#CCB794"), false);
            var value = QdaoUguiFactory.CreateText("StatusValue", parent, 195f, y, 519f, 38f, string.Empty, 28f, ink);
            value.richText = false;
            value.fontStyle = FontStyles.Bold;
            value.enableAutoSizing = true;
            value.fontSizeMin = 20f;
            value.fontSizeMax = 28f;
            return value;
        }

        /// <summary>
        /// 建一层(兄弟顺序即绘制顺序)。nestedCanvas=true 时加嵌套 Canvas(不覆盖排序,随父画布层级绘制),
        /// 该层内任何 transform 变化只触发本子画布 BuildBatch;raycaster=true 再加 GraphicRaycaster
        /// (嵌套 Canvas 下的 Graphic 只登记在自己的画布上,父画布的 raycaster 命中不到)。
        /// </summary>
        private RectTransform CreateLayer(string name, bool nestedCanvas, bool raycaster, RectTransform parent = null)
        {
            var layer = QdaoUguiFactory.CreateRect(name, parent != null ? parent : _root, 0f, 0f, QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            if (nestedCanvas)
            {
                var canvas = layer.gameObject.AddComponent<Canvas>();
                canvas.overrideSorting = false;
                canvas.pixelPerfect = false;
                if (raycaster) layer.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            }
            return layer;
        }

        // ── 开关 ─────────────────────────────────────────────

        public void Open(BattleStateS2C state, ulong myPlayerId)
            => OpenInternal(state, myPlayerId, spectate: false, replay: false, observerCount: 0, viewerTeamIndex: 0);

        /// <summary>
        /// 观战只读模式开屏(§10 D8 观众零写权):无本人 actor(myId=0,
        /// FindMyActor 恒空),命令环整体隐藏;_myTeam 保持 0,即 team 0
        /// 固定显示在下方(我方阵位)。回合播放复用 CoPlayTurn,Ack 与否由 BattleUiRoot 区分。
        /// </summary>
        public void OpenSpectate(BattleStateS2C state, uint observerCount)
            => OpenInternal(state, 0, spectate: true, replay: false, observerCount: observerCount, viewerTeamIndex: 0);

        /// <summary>
        /// 战报回放只读模式开屏(docs/handoff/battle-report-replay-client.md §5):
        /// 只播不发,隐藏命令环、计时环与直连横幅;展示底部回放控制条。
        /// </summary>
        public void OpenReplay(BattleStateS2C state, ulong myPlayerId, uint viewerTeamIndex, string headerInfo, string noticeText)
            => OpenReplay(state, myPlayerId, viewerTeamIndex, headerInfo, noticeText, null);

        public void OpenReplay(BattleStateS2C state, ulong myPlayerId, uint viewerTeamIndex, string headerInfo, string noticeText, BattleReplayAnalysis analysis)
        {
            _replayOverlay?.Bind(analysis);
            OpenInternal(state, myPlayerId, spectate: false, replay: true, observerCount: 0, viewerTeamIndex: viewerTeamIndex);
            if (_spectateText != null) _spectateText.text = headerInfo ?? UiText.Get(UiTextIds.UI_BATTLE_0225);
            if (!string.IsNullOrEmpty(noticeText)) SetHint(noticeText);
            _replayStatsButton?.SetInteractable(analysis != null && analysis.Actors.Count > 0);
            SetTimer(-1, 0f);
        }

        private void OpenInternal(BattleStateS2C state, ulong myPlayerId, bool spectate, bool replay, uint observerCount, uint viewerTeamIndex)
        {
            _spectate = spectate;
            _replay = replay;
            _observerCount = observerCount;
            if (spectate)
            {
                _phase = BattlePhase.None;
                _myTeam = 0;
            }
            else if (replay)
            {
                _phase = BattlePhase.None;
                _myTeam = viewerTeamIndex;
            }
            _myId = myPlayerId;
            _actingId = myPlayerId;
            _submittedActors.Clear();
            _pvpItemsUsedThisBattle = 0u;
            _playing = false;
            IsPresentingTurn = false;
            _playDone = true;
            _lastRound = 0;
            _deadlineMs = 0;
            _deadlineStartMs = 0;
            _roundEndStartMs = 0;
            _resyncedExpiredDeadlineMs = 0;
            _pending = PendingKind.None;
            _selectedTargetId = 0;
            _coreTelegraphTargetLabels.Clear();
            _coreProtectedGuardActorId = 0;
            _shownOutcome = eBattleOutcome.BattleOutcomeOngoing;
            _notReadySince = -1f;   // 宽限期从本局第一次观察到未就绪起算
            ApplyChannelBanner(BattleChannelBanner.Hidden);
            _root.gameObject.SetActive(true);
            ApplyTopSafety();
            _logPanel.Clear();
            _logPanel.SetVisible(false);
            _orderBar.Clear();
            ApplyState(state);
            _roundCounter.SetRound(state?.RoundIndex ?? 0, false, roundLimit: CurrentRoundLimit());
            ExitTargetMode();
            RefreshSpectateHeader();
            SetReplayControlsVisible(replay);
            _presenter.PlayEntrance(_views);
            TryShowShowcaseBanner(state, victory: false, winnerTeam: 0u);
            _logPanel.Append(replay ? UiText.Get(UiTextIds.UI_BATTLE_0226) : UiText.Get(UiTextIds.UI_BATTLE_0227));
        }

        private void TryShowShowcaseBanner(BattleStateS2C state, bool victory, uint winnerTeam)
        {
            if (_showcaseBannerRoot == null || _showcaseBannerBg == null || _showcaseBannerText == null || state == null)
                return;
            BattleActorState featured = null;
            foreach (var actor in state.Actors)
            {
                if (actor.ActorType != eBattleActorType.BattleActorTypePlayer || actor.EntranceVictorySkinId == 0u)
                    continue;
                if (victory && actor.TeamIndex != winnerTeam)
                    continue;
                if (featured == null || actor.ActorId == _myId)
                {
                    featured = actor;
                    if (actor.ActorId == _myId) break;
                }
            }
            if (featured == null) return;
            var sprite = MmorpgClient.UI.Ugui.Gameplay.AppearanceUiArt.LoadShowcaseById(featured.EntranceVictorySkinId);
            if (sprite == null) return;
            _showcaseBannerBg.sprite = sprite;
            _showcaseBannerBg.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            _showcaseBannerBg.color = Color.white;
            string actorName = string.IsNullOrWhiteSpace(featured.Name) ? UiText.Format(UiTextIds.UI_BATTLE_0228,featured.ActorId) : featured.Name;
            _showcaseBannerText.text = victory ? UiText.Format(UiTextIds.UI_BATTLE_0229,actorName) : UiText.Format(UiTextIds.UI_BATTLE_0230,actorName);
            _showcaseBannerRoot.gameObject.SetActive(true);
            _showcaseBannerHideAt = Time.unscaledTime + (victory ? 4.0f : 2.8f);
        }

        public void Close()
        {
            AbortPlayback();
            _presenter.SpeedScale = 1f;
            _presenter.ClearTransient();
            foreach (var view in _views) view.Destroy();
            _views.Clear();
            _viewById.Clear();
            _coreTelegraphTargetLabels.Clear();
            _coreProtectedGuardActorId = 0;
            _surrenderRequestPending = false;
            _surrenderButton?.SetVisible(false);
            _spectateChatPanel?.ResetAndHide();
            if (_showcaseBannerRoot != null) _showcaseBannerRoot.gameObject.SetActive(false);
            _showcaseBannerHideAt = 0f;
            if (_tacticalPuzzleBadgeRoot != null) _tacticalPuzzleBadgeRoot.gameObject.SetActive(false);
            if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
            if (_surrenderVoteStrip != null) _surrenderVoteStrip.gameObject.SetActive(false);
            _quickParryButton?.SetVisible(false);
            _prepState = null;
            _prepRequestPending = false;
            _prepPanelWasVisible = false;
            _prepExpiredShown = false;
            _prepBanPrefilledBattleId = 0ul;
            _prepBanTabIndex = 0;
            _prepProtectMode = false;
            _banStripDetailExpanded = false;
            _banRevealShownBattleId = 0ul;
            _expandedPrepTeamIds.Clear();
            ClearPrepTeamChips();
            ClearPrepBanCards();
            if (_prepBanPanel != null) _prepBanPanel.gameObject.SetActive(false);
            if (_banStripRoot != null) _banStripRoot.gameObject.SetActive(false);
            if (_banStripDetailRoot != null) _banStripDetailRoot.gameObject.SetActive(false);
            if (_banRevealRoot != null)
            {
                RealtimeTween.Kill(_banRevealRoot.gameObject);
                if (_banRevealCanvasGroup != null) _banRevealCanvasGroup.alpha = 1f;
                _banRevealRoot.gameObject.SetActive(false);
            }
            if (_prepPanel != null)
            {
                RealtimeTween.Kill(_prepPanel.gameObject);
                _prepPanel.anchoredPosition = new Vector2(PrepPanelRect.x, -PrepPanelRect.y);
                if (_prepCanvasGroup != null) _prepCanvasGroup.alpha = 1f;
                _prepPanel.gameObject.SetActive(false);
            }
            if (_spectatorPrepBanner != null) _spectatorPrepBanner.gameObject.SetActive(false);
            _itemBagPanel?.Hide();
            HideUnitStatusPopup();
            _orderBar.Clear();
            _partyCards.Clear();
            _state = null;
            _spectate = false;
            _replay = false;
            _observerCount = 0;
            _notReadySince = -1f;
            ApplyChannelBanner(BattleChannelBanner.Hidden);
            RefreshSpectateHeader();
            _replayOverlay?.Clear();
            SetReplayControlsVisible(false);
            _root.gameObject.SetActive(false);
            BattleArtCatalog.ReleaseTransientBattleCaches();
        }

        /// <summary>Scene teardown may destroy the canvas without the normal CloseBattle path.</summary>
        public void Dispose()
        {
            _itemBagPanel?.Hide();
            if (_itemBagModalCanvas != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_itemBagModalCanvas);
                else UnityEngine.Object.DestroyImmediate(_itemBagModalCanvas);
            }
            _spectateChatPanel?.Dispose();
            _presenter.Dispose();
            foreach (var view in _views) view.Destroy();
            _views.Clear();
            _viewById.Clear();
        }

        /// <summary>观战补帧(NotifySpectateState 可重发)刷新观众数。</summary>
        public void SetObserverCount(uint count)
        {
            _observerCount = count;
            RefreshSpectateHeader();
        }

        /// <summary>只把权威预告目标和护卫 ID 映射到可见单位名牌，不参与战斗选择或判定。</summary>
        public void SetCoreLoopActorMarkers(ulong telegraphTargetId, ulong protectedGuardActorId) =>
            SetCoreLoopActorMarkers(telegraphTargetId, 0, protectedGuardActorId);

        public void SetCoreLoopActorMarkers(ulong firstTargetId, ulong secondTargetId,
            ulong protectedGuardActorId)
        {
            _coreTelegraphTargetLabels.Clear();
            string label = UiText.Get(UiTextIds.UI_BATTLE_0231);
            if (firstTargetId != 0UL) _coreTelegraphTargetLabels[firstTargetId] = label;
            if (secondTargetId != 0UL) _coreTelegraphTargetLabels[secondTargetId] = label;
            _coreProtectedGuardActorId = protectedGuardActorId;
            RefreshActorMarkers();
        }

        /// <param name="telegraphTargetLabels">预告目标 → 短字角标(如「重劈·回春」),见 CoreGameplayLoopModels.CollectTelegraphTargetLabels。</param>
        public void SetCoreLoopActorMarkers(IReadOnlyDictionary<ulong, string> telegraphTargetLabels, ulong protectedGuardActorId)
        {
            _coreTelegraphTargetLabels.Clear();
            if (telegraphTargetLabels != null)
            {
                foreach (var pair in telegraphTargetLabels)
                {
                    if (pair.Key != 0UL && !string.IsNullOrEmpty(pair.Value)) _coreTelegraphTargetLabels[pair.Key] = pair.Value;
                }
            }
            _coreProtectedGuardActorId = protectedGuardActorId;
            RefreshActorMarkers();
        }

        public void SetFestivalBeastTelegraphMarker(ulong targetActorId, string label)
        {
            _festivalTelegraphTargetId = targetActorId;
            _festivalTelegraphLabel = string.IsNullOrEmpty(label) ? UiText.Get(UiTextIds.UI_BATTLE_0231) : label;
            RefreshActorMarkers();
        }

        private void RefreshActorMarkers()
        {
            foreach (var pair in _viewById)
            {
                bool festivalMarked = pair.Key != 0UL && pair.Key == _festivalTelegraphTargetId;
                _coreTelegraphTargetLabels.TryGetValue(pair.Key, out var coreLabel);
                pair.Value.SetCoreMarkers(
                    festivalMarked || coreLabel != null,
                    pair.Key == _coreProtectedGuardActorId && _coreProtectedGuardActorId != 0UL,
                    festivalMarked ? _festivalTelegraphLabel : coreLabel);
            }
        }

        private uint CurrentRoundLimit()
        {
            if (_state?.TacticalPuzzleContext?.Spec != null && _state.TacticalPuzzleContext.Spec.RoundLimit > 0u)
                return _state.TacticalPuzzleContext.Spec.RoundLimit;
            if (_state != null && _state.RoundLimit > 0u) return _state.RoundLimit;
            if (!(FestivalBeast.FestivalBeastUiRoot.Instance?.IsActiveFestivalBeastBattle ?? false)) return 0u;
            uint configured = Game.FestivalBeast.FestivalBeastClient.Instance?.Detail?.RoundLimit ?? 0u;
            return configured == 0u ? 12u : configured;
        }

        private void UpdateTacticalPuzzleBadge(BattleStateS2C state)
        {
            if (_tacticalPuzzleBadgeRoot == null) return;
            var ctx = state?.TacticalPuzzleContext;
            if (ctx == null || ctx.PuzzleId == 0ul)
            {
                _tacticalPuzzleBadgeRoot.gameObject.SetActive(false);
                return;
            }
            string modeTag = ctx.IsAuthorVerify ? UiText.Get(UiTextIds.UI_BATTLE_0232) : UiText.Get(UiTextIds.UI_BATTLE_0233);
            string title = string.IsNullOrWhiteSpace(ctx.PuzzleTitle) ? $"#{ctx.PuzzleId}" : ctx.PuzzleTitle;
            _tacticalPuzzleBadgeText.text = $"[{modeTag}] {title}";
            _tacticalPuzzleBadgeRoot.gameObject.SetActive(true);
        }

        public void OnPhaseChanged(BattlePhase phase)
        {
            _phase = phase;
            RefreshActionBar();
        }

        /// <summary>战斗屏被强制关闭(断线)/观战抢占时中止播放态:复位所有 tween、飘字、特效。</summary>
        public void AbortPlayback()
        {
            _presenter.Abort();
            _playing = false;
            IsPresentingTurn = false;
            _playDone = true;
            _pacedPlan = null;
            _orderBar.ResetHighlight();
        }

        // ── 权威状态应用 ─────────────────────────────────────

        public void ApplyState(BattleStateS2C state)
        {
            if (state == null) return;
            _state = state;
            SyncDeadlineFromState(state);

            // 我方 team:按本人 actor 定位;找不到时保持上次值
            foreach (var actor in state.Actors)
            {
                if (actor.ActorId == _myId) { _myTeam = actor.TeamIndex; break; }
            }

            bool structural = _views.Count != state.Actors.Count;
            if (!structural)
            {
                foreach (var actor in state.Actors)
                {
                    if (!_viewById.TryGetValue(actor.ActorId, out var existing))
                    {
                        structural = true;
                        break;
                    }
                    // 论剑 V3 战前换首发宠原地复用 actor_id，pet_id 或 pet_table_id 变化时须重建单位立绘与名牌。
                    if (actor.ActorType == eBattleActorType.BattleActorTypePet && existing.LastState != null &&
                        (existing.LastState.PetId != actor.PetId || existing.LastState.PetTableId != actor.PetTableId))
                    {
                        structural = true;
                        break;
                    }
                }
            }
            if (structural) RebuildUnits(state);
            else
            {
                foreach (var actor in state.Actors)
                {
                    if (_viewById.TryGetValue(actor.ActorId, out var view)) view.Apply(actor);
                }
            }

            // 播放中先不翻:下一回合的数字等开始收集指令那一刻才换(见 CoPlayTurnInternal 结尾)
            if (!_playing)
                _roundCounter.SetRound(state.RoundIndex, state.RoundIndex != _roundCounter.Round && _roundCounter.Round != 0,
                    roundLimit: CurrentRoundLimit());
            UpdateTacticalPuzzleBadge(state);
            _partyCards.Refresh(BattleHudLogic.PartyCardOrder(state.Actors, _myId, _myTeam, BattlePartyCards.MaxCards), ResolveTile);

            // 新回合开始:重置本地已提交标记。目标选择只对选的那一回合有效:直连断线期间服务端可能已替本人
            // 默认出手并进入下一回合,补拉到新回合时收起旧的选择,免得「确认」落到玩家没看过的回合
            if (state.RoundIndex != _lastRound)
            {
                _lastRound = state.RoundIndex;
                _submittedActors.Clear();
                ExitTargetMode();
            }
            SelectNextActorIfNeeded();
            EnsureSkillCatalog();

            // 终局:胜方存活单位做胜利姿势(一次);回放往回跳到进行中的回合时重置标记以便再次播到终局仍可触发
            if (state.Outcome == eBattleOutcome.BattleOutcomeOngoing)
            {
                _shownOutcome = eBattleOutcome.BattleOutcomeOngoing;
            }
            else if (state.Outcome != _shownOutcome)
            {
                _shownOutcome = state.Outcome;
                if (state.Outcome != eBattleOutcome.BattleOutcomeDraw)
                {
                    uint winnerTeam = state.Outcome == eBattleOutcome.BattleOutcomeSideAWin ? 0u : 1u;
                    _presenter.PlayVictory(_views, winnerTeam == _myTeam);
                    TryShowShowcaseBanner(state, victory: true, winnerTeam: winnerTeam);
                }
            }

            _prepState = state.PrepState != null && state.PrepState.Active ? state.PrepState.Clone() : null;
            RefreshPendingText();
            RefreshActionBar();
            RefreshPrepUi();
            RefreshBanStrip(state);
            RefreshTacticalPingBar();
            RefreshWinStreakBanner(state);
            RefreshUnitTacticalPings(_owner?.Client?.CurrentTeamPings ?? state.TeamPings);
            RefreshUnitStatusPopup();
            _itemBagPanel?.RefreshIfVisible(_state, _myId, _myTeam, IsPveBattle(), _pvpItemsUsedThisBattle, ResolveTile, ResolveName);
            _spectateChatPanel?.Sync(state, _spectate, _replay);
        }

        private void RebuildUnits(BattleStateS2C state)
        {
            foreach (var view in _views) view.Destroy();
            _views.Clear();
            _viewById.Clear();

            // 宝宝跟随主人的物理列和原槽位深度，换列时保留每个单位的显示尺寸。
            var placement = BattleStage.AssignAll(state.Actors, _myTeam);
            foreach (var actor in state.Actors)
            {
                if (actor == null) continue;
                bool mine = actor.TeamIndex == _myTeam;
                int slot = 0;
                int depthSlot = 0;
                if (placement.TryGetValue(actor.ActorId, out var p))
                {
                    mine = p.teamIsMine;
                    slot = p.slot;
                    depthSlot = p.depthSlot;
                }
                bool pet = BattleStage.IsPetPlacement(actor, placement);
                var view = new BattleUnitView(_owner, _stageRoot, actor.ActorId, actor.ActorId == _myId && _myId != 0,
                    mine, slot, OnUnitClicked, _plateLayer, OnUnitStatusClicked, ToggleUnitStatusPopup)
                {
                    Fx = _presenter.Fx,
                    Numbers = _presenter.Numbers,
                    Ghosts = _presenter.Ghosts,
                };
                if (pet)
                    view.SetPlacement(BattleStage.PetSlotPosition(mine, slot), BattleStage.PetSlotScale(mine, depthSlot), slot);
                else
                    view.SetPlacement(BattleStage.SlotPosition(mine, slot), BattleStage.SlotScale(mine, depthSlot), slot);
                view.Apply(actor);
                _views.Add(view);
                _viewById[actor.ActorId] = view;
            }
            RefreshActorMarkers();

            // 绘制顺序:脚底 y 升序(下方的后画,盖住上方的);宝宝脚底在主人左上方,自然被主人盖住(与视频一致)
            _views.Sort((a, b) => BattleStage.CompareDepth(a.FootPosition, b.FootPosition));
            for (int i = 0; i < _views.Count; i++) _views[i].SetSiblingIndex(i);
        }

        // ── 每帧驱动(倒计时) ────────────────────────────────

        public void Tick()
        {
            if (!IsOpen) return;
            if (_showcaseBannerRoot != null && _showcaseBannerRoot.gameObject.activeSelf
                && _showcaseBannerHideAt > 0f && Time.unscaledTime >= _showcaseBannerHideAt)
            {
                _showcaseBannerRoot.gameObject.SetActive(false);
                _showcaseBannerHideAt = 0f;
            }
            float pulseAlpha = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 5f);
            foreach (var view in _views) view.UpdateChargeBadge(pulseAlpha);
            ApplyTopSafety();
            // 直连状态没有「掉线恢复中」事件(IBattleChannel 只报就绪 / 终结),每帧轮询才能及时置灰;
            // 放在播放分支之前:回合播放中直连断开 / 恢复,横幅照样更新
            RefreshChannelState();
            if (_replay)
            {
                // 回放没有实时行动截止与倒计时(handoff §5)
                SetTimer(-1, 0f);
                return;
            }
            _spectateChatPanel?.Tick();
            if (_playing)
            {
                ShowRoundPhase();
                return;
            }
            if (_spectate)
            {
                // 观众没有本地相位,顶部信息完全由权威状态推导
                if (_prepState != null && _prepState.Active)
                {
                    long prepRemainMs = (long)_prepState.DeadlineMs - ServerNowMs();
                    float totalMs = System.Math.Max(1000f, (_prepState.DurationSeconds > 0 ? _prepState.DurationSeconds : 15u) * 1000f);
                    string specCaption = prepRemainMs > 0 ? UiText.Get(UiTextIds.UI_BATTLE_0218) : UiText.Get(UiTextIds.UI_BATTLE_0236);
                    _phaseText.text = specCaption;
                    if (_spectatorPrepText != null) _spectatorPrepText.text = specCaption;
                    SetTimer(_prepState.DeadlineMs != 0 ? System.Math.Max(0, prepRemainMs) : -1,
                        prepRemainMs > 0 ? Mathf.Clamp01(prepRemainMs / totalMs) : 0f);
                }
                else if (_state != null && _state.Outcome == eBattleOutcome.BattleOutcomeOngoing)
                {
                    if (IsPreviousRoundOnShow())
                    {
                        ShowRoundPhase();
                    }
                    else
                    {
                        long remainMs = ClampedRemainMs((long)_deadlineMs - ServerNowMs());
                        bool nobodyPending = _state.PendingActorIds.Count == 0; // 全员自动,服务端马上开打
                        _phaseText.text = remainMs > 0 && !nobodyPending
                            ? UiText.Get(UiTextIds.UI_BATTLE_0237)
                            : UiText.Get(UiTextIds.UI_BATTLE_0238);
                        SetTimer(_deadlineMs != 0 && !nobodyPending ? System.Math.Max(0, remainMs) : -1, TimerRatio(remainMs));
                    }
                }
                else
                {
                    _phaseText.text = UiText.Get(UiTextIds.GAME_BATTLE_0041);
                    SetTimer(-1, 0f);
                }
                return;
            }
            if (_prepState != null && _prepState.Active)
            {
                long prepRemainMs = (long)_prepState.DeadlineMs - ServerNowMs();
                float totalMs = System.Math.Max(1000f, (_prepState.DurationSeconds > 0 ? _prepState.DurationSeconds : 15u) * 1000f);
                int sec = prepRemainMs > 0 ? (int)((prepRemainMs + 999L) / 1000L) : 0;
                float ratio = prepRemainMs > 0 ? Mathf.Clamp01(prepRemainMs / totalMs) : 0f;
                bool expired = _prepState.DeadlineMs != 0 && prepRemainMs <= 0;
                if (expired != _prepExpiredShown)
                {
                    _prepExpiredShown = expired;
                    RefreshPrepUi();
                }
                _phaseText.text = IsChannelFailed() ? ChannelFailedPhaseText
                    : !IsChannelReady() ? UiText.Get(UiTextIds.UI_BATTLE_0239)
                    : !expired ? UiText.Get(UiTextIds.UI_BATTLE_0193) : UiText.Get(UiTextIds.UI_BATTLE_0236);
                SetTimer(_prepState.DeadlineMs != 0 ? System.Math.Max(0, prepRemainMs) : -1, ratio);
                UpdatePrepCountdownLabel(sec, ratio);
                return;
            }
            // 断线重连赶上上一回合还在放:照样提示阶段,但已经可以提前下指令
            if ((_phase == BattlePhase.WaitingAction || _phase == BattlePhase.Resolving) && IsPreviousRoundOnShow() && IsChannelReady())
            {
                ShowRoundPhase();
                return;
            }
            switch (_phase)
            {
                case BattlePhase.WaitingAction:
                {
                    long rawRemainMs = (long)_deadlineMs - ServerNowMs();
                    // 到点 1.2 秒还没等到回合结果(那一帧可能丢了):补拉一次
                    if (_deadlineMs != 0 && rawRemainMs < -1200 && _resyncedExpiredDeadlineMs != _deadlineMs && IsChannelReady())
                    {
                        _resyncedExpiredDeadlineMs = _deadlineMs;
                        _owner?.Client?.RequestState();
                    }
                    long remainMs = ClampedRemainMs(rawRemainMs);
                    // 全员自动:服务端马上开打,不催玩家选行动,也不闪一下 25 秒
                    bool nobodyPending = _state != null && _state.PendingActorIds.Count == 0 && _owner?.Client?.IsMyActorAuto == true;
                    // 已判定连不上:链路不会自己恢复,回合结果也到不了,「等待…」类文案都与横幅矛盾,排最前;
                    // 窗口已过(服务端正按默认行动结算,回合结果在路上):不再提示「请选择行动」;
                    // 直连未就绪时出手按钮是灰的,已提交的回合结果也要等直连就绪补拉才到,排在「已提交」之前
                    _phaseText.text = IsChannelFailed() ? ChannelFailedPhaseText
                        : rawRemainMs < 0 && _deadlineMs != 0 || nobodyPending ? UiText.Get(UiTextIds.UI_BATTLE_0238)
                        : !IsChannelReady() ? UiText.Get(UiTextIds.UI_BATTLE_0239)
                        : _submitted ? UiText.Get(UiTextIds.UI_BATTLE_0240) : UiText.Get(UiTextIds.UI_BATTLE_0241);
                    SetTimer(_deadlineMs != 0 && !nobodyPending ? System.Math.Max(0, remainMs) : -1, TimerRatio(remainMs));
                    break;
                }
                case BattlePhase.Resolving:
                {
                    // 已提交 / 已阵亡、等回合结果:连不上时结果到不了,同样不说「结算中」;
                    // 最后一回合已播完、只等结算包时说在结算战斗
                    var battle = _owner?.Client;
                    _phaseText.text = IsChannelFailed() ? ChannelFailedPhaseText
                        : battle != null && battle.IsBattleDecided ? BattleSettlingPhaseText
                        : UiText.Get(UiTextIds.UI_BATTLE_0242);
                    long remainMs = ClampedRemainMs((long)_deadlineMs - ServerNowMs());
                    SetTimer(_deadlineMs != 0 ? System.Math.Max(0, remainMs) : -1, TimerRatio(remainMs));
                    break;
                }
                case BattlePhase.Ended:
                    _phaseText.text = UiText.Get(UiTextIds.GAME_BATTLE_0140);
                    SetTimer(-1, 0f);
                    break;
                default:
                    _phaseText.text = string.Empty;
                    SetTimer(-1, 0f);
                    break;
            }
        }

        /// <summary>只移动战斗顶部控件，避让设备安全区与小游戏右上胶囊；舞台和底部指令不位移。</summary>
        private void ApplyTopSafety()
        {
            var canvas = _hudRoot.GetComponentInParent<Canvas>();
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            var pixels = canvas.pixelRect;
            if (pixels.width <= 0f || pixels.height <= 0f) return;
            float insetPixels = 0f;
            if (canvas.targetDisplay == 0 && Screen.safeArea.width > 0f && Screen.safeArea.height > 0f)
                insetPixels = Mathf.Max(0f, pixels.yMax - Mathf.Min(pixels.yMax, Screen.safeArea.yMax));
#if UNITY_WEBGL && !UNITY_EDITOR
            // 微信/抖音胶囊不一定计入 Screen.safeArea；保守预留宿主原生按钮上带。
            insetPixels = Mathf.Max(insetPixels, 76f);
#endif
            float scale = Mathf.Max(0.001f, canvas.scaleFactor);
            float offset = insetPixels / scale;
            if (Mathf.Abs(offset - _safeTopOffsetDesign) < 0.5f) return;
            _safeTopOffsetDesign = offset;
            _roundCounter.Root.anchoredPosition = new Vector2(RoundCounterX, -(RoundCounterY + offset));
            _logPanel.ButtonRoot.anchoredPosition = new Vector2(LogButtonRect.x, -(LogButtonRect.y + offset));
            _orderBar.Root.anchoredPosition = new Vector2(0f, -(BattleActionOrderBar.Top + offset));
            _timerRoot.anchoredPosition = new Vector2(TimerRect.x, -(TimerRect.y + offset));
            _phaseText.rectTransform.anchoredPosition = new Vector2(40f, -(98f + offset));
            if (_spectatorPrepBanner != null)
                _spectatorPrepBanner.anchoredPosition = new Vector2(920f, -(122f + offset));
            if (_banStripRoot != null)
                _banStripRoot.anchoredPosition = new Vector2((QdaoUguiTheme.DesignWidth - 560f) * 0.5f, -(118f + offset));
            if (_banStripDetailRoot != null)
                _banStripDetailRoot.anchoredPosition = new Vector2((QdaoUguiTheme.DesignWidth - 680f) * 0.5f, -(178f + offset));
            if (_winStreakBanner != null)
                _winStreakBanner.anchoredPosition = new Vector2(548f, -(24f + offset));
            _pendingText.rectTransform.anchoredPosition = new Vector2(PendingTextRect.x,
                -(PendingTextRect.y + offset));
            float partyOffset = offset;
#if UNITY_WEBGL && !UNITY_EDITOR
            // 角色卡占右上角整列；其首卡须落在宿主胶囊下方。
            partyOffset = Mathf.Max(partyOffset, 155f);
#endif
            _partyCards.SetTopOffset(partyOffset);
        }

        /// <summary>上一回合的战斗和回合结束还没放完,还没轮到收集指令。第一回合之前没有战斗。</summary>
        private bool IsPreviousRoundOnShow()
            => _state != null && _state.RoundIndex > 1u && _roundEndStartMs != 0 && ServerNowMs() < _deadlineStartMs;

        /// <summary>战斗阶段只写阶段名;回合结束阶段另外倒数到开始收集指令。</summary>
        private void ShowRoundPhase()
        {
            long nowMs = ServerNowMs();
            bool roundEnd = _roundEndStartMs != 0 && nowMs >= _roundEndStartMs;
            if (roundEnd != _roundEndShown)
            {
                _roundEndShown = roundEnd;
                RefreshActionBar();
            }
            _phaseText.text = RoundPhaseText;
            long remainMs = System.Math.Max(0L, _deadlineStartMs - nowMs);
            SetTimer(roundEnd ? remainMs : -1, roundEnd ? Mathf.Clamp01((float)remainMs / (_deadlineStartMs - _roundEndStartMs)) : 0f);
        }

        private string RoundPhaseText => UiText.Get(_roundEndShown ? UiTextIds.UI_BATTLE_0576 : UiTextIds.UI_BATTLE_0235);

        private static long LocalNowMs() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        /// <summary>服务端下发的时刻都拿它比;没收到过服务端时间的离线画面退回系统时间。</summary>
        private long ServerNowMs() => _serverClock.NowMs(LocalNowMs(), BattleUiWidgets.NowUnixMs());

        private void SyncDeadlineFromState(BattleStateS2C state)
        {
            if (state == null) return;
            _serverClock.Observe(state.BattleId, state.ServerTimeMs, LocalNowMs());
            long startMs = state.ActionWindowStartMs != 0UL
                ? (long)state.ActionWindowStartMs
                : (state.ActionDeadlineMs != _deadlineMs ? ServerNowMs() : _deadlineStartMs);
            _deadlineMs = state.ActionDeadlineMs;
            _deadlineStartMs = startMs;
            _roundEndStartMs = (long)state.RoundEndStartMs;
        }

        private long ClampedRemainMs(long rawRemainMs)
        {
            long windowMs = _deadlineStartMs > 0 && (long)_deadlineMs > _deadlineStartMs
                ? (long)_deadlineMs - _deadlineStartMs
                : long.MaxValue;
            return rawRemainMs > windowMs ? windowMs : rawRemainMs;
        }

        private float TimerRatio(long remainMs)
        {
            long total = (long)_deadlineMs - _deadlineStartMs;
            if (total <= 0 || remainMs <= 0) return 0f;
            return Mathf.Clamp01((float)remainMs / total);
        }

        private void SetTimer(long remainMs, float ratio)
        {
            bool show = remainMs >= 0;
            _timerRoot.gameObject.SetActive(show);
            if (_timerRing != null)
            {
                _timerRing.gameObject.SetActive(show);
                _timerRing.fillAmount = ratio;
                _timerRing.color = ratio < 0.25f ? BattleUiStyle.DamageText : BattleUiStyle.WarnText;
            }
            if (_timerText != null)
            {
                _timerText.gameObject.SetActive(show);
                if (show) _timerText.text = BattleHudLogic.CountdownSeconds(remainMs).ToString();
            }
        }

        // ── 命令环交互 ──────────────────────────────────────

        private void OnCommand(BattleCommand command)
        {
            switch (command)
            {
                case BattleCommand.Attack:
                    if (!CanAct()) return;
                    ExitTargetMode();
                    _pending = PendingKind.Attack;
                    EnterTargetMode(UiText.Get(UiTextIds.UI_BATTLE_0243));
                    break;
                case BattleCommand.Spell:
                    if (!CanAct()) return;
                    if (_skillPanel.gameObject.activeSelf) { CloseSkillPanel(); return; }
                    ExitTargetMode();
                    PopulateSkillPanel();
                    _skillPanel.gameObject.SetActive(true);
                    _skillPanel.SetAsLastSibling();
                    break;
                case BattleCommand.Defend:
                    if (!CanAct()) return;
                    CloseSubPanels();
                    Submit(new BattleAction { ActionType = eBattleActionType.BattleActionDefend });
                    break;
                case BattleCommand.Item:
                    if (!CanAct()) return;
                    if (FindMyActor()?.ActorType == eBattleActorType.BattleActorTypePet) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0244)); return; }
                    if (_itemBagPanel != null && _itemBagPanel.IsVisible) { _itemBagPanel.Hide(); return; }
                    ExitTargetMode();
                    OpenItemBagPanel();
                    break;
                case BattleCommand.Capture:
                    if (!CanAct()) return;
                    var recallPet = FindRecallablePet();
                    if (recallPet != null)
                    {
                        ExitTargetMode();
                        _pending = PendingKind.RecallPet;
                        EnterTargetMode(UiText.Format(UiTextIds.UI_BATTLE_0245,ResolveName(recallPet.ActorId)));
                        _selectedTargetId = recallPet.ActorId;
                        RefreshTargetSelection();
                        break;
                    }
                    if (!HasCaptureTarget()) return;
                    ExitTargetMode();
                    _pending = PendingKind.Capture;
                    EnterTargetMode(UiText.Get(UiTextIds.UI_BATTLE_0246));
                    break;
                case BattleCommand.Flee:
                    if (!CanAct()) return;
                    if (FindMyActor()?.ActorType == eBattleActorType.BattleActorTypePet) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0244)); return; }
                    if (!IsPveBattle()) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0247)); return; }
                    CloseSubPanels();
                    if (CoreGameplayLoopModels.IsBossTrialKind(_state?.BossTrialKind ?? 0u))
                        SetHint(UiText.Get(UiTextIds.UI_BATTLE_0248));
                    Submit(new BattleAction { ActionType = eBattleActionType.BattleActionFlee });
                    break;
                case BattleCommand.Auto:
                    OnAutoClicked();
                    break;
            }
        }

        private void OnAutoCommand(AutoBattleCommand command)
        {
            switch (command)
            {
                case AutoBattleCommand.Character:
                    SelectActingActor(_myId);
                    break;
                case AutoBattleCommand.Pet:
                    if (_state != null)
                        foreach (var actor in _state.Actors)
                            if (actor.ActorType == eBattleActorType.BattleActorTypePet && IsControlled(actor))
                            { SelectActingActor(actor.ActorId); break; }
                    break;
                case AutoBattleCommand.CancelAuto:
                {
                    var client = _owner?.Client;
                    if (client == null) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
                    client.SetAutoBattle(false);
                    SetHint(AutoToggleHint(false, client));
                    break;
                }
            }
        }

        private void OnSkillPicked(uint skillTableId)
        {
            if (!CanAct()) return;
            // 只认服务端回填的禁用原因(与提交校验同一条判定链),不在客户端另判
            var me = FindMyActor();
            if (me != null && me.SkillBlockReasons.TryGetValue(skillTableId, out var blockReason)
                && blockReason != eBattleSkillBlockReason.BattleSkillBlockNone)
            {
                me.SkillCooldownRounds.TryGetValue(skillTableId, out uint cooldown);
                SetHint(BattleSkillPanelLogic.BlockHintText(blockReason, cooldown));
                ShowSkillDetail(skillTableId, isPassiveEntry: false, inTargetMode: false);
                return;
            }
            var definition = Skills.SkillUiRoot.FindPresentation(skillTableId);
            bool isMirrorCopy = skillTableId == TurnPlan.MirrorCopySkillId;
            if (!isMirrorCopy && definition == null && MmorpgClient.Game.Skills.SkillBookClient.Instance != null)
            { EnsureSkillCatalog(); SetHint(UiText.Get(UiTextIds.UI_BATTLE_0250)); return; }
            _skillPanel.gameObject.SetActive(false);
            _pending = PendingKind.Skill;
            _pendingSkillId = skillTableId;
            if (isMirrorCopy)
            {
                EnterTargetMode(UiText.Get(UiTextIds.UI_BATTLE_0251));
                ShowSkillDetail(skillTableId, isPassiveEntry: false, inTargetMode: true);
                return;
            }
            bool self = string.Equals(definition?.targetTeam, "self", System.StringComparison.OrdinalIgnoreCase);
            var name = definition?.name ?? UiText.Format(UiTextIds.GAME_BATTLE_0169,skillTableId);
            EnterTargetMode(self ? UiText.Format(UiTextIds.UI_BATTLE_0252,name) : UiText.Format(UiTextIds.UI_BATTLE_0253,name));
            // 自身技能只预选本人，复用现有确认按钮；选择技能本身不发送行动。
            // 不走 OnUnitClicked：战术标记已点选时，那里会把这次当成给自己发标记。
            if (self)
            {
                _selectedTargetId = _actingId;
                RefreshTargetSelection();
            }
            ShowSkillDetail(skillTableId, isPassiveEntry: false, inTargetMode: true);
        }

        private void OnPassiveSkillClicked(uint skillTableId)
        {
            ShowSkillDetail(skillTableId, isPassiveEntry: true, inTargetMode: false);
        }

        private void ShowSkillDetail(uint skillId, bool isPassiveEntry, bool inTargetMode)
        {
            if (_skillDetailCard == null || skillId == 0u) return;
            var me = FindMyActor();
            var definition = Skills.SkillUiRoot.FindPresentation(skillId);
            var tableRow = SkillTableManager.Instance.FindById(skillId);
            eBattleSkillBlockReason blockReason = eBattleSkillBlockReason.BattleSkillBlockNone;
            if (!isPassiveEntry && me != null)
                me.SkillBlockReasons.TryGetValue(skillId, out blockReason);
            uint lastUsedSkillId = _owner?.Client?.GetLastUsedSkillId(_actingId) ?? 0u;
            bool isLastUsed = lastUsedSkillId != 0u && skillId == lastUsedSkillId;
            bool isSeasonal = MmorpgClient.Game.Season.SeasonModels.IsSeasonalSkill(skillId);
            var targetSide = inTargetMode
                ? BattleSkillPanelLogic.ResolveTargetSide(skillId, definition, tableRow)
                : BattleSkillDetailTargetSide.None;
            // 敌我双侧均可选的兜底技能不弹大卡压阵，保证全部 20 单位 100% 可点选。
            if (inTargetMode && targetSide == BattleSkillDetailTargetSide.Both)
            {
                _skillDetailSuspendedByChannel = false;
                _skillDetailCard.Hide();
                return;
            }
            var snapshot = BattleSkillPanelLogic.BuildSkillDetail(
                me, skillId, definition, tableRow, isPassiveEntry, blockReason, isLastUsed, isSeasonal, inTargetMode);
            var iconSprite = LoadSkillIconSprite(skillId, definition);
            _skillDetailSuspendedByChannel = false;
            _skillDetailCard.Show(snapshot, iconSprite, inTargetMode, targetSide);
        }

        private void OpenItemBagPanel()
        {
            _itemBagPanel?.Show(_state, _myId, _myTeam, IsPveBattle(), _pvpItemsUsedThisBattle, ResolveTile, ResolveName);
        }

        private void OnItemUseConfirmedFromBag(uint itemTableId, ulong targetActorId)
        {
            if (!CanAct() || itemTableId == 0u || targetActorId == 0UL) return;
            Submit(new BattleAction
            {
                ActionType = eBattleActionType.BattleActionItem,
                ItemTableId = itemTableId,
                TargetId = targetActorId,
            });
        }

        private void OnItemPickOnFieldRequested(uint itemTableId, string itemDisplayName)
        {
            if (!CanAct() || itemTableId == 0u) return;
            _pending = PendingKind.Item;
            _pendingItemId = itemTableId;
            string name = string.IsNullOrEmpty(itemDisplayName)
                ? BattleItemBagModel.ResolveItemDisplayName(itemTableId)
                : itemDisplayName;
            EnterTargetMode(UiText.Format(UiTextIds.UI_BATTLE_0568, name));
        }

        private void OnAutoClicked()
        {
            var client = _owner?.Client;
            if (client == null) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
            // 切换基准取本地意愿(AutoBattleLatched)而非权威值:服务器未回执前
            // 再点一次也能撤销;按钮文案只跟 is_auto 权威回执翻转(§11.2)
            bool enable = !client.AutoBattleLatched;
            client.SetAutoBattle(enable);
            SetHint(AutoToggleHint(enable, client));
        }

        /// <summary>
        /// 自动战斗开关后的提示。直连未就绪时 BattleClient 只记意愿、不发请求也不报错
        /// (直连就绪后按记忆补发,turn-based §22 D74),提示由 UI 在这里给,免得玩家以为点了没反应。
        /// </summary>
        private static string AutoToggleHint(bool enable, BattleClient client)
        {
            if (client != null && !client.IsBattleChannelReady)
                return enable ? UiText.Get(UiTextIds.UI_BATTLE_0256) : UiText.Get(UiTextIds.UI_BATTLE_0257);
            return enable ? UiText.Get(UiTextIds.UI_BATTLE_0258) : UiText.Get(UiTextIds.UI_BATTLE_0259);
        }

        /// <summary>BattleClient.OnAutoStateChanged(is_auto 权威变化)驱动:同步最新指令截止并刷新命令环模式与置灰。</summary>
        public void OnAutoStateChanged(bool isAuto)
        {
            SyncDeadlineFromState(_owner?.Client?.State);
            RefreshActionBar();
        }

        // ── 目标选择 ────────────────────────────────────────

        private void OnUnitClicked(ulong actorId)
        {
            if (_armedPingKind != BattlePingKind.BattlePingUnspecified && !IsReadOnly && _owner?.Client != null)
            {
                var pingKind = _armedPingKind;
                _armedPingKind = BattlePingKind.BattlePingUnspecified;
                RefreshTacticalPingBar();
                _owner.Client.SendBattlePing(actorId, pingKind);
                return;
            }
            if (_pending == PendingKind.None)
            {
                var clickedActor = FindActor(actorId);
                bool canSwitchActing = !IsReadOnly && !_playing && _phase == BattlePhase.WaitingAction &&
                    IsControlled(clickedActor) && _actingId != actorId;
                if (canSwitchActing) SelectActingActor(actorId);
                ToggleUnitStatusPopup(actorId);
                return;
            }
            if (!CanAct()) return;
            if (!_viewById.TryGetValue(actorId, out var view)) return;
            if (!IsTargetable(view)) return;

            _selectedTargetId = actorId;
            RefreshTargetSelection();
        }

        private void ToggleUnitStatusPopup(ulong actorId)
        {
            if (_statusPopup == null || actorId == 0) return;
            if (_statusPopup.gameObject.activeSelf && _inspectedActorId == actorId)
            {
                HideUnitStatusPopup();
                return;
            }
            _inspectedActorId = actorId;
            _statusPopup.gameObject.SetActive(true);
            _statusPopup.transform.SetAsLastSibling();
            RefreshUnitStatusPopup();
            _statusScroll.verticalNormalizedPosition = 1f;
        }

        private void OnUnitStatusClicked(ulong actorId)
        {
            if (_pending == PendingKind.None) ToggleUnitStatusPopup(actorId);
            else OnUnitClicked(actorId);
        }

        private void HideUnitStatusPopup()
        {
            _inspectedActorId = 0;
            if (_statusPopup != null) _statusPopup.gameObject.SetActive(false);
        }

        private void RefreshUnitStatusPopup()
        {
            if (_statusPopup == null || !_statusPopup.gameObject.activeSelf) return;
            var actor = FindActor(_inspectedActorId);
            if (actor == null) { HideUnitStatusPopup(); return; }
            var summary = BattleUnitStatusInspector.Inspect(actor,
                skillId => Skills.SkillUiRoot.FindPresentation(skillId)?.name);
            string actorName = ResolveName(_inspectedActorId);
            _statusPopupTitle.text = UiText.Format(UiTextIds.UI_BATTLE_0260,actorName);
            _statusHealth.text = $"{actor.Attributes?.Health ?? 0UL:N0} / {actor.MaxHealth:N0}";
            _statusMana.text = $"{actor.Attributes?.Mana ?? 0UL:N0} / {actor.MaxMana:N0}";
            _statusShield.text = summary.TotalShieldCapacity.ToString("N0");
            _statusCharge.text = summary.IsCharging ? UiText.Format(UiTextIds.UI_BATTLE_0261,summary.ChargingSkillName) : UiText.Get(UiTextIds.UI_BATTLE_0262);
            RefreshStatusRows(summary);
        }

        private void RefreshStatusRows(BattleUnitStatusSummary summary)
        {
            const float rowHeight = 58f;
            int rowCount = Mathf.Max(summary.Buffs.Count, 1);
            while (_statusBuffRows.Count < rowCount)
            {
                int index = _statusBuffRows.Count;
                var row = BattleUiWidgets.CreatePanel("StatusBuffRow", _statusBuffContent, 0f, index * rowHeight,
                    712f, rowHeight, SeasonEconomyUiArt.BattleArenaPaper, false);
                SeasonEconomyUiArt.ApplyFixedControlSprite(row,
                    SeasonEconomyUiArt.LoadGuildFidelityAsset("guild_row_normal"), SeasonEconomyUiArt.BattleArenaPaper);
                Color ink = QdaoUguiTheme.Html("#17382A");
                var source = QdaoUguiFactory.CreateText("BuffSource", row.transform,
                    19f, 0f, 229f, rowHeight, string.Empty, 29f, ink);
                source.richText = false;
                source.fontStyle = FontStyles.Bold;
                source.enableAutoSizing = true;
                source.fontSizeMin = 21f;
                source.fontSizeMax = 29f;
                var rounds = QdaoUguiFactory.CreateText("BuffRounds", row.transform,
                    260f, 0f, 224f, rowHeight, string.Empty, 27f, ink, TextAlignmentOptions.Center);
                var effect = BattleUiWidgets.CreateWrappedText("BuffEffect", row.transform,
                    500f, 3f, 198f, rowHeight - 6f, string.Empty, 23f, ink);
                effect.alignment = TextAlignmentOptions.MidlineLeft;
                effect.enableAutoSizing = true;
                effect.fontSizeMin = 17f;
                effect.fontSizeMax = 23f;
                _statusBuffRows.Add((row.rectTransform, source, rounds, effect));
            }
            float tableHeight = 0f;
            for (int index = 0; index < _statusBuffRows.Count; index++)
            {
                var row = _statusBuffRows[index];
                row.Root.gameObject.SetActive(index < rowCount);
                if (index >= rowCount) continue;
                var buff = summary.Buffs.Count == 0 ? null : summary.Buffs[index];
                row.Source.text = buff?.SourceName ?? UiText.Get(UiTextIds.UI_BATTLE_0263);
                row.Rounds.text = buff == null ? string.Empty : FormatBuffDuration(buff);
                row.Effect.text = buff == null ? string.Empty : FormatBuffEffects(buff);
                float height = Mathf.Max(rowHeight, Mathf.Ceil(row.Effect.GetPreferredValues(row.Effect.text, 198f, 0f).y) + 6f);
                row.Root.anchoredPosition = new Vector2(0f, -tableHeight);
                row.Root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                row.Source.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                row.Rounds.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                row.Effect.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height - 6f);
                tableHeight += height;
            }
            _statusBuffContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(_statusScroll.viewport.rect.height, tableHeight));
        }

        private const uint BattleOpGrowingAura = 25u;

        private static string GrowingModifierLabel(uint modifierStat) => modifierStat switch
        {
            5u => UiText.Get(UiTextIds.UI_BATTLE_0264),
            17u => UiText.Get(UiTextIds.UI_BATTLE_0265),
            18u => UiText.Get(UiTextIds.UI_BATTLE_0266),
            19u => UiText.Get(UiTextIds.UI_BATTLE_0267),
            20u => UiText.Get(UiTextIds.UI_ATTRIBUTE_0100),
            25u => UiText.Get(UiTextIds.UI_BATTLE_0268),
            26u => UiText.Get(UiTextIds.UI_BATTLE_0269),
            27u => UiText.Get(UiTextIds.UI_BATTLE_0270),
            28u => UiText.Get(UiTextIds.UI_BATTLE_0271),
            _ => string.Empty,
        };

        private static string FormatBuffDuration(BattleUnitBuffDetail buff, System.Func<uint, BuffTable> resolveBuff = null)
        {
            if (buff.RemainRounds > 0) return UiText.Format(UiTextIds.UI_BATTLE_0272,buff.RemainRounds);
            var row = (resolveBuff ?? BuffTableManager.Instance.FindById)(buff.BuffTableId);
            return row != null && row.InfiniteDuration != 0 ? UiText.Get(UiTextIds.UI_BATTLE_0273) : "—";
        }

        private static string FormatBuffEffects(BattleUnitBuffDetail buff, System.Func<uint, BuffTable> resolveBuff = null)
        {
            var fields = new List<string>(4);
            var row = (resolveBuff ?? BuffTableManager.Instance.FindById)(buff.BuffTableId);
            uint stackLimit = row?.StackLimit ?? 0u;
            if (buff.IsShield) fields.Add(UiText.Format(UiTextIds.UI_BATTLE_0274,buff.RemainingCapacity));
            if (buff.RemainingHits > 0) fields.Add(UiText.Format(UiTextIds.UI_BATTLE_0275,buff.RemainingHits));
            if (buff.RemainingTicks > 0)
            {
                bool isReviveMark = row != null && row.Tag.TryGetValue("Revive", out bool revive) && revive;
                fields.Add(isReviveMark ? UiText.Format(UiTextIds.UI_BATTLE_0276,buff.RemainingTicks) : UiText.Format(UiTextIds.UI_BATTLE_0277,buff.RemainingTicks));
            }
            if (row != null && row.BattleOp == BattleOpGrowingAura)
            {
                // 成长光环严格使用权威 stacks（未触发为 0 层，绝不把 layer=1 误显为 1 层）。
                uint stacks = buff.RawStacks;
                if (stacks == 0u)
                {
                    fields.Add(stackLimit > 1 ? UiText.Format(UiTextIds.UI_BATTLE_0278,stackLimit) : UiText.Get(UiTextIds.UI_BATTLE_0279));
                }
                else
                {
                    fields.Add(stackLimit > 1 ? UiText.Format(UiTextIds.UI_BATTLE_0280,stacks,stackLimit) : UiText.Format(UiTextIds.UI_BATTLE_0281,stacks));
                    int pct = (int)System.Math.Round(row.Ratio * stacks * 100.0, System.MidpointRounding.AwayFromZero);
                    string statLabel = GrowingModifierLabel(row.ModifierStat);
                    if (pct > 0 && !string.IsNullOrEmpty(statLabel))
                        fields.Add($"{statLabel}+{pct}%");
                }
            }
            else if (buff.Stacks > 0)
            {
                fields.Add(stackLimit > 1 ? UiText.Format(UiTextIds.UI_BATTLE_0280,buff.Stacks,stackLimit) : UiText.Format(UiTextIds.UI_BATTLE_0281,buff.Stacks));
            }
            return string.Join(" · ", fields);
        }

        public static string FormatUnitStatusBody(BattleActorState actor, BattleUnitStatusSummary summary,
            System.Func<uint, BuffTable> resolveBuff = null)
        {
            if (actor == null || summary == null) return string.Empty;
            var sb = new System.Text.StringBuilder(192);
            ulong hp = actor.Attributes?.Health ?? 0UL;
            ulong mp = actor.Attributes?.Mana ?? 0UL;
            sb.Append(UiText.Format(UiTextIds.UI_BATTLE_0282,hp,actor.MaxHealth,mp,actor.MaxMana));
            sb.Append(UiText.Format(UiTextIds.UI_BATTLE_0283,summary.TotalShieldCapacity));
            sb.Append(summary.IsCharging ? UiText.Format(UiTextIds.UI_BATTLE_0284,summary.ChargingSkillName) : UiText.Get(UiTextIds.UI_BATTLE_0285));
            if (summary.Buffs.Count == 0)
            {
                sb.Append(UiText.Get(UiTextIds.UI_BATTLE_0286));
                return sb.ToString();
            }
            sb.Append('\n');
            for (int i = 0; i < summary.Buffs.Count; i++)
            {
                var b = summary.Buffs[i];
                sb.Append($"\n· {b.SourceName}");
                string effects = FormatBuffEffects(b, resolveBuff);
                if (!string.IsNullOrEmpty(effects)) sb.Append($"  {effects}");
                if (b.RemainRounds > 0)
                {
                    sb.Append(UiText.Format(UiTextIds.UI_BATTLE_0287,b.RemainRounds));
                }
                else
                {
                    var row = (resolveBuff ?? BuffTableManager.Instance.FindById)(b.BuffTableId);
                    if (row != null && row.InfiniteDuration != 0) sb.Append(UiText.Get(UiTextIds.UI_BATTLE_0288));
                }
            }
            return sb.ToString();
        }

        private bool IsSelectingMirrorCopy => _pending == PendingKind.Skill && _pendingSkillId == TurnPlan.MirrorCopySkillId;

        private bool IsTargetable(BattleUnitView view)
        {
            if (view == null || _pending == PendingKind.None) return false;
            if (_pending == PendingKind.RecallPet) return CanRecallPet(FindActor(view.ActorId));
            if (_pending == PendingKind.Capture) return CanCapture(FindActor(view.ActorId));
            // 这里只过滤可见目标；最终施放资格和战斗规则仍由业务与服务端校验。
            if (_pending == PendingKind.Skill && !BattleTargetPresentation.AllowsConfiguredTarget(
                    SkillTableManager.Instance.FindById(_pendingSkillId), BuffTableManager.Instance.FindById,
                    _actingId, view.LastState))
                return false;
            var targetTeam = _pending == PendingKind.Attack || IsSelectingMirrorCopy ? "enemy" :
                _pending == PendingKind.Item ? BattleItemBagModel.TargetTeamAlly :
                _pending == PendingKind.Skill ? Skills.SkillUiRoot.FindPresentation(_pendingSkillId)?.targetTeam : null;
            bool allowDead = _pending == PendingKind.Skill &&
                Skills.SkillUiRoot.FindPresentation(_pendingSkillId)?.allowDeadTarget == true;
            return BattleTargetPresentation.AllowsTarget(targetTeam, _actingId, _myTeam,
                view.ActorId, view.TeamIndex, view.IsDead, view.Fled, allowDead);
        }

        private void RefreshTargetSelection()
        {
            if (!CanChooseAction())
            {
                ExitTargetMode();
                return;
            }
            // 同回合快照可能移除目标、使其阵亡或逃跑；旧选择不能继续确认。
            if (!_viewById.TryGetValue(_selectedTargetId, out var selected) || !IsTargetable(selected))
                _selectedTargetId = 0;
            // 临时断线只收起高亮与确认，保留本回合的选择，连接恢复后可以继续确认。
            bool ready = IsChannelReady();
            bool splashFocus = _pending == PendingKind.Skill && ready &&
                CoreGameplayLoopModels.IsSplashFocusApplicable(_state, BattleTargetPresentation.DirectDamageTargetCount(
                    SkillTableManager.Instance.FindById(_pendingSkillId), BuffTableManager.Instance.FindById,
                    FindMyActor()?.ActorType == eBattleActorType.BattleActorTypePet));
            foreach (var view in _views)
            {
                bool targetable = IsTargetable(view);
                view.SetHighlight(!ready || !targetable ? SlotHighlight.None :
                    view.ActorId == _selectedTargetId ? SlotHighlight.Selected : SlotHighlight.Targetable);
                if (ready && IsSelectingMirrorCopy && view.TeamIndex != _myTeam && view.LastState?.IsBoss == true)
                {
                    view.SetTargetFocusTag(UiText.Get(UiTextIds.UI_BATTLE_0289), false, showFocusIcon: false);
                }
                else if (splashFocus && targetable && view.TeamIndex != _myTeam)
                {
                    if (view.ActorId == _selectedTargetId)
                        view.SetTargetFocusTag(UiText.Get(UiTextIds.UI_BATTLE_0290), true);
                    else if (_selectedTargetId != 0UL)
                        view.SetTargetFocusTag(UiText.Get(UiTextIds.UI_BATTLE_0291), false);
                    else
                        view.SetTargetFocusTag(null, false);
                }
                else
                {
                    view.SetTargetFocusTag(null, false);
                }
            }
            _confirmButton.SetVisible(ready && _selectedTargetId != 0);
            if (_pending == PendingKind.Skill && _skillDetailCard != null)
            {
                if (!ready && _skillDetailCard.IsVisible)
                {
                    _skillDetailCard.Hide();
                    _skillDetailSuspendedByChannel = true;
                }
                else if (ready && _skillDetailSuspendedByChannel && _pendingSkillId != 0u)
                {
                    ShowSkillDetail(_pendingSkillId, isPassiveEntry: false, inTargetMode: true);
                }
            }
        }

        private void EnterTargetMode(string hint)
        {
            HideUnitStatusPopup();
            _selectedTargetId = 0;
            _targetHintText.text = hint ?? string.Empty;
            RefreshTargetSelection();
            bool returnsToList = BattleSkillPanelLogic.ResolveCancelReturnLayer(ToCancelOrigin(_pending)) != BattleCancelReturnLayer.CommandRing;
            _cancelButton.SetText(UiText.Get(returnsToList ? UiTextIds.UI_BATTLE_0111 : UiTextIds.COMMON_CANCEL));
            _cancelButton.SetVisible(true);
        }

        private static BattleCancelActionOrigin ToCancelOrigin(PendingKind pending) => pending switch
        {
            PendingKind.Attack => BattleCancelActionOrigin.Attack,
            PendingKind.Skill => BattleCancelActionOrigin.Skill,
            PendingKind.Item => BattleCancelActionOrigin.Item,
            PendingKind.Capture => BattleCancelActionOrigin.Capture,
            PendingKind.RecallPet => BattleCancelActionOrigin.RecallPet,
            _ => BattleCancelActionOrigin.None,
        };

        /// <summary>玩家主动点「取消 / 返回列表」：清除选目标状态并返回上一层（施法回技能列表、用道具回道具面板）。</summary>
        private void OnCancelActionClicked()
        {
            var origin = ToCancelOrigin(_pending);
            uint cancelledSkillId = _pendingSkillId;
            ExitTargetMode();
            if (!CanAct()) return;
            switch (BattleSkillPanelLogic.ResolveCancelReturnLayer(origin))
            {
                case BattleCancelReturnLayer.SkillPanel:
                    PopulateSkillPanel();
                    _skillPanel.gameObject.SetActive(true);
                    _skillPanel.SetAsLastSibling();
                    if (cancelledSkillId != 0u)
                        ShowSkillDetail(cancelledSkillId, isPassiveEntry: false, inTargetMode: false);
                    break;
                case BattleCancelReturnLayer.ItemPanel:
                    OpenItemBagPanel();
                    break;
            }
        }

        private void ExitTargetMode()
        {
            _pending = PendingKind.None;
            _pendingSkillId = 0;
            _pendingItemId = 0;
            _selectedTargetId = 0;
            _skillDetailSuspendedByChannel = false;
            _targetHintText.text = string.Empty;
            foreach (var view in _views)
            {
                view.SetHighlight(SlotHighlight.None);
                view.SetTargetFocusTag(null, false);
            }
            _confirmButton.SetVisible(false);
            _cancelButton.SetVisible(false);
            CloseSubPanels();
        }

        private void OnConfirmClicked()
        {
            if (_pending == PendingKind.None) return;
            RefreshTargetSelection();
            if (!CanAct() || _selectedTargetId == 0) return;
            BattleAction action;
            switch (_pending)
            {
                case PendingKind.RecallPet:
                    action = new BattleAction { ActionType = eBattleActionType.BattleActionRecallPet, TargetId = _selectedTargetId };
                    break;
                case PendingKind.Capture:
                    action = new BattleAction
                    {
                        ActionType = eBattleActionType.BattleActionCapture,
                        TargetId = _selectedTargetId,
                    };
                    break;
                case PendingKind.Attack:
                    action = new BattleAction
                    {
                        ActionType = eBattleActionType.BattleActionAttack,
                        TargetId = _selectedTargetId,
                    };
                    break;
                case PendingKind.Skill:
                    action = new BattleAction
                    {
                        ActionType = eBattleActionType.BattleActionSkill,
                        SkillTableId = _pendingSkillId,
                        TargetId = _selectedTargetId,
                    };
                    break;
                case PendingKind.Item:
                    action = new BattleAction
                    {
                        ActionType = eBattleActionType.BattleActionItem,
                        ItemTableId = _pendingItemId,
                        TargetId = _selectedTargetId,
                    };
                    break;
                default:
                    return;
            }
            Submit(action);
        }

        private void Submit(BattleAction action)
        {
            var client = _owner?.Client;
            if (client == null) { SetHint(UiText.Get(UiTextIds.UI_BATTLE_0057)); return; }
            // 只有请求真的发出才算本回合已提交。本地拒绝(直连未就绪 / 相位已变)时原因已由
            // BattleClient.OnError 弹出:不置 _submitted、保留目标选择,直连就绪后可直接再点确认
            // (置了就会一直显示「等待其他玩家」、按钮全灰,玩家再也出不了手,turn-based §22 D74)
            ulong actorId = _actingId;
            uint round = _lastRound;
            ulong battleId = _state?.BattleId ?? 0;
            _submittedActors.Add(actorId);
            if (!client.SubmitAction(action, actorId, success =>
            {
                if (_state?.BattleId != battleId || _lastRound != round) return;
                if (!success) _submittedActors.Remove(actorId);
                SelectNextActorIfNeeded();
                RefreshActionBar();
            }, round))
            {
                _submittedActors.Remove(actorId);
                RefreshActionBar();
                return;
            }
            ExitTargetMode();
            SelectNextActorIfNeeded();
            RefreshActionBar();
        }

        private bool CanAct() => CanChooseAction() && IsChannelReady();

        // 回合/本人状态失效应丢弃选择；连接暂不可用不改变玩家的本回合选择意图。
        private bool CanChooseAction()
        {
            if (IsReadOnly) return false;
            // 自动战斗中禁止手动出招(is_auto 单位不进 pending,提交会被服务端拒)
            var me = FindMyActor();
            return _phase == BattlePhase.WaitingAction && !_playing && !_submitted
                   && IsControlled(me) && !me.IsAuto && !me.IsDead && !me.Fled;
        }

        /// <summary>
        /// 本局战斗直连就绪(可以出手)。没有 BattleClient(QA 截图 / 演出台直接建屏)视为就绪,
        /// 保持这些离线路径的旧行为;BattleClient 无直连通道时自身也恒为就绪。
        /// </summary>
        private bool IsChannelReady()
        {
            var client = _owner?.Client;
            return client == null || client.IsBattleChannelReady;
        }

        /// <summary>本局直连已判定连不上(恢复预算用完,只有「重新连接」能再试)。没有 BattleClient 时恒为 false。</summary>
        private bool IsChannelFailed()
        {
            var client = _owner?.Client;
            return client != null && client.IsBattleChannelFailed;
        }

        /// <summary>
        /// 每帧同步直连提示:横幅档位按 <see cref="BattleHudLogic.DecideChannelBanner"/>;
        /// 就绪值与命令环上次刷新时不同则重刷命令环(置灰 / 解灰 + 底部提示)。观战不显示
        /// (观众的直连失败由 SpectateClient 以 OnError + 回 None 体现,观战屏随之关闭)。
        /// </summary>
        private void RefreshChannelState()
        {
            if (IsReadOnly)
            {
                ApplyChannelBanner(BattleChannelBanner.Hidden);
                return;
            }
            var client = _owner?.Client;
            bool ready = client == null || client.IsBattleChannelReady;
            bool failed = client != null && client.IsBattleChannelFailed;
            float now = Time.realtimeSinceStartup;
            if (ready) _notReadySince = -1f;
            else if (_notReadySince < 0f) _notReadySince = now;

            // 已出胜负:battle 在最后一回合帧之后正常关掉直连,不再需要它,不算「回合内」——不亮连接横幅。
            bool decided = client != null && client.IsBattleDecided;
            bool inBattle = !decided && (_phase == BattlePhase.WaitingAction || _phase == BattlePhase.Resolving);
            ApplyChannelBanner(BattleHudLogic.DecideChannelBanner(inBattle, ready, failed,
                ready ? 0f : now - _notReadySince));
            if (ready != _channelReadyShown || failed != _channelFailedShown) RefreshActionBar();
        }

        private void ApplyChannelBanner(BattleChannelBanner banner)
        {
            if (_channelBanner == null || banner == _bannerShown) return;
            _bannerShown = banner;
            bool visible = banner != BattleChannelBanner.Hidden;
            _channelBanner.gameObject.SetActive(visible);
            if (visible)
            {
                bool failed = banner == BattleChannelBanner.Failed;
                _channelBannerText.text = failed ? ChannelFailedBannerText : ChannelConnectingBannerText;
                _channelBannerText.color = failed ? BattleUiStyle.DamageText : BattleUiStyle.WarnText;
            }
            _reconnectButton.SetVisible(banner == BattleChannelBanner.Failed);
        }

        private void OnReconnectClicked()
        {
            var client = _owner?.Client;
            if (client == null) return;
            client.RetryBattleChannel();
            // 手动重连是玩家刚点的:连接中横幅立即出现(不走开局宽限期),给出「点了有反应」的反馈;
            // 结果由 BattleClient 回来 —— 就绪则横幅收起,再次失败则 IsBattleChannelFailed 置回、横幅回失败档。
            // 不另弹 toast:横幅已写「正在连接战斗服务器…」,同一句话出现两处只是噪音
            _notReadySince = Time.realtimeSinceStartup - BattleHudLogic.ChannelConnectingBannerDelaySeconds;
            RefreshChannelState();
        }

        // ── 回合播放 ────────────────────────────────────────

        /// <summary>
        /// 按 TurnPlan 播放回合表现(BattlePresenter 驱动),播完全量应用 state,再等「回合结束」走完才返回。
        /// 由 BattleUiRoot 以协程驱动;协程被 StopCoroutine 抢占后需再调 AbortPlayback 复位表现。
        ///
        /// 时间全听服务端的:战斗按出手次数给时间,之后停 3 秒,再开始收集指令。每次出手开始时按
        /// <see cref="PlaybackBudget.PaceSlot"/> 对一次表,所以各端播得一样快,演出也不占玩家下指令的时间。
        /// </summary>
        public IEnumerator CoPlayTurn(TurnResultS2C result)
            => CoPlayTurnInternal(result, fixedReplaySpeed: null);

        /// <summary>战报回放专用回合播放:没有服务端时间表,严格按玩家所选倍速播放。</summary>
        public IEnumerator CoPlayReplayTurn(TurnResultS2C result, float speedScale)
            => CoPlayTurnInternal(result, fixedReplaySpeed: speedScale);

        private IEnumerator CoPlayTurnInternal(TurnResultS2C result, float? fixedReplaySpeed)
        {
            if (result == null) yield break;
            // 抢占:上一回合若还在播,先复位
            if (_presenter.IsPlaying) _presenter.Abort();

            _playing = true;
            IsPresentingTurn = true;
            _playDone = false;
            _roundEndShown = false;
            // 终局回合没有下一回合的时间表(时刻全为 0),和回放一样原速播完就收
            bool live = !fixedReplaySpeed.HasValue && (result.State?.RoundEndStartMs ?? 0UL) != 0UL;
            if (live) SyncDeadlineFromState(result.State);
            else _roundEndStartMs = 0;
            ExitTargetMode();
            RefreshActionBar();
            _roundCounter.SetRound(result.RoundIndex, true, fixedReplaySpeed.HasValue ? UiText.Get(UiTextIds.UI_BATTLE_0292) : UiText.Get(UiTextIds.UI_BATTLE_0293), CurrentRoundLimit());

            var plan = TurnPlan.Build(result, _myTeam);
            _presenter.PreparePlan(plan);
            var order = BattleHudLogic.ResolveActionOrder(_state?.Actors, plan.ActionOrder);
            _orderBar.SetOrder(order, ResolveTile);
            _logPanel.Append(UiText.Format(UiTextIds.UI_BATTLE_0294,result.RoundIndex));
            for (int i = 0; i < result.Events.Count; i++)
            {
                var ev = result.Events[i];
                if (ev.EventType == eBattleEventType.BattleEventItem && ev.SourceId == _myId && _myId != 0UL)
                    ++_pvpItemsUsedThisBattle;
                if (ev.EventType != eBattleEventType.BattleEventSummonPet) continue;
                string summonPetName = null;
                if (result.State != null)
                {
                    for (int a = 0; a < result.State.Actors.Count; a++)
                    {
                        if (result.State.Actors[a].ActorId == ev.TargetId && !string.IsNullOrEmpty(result.State.Actors[a].Name))
                        {
                            summonPetName = result.State.Actors[a].Name;
                            break;
                        }
                    }
                }
                if (string.IsNullOrEmpty(summonPetName))
                {
                    summonPetName = UiText.Get(UiTextIds.UI_BATTLE_0295);
                }
                _logPanel.Append(UiText.Format(UiTextIds.UI_BATTLE_0296,ResolveName(ev.SourceId),summonPetName));
            }

            _pacedPlan = live ? plan : null;
            _presenter.SpeedScale = fixedReplaySpeed ?? 1f;
            _presenter.Play(plan);
            while (!_playDone)
            {
                // 该收集指令了还没播完(多半是刚从后台切回来):剩下的直接落终态
                if (live && ServerNowMs() >= _deadlineStartMs)
                {
                    _logPanel.Append(UiText.Get(UiTextIds.UI_BATTLE_0298));
                    _pacedPlan = null;
                    _presenter.Skip();
                }
                yield return null;
            }
            _pacedPlan = null;
            if (live) _presenter.SpeedScale = 1f;

            _orderBar.ResetHighlight();
            if (result.State != null) ApplyState(result.State);
            IsPresentingTurn = false;
            // 对手这时投降就不用等了
            while (live && _phase != BattlePhase.Ended && ServerNowMs() < _deadlineStartMs) yield return null;

            uint nextRound = result.State?.RoundIndex ?? result.RoundIndex;
            _roundCounter.SetRound(nextRound, nextRound != result.RoundIndex, roundLimit: CurrentRoundLimit());
            _playing = false;
            RefreshActionBar();
        }

        private void OnBeatStarted(Beat beat, int index)
        {
            _orderBar.Highlight(beat.ActorId);
            if (_pacedPlan == null) return;
            float? speed = PlaybackBudget.PaceSlot(_pacedPlan, index, ServerNowMs(), _roundEndStartMs, _deadlineStartMs);
            if (speed.HasValue) _presenter.SpeedScale = speed.Value;
        }

        /// <summary>回放中即时切换播放倍速。</summary>
        public void SetReplaySpeed(float speed)
        {
            if (!_replay) return;
            _presenter.SpeedScale = speed;
            _replaySpeedButton?.SetText($"{speed:0.#}x");
        }

        /// <summary>同步回放控制条文案与按钮可用态。</summary>
        public void UpdateReplayHud(string phaseText, string headerInfo, string hintText, float speed,
            bool paused, int currentRound, int recordedRounds, bool finished)
        {
            if (!_replay) return;
            if (_phaseText != null) _phaseText.text = phaseText ?? string.Empty;
            if (_spectateText != null && headerInfo != null) _spectateText.text = headerInfo;
            if (hintText != null) SetHint(hintText);
            _replayPauseButton?.SetText(paused ? UiText.Get(UiTextIds.UI_BATTLE_0299) : UiText.Get(UiTextIds.UI_BATTLE_0183));
            _replaySpeedButton?.SetText($"{speed:0.#}x");
            bool hasRounds = recordedRounds > 0;
            _replayPrevButton?.SetInteractable(hasRounds && (currentRound > 1 || finished));
            _replayPauseButton?.SetInteractable(hasRounds && !finished);
            _replayNextButton?.SetInteractable(hasRounds && currentRound < recordedRounds && !finished);
            _replaySkipButton?.SetInteractable(!finished);
            _replayJumpButton?.SetInteractable(hasRounds);
        }

        // ── 内部刷新 ────────────────────────────────────────

        private BattleTileInfo ResolveTile(ulong actorId)
        {
            var info = new BattleTileInfo { Name = ResolveName(actorId), IsSelf = actorId == _myId && _myId != 0 };
            var actor = FindActor(actorId);
            if (actor != null)
            {
                info.IsMine = actor.TeamIndex == _myTeam;
                bool monster = actor.ActorType == eBattleActorType.BattleActorTypeMonster && actor.CapturePetTableId == 0;
                info.Portrait = monster
                    ? BattleArtCatalog.LoadMonsterPortrait(actor.MonsterTableId)
                    : BattleArtCatalog.LoadPlayerPortrait(actor, playerId => AppBootstrap.Instance?.GameClient?.ResolveCharacterId(playerId));
            }
            else
            {
                info.Portrait = BattleArtCatalog.LoadPlayerPortrait(actorId);
            }
            return info;
        }

        private string ResolveName(ulong actorId)
        {
            var actor = FindActor(actorId);
            if (actor == null) return UiText.Format(UiTextIds.GAME_BATTLE_0089,actorId);
            if (actor.ActorType == eBattleActorType.BattleActorTypeMonster && actor.CapturePetTableId == 0 &&
                BattleArtCatalog.IsGenericMonsterName(actor.Name))
            {
                var trialName = BattleArtCatalog.ResolveMonsterDisplayName(actor.MonsterTableId);
                if (!string.IsNullOrEmpty(trialName)) return trialName;
            }
            if (!string.IsNullOrEmpty(actor.Name))
                return UiText.ResolveServerText(actor.Name, allowLocalizedToken: actor.ActorType != eBattleActorType.BattleActorTypePlayer);
            return actor.ActorType == eBattleActorType.BattleActorTypeMonster
                ? UiText.Format(UiTextIds.UI_BATTLE_0301,actor.MonsterTableId)
                : UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT,actor.ActorId);
        }

        private BattleActorState FindActor(ulong actorId)
        {
            if (_state == null) return null;
            foreach (var actor in _state.Actors)
            {
                if (actor.ActorId == actorId) return actor;
            }
            return null;
        }

        private void PopulateSkillPanel()
        {
            foreach (var row in _skillPanelRows)
            {
                if (row == null) continue;
                row.SetActive(false);
                UnityEngine.Object.Destroy(row);
            }
            _skillPanelRows.Clear();

            var me = FindMyActor();
            bool isPet = me?.ActorType == eBattleActorType.BattleActorTypePet;
            _petSkillLimitText.gameObject.SetActive(isPet);
            float viewportTop = isPet ? SkillPanelTitleBottom + 34f : 76f;
            float viewportHeight = SkillPanelListBottom - viewportTop;
            _skillViewport.anchoredPosition = new Vector2(24f, -viewportTop);
            _skillViewport.sizeDelta = new Vector2(852f, viewportHeight);
            _skillEmptyText.rectTransform.anchoredPosition = new Vector2(24f, -viewportTop);

            // 列表、分组与能否施放都来自战斗快照(skill_table_ids / runtime_skills / skill_block_reasons),这里只补显示元数据
            var entries = BattleSkillPanelLogic.BuildEntries(me, Skills.SkillUiRoot.FindPresentation);
            uint lastUsedSkillId = _owner?.Client?.GetLastUsedSkillId(_actingId) ?? 0u;
            float y = 0f;
            int column = 0;
            BattleSkillPanelLogic.Group? group = null;
            foreach (var entry in entries)
            {
                if (entry.Group != group)
                {
                    if (column > 0) { y += SkillPanelRowPitch; column = 0; }
                    group = entry.Group;
                    var header = QdaoUguiFactory.CreateText($"SkillGroup_{(int)entry.Group}", _skillContent,
                        4f, y, 844f, 32f, BattleSkillPanelLogic.GroupTitle(entry.Group), 22f, QdaoUguiTheme.StatusCream);
                    header.fontStyle = FontStyles.Bold;
                    header.raycastTarget = false;
                    _skillPanelRows.Add(header.gameObject);
                    y += 38f;
                }
                if (entry.Group == BattleSkillPanelLogic.Group.Passive)
                {
                    CreatePassiveSkillRow(entry.SkillId, y);
                    y += SkillPanelRowPitch;
                    continue;
                }
                CreateSkillButton(me, entry, column * 284f, y, lastUsedSkillId);
                if (++column == 3) { column = 0; y += SkillPanelRowPitch; }
            }
            if (column > 0) y += SkillPanelRowPitch;
            _skillContent.sizeDelta = new Vector2(852f, Mathf.Max(viewportHeight, y));
            _skillScroll.verticalNormalizedPosition = 1f;
            _skillEmptyText.gameObject.SetActive(entries.Count == 0);
        }

        private void CreateSkillButton(BattleActorState me, BattleSkillPanelLogic.Entry entry, float x, float y, uint lastUsedSkillId)
        {
            uint skillId = entry.SkillId;
            var definition = Skills.SkillUiRoot.FindPresentation(skillId);
            me.SkillCooldownRounds.TryGetValue(skillId, out uint cooldown);
            bool canUse = entry.Castable;
            bool isRuleBan = BattleSkillPanelLogic.IsRuleBan(entry.BlockReason);
            bool isLastUsed = !isRuleBan && lastUsedSkillId != 0u && skillId == lastUsedSkillId;
            var plateColor = isLastUsed ? BattleUiStyle.PveSizeSelectedPlate : BattleUiStyle.ButtonPlate;
            var button = BattleUiWidgets.CreateTextButton($"Skill_{skillId}", _skillContent, x, y, 270f, 88f,
                string.Empty, 24f, plateColor, BattleUiStyle.ButtonText);
            button.Label.gameObject.SetActive(false);
            BattleRoundCounter.ApplyNineSlice(button.Plate, "button_9slice");
            var icon = CreateSkillIcon(button.Rect, skillId, definition);
            if (isRuleBan)
            {
                icon.color = new Color(0.50f, 0.50f, 0.50f, 0.85f);
                var banStamp = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
                if (banStamp != null)
                {
                    var stampImg = QdaoUguiFactory.CreateImage("BannedStamp", icon.transform, 0f, 0f, 60f, 60f, banStamp, false);
                    stampImg.preserveAspect = true;
                }
            }
            if (MmorpgClient.Game.Season.SeasonModels.IsSeasonalSkill(skillId))
                SeasonV1UiArt.CreateSeasonCornerBadge(icon.transform, "SeasonCornerBadge", 38f, 2f, 20f);
            CreateSkillName(button.Rect, skillId, definition, 182f);
            if (isLastUsed)
            {
                var lastTag = QdaoUguiFactory.CreateText("LastUsed", button.Rect, 198f, 4f, 66f, 20f,
                    UiText.Get(UiTextIds.UI_BATTLE_0307), 13f, new Color(1f, 0.88f, 0.42f, 1f), TextAlignmentOptions.MidlineRight);
                lastTag.fontStyle = FontStyles.Bold;
                lastTag.raycastTarget = false;
            }
            var detail = !canUse ? BattleSkillPanelLogic.BlockReasonText(entry.BlockReason, cooldown) :
                definition == null ? UiText.Get(UiTextIds.UI_BATTLE_0308) : UiText.Format(UiTextIds.UI_BATTLE_0309,definition.KindLabel,definition.TargetLabel,definition.manaPercent * 100);
            var caption = QdaoUguiFactory.CreateText("Detail", button.Rect, 80f, 45f, 182f, 30f,
                detail, 18f, !canUse ? BattleUiStyle.WarnText : QdaoUguiTheme.Cream);
            caption.raycastTarget = false;
            // 不可施放技能仍保持可点击，点开即可查看完整技能介绍与服务端禁用原因（提交仍以服务端为准）。
            button.SetInteractable(true);
            button.Button.onClick.AddListener(() => OnSkillPicked(skillId));
            BattleFidelityArt.Button(button.Button);
            if (!canUse)
            {
                if (!isRuleBan) icon.color = new Color(0.58f, 0.58f, 0.58f, 0.90f);
                button.Plate.color = new Color(0.86f, 0.84f, 0.80f, 1f);
                caption.color = entry.BlockReason == eBattleSkillBlockReason.BattleSkillBlockCooldown
                    ? QdaoUguiTheme.Html("#92611D")
                    : SeasonEconomyUiArt.BattleArenaVermilion;
            }
            _skillPanelRows.Add(button.Rect.gameObject);
        }

        /// <summary>被动 / 条件追击 / 开场技能整行可点看详情，不可施放。</summary>
        private void CreatePassiveSkillRow(uint skillId, float y)
        {
            var definition = Skills.SkillUiRoot.FindPresentation(skillId);
            var row = BattleUiWidgets.CreatePanel($"Passive_{skillId}", _skillContent, 0f, y, 838f, 88f,
                BattleUiStyle.PanelBg, true);
            var rowButton = row.gameObject.AddComponent<Button>();
            rowButton.targetGraphic = row;
            rowButton.onClick.AddListener(() => OnPassiveSkillClicked(skillId));
            CreateSkillIcon(row.rectTransform, skillId, definition);
            CreateSkillName(row.rectTransform, skillId, definition, 748f);
            var description = QdaoUguiFactory.CreateText("Description", row.rectTransform, 80f, 40f, 748f, 44f,
                string.IsNullOrEmpty(definition?.description) ? UiText.Get(UiTextIds.UI_BATTLE_0310) : definition.description,
                17f, QdaoUguiTheme.StatusCream);
            description.raycastTarget = false;
            description.overflowMode = TextOverflowModes.Ellipsis;
            _skillPanelRows.Add(row.gameObject);
        }

        private static Sprite LoadSkillIconSprite(uint skillId, Skills.SkillDefinition definition) =>
            CharacterPetArt.Skill(skillId, 64) ??
            (definition == null ? null : QdaoUguiTheme.LoadSprite(definition.IconResource)) ??
            SeasonV1UiArt.LoadSkillIcon(skillId);

        private static Image CreateSkillIcon(RectTransform parent, uint skillId, Skills.SkillDefinition definition)
        {
            var iconSprite = LoadSkillIconSprite(skillId, definition);
            var icon = QdaoUguiFactory.CreateImage("Icon", parent, 10f, 14f, 60f, 60f,
                iconSprite != null ? iconSprite : QdaoRefreshArt.Load("round_badge_taiji"));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return icon;
        }

        private static void CreateSkillName(RectTransform parent, uint skillId, Skills.SkillDefinition definition, float width)
        {
            var skillName = QdaoUguiFactory.CreateText("Name", parent, 80f, 7f, width, 36f,
                definition?.name ?? UiText.Format(UiTextIds.GAME_BATTLE_0169,skillId), 24f, QdaoUguiTheme.Cream);
            skillName.raycastTarget = false;
            skillName.textWrappingMode = TextWrappingModes.NoWrap;
            skillName.overflowMode = TextOverflowModes.Ellipsis;
        }

        private void CloseSkillPanel()
        {
            _skillPanel.gameObject.SetActive(false);
            _skillDetailCard?.Hide();
        }

        private void CloseSubPanels()
        {
            _skillPanel.gameObject.SetActive(false);
            _itemBagPanel?.Hide();
            _skillDetailCard?.Hide();
        }

        private void RefreshPendingText()
        {
            if (_replay)
            {
                _pendingText.text = string.Empty;
                return;
            }
            // 观战没有本地相位,只要权威 pending 列表非空就展示
            bool show = _state != null && _state.PendingActorIds.Count > 0
                        && (_spectate || _phase == BattlePhase.WaitingAction);
            if (!show)
            {
                _pendingText.text = string.Empty;
                return;
            }
            var names = new List<string>();
            foreach (var actorId in _state.PendingActorIds) names.Add(ResolveName(actorId));
            _pendingText.text = UiText.Format(UiTextIds.UI_BATTLE_0317,string.Join(UiText.Get(UiTextIds.COMMON_LIST_SEPARATOR), names));
        }

        private void RefreshActionBar()
        {
            if (_pending != PendingKind.None) RefreshTargetSelection();
            bool inPrep = _prepState != null && _prepState.Active;
            // 观战 / 回放只读或战前变阵期:命令环整体隐藏
            _commandRing.SetVisible(!IsReadOnly && !inPrep);
            if (IsReadOnly || inPrep)
            {
                CloseSubPanels();
                _quickParryButton?.SetVisible(false);
                _surrenderButton?.SetVisible(false);
                if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
                if (_surrenderVoteStrip != null) _surrenderVoteStrip.gameObject.SetActive(false);
                if (inPrep)
                {
                    _channelReadyShown = IsChannelReady();
                    _channelFailedShown = IsChannelFailed();
                    RefreshPrepUi();
                }
                if (_spectate || inPrep) SetHint(string.Empty);
                return;
            }

            var me = FindMyActor();
            // 参战取 BattleClient 的权威值:SetAutoBattle 成功回执即切换,播回合期间屏上的旧帧不拖后腿
            var autoClient = _spectate ? null : _owner?.Client;
            bool myAuto = autoClient != null ? autoClient.IsMyActorAuto : me?.IsAuto == true;
            // 直连未就绪时出手按钮置灰(turn-based §22 D74);记下这次看到的值,Tick 据此判断要不要重刷
            bool channelReady = IsChannelReady();
            bool channelFailed = IsChannelFailed();
            _channelReadyShown = channelReady;
            _channelFailedShown = channelFailed;
            bool canAct = CanAct();
            // 一期规则:PVP 不可逃跑(客户端以「敌方含玩家」近似判定,见 open_issues)
            bool petCommand = me?.ActorType == eBattleActorType.BattleActorTypePet;
            bool canFlee = IsPveBattle() && !petCommand;
            // 「自动」不受已提交/播放中限制:战斗内随时可切(播放中切换下回合生效)
            bool inRound = _phase == BattlePhase.WaitingAction || _phase == BattlePhase.Resolving;
            bool autoInteractable = inRound && HasCommandedUnitInBattle();

            _commandRing.SetAutoMode(myAuto);
            RefreshAutoCommandNames(autoClient?.State ?? _state);
            _commandRing.SetState(canAct, canFlee, autoInteractable, myAuto, HasCaptureTarget(), !petCommand, FindRecallablePet() != null);
            _commandRing.SetAutoKeysInteractable(true);
            RefreshQuickParryUi(channelReady);
            RefreshSurrenderUi();
            RefreshSummonUi();

            if (me == null) SetHint(string.Empty);
            else if (me.IsDead) SetHint(UiText.Get(UiTextIds.UI_BATTLE_0318));
            else if (me.Fled) SetHint(UiText.Get(UiTextIds.UI_BATTLE_0319));
            else if (myAuto) SetHint(UiText.Get(UiTextIds.UI_BATTLE_0320));
            else if (_playing) SetHint(RoundPhaseText);
            // 排在「已提交」之前:已提交但直连断了,回合结果也要等重连后补拉才到,连接状态更要紧
            else if (!channelReady && _phase == BattlePhase.WaitingAction)
                SetHint(channelFailed ? ChannelFailedHintText : BattleClient.BattleChannelConnectingText);
            else if (_submitted && _phase == BattlePhase.WaitingAction) SetHint(UiText.Get(UiTextIds.UI_BATTLE_0321));
            else if (_phase == BattlePhase.WaitingAction)
                SetHint(UiText.Format(UiTextIds.UI_BATTLE_0322,ResolveName(_actingId)) +
                    (petCommand ? UiText.Get(UiTextIds.UI_BATTLE_0323) : RecallWaitHint() + (canFlee ? "" : UiText.Get(UiTextIds.UI_BATTLE_0324))));
            else SetHint(string.Empty);
        }

        public void OnSurrenderVoteChanged(BattleSurrenderVoteState vote)
        {
            _surrenderRequestPending = false;
            RefreshSurrenderUi();
        }

        public void OnBattlePrepChanged(BattlePrepState prep)
        {
            _prepState = prep != null && prep.Active ? prep.Clone() : null;
            if (_prepState == null) _prepRequestPending = false;
            RefreshActionBar();
            RefreshPrepUi();
            RefreshBanStrip(_state);
            RefreshTacticalPingBar();
        }

        public void OnTeamPingsChanged(IReadOnlyList<BattleTacticalPing> pings)
        {
            RefreshUnitTacticalPings(pings);
        }

        private void OnPingButtonClicked(BattlePingKind kind)
        {
            if (IsReadOnly || _owner?.Client == null) return;
            _armedPingKind = _armedPingKind == kind ? BattlePingKind.BattlePingUnspecified : kind;
            RefreshTacticalPingBar();
        }

        private void OnPingMuteClicked()
        {
            if (_owner?.Client == null) return;
            _owner.Client.TeamPingsMuted = !_owner.Client.TeamPingsMuted;
            RefreshTacticalPingBar();
            RefreshUnitTacticalPings(_owner.Client.CurrentTeamPings);
        }

        private void RefreshTacticalPingBar()
        {
            if (_pingBarRoot == null) return;
            int myTeamPlayers = 0;
            if (_state != null)
            {
                for (int i = 0; i < _state.Actors.Count; i++)
                {
                    var a = _state.Actors[i];
                    if (a != null && a.ActorType == eBattleActorType.BattleActorTypePlayer && a.TeamIndex == _myTeam)
                        myTeamPlayers++;
                }
            }
            bool prepBlocking = _prepState != null && _prepState.Active;
            bool show = !IsReadOnly && !prepBlocking && _state != null && _state.Outcome == eBattleOutcome.BattleOutcomeOngoing && myTeamPlayers >= 2;
            _pingBarRoot.gameObject.SetActive(show);
            if (!show)
            {
                _armedPingKind = BattlePingKind.BattlePingUnspecified;
                return;
            }
            var kinds = new[]
            {
                BattlePingKind.BattlePingFocus,
                BattlePingKind.BattlePingControl,
                BattlePingKind.BattlePingProtect,
                BattlePingKind.BattlePingDispel,
            };
            for (int i = 0; i < _pingKindButtons.Length; i++)
            {
                if (_pingKindButtons[i] == null) continue;
                bool armed = _armedPingKind == kinds[i];
                _pingKindButtons[i].Plate.color = _hasPingBarArt
                    ? (armed ? new Color(0.85f, 0.56f, 0.16f, 0.45f) : Color.clear)
                    : (armed ? SeasonEconomyUiArt.BattleArenaVermilion : SeasonEconomyUiArt.BattleArenaJade);
            }
            bool muted = _owner?.Client?.TeamPingsMuted == true;
            if (_pingMuteButton != null)
            {
                _pingMuteButton.Label.text = muted ? UiText.Get(UiTextIds.UI_BATTLE_0325) : UiText.Get(UiTextIds.UI_BATTLE_0219);
                _pingMuteButton.Label.color = (_hasPingBarArt && !muted)
                    ? SeasonEconomyUiArt.BattleArenaInk
                    : QdaoUguiTheme.Cream;
                _pingMuteButton.Plate.color = muted
                    ? SeasonEconomyUiArt.BattleArenaAmber
                    : (_hasPingBarArt ? SeasonEconomyUiArt.BattleArenaPaper : SeasonEconomyUiArt.BattleArenaDisabled);
            }
            if (_pingArmedHint != null)
            {
                bool hasArmed = _armedPingKind != BattlePingKind.BattlePingUnspecified;
                _pingArmedHint.gameObject.SetActive(hasArmed);
                if (hasArmed)
                    _pingArmedHint.text = UiText.Format(UiTextIds.UI_BATTLE_0326,RankedFormatting.PingDisplayName(_armedPingKind));
            }
        }

        private void RefreshUnitTacticalPings(IReadOnlyList<BattleTacticalPing> pings)
        {
            for (int i = 0; i < _views.Count; i++)
                _views[i].SetTacticalPing(BattlePingKind.BattlePingUnspecified);
            if (IsReadOnly || _owner?.Client?.TeamPingsMuted == true || pings == null) return;
            for (int i = 0; i < pings.Count; i++)
            {
                var p = pings[i];
                if (p == null || p.TargetActorId == 0) continue;
                if (_viewById.TryGetValue(p.TargetActorId, out var view))
                    view.SetTacticalPing(p.Kind);
            }
        }

        private void RefreshWinStreakBanner(BattleStateS2C state)
        {
            if (_winStreakBanner == null || _winStreakBannerText == null) return;
            bool inIntro = state != null && state.Outcome == eBattleOutcome.BattleOutcomeOngoing
                && ((state.PrepState != null && state.PrepState.Active) || state.RoundIndex <= 1u);
            if (!inIntro)
            {
                _winStreakBanner.gameObject.SetActive(false);
                return;
            }
            uint bestAlly = 0u;
            uint bestEnemy = 0u;
            for (int i = 0; i < state.Actors.Count; i++)
            {
                var a = state.Actors[i];
                if (a == null || a.ActorType != eBattleActorType.BattleActorTypePlayer || a.WinStreak < 3u) continue;
                if (a.TeamIndex == _myTeam)
                {
                    if (a.WinStreak > bestAlly) bestAlly = a.WinStreak;
                }
                else
                {
                    if (a.WinStreak > bestEnemy) bestEnemy = a.WinStreak;
                }
            }
            if (bestEnemy >= 3u)
            {
                _winStreakBannerText.text = UiText.Format(UiTextIds.UI_BATTLE_0327,RankedFormatting.WinStreakBannerText(bestEnemy));
                _winStreakBanner.gameObject.SetActive(true);
            }
            else if (bestAlly >= 3u)
            {
                _winStreakBannerText.text = UiText.Format(UiTextIds.UI_BATTLE_0328,RankedFormatting.WinStreakBannerText(bestAlly));
                _winStreakBanner.gameObject.SetActive(true);
            }
            else
            {
                _winStreakBanner.gameObject.SetActive(false);
            }
        }

        private void RefreshPrepUi()
        {
            if (_prepPanel == null) return;
            bool prepActive = _prepState != null && _prepState.Active;
            bool hasSkillClone = BattleSkillBanModels.HasSkillClonePrep(_prepState);
            bool hasSkillBan = !hasSkillClone && prepActive && _prepState.SkillBanSlotsPerTeam > 0u && _prepState.BanCandidateSkillIds.Count > 0;
            if (_spectatorPrepBanner != null)
            {
                _spectatorPrepBanner.gameObject.SetActive(_spectate && prepActive);
                if (_spectatorPrepText != null)
                {
                    _spectatorPrepText.text = hasSkillClone
                        ? UiText.Get(UiTextIds.UI_BATTLE_0530)
                        : ((prepActive && _prepState.SkillBanSlotsPerTeam > 0u) ? UiText.Get(UiTextIds.UI_BATTLE_0329) : UiText.Get(UiTextIds.UI_BATTLE_0218));
                }
            }

            bool show = !IsReadOnly && prepActive;
            if (!show)
            {
                _prepExpiredShown = false;
                if (_prepBanPanel != null) _prepBanPanel.gameObject.SetActive(false);
                if (_prepPanelWasVisible && _prepPanel.gameObject.activeSelf)
                {
                    _prepPanelWasVisible = false;
                    StartPrepExitAnimation();
                }
                else
                {
                    _prepPanelWasVisible = false;
                    _prepPanel.gameObject.SetActive(false);
                }
                return;
            }

            RealtimeTween.Kill(_prepPanel.gameObject);
            _prepPanel.anchoredPosition = new Vector2(PrepPanelRect.x, -PrepPanelRect.y);
            if (_prepCanvasGroup != null)
            {
                _prepCanvasGroup.alpha = 1f;
                _prepCanvasGroup.interactable = true;
                _prepCanvasGroup.blocksRaycasts = true;
            }
            if (!_prepPanelWasVisible)
            {
                _prepPanelWasVisible = true;
                _prepPulseOriginTime = Time.unscaledTime;
            }
            _prepPanel.gameObject.SetActive(true);
            _prepPanel.SetAsLastSibling();

            var selfState = FindPrepPlayerState(_prepState, _myId);
            uint selectedSeal = selfState?.SelectedSealId ?? 0u;
            ulong selectedPet = selfState?.SelectedPetId ?? 0ul;
            bool locked = selfState?.Ready == true;
            bool channelReady = IsChannelReady();
            long remainMs = (long)_prepState.DeadlineMs - ServerNowMs();
            float totalMs = System.Math.Max(1000f, (_prepState.DurationSeconds > 0 ? _prepState.DurationSeconds : 15u) * 1000f);
            int sec = remainMs > 0 ? (int)((remainMs + 999L) / 1000L) : 0;
            float ratio = remainMs > 0 ? Mathf.Clamp01(remainMs / totalMs) : 0f;
            bool expired = _prepState.DeadlineMs != 0 && remainMs <= 0;
            _prepExpiredShown = expired;
            bool canEdit = channelReady && !locked && !expired && !_prepRequestPending;

            // 1. 赛季印临场切换（至多 4 枚，d129182 深玉底米白字选中态 + 象牙纸面常态）
            var sealNormalSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-seal-normal");
            var sealSelectedSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-seal-selected");
            Color selectedCream = QdaoUguiTheme.Html("#FFF3D9");
            Color selectedTagGold = QdaoUguiTheme.Html("#F1E5BD");
            Color sealNormalInk = QdaoUguiTheme.Html("#172D20");
            int sealCount = _prepState.SelfAvailableSeals.Count;
            if (_prepSealEmptyText != null) _prepSealEmptyText.gameObject.SetActive(sealCount == 0);
            for (int i = 0; i < _prepSealSlots.Length; i++)
            {
                var slot = _prepSealSlots[i];
                if (i < sealCount)
                {
                    var opt = _prepState.SelfAvailableSeals[i];
                    _prepSealIds[i] = opt.SealId;
                    bool active = opt.SealId == selectedSeal;
                    SeasonEconomyUiArt.ApplyFixedControlSprite(slot.Button.Plate,
                        active ? sealSelectedSprite : sealNormalSprite,
                        active ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);
                    if (!canEdit)
                        slot.Button.Plate.color = locked ? new Color(0.88f, 0.90f, 0.87f, 0.90f) : new Color(0.82f, 0.84f, 0.82f, 0.78f);
                    var sealIcon = SeasonEconomyUiArt.LoadBattleArenaSealIcon(opt.SealId);
                    slot.Icon.sprite = sealIcon;
                    slot.Icon.gameObject.SetActive(sealIcon != null);
                    slot.FallbackPlaque.gameObject.SetActive(sealIcon == null);
                    slot.NameText.text = opt.Name;
                    slot.NameText.color = active ? selectedCream
                        : !canEdit ? SeasonEconomyUiArt.BattleArenaDisabled : sealNormalInk;
                    slot.TagText.text = PrepSealTag(opt.EffectId);
                    slot.TagText.rectTransform.anchoredPosition = new Vector2(active ? 236f : 272f, -19f);
                    slot.TagText.rectTransform.sizeDelta = new Vector2(active ? 116f : 136f, 26f);
                    slot.TagText.color = active ? selectedTagGold
                        : !canEdit ? SeasonEconomyUiArt.BattleArenaDisabled : PrepSealTagColor(opt.EffectId);
                    if (slot.SelectedStamp != null) slot.SelectedStamp.gameObject.SetActive(active);
                    slot.Button.SetInteractable(canEdit && !active);
                    slot.Button.SetVisible(true);
                }
                else
                {
                    _prepSealIds[i] = 0u;
                    slot.Button.SetVisible(false);
                }
            }

            // 2. 首发灵宠临场切换（至多 6 只，d129182 深玉底米白字选中态；缺头像显示中性「灵」玉符，严禁借别宠肖像）
            var petNormalSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-pet-normal");
            var petSelectedSprite = SeasonEconomyUiArt.LoadRankedV3PrepControl("prep-pet-selected");
            Color petSelectedName = QdaoUguiTheme.Html("#FFF4DC");
            Color petSelectedLvl = QdaoUguiTheme.Html("#EADFBE");
            Color petSelectedStats = QdaoUguiTheme.Html("#FFF1CD");
            Color petNormalName = QdaoUguiTheme.Html("#173522");
            Color petNormalLvl = QdaoUguiTheme.Html("#765C3E");
            Color petNormalStats = QdaoUguiTheme.Html("#182C20");
            int petCount = _prepState.SelfAvailablePets.Count;
            bool showPetButtons = petCount > 1 || (petCount == 1 && selectedPet == 0ul);
            if (_prepPetEmptyText != null) _prepPetEmptyText.gameObject.SetActive(!showPetButtons);
            for (int i = 0; i < _prepPetSlots.Length; i++)
            {
                var slot = _prepPetSlots[i];
                if (showPetButtons && i < petCount)
                {
                    var opt = _prepState.SelfAvailablePets[i];
                    _prepPetIds[i] = opt.PetId;
                    bool active = opt.PetId == selectedPet;
                    SeasonEconomyUiArt.ApplyFixedControlSprite(slot.Button.Plate,
                        active ? petSelectedSprite : petNormalSprite,
                        active ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);
                    if (!canEdit)
                        slot.Button.Plate.color = locked ? new Color(0.88f, 0.90f, 0.87f, 0.90f) : new Color(0.82f, 0.84f, 0.82f, 0.78f);
                    var petEntry = QdaoPetCatalog.Resolve(opt.PetTableId);
                    var portrait = petEntry != null ? QdaoPetCatalog.LoadPortrait(petEntry.id) : null;
                    slot.Portrait.sprite = portrait;
                    slot.Portrait.gameObject.SetActive(portrait != null);
                    slot.FallbackPlaque.gameObject.SetActive(portrait == null);
                    slot.NameText.text = opt.DisplayName;
                    slot.NameText.color = active ? petSelectedName
                        : !canEdit ? SeasonEconomyUiArt.BattleArenaDisabled : petNormalName;
                    slot.LevelText.text = $"Lv.{opt.Level}";
                    slot.LevelText.color = active ? petSelectedLvl : petNormalLvl;
                    slot.StatsText.text = UiText.Format(UiTextIds.UI_BATTLE_0330,opt.Speed,opt.MaxHealth);
                    slot.StatsText.color = active ? petSelectedStats
                        : !canEdit ? SeasonEconomyUiArt.BattleArenaDisabled : petNormalStats;
                    if (slot.SelectedCheck != null) slot.SelectedCheck.gameObject.SetActive(active);
                    slot.Button.SetInteractable(canEdit && !active);
                    slot.Button.SetVisible(true);
                }
                else
                {
                    _prepPetIds[i] = 0ul;
                    slot.Button.SetVisible(false);
                }
            }

            // 3. 敌方公开初阵速览（仅读公开初阵单位，绝不推测或读取敌方变阵选择）
            if (_prepEnemySummaryText != null)
            {
                var enemies = new List<string>();
                if (_state != null)
                {
                    foreach (var actor in _state.Actors)
                    {
                        if (actor == null || actor.TeamIndex == _myTeam) continue;
                        string roleTag = actor.ActorType == eBattleActorType.BattleActorTypePet ? UiText.Get(UiTextIds.UI_BATTLE_0070) : UiText.Get(UiTextIds.UI_BATTLE_0331);
                        string enemyName = UiText.ResolveServerText(actor.Name, allowLocalizedToken: actor.ActorType != eBattleActorType.BattleActorTypePlayer);
                        enemies.Add($"{roleTag}{enemyName} Lv.{actor.Level}");
                    }
                }
                _prepEnemySummaryText.text = enemies.Count > 0 ? string.Join("  ·  ", enemies) : UiText.Get(UiTextIds.UI_BATTLE_0332);
            }

            // 3b. 论剑 V6 宿敌交手标签（仅展示本人视角的敌方宿敌，优先可雪耻目标，避免遮挡敌方初阵文字）
            if (_prepRivalryTagRoot != null && _prepRivalryTagText != null)
            {
                RankedRivalryEncounter topRival = null;
                if (_prepState != null && _prepState.SelfRivalries.Count > 0)
                {
                    for (int i = 0; i < _prepState.SelfRivalries.Count; i++)
                    {
                        var r = _prepState.SelfRivalries[i];
                        if (r == null || (r.Wins + r.Losses) == 0u) continue;
                        if (topRival == null
                            || (r.RevengeTarget && !topRival.RevengeTarget)
                            || (r.RevengeTarget == topRival.RevengeTarget && (r.Wins + r.Losses) > (topRival.Wins + topRival.Losses)))
                        {
                            topRival = r;
                        }
                    }
                }
                string rivalLabel = RankedFormatting.PrepRivalryTagText(topRival);
                bool showRival = !string.IsNullOrEmpty(rivalLabel);
                _prepRivalryTagRoot.gameObject.SetActive(showRival);
                if (showRival)
                {
                    _prepRivalryTagText.text = rivalLabel;
                    if (_prepRivalryHasArt)
                    {
                        _prepRivalryTagText.color = topRival != null && topRival.RevengeTarget
                            ? SeasonEconomyUiArt.BattleArenaVermilion
                            : SeasonEconomyUiArt.BattleArenaInk;
                    }
                }
                if (_prepEnemySummaryText != null)
                {
                    var rt = _prepEnemySummaryText.rectTransform;
                    rt.sizeDelta = new Vector2(showRival ? 1108f : 1380f, rt.sizeDelta.y);
                }
            }

            // 4. 己方同队横向协同条 + 锁定统计竖丸（仅统计 TeamStates）
            RebuildPrepTeamChips();

            // 5. 状态提示、三态帮会锁定主按钮与倒计时
            if (_prepLockHintText != null)
            {
                if (!channelReady)
                {
                    _prepLockHintText.text = UiText.Get(UiTextIds.UI_BATTLE_0239);
                    _prepLockHintText.color = QdaoUguiTheme.Html("#A73E2B");
                }
                else if (locked)
                {
                    _prepLockHintText.text = UiText.Get(UiTextIds.UI_BATTLE_0333);
                    _prepLockHintText.color = QdaoUguiTheme.Html("#3B7045");
                }
                else if (expired)
                {
                    _prepLockHintText.text = UiText.Get(UiTextIds.UI_BATTLE_0334);
                    _prepLockHintText.color = SeasonEconomyUiArt.BattleArenaAmber;
                }
                else if (_prepRequestPending)
                {
                    _prepLockHintText.text = UiText.Get(UiTextIds.UI_BATTLE_0335);
                    _prepLockHintText.color = QdaoUguiTheme.Html("#235E42");
                }
                else
                {
                    _prepLockHintText.text = UiText.Get(UiTextIds.UI_BATTLE_0208);
                    _prepLockHintText.color = QdaoUguiTheme.Html("#735A36");
                }
            }
            if (_prepLockButton != null)
            {
                var lockSprite = locked
                    ? SeasonEconomyUiArt.LoadRankedV3PrepControl("lock-button-locked")
                    : canEdit
                        ? SeasonEconomyUiArt.LoadRankedV3PrepControl("lock-button-normal")
                        : SeasonEconomyUiArt.LoadRankedV3PrepControl("lock-button-disabled");
                if (lockSprite != null)
                    SeasonEconomyUiArt.ApplyFixedControlSprite(_prepLockButton.Plate, lockSprite, SeasonEconomyUiArt.BattleArenaJade);
                _prepLockButton.SetText(locked ? UiText.Get(UiTextIds.UI_BATTLE_0336) : _prepRequestPending ? UiText.Get(UiTextIds.UI_BATTLE_0337) : UiText.Get(UiTextIds.UI_BATTLE_0209));
                _prepLockButton.Label.fontSize = locked ? 24f : 32f;
                _prepLockButton.Label.color = locked || canEdit ? QdaoUguiTheme.Html("#FFF3D4") : QdaoUguiTheme.Html("#F2EFE6");
                _prepLockButton.SetInteractable(canEdit);
            }
            if (_prepTitleText != null)
            {
                bool hasLoadoutChoices = _prepState.SelfAvailableSeals.Count > 0 || _prepState.SelfAvailablePets.Count > 0;
                _prepTitleText.text = hasSkillClone
                    ? UiText.Format(UiTextIds.UI_BATTLE_0531, BattleSkillBanModels.SkillCloneRuleTitle(_prepState.SkillCloneRule))
                    : hasSkillBan
                        ? (hasLoadoutChoices ? UiText.Get(UiTextIds.UI_BATTLE_0338) : UiText.Get(UiTextIds.UI_BATTLE_0339))
                        : UiText.Get(UiTextIds.UI_BATTLE_0193);
            }
            if (hasSkillBan && canEdit && selfState != null
                && selfState.NominatedBanSkillIds.Count == 0 && selfState.NominatedProtectSkillId == 0u
                && _state != null && _state.BattleId != 0ul && _prepBanPrefilledBattleId != _state.BattleId)
            {
                _prepBanPrefilledBattleId = _state.BattleId;
                var saved = BattleSkillBanModels.PreferenceStore.LoadFiltered(
                    _myId, _prepState.BanCandidateSkillIds, _prepState.SkillBanSlotsPerTeam);
                uint savedProtect = _prepState.SkillProtectSlotsPerTeam > 0u
                    ? BattleSkillBanModels.PreferenceStore.LoadProtectedFiltered(
                        _myId, _prepState.BanCandidateSkillIds, saved)
                    : 0u;
                if (saved.Count > 0 || savedProtect != 0u)
                {
                    SendPrepBanAndProtectUpdate(saved.Count > 0, saved, savedProtect != 0u, savedProtect);
                    return;
                }
            }
            RefreshPrepBanUi();
            UpdatePrepCountdownLabel(sec, ratio);
        }

        private static BanRevealSlotView CreateBanRevealSlot(
            RectTransform parent, string name, float x, bool isProtectSlot,
            Sprite emptyBanSprite, Sprite emptyProtectSprite, Sprite stampSprite, Sprite protectBadgeSprite)
        {
            var slotRoot = QdaoUguiFactory.CreateRect(name, parent, x, 68f, 64f, 108f);
            float iconPad = isProtectSlot ? 14f : 10f;
            float iconSize = isProtectSlot ? 36f : 44f;
            var icon = QdaoUguiFactory.CreateImage("Icon", slotRoot, iconPad, isProtectSlot ? 16f : iconPad, iconSize, iconSize, null, false);
            icon.preserveAspect = true;
            icon.gameObject.SetActive(false);
            var frame = QdaoUguiFactory.CreateImage("Frame", slotRoot, 0f, 0f, 64f, 64f,
                isProtectSlot ? emptyProtectSprite : emptyBanSprite, false);
            frame.type = Image.Type.Simple;
            frame.color = Color.white;
            var overlay = QdaoUguiFactory.CreateImage("Overlay", slotRoot,
                isProtectSlot ? 36f : 12f, isProtectSlot ? 36f : 12f,
                isProtectSlot ? 28f : 40f, isProtectSlot ? 28f : 40f,
                isProtectSlot ? protectBadgeSprite : stampSprite, false);
            overlay.preserveAspect = true;
            overlay.gameObject.SetActive(false);
            var nameTxt = QdaoUguiFactory.CreateText("Name", slotRoot, -4f, 70f, 72f, 36f,
                string.Empty, 13f, QdaoUguiTheme.Html("#172D20"), TextAlignmentOptions.Top);
            nameTxt.enableAutoSizing = true;
            nameTxt.fontSizeMin = 10f;
            nameTxt.fontSizeMax = 13f;
            nameTxt.overflowMode = TextOverflowModes.Ellipsis;
            nameTxt.raycastTarget = false;
            return new BanRevealSlotView { Frame = frame, Icon = icon, Overlay = overlay, NameText = nameTxt };
        }

        private void TogglePrepProtectMode()
        {
            if (_prepState == null || BattleSkillBanModels.HasSkillClonePrep(_prepState) || _prepState.SkillProtectSlotsPerTeam == 0u) return;
            _prepProtectMode = !_prepProtectMode;
            RefreshPrepBanUi();
        }

        private Sprite LoadSkillIconForBan(uint skillId)
        {
            var def = Skills.SkillUiRoot.FindPresentation(skillId);
            return CharacterPetArt.Skill(skillId, 64)
                ?? (def == null ? null : QdaoUguiTheme.LoadSprite(def.IconResource))
                ?? SeasonV1UiArt.LoadSkillIcon(skillId)
                ?? QdaoRefreshArt.Load("round_badge_taiji");
        }

        private void ClearPrepBanCards()
        {
            for (int i = 0; i < _prepBanCards.Count; i++)
            {
                if (_prepBanCards[i] != null) UnityEngine.Object.Destroy(_prepBanCards[i]);
            }
            _prepBanCards.Clear();
        }

        private void RefreshPrepBanUi()
        {
            if (_prepBanPanel == null) return;
            bool hasSkillClone = !IsReadOnly && BattleSkillBanModels.HasSkillClonePrep(_prepState);
            bool hasSkillBan = !IsReadOnly && !hasSkillClone && _prepState != null && _prepState.Active
                && _prepState.SkillBanSlotsPerTeam > 0u && _prepState.BanCandidateSkillIds.Count > 0;
            bool show = hasSkillClone || hasSkillBan;
            _prepBanPanel.gameObject.SetActive(show);
            if (!show)
            {
                ClearPrepBanCards();
                return;
            }
            _prepBanPanel.SetAsLastSibling();

            if (hasSkillClone)
            {
                RefreshPrepSkillCloneUi();
                return;
            }

            if (_prepBanTitleText != null)
                _prepBanTitleText.text = UiText.Get(UiTextIds.UI_BATTLE_0210);
            for (int i = 0; i < _prepBanSlots.Length; i++)
                _prepBanSlots[i].Frame.transform.parent.gameObject.SetActive(true);

            var selfState = FindPrepPlayerState(_prepState, _myId);
            bool locked = selfState?.Ready == true;
            long remainMs = (long)_prepState.DeadlineMs - ServerNowMs();
            bool expired = _prepState.DeadlineMs != 0 && remainMs <= 0;
            bool canEdit = IsChannelReady() && !locked && !expired && !_prepRequestPending;
            uint maxSlots = _prepState.SkillBanSlotsPerTeam;
            bool hasProtect = _prepState.SkillProtectSlotsPerTeam > 0u;
            if (!hasProtect) _prepProtectMode = false;

            var effectiveBans = _prepState.TeamEffectiveBanSkillIds;
            uint effectiveProtect = hasProtect ? _prepState.TeamEffectiveProtectedSkillId : 0u;
            var emptySlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_empty");
            var filledSlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_filled");
            var emptyProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_empty");
            var filledProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_filled");
            var stampSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
            var protectBadgeSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_protected_badge");
            var teammateTagSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_teammate_equipped_tag");
            for (int i = 0; i < _prepBanSlots.Length; i++)
            {
                var slot = _prepBanSlots[i];
                uint sid = i < effectiveBans.Count ? effectiveBans[i] : 0u;
                bool filled = sid != 0u;
                slot.Frame.sprite = filled ? (filledSlotSprite ?? emptySlotSprite) : emptySlotSprite;
                slot.Frame.color = slot.Frame.sprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJadeLight;
                slot.SkillIcon.gameObject.SetActive(filled);
                if (filled) slot.SkillIcon.sprite = LoadSkillIconForBan(sid);
                slot.Stamp.gameObject.SetActive(filled && stampSprite != null);
                slot.NameText.text = filled ? BattleSkillBanModels.ResolveSkillName(sid) : UiText.Get(UiTextIds.UI_BATTLE_0340);
            }

            if (_prepProtectSlotRoot != null && _prepProtectSlot != null)
            {
                _prepProtectSlotRoot.gameObject.SetActive(hasProtect);
                if (hasProtect)
                {
                    bool pFilled = effectiveProtect != 0u;
                    _prepProtectSlot.Frame.sprite = pFilled ? (filledProtectSprite ?? emptyProtectSprite) : emptyProtectSprite;
                    _prepProtectSlot.Frame.color = _prepProtectMode
                        ? new Color(0.92f, 1f, 0.94f, 1f)
                        : (_prepProtectSlot.Frame.sprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJade);
                    _prepProtectSlot.SkillIcon.gameObject.SetActive(pFilled);
                    if (pFilled) _prepProtectSlot.SkillIcon.sprite = LoadSkillIconForBan(effectiveProtect);
                    _prepProtectSlot.Stamp.gameObject.SetActive(pFilled && protectBadgeSprite != null);
                    _prepProtectSlot.NameText.text = pFilled
                        ? BattleSkillBanModels.ResolveSkillName(effectiveProtect)
                        : (_prepProtectMode ? UiText.Get(UiTextIds.UI_BATTLE_0341) : UiText.Get(UiTextIds.UI_BATTLE_0212));
                }
            }

            int selfCount = selfState?.NominatedBanSkillIds.Count ?? 0;
            uint selfProtect = selfState?.NominatedProtectSkillId ?? 0u;
            if (_prepBanCountText != null)
            {
                string protectPart = hasProtect ? UiText.Format(UiTextIds.UI_BATTLE_0342,(effectiveProtect != 0u ? 1 : 0)) : string.Empty;
                string modePart = _prepProtectMode ? UiText.Get(UiTextIds.UI_BATTLE_0343) : UiText.Get(UiTextIds.UI_BATTLE_0344);
                _prepBanCountText.text = locked
                    ? UiText.Format(UiTextIds.UI_BATTLE_0345,effectiveBans.Count,maxSlots,protectPart)
                    : UiText.Format(UiTextIds.UI_BATTLE_0346,effectiveBans.Count,maxSlots,protectPart,selfCount,maxSlots,modePart);
            }
            if (_prepBanModeButton != null)
            {
                _prepBanModeButton.SetVisible(hasProtect);
                _prepBanModeButton.SetInteractable(canEdit);
                _prepBanModeButton.SetText(_prepProtectMode ? UiText.Get(UiTextIds.UI_BATTLE_0347) : UiText.Get(UiTextIds.UI_BATTLE_0213));
                _prepBanModeButton.Plate.color = _prepProtectMode
                    ? SeasonEconomyUiArt.BattleArenaJade
                    : SeasonEconomyUiArt.BattleArenaPaper;
                _prepBanModeButton.Label.color = _prepProtectMode
                    ? QdaoUguiTheme.Html("#FFF3D9")
                    : QdaoUguiTheme.Html("#173F28");
            }
            if (_prepBanClearButton != null)
                _prepBanClearButton.SetInteractable(canEdit && (selfCount > 0 || selfProtect != 0u));

            var tabActiveSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_tab_active");
            var tabInactiveSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_tab_inactive");
            var grouped = BattleSkillBanModels.GroupCandidatesByCategory(_prepState.BanCandidateSkillIds);
            if (_prepBanTabIndex < 0 || _prepBanTabIndex >= grouped.Length) _prepBanTabIndex = 0;
            if (grouped[_prepBanTabIndex].Count == 0)
            {
                for (int i = 0; i < grouped.Length; i++)
                {
                    if (grouped[i].Count > 0) { _prepBanTabIndex = i; break; }
                }
            }
            for (int i = 0; i < _prepBanTabs.Length; i++)
            {
                bool active = i == _prepBanTabIndex;
                SeasonEconomyUiArt.ApplySlicedControlSprite(_prepBanTabs[i].Plate,
                    active ? tabActiveSprite : tabInactiveSprite,
                    active ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);
                _prepBanTabs[i].Label.color = active ? QdaoUguiTheme.Html("#FFF3D9") : QdaoUguiTheme.Html("#172D20");
                _prepBanTabs[i].SetText($"{BattleSkillBanModels.CategoryTabLabels[i]}({grouped[i].Count})");
            }

            ClearPrepBanCards();
            var selfNominated = new HashSet<uint>();
            if (selfState != null)
            {
                for (int i = 0; i < selfState.NominatedBanSkillIds.Count; i++)
                    selfNominated.Add(selfState.NominatedBanSkillIds[i]);
            }

            var normalCardSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_candidate_normal");
            var selectedCardSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_candidate_selected");
            var bucket = grouped[_prepBanTabIndex];
            const int cols = 18;
            const float cardSize = 92f;
            const float pitch = 104f;
            Color normalInk = QdaoUguiTheme.Html("#172D20");
            Color selectedCream = QdaoUguiTheme.Html("#FFF3D9");
            for (int i = 0; i < bucket.Count; i++)
            {
                uint sid = bucket[i];
                bool isSelfBanned = selfNominated.Contains(sid);
                bool isSelfProtected = hasProtect && selfProtect == sid;
                bool selected = isSelfBanned || isSelfProtected;
                bool teammateHas = BattleSkillBanModels.IsTeammateEquipped(_prepState, sid);
                int votes = BattleSkillBanModels.CountTeamVotes(_prepState, sid);
                int protVotes = hasProtect ? BattleSkillBanModels.CountTeamProtectVotes(_prepState, sid) : 0;
                int row = i / cols;
                int col = i % cols;

                var cardBtn = BattleUiWidgets.CreateTextButton($"BanCard_{sid}", _prepBanContent,
                    col * pitch + 8f, row * pitch + 6f, cardSize, cardSize, string.Empty, 14f,
                    selected ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper,
                    selected ? selectedCream : normalInk);
                cardBtn.Label.gameObject.SetActive(false);
                SeasonEconomyUiArt.ApplySlicedControlSprite(cardBtn.Plate,
                    selected ? selectedCardSprite : normalCardSprite,
                    selected ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);

                var icon = QdaoUguiFactory.CreateImage("Icon", cardBtn.Rect, 18f, 8f, 56f, 56f,
                    LoadSkillIconForBan(sid), false);
                icon.preserveAspect = true;

                // 队友已带防误禁角标：严格按 integration.md 局部矩形 [68,2,90,24]（22×22）放右上角
                if (teammateHas && teammateTagSprite != null)
                {
                    var tmImg = QdaoUguiFactory.CreateImage("TeammateTag", cardBtn.Rect, 68f, 2f, 22f, 22f, teammateTagSprite, false);
                    tmImg.preserveAspect = true;
                }
                if (isSelfBanned && stampSprite != null)
                {
                    var st = QdaoUguiFactory.CreateImage("Stamp", cardBtn.Rect, 58f, 40f, 26f, 26f, stampSprite, false);
                    st.preserveAspect = true;
                }
                else if (isSelfProtected && protectBadgeSprite != null)
                {
                    var pb = QdaoUguiFactory.CreateImage("ProtectStamp", cardBtn.Rect, 58f, 40f, 26f, 26f, protectBadgeSprite, false);
                    pb.preserveAspect = true;
                }
                if (votes > 0 || protVotes > 0)
                {
                    string badgeText = votes > 0 && protVotes > 0
                        ? UiText.Format(UiTextIds.UI_BATTLE_0348,votes,protVotes)
                        : (votes > 0 ? $"×{votes}" : UiText.Format(UiTextIds.UI_BATTLE_0349,protVotes));
                    var voteTxt = QdaoUguiFactory.CreateText("Votes", cardBtn.Rect, 4f, 4f, 60f, 20f,
                        badgeText, 13f, selected ? selectedCream : (protVotes > 0 && votes == 0 ? QdaoUguiTheme.Html("#1B5A3A") : QdaoUguiTheme.Html("#8E3B28")),
                        TextAlignmentOptions.MidlineLeft);
                    voteTxt.fontStyle = FontStyles.Bold;
                    voteTxt.raycastTarget = false;
                }

                var nameTxt = QdaoUguiFactory.CreateText("Name", cardBtn.Rect, 6f, 64f, 80f, 24f,
                    BattleSkillBanModels.ResolveSkillName(sid), 15f, selected ? selectedCream : normalInk, TextAlignmentOptions.Center);
                nameTxt.enableAutoSizing = true;
                nameTxt.fontSizeMin = 11f;
                nameTxt.fontSizeMax = 15f;
                nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.raycastTarget = false;

                uint captured = sid;
                cardBtn.SetInteractable(canEdit);
                cardBtn.Button.onClick.AddListener(() => OnPrepBanCandidateClicked(captured));
                _prepBanCards.Add(cardBtn.Rect.gameObject);
            }

            int totalRows = (bucket.Count + cols - 1) / cols;
            _prepBanContent.sizeDelta = new Vector2(1912f, Mathf.Max(300f, totalRows * pitch + 16f));
        }

        private void RefreshPrepSkillCloneUi()
        {
            var selfState = FindPrepPlayerState(_prepState, _myId);
            bool locked = selfState?.Ready == true;
            long remainMs = (long)_prepState.DeadlineMs - ServerNowMs();
            bool expired = _prepState.DeadlineMs != 0 && remainMs <= 0;
            bool canEdit = IsChannelReady() && !locked && !expired && !_prepRequestPending;
            uint maxSlots = _prepState.CloneVoteSlotsPerPlayer;
            _prepProtectMode = false;

            if (_prepBanTitleText != null)
            {
                _prepBanTitleText.text =
                    $"{BattleSkillBanModels.SkillCloneRuleTitle(_prepState.SkillCloneRule)} · {BattleSkillBanModels.SkillCloneRuleSubtitle(_prepState.SkillCloneRule)}";
            }

            var previewIds = _prepState.TeamEffectiveCloneSkillIds.Count > 0
                ? (IReadOnlyList<uint>)_prepState.TeamEffectiveCloneSkillIds
                : (selfState != null ? (IReadOnlyList<uint>)selfState.NominatedCloneSkillIds : System.Array.Empty<uint>());
            var emptySlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_empty");
            var filledSlotSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_filled");
            var emptyProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_empty");
            var filledProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_filled");

            for (int i = 0; i < _prepBanSlots.Length; i++)
            {
                var slot = _prepBanSlots[i];
                bool slotVisible = (uint)i < maxSlots;
                slot.Frame.transform.parent.gameObject.SetActive(slotVisible);
                if (!slotVisible) continue;
                uint sid = i < previewIds.Count ? previewIds[i] : 0u;
                bool filled = sid != 0u;
                slot.Frame.sprite = filled ? (filledSlotSprite ?? emptySlotSprite) : emptySlotSprite;
                slot.Frame.color = slot.Frame.sprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJadeLight;
                slot.SkillIcon.gameObject.SetActive(filled);
                if (filled) slot.SkillIcon.sprite = LoadSkillIconForBan(sid);
                slot.Stamp.gameObject.SetActive(false);
                slot.NameText.text = filled ? BattleSkillBanModels.ResolveSkillName(sid) : UiText.Format(UiTextIds.UI_BATTLE_0532, i + 1);
            }

            if (_prepProtectSlotRoot != null && _prepProtectSlot != null)
            {
                bool showFourth = maxSlots >= 4u;
                _prepProtectSlotRoot.gameObject.SetActive(showFourth);
                if (showFourth)
                {
                    uint sid4 = previewIds.Count > 3 ? previewIds[3] : 0u;
                    bool filled4 = sid4 != 0u;
                    _prepProtectSlot.Frame.sprite = filled4 ? (filledProtectSprite ?? emptyProtectSprite) : emptyProtectSprite;
                    _prepProtectSlot.Frame.color = _prepProtectSlot.Frame.sprite != null ? Color.white : SeasonEconomyUiArt.BattleArenaJade;
                    _prepProtectSlot.SkillIcon.gameObject.SetActive(filled4);
                    if (filled4) _prepProtectSlot.SkillIcon.sprite = LoadSkillIconForBan(sid4);
                    _prepProtectSlot.Stamp.gameObject.SetActive(false);
                    _prepProtectSlot.NameText.text = filled4 ? BattleSkillBanModels.ResolveSkillName(sid4) : UiText.Format(UiTextIds.UI_BATTLE_0532, 4);
                }
            }

            int selfCount = selfState?.NominatedCloneSkillIds.Count ?? 0;
            if (_prepBanCountText != null)
            {
                bool teamSplit = _prepState.SkillCloneRule == SkillCloneRuleKind.SkillCloneTeamSplit;
                _prepBanCountText.text = locked
                    ? UiText.Format(teamSplit ? UiTextIds.UI_BATTLE_0533 : UiTextIds.UI_BATTLE_0534, previewIds.Count, maxSlots)
                    : UiText.Format(teamSplit ? UiTextIds.UI_BATTLE_0535 : UiTextIds.UI_BATTLE_0536, selfCount, maxSlots, previewIds.Count, maxSlots);
            }
            if (_prepBanModeButton != null)
                _prepBanModeButton.SetVisible(false);
            if (_prepBanClearButton != null)
                _prepBanClearButton.SetInteractable(canEdit && selfCount > 0);

            var tabActiveSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_tab_active");
            var tabInactiveSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_tab_inactive");
            var grouped = BattleSkillBanModels.GroupCandidatesByCategory(
                _prepState.CloneCandidateSkillIds, BattleSkillBanModels.ResolveSkillCloneCategory);
            if (_prepBanTabIndex < 0 || _prepBanTabIndex >= grouped.Length) _prepBanTabIndex = 0;
            if (grouped[_prepBanTabIndex].Count == 0)
            {
                for (int i = 0; i < grouped.Length; i++)
                {
                    if (grouped[i].Count > 0) { _prepBanTabIndex = i; break; }
                }
            }
            for (int i = 0; i < _prepBanTabs.Length; i++)
            {
                bool active = i == _prepBanTabIndex;
                SeasonEconomyUiArt.ApplySlicedControlSprite(_prepBanTabs[i].Plate,
                    active ? tabActiveSprite : tabInactiveSprite,
                    active ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);
                _prepBanTabs[i].Label.color = active ? QdaoUguiTheme.Html("#FFF3D9") : QdaoUguiTheme.Html("#172D20");
                _prepBanTabs[i].SetText($"{BattleSkillBanModels.CategoryTabLabels[i]}({grouped[i].Count})");
            }

            ClearPrepBanCards();
            var selfNominated = new HashSet<uint>();
            if (selfState != null)
            {
                for (int i = 0; i < selfState.NominatedCloneSkillIds.Count; i++)
                    selfNominated.Add(selfState.NominatedCloneSkillIds[i]);
            }

            var normalCardSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_candidate_normal");
            var selectedCardSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_candidate_selected");
            var bucket = grouped[_prepBanTabIndex];
            const int cols = 18;
            const float cardSize = 92f;
            const float pitch = 104f;
            Color normalInk = QdaoUguiTheme.Html("#172D20");
            Color selectedCream = QdaoUguiTheme.Html("#FFF3D9");
            for (int i = 0; i < bucket.Count; i++)
            {
                uint sid = bucket[i];
                bool selected = selfNominated.Contains(sid);
                int votes = BattleSkillBanModels.CountTeamCloneVotes(_prepState, sid);
                int row = i / cols;
                int col = i % cols;

                var cardBtn = BattleUiWidgets.CreateTextButton($"CloneCard_{sid}", _prepBanContent,
                    col * pitch + 8f, row * pitch + 6f, cardSize, cardSize, string.Empty, 14f,
                    selected ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper,
                    selected ? selectedCream : normalInk);
                cardBtn.Label.gameObject.SetActive(false);
                SeasonEconomyUiArt.ApplySlicedControlSprite(cardBtn.Plate,
                    selected ? selectedCardSprite : normalCardSprite,
                    selected ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);

                var icon = QdaoUguiFactory.CreateImage("Icon", cardBtn.Rect, 18f, 8f, 56f, 56f,
                    LoadSkillIconForBan(sid), false);
                icon.preserveAspect = true;

                if (votes > 0)
                {
                    var voteTxt = QdaoUguiFactory.CreateText("Votes", cardBtn.Rect, 4f, 4f, 60f, 20f,
                        $"×{votes}", 13f, selected ? selectedCream : QdaoUguiTheme.Html("#1B5A3A"),
                        TextAlignmentOptions.MidlineLeft);
                    voteTxt.fontStyle = FontStyles.Bold;
                    voteTxt.raycastTarget = false;
                }

                var nameTxt = QdaoUguiFactory.CreateText("Name", cardBtn.Rect, 6f, 64f, 80f, 24f,
                    BattleSkillBanModels.ResolveSkillName(sid), 15f, selected ? selectedCream : normalInk, TextAlignmentOptions.Center);
                nameTxt.enableAutoSizing = true;
                nameTxt.fontSizeMin = 11f;
                nameTxt.fontSizeMax = 15f;
                nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
                nameTxt.overflowMode = TextOverflowModes.Ellipsis;
                nameTxt.raycastTarget = false;

                uint captured = sid;
                cardBtn.SetInteractable(canEdit);
                cardBtn.Button.onClick.AddListener(() => OnPrepCloneCandidateClicked(captured));
                _prepBanCards.Add(cardBtn.Rect.gameObject);
            }

            int totalRows = (bucket.Count + cols - 1) / cols;
            _prepBanContent.sizeDelta = new Vector2(1912f, Mathf.Max(300f, totalRows * pitch + 16f));
        }

        private void OnPrepCloneCandidateClicked(uint skillId)
        {
            if (_prepState == null || _prepRequestPending || !BattleSkillBanModels.HasSkillClonePrep(_prepState)) return;
            var selfState = FindPrepPlayerState(_prepState, _myId);
            var nextClones = new List<uint>();
            if (selfState != null)
            {
                for (int i = 0; i < selfState.NominatedCloneSkillIds.Count; i++)
                    nextClones.Add(selfState.NominatedCloneSkillIds[i]);
            }
            if (!BattleSkillBanModels.ToggleCloneNomination(nextClones, skillId, _prepState.CloneVoteSlotsPerPlayer))
            {
                SetHint(UiText.Format(UiTextIds.UI_BATTLE_0537, _prepState.CloneVoteSlotsPerPlayer));
                return;
            }
            SendPrepCloneUpdate(nextClones);
        }

        private void SendPrepCloneUpdate(IReadOnlyList<uint> cloneIds)
        {
            if (_prepRequestPending || _owner?.Client == null) return;
            ulong battleId = _state?.BattleId ?? 0ul;
            _prepRequestPending = true;
            RefreshPrepUi();
            _owner.Client.UpdateBattlePrep(0u, 0ul, false, _ =>
            {
                if (_state?.BattleId != battleId) return;
                _prepRequestPending = false;
                RefreshPrepUi();
            }, updateClonedSkills: true, clonedSkillIds: cloneIds);
        }

        private void OnPrepBanCandidateClicked(uint skillId)
        {
            if (_prepState == null || _prepRequestPending) return;
            var selfState = FindPrepPlayerState(_prepState, _myId);
            var nextBans = new List<uint>();
            if (selfState != null)
            {
                for (int i = 0; i < selfState.NominatedBanSkillIds.Count; i++)
                    nextBans.Add(selfState.NominatedBanSkillIds[i]);
            }
            uint curProtect = selfState?.NominatedProtectSkillId ?? 0u;
            if (_prepProtectMode && _prepState.SkillProtectSlotsPerTeam > 0u)
            {
                var (nextProtect, bansModified) = BattleSkillBanModels.ToggleProtectNomination(nextBans, curProtect, skillId);
                BattleSkillBanModels.PreferenceStore.SaveProtected(_myId, nextProtect);
                if (bansModified) BattleSkillBanModels.PreferenceStore.Save(_myId, nextBans);
                SendPrepBanAndProtectUpdate(bansModified, nextBans, true, nextProtect);
                return;
            }
            var (accepted, nextProtAfterBan, protModified) = BattleSkillBanModels.ToggleBanWithProtectClear(
                nextBans, curProtect, skillId, _prepState.SkillBanSlotsPerTeam);
            if (!accepted)
            {
                SetHint(UiText.Format(UiTextIds.UI_BATTLE_0350,_prepState.SkillBanSlotsPerTeam));
                return;
            }
            BattleSkillBanModels.PreferenceStore.Save(_myId, nextBans);
            if (protModified) BattleSkillBanModels.PreferenceStore.SaveProtected(_myId, nextProtAfterBan);
            SendPrepBanAndProtectUpdate(true, nextBans, protModified, nextProtAfterBan);
        }

        private void OnPrepBanClearClicked()
        {
            if (_prepState == null || _prepRequestPending) return;
            var empty = new List<uint>();
            if (BattleSkillBanModels.HasSkillClonePrep(_prepState))
            {
                SendPrepCloneUpdate(empty);
                return;
            }
            bool hasProtect = _prepState.SkillProtectSlotsPerTeam > 0u;
            BattleSkillBanModels.PreferenceStore.Save(_myId, empty);
            if (hasProtect) BattleSkillBanModels.PreferenceStore.SaveProtected(_myId, 0u);
            SendPrepBanAndProtectUpdate(true, empty, hasProtect, 0u);
        }

        private void SendPrepBanAndProtectUpdate(
            bool updateBans, IReadOnlyList<uint> banIds,
            bool updateProtect, uint protectSkillId)
        {
            if (_prepRequestPending || _owner?.Client == null) return;
            ulong battleId = _state?.BattleId ?? 0ul;
            _prepRequestPending = true;
            RefreshPrepUi();
            _owner.Client.UpdateBattlePrep(0u, 0ul, false, _ =>
            {
                if (_state?.BattleId != battleId) return;
                _prepRequestPending = false;
                RefreshPrepUi();
            }, updateBannedSkills: updateBans, bannedSkillIds: banIds,
               updateProtectedSkill: updateProtect, protectedSkillId: protectSkillId);
        }

        private void RefreshBanStrip(BattleStateS2C state)
        {
            if (_banStripRoot == null) return;
            bool inPrep = _prepState != null && _prepState.Active;
            bool hasClone = BattleSkillBanModels.HasSkillCloneReveal(state);
            bool show = state != null && !inPrep && (hasClone || BattleSkillBanModels.HasAnyBanOrProtectReveal(state));
            _banStripRoot.gameObject.SetActive(show);
            if (!show)
            {
                _banStripDetailExpanded = false;
                if (_banStripDetailRoot != null) _banStripDetailRoot.gameObject.SetActive(false);
                return;
            }

            if (hasClone)
            {
                if (_banStripCenterText != null) _banStripCenterText.text = UiText.Get(UiTextIds.GAME_BATTLE_0238);
                var leftIds = new List<uint>(3);
                var rightIds = new List<uint>(3);
                if (state.SkillCloneRule == SkillCloneRuleKind.SkillCloneTeamSplit)
                {
                    for (int i = 0; i < state.TeamAClonedSkillIds.Count && leftIds.Count < 3; i++) leftIds.Add(state.TeamAClonedSkillIds[i]);
                    for (int i = 0; i < state.TeamBClonedSkillIds.Count && rightIds.Count < 3; i++) rightIds.Add(state.TeamBClonedSkillIds[i]);
                }
                else
                {
                    int split = state.ClonedSkillIds.Count > 2 ? 2 : state.ClonedSkillIds.Count;
                    for (int i = 0; i < split && leftIds.Count < 3; i++) leftIds.Add(state.ClonedSkillIds[i]);
                    for (int i = split; i < state.ClonedSkillIds.Count && rightIds.Count < 3; i++) rightIds.Add(state.ClonedSkillIds[i]);
                }
                for (int i = 0; i < 3; i++)
                {
                    uint sidA = i < leftIds.Count ? leftIds[i] : 0u;
                    _banStripIconsA[i].gameObject.SetActive(sidA != 0u);
                    if (sidA != 0u) _banStripIconsA[i].sprite = LoadSkillIconForBan(sidA);
                    _banStripStampsA[i].gameObject.SetActive(false);

                    uint sidB = i < rightIds.Count ? rightIds[i] : 0u;
                    _banStripIconsB[i].gameObject.SetActive(sidB != 0u);
                    if (sidB != 0u) _banStripIconsB[i].sprite = LoadSkillIconForBan(sidB);
                    _banStripStampsB[i].gameObject.SetActive(false);
                }
                if (_banStripDetailText != null)
                    _banStripDetailText.text = BattleSkillBanModels.FormatCloneRevealSummary(state);
                if (_banStripDetailRoot != null)
                    _banStripDetailRoot.gameObject.SetActive(_banStripDetailExpanded);
                if (state.BattleId != 0ul && state.RoundIndex <= 1u && _banRevealShownBattleId != state.BattleId)
                    ShowBanRevealBanner(state);
                return;
            }

            if (_banStripCenterText != null) _banStripCenterText.text = UiText.Get(UiTextIds.UI_BATTLE_0215);
            var stampSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
            var protectBadgeSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_protected_badge");
            for (int i = 0; i < 3; i++)
            {
                uint sidA = i < state.TeamABannedSkillIds.Count ? state.TeamABannedSkillIds[i] : 0u;
                bool hasA = sidA != 0u;
                bool counteredA = hasA && BattleSkillBanModels.IsSkillCountered(state, sidA);
                _banStripIconsA[i].gameObject.SetActive(hasA);
                if (hasA) _banStripIconsA[i].sprite = LoadSkillIconForBan(sidA);
                var ovA = counteredA ? (protectBadgeSprite ?? stampSprite) : stampSprite;
                _banStripStampsA[i].sprite = ovA;
                _banStripStampsA[i].gameObject.SetActive(hasA && ovA != null);

                uint sidB = i < state.TeamBBannedSkillIds.Count ? state.TeamBBannedSkillIds[i] : 0u;
                bool hasB = sidB != 0u;
                bool counteredB = hasB && BattleSkillBanModels.IsSkillCountered(state, sidB);
                _banStripIconsB[i].gameObject.SetActive(hasB);
                if (hasB) _banStripIconsB[i].sprite = LoadSkillIconForBan(sidB);
                var ovB = counteredB ? (protectBadgeSprite ?? stampSprite) : stampSprite;
                _banStripStampsB[i].sprite = ovB;
                _banStripStampsB[i].gameObject.SetActive(hasB && ovB != null);
            }
            if (_banStripDetailText != null)
            {
                _banStripDetailText.text = BattleSkillBanModels.FormatTeamBansSummary(state);
            }
            if (_banStripDetailRoot != null)
                _banStripDetailRoot.gameObject.SetActive(_banStripDetailExpanded);

            if (state.BattleId != 0ul && state.RoundIndex <= 1u && _banRevealShownBattleId != state.BattleId)
            {
                ShowBanRevealBanner(state);
            }
        }

        private void ShowBanRevealBanner(BattleStateS2C state)
        {
            if (_banRevealRoot == null || state == null) return;
            _banRevealShownBattleId = state.BattleId;

            var emptyBanSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_empty");
            var filledBanSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_ban_slot_filled");
            var emptyProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_empty");
            var filledProtectSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("prep_protect_slot_filled");
            var stampSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_banned_stamp");
            var protectBadgeSprite = SeasonEconomyUiArt.LoadBattlePrepSkillBanSlice("skill_protected_badge");

            if (BattleSkillBanModels.HasSkillCloneReveal(state))
            {
                string title = BattleSkillBanModels.SkillCloneRuleTitle(state.SkillCloneRule);
                if (_banRevealTitleText != null)
                    _banRevealTitleText.text = UiText.Format(UiTextIds.UI_BATTLE_0538, title);
                if (_banRevealCenterText != null)
                {
                    _banRevealCenterText.text = state.SkillCloneRule == SkillCloneRuleKind.SkillCloneSingleSkill
                        ? UiText.Get(UiTextIds.UI_BATTLE_0539)
                        : state.SkillCloneRule == SkillCloneRuleKind.SkillCloneTeamSplit
                            ? UiText.Format(UiTextIds.UI_BATTLE_0540, state.ClonedSkillIds.Count)
                            : UiText.Format(UiTextIds.UI_BATTLE_0541, state.ClonedSkillIds.Count);
                }
                var leftClones = new List<uint>(4);
                var rightClones = new List<uint>(4);
                if (state.SkillCloneRule == SkillCloneRuleKind.SkillCloneTeamSplit)
                {
                    for (int i = 0; i < state.TeamAClonedSkillIds.Count && leftClones.Count < 4; i++) leftClones.Add(state.TeamAClonedSkillIds[i]);
                    for (int i = 0; i < state.TeamBClonedSkillIds.Count && rightClones.Count < 4; i++) rightClones.Add(state.TeamBClonedSkillIds[i]);
                }
                else if (state.SkillCloneRule == SkillCloneRuleKind.SkillCloneSingleSkill)
                {
                    if (state.ClonedSkillIds.Count > 0)
                    {
                        leftClones.Add(state.ClonedSkillIds[0]);
                        rightClones.Add(state.ClonedSkillIds[0]);
                    }
                }
                else
                {
                    int split = state.ClonedSkillIds.Count > 2 ? 2 : state.ClonedSkillIds.Count;
                    for (int i = 0; i < split && leftClones.Count < 4; i++) leftClones.Add(state.ClonedSkillIds[i]);
                    for (int i = split; i < state.ClonedSkillIds.Count && rightClones.Count < 4; i++) rightClones.Add(state.ClonedSkillIds[i]);
                }
                PopulateCloneRevealSide(_banRevealLeftSlots, leftClones, emptyBanSprite, filledBanSprite, emptyProtectSprite, filledProtectSprite);
                PopulateCloneRevealSide(_banRevealRightSlots, rightClones, emptyBanSprite, filledBanSprite, emptyProtectSprite, filledProtectSprite);
            }
            else
            {
                int doubleCount = 0;
                for (int i = 0; i < state.TeamABannedSkillIds.Count; i++)
                {
                    if (BattleSkillBanModels.IsDoubleBanned(state, state.TeamABannedSkillIds[i])) doubleCount++;
                }
                int counterCount = state.CounteredBanSkillIds.Count;

                if (_banRevealTitleText != null)
                {
                    _banRevealTitleText.text = counterCount > 0
                        ? UiText.Get(UiTextIds.UI_BATTLE_0351)
                        : (doubleCount > 0 ? UiText.Get(UiTextIds.UI_BATTLE_0352) : UiText.Get(UiTextIds.UI_BATTLE_0216));
                }
                if (_banRevealCenterText != null)
                {
                    string sub = counterCount > 0
                        ? UiText.Format(UiTextIds.UI_BATTLE_0353,counterCount)
                        : (doubleCount > 0 ? UiText.Format(UiTextIds.UI_BATTLE_0354,doubleCount) : UiText.Format(UiTextIds.UI_BATTLE_0355,state.BannedSkillIds.Count));
                    _banRevealCenterText.text = UiText.Format(UiTextIds.UI_BATTLE_0356,sub);
                }

                PopulateBanRevealSide(_banRevealLeftSlots, state, state.TeamABannedSkillIds, state.TeamAProtectedSkillId,
                    emptyBanSprite, filledBanSprite, emptyProtectSprite, filledProtectSprite, stampSprite, protectBadgeSprite);
                PopulateBanRevealSide(_banRevealRightSlots, state, state.TeamBBannedSkillIds, state.TeamBProtectedSkillId,
                    emptyBanSprite, filledBanSprite, emptyProtectSprite, filledProtectSprite, stampSprite, protectBadgeSprite);
            }

            RealtimeTween.Kill(_banRevealRoot.gameObject);
            _banRevealRoot.gameObject.SetActive(true);
            _banRevealRoot.SetAsLastSibling();
            if (_banRevealCanvasGroup != null) _banRevealCanvasGroup.alpha = 0f;

            // 单段 2.65 秒包络：0.18s 淡入 → 2.17s 停留 → 0.30s 淡出隐藏（无嵌套回调，WebGL2 友好）
            RealtimeTween.To(0f, 2.65f, 2.65f).SetIgnoreEngineTimeScale(true).SetTarget(_banRevealRoot.gameObject)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (_banRevealCanvasGroup == null) return;
                    float elapsed = t.Value.x;
                    if (elapsed < 0.18f) _banRevealCanvasGroup.alpha = elapsed / 0.18f;
                    else if (elapsed <= 2.35f) _banRevealCanvasGroup.alpha = 1f;
                    else _banRevealCanvasGroup.alpha = Mathf.Clamp01((2.65f - elapsed) / 0.30f);
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (_banRevealRoot == null) return;
                    if (_banRevealCanvasGroup != null) _banRevealCanvasGroup.alpha = 1f;
                    _banRevealRoot.gameObject.SetActive(false);
                }));
        }

        private void PopulateCloneRevealSide(
            BanRevealSlotView[] slots, IReadOnlyList<uint> skillIds,
            Sprite emptyBanSprite, Sprite filledBanSprite,
            Sprite emptyProtectSprite, Sprite filledProtectSprite)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                uint sid = i < skillIds.Count ? skillIds[i] : 0u;
                bool has = sid != 0u;
                Sprite emptySp = i == 3 ? emptyProtectSprite : emptyBanSprite;
                Sprite filledSp = i == 3 ? filledProtectSprite : filledBanSprite;
                slot.Frame.sprite = has ? (filledSp ?? emptySp) : emptySp;
                slot.Icon.gameObject.SetActive(has);
                if (has) slot.Icon.sprite = LoadSkillIconForBan(sid);
                slot.Overlay.gameObject.SetActive(false);
                slot.NameText.text = has ? BattleSkillBanModels.ResolveSkillName(sid) : string.Empty;
                slot.NameText.color = QdaoUguiTheme.Html("#1B5A3A");
            }
        }

        private void PopulateBanRevealSide(
            BanRevealSlotView[] slots, BattleStateS2C state,
            IReadOnlyList<uint> teamBans, uint teamProtectId,
            Sprite emptyBanSprite, Sprite filledBanSprite,
            Sprite emptyProtectSprite, Sprite filledProtectSprite,
            Sprite stampSprite, Sprite protectBadgeSprite)
        {
            for (int i = 0; i < 3; i++)
            {
                var slot = slots[i];
                uint sid = i < teamBans.Count ? teamBans[i] : 0u;
                bool has = sid != 0u;
                bool countered = has && BattleSkillBanModels.IsSkillCountered(state, sid);
                bool doubled = has && BattleSkillBanModels.IsDoubleBanned(state, sid);
                slot.Frame.sprite = has ? (filledBanSprite ?? emptyBanSprite) : emptyBanSprite;
                slot.Icon.gameObject.SetActive(has);
                if (has) slot.Icon.sprite = LoadSkillIconForBan(sid);
                var ov = countered ? (protectBadgeSprite ?? stampSprite) : stampSprite;
                slot.Overlay.sprite = ov;
                slot.Overlay.gameObject.SetActive(has && ov != null);
                slot.NameText.text = !has
                    ? UiText.Get(UiTextIds.UI_BATTLE_0357)
                    : (countered ? UiText.Format(UiTextIds.UI_BATTLE_0358,BattleSkillBanModels.ResolveSkillName(sid))
                        : (doubled ? UiText.Format(UiTextIds.UI_BATTLE_0359,BattleSkillBanModels.ResolveSkillName(sid)) : BattleSkillBanModels.ResolveSkillName(sid)));
                slot.NameText.color = countered
                    ? QdaoUguiTheme.Html("#1B5A3A")
                    : (doubled ? QdaoUguiTheme.Html("#9A2D22") : QdaoUguiTheme.Html("#172D20"));
            }
            var pSlot = slots[3];
            bool pHas = teamProtectId != 0u;
            bool pCountered = pHas && BattleSkillBanModels.IsSkillCountered(state, teamProtectId);
            pSlot.Frame.sprite = pHas ? (filledProtectSprite ?? emptyProtectSprite) : emptyProtectSprite;
            pSlot.Icon.gameObject.SetActive(pHas);
            if (pHas) pSlot.Icon.sprite = LoadSkillIconForBan(teamProtectId);
            pSlot.Overlay.sprite = protectBadgeSprite;
            pSlot.Overlay.gameObject.SetActive(pHas && protectBadgeSprite != null);
            pSlot.NameText.text = !pHas
                ? UiText.Get(UiTextIds.UI_BATTLE_0360)
                : (pCountered ? UiText.Format(UiTextIds.UI_BATTLE_0361,BattleSkillBanModels.ResolveSkillName(teamProtectId)) : UiText.Format(UiTextIds.UI_BATTLE_0362,BattleSkillBanModels.ResolveSkillName(teamProtectId)));
            pSlot.NameText.color = QdaoUguiTheme.Html("#1B5A3A");
        }

        private void StartPrepExitAnimation()
        {
            if (_prepPanel == null) return;
            RealtimeTween.Kill(_prepPanel.gameObject);
            if (_prepCanvasGroup != null)
            {
                _prepCanvasGroup.interactable = false;
                _prepCanvasGroup.blocksRaycasts = false;
            }
            float startY = -PrepPanelRect.y;
            RealtimeTween.To(0f, 1f, 0.2f).SetEase(RealtimeEase.QuadIn)
                .SetIgnoreEngineTimeScale(true).SetTarget(_prepPanel.gameObject)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (_prepPanel == null) return;
                    float k = t.Value.x;
                    _prepPanel.anchoredPosition = new Vector2(PrepPanelRect.x, startY - 28f * k);
                    if (_prepCanvasGroup != null) _prepCanvasGroup.alpha = 1f - k;
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (_prepPanel == null) return;
                    _prepPanel.anchoredPosition = new Vector2(PrepPanelRect.x, startY);
                    if (_prepCanvasGroup != null) _prepCanvasGroup.alpha = 1f;
                    _prepPanel.gameObject.SetActive(false);
                }));
        }

        private void ClearPrepTeamChips()
        {
            for (int i = 0; i < _prepTeamChips.Count; i++)
            {
                if (_prepTeamChips[i] != null) UnityEngine.Object.Destroy(_prepTeamChips[i]);
            }
            _prepTeamChips.Clear();
        }

        private void RebuildPrepTeamChips()
        {
            ClearPrepTeamChips();
            if (_prepState == null || _prepTeamContent == null) return;

            Color readyDotColor = QdaoUguiTheme.Html("#47895B");
            Color idleDotColor = QdaoUguiTheme.Html("#E3D6B7");
            Color chipReadyDot = QdaoUguiTheme.Html("#438D55");
            Color chipAdjustDot = QdaoUguiTheme.Html("#B18A45");
            Color dividerColor = QdaoUguiTheme.Html("#D3C19B");

            int readyCount = 0;
            int total = _prepState.TeamStates.Count;
            float cursorX = 0f;
            for (int i = 0; i < total; i++)
            {
                var ps = _prepState.TeamStates[i];
                if (ps.Ready) readyCount++;
                if (i < _prepReadyDots.Length && _prepReadyDots[i] != null)
                {
                    _prepReadyDots[i].gameObject.SetActive(true);
                    _prepReadyDots[i].color = ps.Ready ? readyDotColor : idleDotColor;
                }

                ulong pid = ps.PlayerId;
                bool expanded = _expandedPrepTeamIds.Contains(pid);
                float chipW = expanded ? 430f : 264f;
                var chipBg = BattleUiWidgets.CreatePanel($"PrepTeamChip_{i}", _prepTeamContent, cursorX, 2f, chipW, 48f,
                    expanded ? new Color(0.90f, 0.92f, 0.84f, 0.55f) : new Color(0f, 0f, 0f, 0.001f), raycastTarget: true);
                var chipBtn = chipBg.gameObject.AddComponent<UnityEngine.UI.Button>();
                chipBtn.transition = UnityEngine.UI.Selectable.Transition.None;
                chipBtn.onClick.AddListener(() =>
                {
                    if (!_expandedPrepTeamIds.Add(pid)) _expandedPrepTeamIds.Remove(pid);
                    RebuildPrepTeamChips();
                });

                if (i > 0)
                {
                    var leftBar = QdaoUguiFactory.CreateImage("Div", chipBg.transform, 0f, 4f, 1f, 40f, null, false);
                    leftBar.color = dividerColor;
                }
                float padLeft = i > 0 ? 12f : 2f;
                var dot = QdaoUguiFactory.CreateImage("Dot", chipBg.transform, padLeft, 8f, 10f, 10f, null, false);
                dot.color = ps.Ready ? chipReadyDot : chipAdjustDot;
                string who = pid == _myId ? UiText.Get(UiTextIds.UI_BATTLE_0363) : ResolveName(pid);
                string sealName = ResolvePrepSealName(_prepState, ps.SelectedSealId);
                string petName = string.IsNullOrEmpty(ps.SelectedPetDisplayName) ? UiText.Get(UiTextIds.UI_BATTLE_0364) : ps.SelectedPetDisplayName;
                string stateLabel = ps.Ready ? UiText.Get(UiTextIds.UI_BATTLE_0365) : UiText.Get(UiTextIds.UI_BATTLE_0366);

                var topLine = QdaoUguiFactory.CreateText("Top", chipBg.transform, padLeft + 16f, 0f, chipW - padLeft - 88f, 24f,
                    who, 22f, QdaoUguiTheme.Html("#142F21"), TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyTypographyAuto(topLine);
                topLine.fontStyle = FontStyles.Bold;
                topLine.fontWeight = FontWeight.Bold;
                topLine.overflowMode = expanded ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
                topLine.raycastTarget = false;

                var stateTxt = QdaoUguiFactory.CreateText("State", chipBg.transform, chipW - 72f, 0f, 66f, 24f,
                    stateLabel, 20f, ps.Ready ? QdaoUguiTheme.Html("#3B7045") : QdaoUguiTheme.Html("#8B672C"), TextAlignmentOptions.MidlineRight);
                QdaoUguiTheme.ApplyTypographyAuto(stateTxt);
                stateTxt.raycastTarget = false;

                var buildTxt = QdaoUguiFactory.CreateText("Build", chipBg.transform, padLeft, 24f, chipW - padLeft - 6f, 22f,
                    $"{sealName} · {petName}", 20f, QdaoUguiTheme.Html("#6C593A"), TextAlignmentOptions.MidlineLeft);
                buildTxt.overflowMode = expanded ? TextOverflowModes.Truncate : TextOverflowModes.Ellipsis;
                buildTxt.raycastTarget = false;

                _prepTeamChips.Add(chipBg.gameObject);
                cursorX += chipW + 12f;
            }
            for (int i = total; i < _prepReadyDots.Length; i++)
            {
                if (_prepReadyDots[i] != null) _prepReadyDots[i].gameObject.SetActive(false);
            }
            _prepTeamContent.sizeDelta = new Vector2(Mathf.Max(1380f, cursorX), 52f);
            if (_prepTeamReadyText != null)
                _prepTeamReadyText.text = total > 0 ? UiText.Format(UiTextIds.UI_BATTLE_0367,readyCount,total) : UiText.Get(UiTextIds.UI_BATTLE_0368);
        }

        private void UpdatePrepCountdownLabel(int remainSeconds, float ratio)
        {
            if (_prepCountdownText == null || _prepState == null) return;
            _prepCountdownText.text = UiText.Format(UiTextIds.UI_BATTLE_0050,remainSeconds);
            bool warn = remainSeconds > 0 && remainSeconds <= 5;
            _prepCountdownText.color = warn ? QdaoUguiTheme.Html("#A73E2B")
                : remainSeconds == 0 ? SeasonEconomyUiArt.BattleArenaAmber
                : QdaoUguiTheme.Html("#235E42");
            if (warn)
            {
                float wave = 0.5f - 0.5f * Mathf.Cos((Time.unscaledTime - _prepPulseOriginTime) * (2f * Mathf.PI / 0.8f));
                float scale = 1f + 0.035f * wave;
                _prepCountdownText.rectTransform.localScale = new UnityEngine.Vector3(scale, scale, 1f);
            }
            else
            {
                _prepCountdownText.rectTransform.localScale = UnityEngine.Vector3.one;
            }
            if (_prepCountdownFill != null)
            {
                _prepCountdownFill.sizeDelta = new Vector2(126f * Mathf.Clamp01(ratio), _prepCountdownFill.sizeDelta.y);
                if (_prepCountdownFillImg != null)
                    _prepCountdownFillImg.color = warn ? QdaoUguiTheme.Html("#B45636") : QdaoUguiTheme.Html("#528567");
            }
        }

        private void OnPrepSealClicked(int slotIdx)
        {
            if (slotIdx < 0 || slotIdx >= _prepSealIds.Length) return;
            uint sealId = _prepSealIds[slotIdx];
            if (sealId == 0u) return;
            SendPrepUpdate(sealId, 0ul, false);
        }

        private void OnPrepPetClicked(int slotIdx)
        {
            if (slotIdx < 0 || slotIdx >= _prepPetIds.Length) return;
            ulong petId = _prepPetIds[slotIdx];
            if (petId == 0ul) return;
            SendPrepUpdate(0u, petId, false);
        }

        private void OnPrepLockClicked() => SendPrepUpdate(0u, 0ul, true);

        private void SendPrepUpdate(uint sealId, ulong petId, bool ready)
        {
            if (_prepRequestPending || _owner?.Client == null) return;
            ulong battleId = _state?.BattleId ?? 0ul;
            _prepRequestPending = true;
            RefreshPrepUi();
            _owner.Client.UpdateBattlePrep(sealId, petId, ready, _ =>
            {
                if (_state?.BattleId != battleId) return;
                _prepRequestPending = false;
                RefreshPrepUi();
            });
        }

        private static BattlePrepPlayerState FindPrepPlayerState(BattlePrepState prep, ulong playerId)
        {
            if (prep == null || playerId == 0ul) return null;
            for (int i = 0; i < prep.TeamStates.Count; i++)
            {
                if (prep.TeamStates[i].PlayerId == playerId) return prep.TeamStates[i];
            }
            return null;
        }

        private static string ResolvePrepSealName(BattlePrepState prep, uint sealId)
        {
            if (sealId == 0u) return UiText.Get(UiTextIds.UI_BATTLE_0369);
            if (prep != null)
            {
                for (int i = 0; i < prep.SelfAvailableSeals.Count; i++)
                {
                    if (prep.SelfAvailableSeals[i].SealId == sealId) return prep.SelfAvailableSeals[i].Name;
                }
            }
            return sealId switch
            {
                101u => UiText.Get(UiTextIds.UI_BATTLE_0370),
                102u => UiText.Get(UiTextIds.UI_BATTLE_0371),
                103u => UiText.Get(UiTextIds.UI_BATTLE_0372),
                104u => UiText.Get(UiTextIds.UI_BATTLE_0373),
                _ => UiText.Format(UiTextIds.UI_BATTLE_0374,sealId),
            };
        }

        private static string PrepSealTag(uint effectId) => effectId switch
        {
            1u => UiText.Get(UiTextIds.UI_BATTLE_0375),
            2u => UiText.Get(UiTextIds.UI_BATTLE_0376),
            6u => UiText.Get(UiTextIds.UI_BATTLE_0377),
            7u => UiText.Get(UiTextIds.UI_BATTLE_0378),
            _ => string.Empty,
        };

        private static Color PrepSealTagColor(uint effectId) => effectId switch
        {
            1u => QdaoUguiTheme.Html("#8B5036"),
            2u => QdaoUguiTheme.Html("#565581"),
            6u => QdaoUguiTheme.Html("#436C45"),
            7u => QdaoUguiTheme.Html("#376F68"),
            _ => QdaoUguiTheme.Html("#6E5134"),
        };

        private void RefreshQuickParryUi(bool channelReady)
        {
            if (_quickParryButton == null) return;
            if (IsReadOnly || _playing || _phase != BattlePhase.WaitingAction || !channelReady || _state == null)
            {
                _quickParryButton.SetVisible(false);
                return;
            }
            var rawIds = CoreGameplayLoopModels.CollectQuickParryDefendActorIds(_myId, _state);
            if (rawIds == null || rawIds.Count == 0)
            {
                _quickParryButton.SetVisible(false);
                return;
            }
            int pendingParry = 0;
            for (int i = 0; i < rawIds.Count; i++)
            {
                if (!IsSubmitted(rawIds[i])) pendingParry++;
            }
            if (pendingParry == 0)
            {
                _quickParryButton.SetVisible(false);
                return;
            }
            _quickParryButton.SetVisible(true);
            _quickParryButton.SetInteractable(true);
            _quickParryButton.SetText(pendingParry > 1 ? UiText.Format(UiTextIds.UI_BATTLE_0379,pendingParry) : UiText.Get(UiTextIds.UI_BATTLE_0380));
        }

        private void OnQuickParryClicked()
        {
            if (IsReadOnly || _playing || _phase != BattlePhase.WaitingAction || _state == null) return;
            var client = _owner?.Client;
            var rawIds = CoreGameplayLoopModels.CollectQuickParryDefendActorIds(_myId, _state);
            if (client == null || rawIds == null || rawIds.Count == 0)
            {
                RefreshQuickParryUi(IsChannelReady());
                return;
            }
            ulong battleId = _state.BattleId;
            uint round = _state.RoundIndex;
            bool dispatched = false;
            for (int i = 0; i < rawIds.Count; i++)
            {
                ulong actorId = rawIds[i];
                if (actorId == 0 || IsSubmitted(actorId)) continue;
                _submittedActors.Add(actorId);
                if (!client.SubmitQuickParryDefend(actorId, success =>
                {
                    if (_state?.BattleId != battleId || _lastRound != round) return;
                    if (!success) _submittedActors.Remove(actorId);
                    SelectNextActorIfNeeded();
                    RefreshActionBar();
                }))
                {
                    _submittedActors.Remove(actorId);
                }
                else
                {
                    dispatched = true;
                }
            }
            if (dispatched)
            {
                ExitTargetMode();
                SelectNextActorIfNeeded();
            }
            RefreshActionBar();
        }

        private void RefreshSurrenderUi()
        {
            if (_surrenderButton == null) return;
            if (IsReadOnly || _state == null || _state.SurrenderUnlockRound == 0u ||
                _phase == BattlePhase.Ended || _phase == BattlePhase.None)
            {
                _surrenderButton.SetVisible(false);
                if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
                if (_surrenderVoteStrip != null) _surrenderVoteStrip.gameObject.SetActive(false);
                return;
            }

            _surrenderButton.SetVisible(true);
            var client = _owner?.Client;
            var vote = client?.CurrentSurrenderVote;
            if (vote != null && vote.Active)
            {
                _surrenderButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0381));
                _surrenderButton.SetInteractable(false);
                _surrenderButton.Label.color = SeasonEconomyUiArt.BattleArenaDisabled;
                if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
                if (_surrenderVoteStrip != null)
                {
                    _surrenderVoteStrip.gameObject.SetActive(true);
                    bool alreadyAgreed = _myId != 0 && vote.AgreedPlayerIds.Contains(_myId);
                    if (_surrenderVoteText != null)
                        _surrenderVoteText.text = alreadyAgreed
                            ? UiText.Format(UiTextIds.UI_BATTLE_0382,vote.AgreedPlayerIds.Count,vote.RequiredAgrees)
                            : UiText.Format(UiTextIds.UI_BATTLE_0383,vote.AgreedPlayerIds.Count,vote.RequiredAgrees);
                    _surrenderAgreeButton?.SetInteractable(!alreadyAgreed && !_surrenderRequestPending);
                    _surrenderRejectButton?.SetInteractable(!alreadyAgreed && !_surrenderRequestPending);
                }
                return;
            }

            if (_surrenderVoteStrip != null) _surrenderVoteStrip.gameObject.SetActive(false);
            uint round = _state.RoundIndex;
            uint unlock = _state.SurrenderUnlockRound;
            uint cooldownRound = vote != null ? vote.NextAllowedRound : 0u;
            bool canSurrender = client != null && client.CanSurrenderNow && !_surrenderRequestPending;

            if (round < unlock)
            {
                _surrenderButton.SetText(UiText.Format(UiTextIds.UI_BATTLE_0384,unlock));
                _surrenderButton.SetInteractable(false);
                _surrenderButton.Label.color = SeasonEconomyUiArt.BattleArenaDisabled;
            }
            else if (cooldownRound > round)
            {
                _surrenderButton.SetText(UiText.Format(UiTextIds.UI_BATTLE_0385,cooldownRound));
                _surrenderButton.SetInteractable(false);
                _surrenderButton.Label.color = SeasonEconomyUiArt.BattleArenaDisabled;
            }
            else
            {
                _surrenderButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0188));
                _surrenderButton.SetInteractable(canSurrender);
                _surrenderButton.Label.color = canSurrender ? SeasonEconomyUiArt.BattleArenaInk : SeasonEconomyUiArt.BattleArenaDisabled;
            }
            if (!canSurrender && _surrenderConfirmStrip != null)
                _surrenderConfirmStrip.gameObject.SetActive(false);
        }

        private void RefreshSummonUi()
        {
            if (_summonButton == null) return;
            ulong battleId = _state?.BattleId ?? 0UL;
            if (battleId != _summonTrackedBattleId)
            {
                _summonTrackedBattleId = battleId;
                _summonEverAvailable = false;
                _summonSelectedPetId = 0UL;
                _summonRequestPending = false;
                if (_summonDrawer != null) _summonDrawer.gameObject.SetActive(false);
            }

            bool inPrep = _prepState != null && _prepState.Active;
            if (IsReadOnly || _state == null || _state.SummonPetUnlockRound == 0u || inPrep
                || _phase == BattlePhase.Ended || _phase == BattlePhase.None)
            {
                _summonButton.SetVisible(false);
                if (_summonDrawer != null) _summonDrawer.gameObject.SetActive(false);
                return;
            }

            if (_state.SelfSummonPetRemaining > 0u && _state.SelfStandbyPets.Count > 0)
                _summonEverAvailable = true;

            if (!_summonEverAvailable)
            {
                _summonButton.SetVisible(false);
                if (_summonDrawer != null) _summonDrawer.gameObject.SetActive(false);
                return;
            }

            var client = _owner?.Client;
            var myHero = FindActor(_myId);
            bool myHeroOperable = myHero != null && !myHero.IsDead && !myHero.Fled && !myHero.IsAuto
                && !_submittedActors.Contains(_myId) && !_playing && _phase == BattlePhase.WaitingAction;
            bool remaining = _state.SelfSummonPetRemaining > 0u && _state.SelfStandbyPets.Count > 0;
            bool unlocked = _state.RoundIndex >= _state.SummonPetUnlockRound;
            bool canSummon = client != null && client.CanSummonStandbyPetNow && myHeroOperable && !_summonRequestPending;

            _summonButton.SetVisible(true);
            var btnSprite = SeasonEconomyUiArt.LoadRankedV4TacticalControl(
                canSummon ? "summon-btn-normal" : "summon-btn-disabled");
            if (btnSprite != null)
                SeasonEconomyUiArt.ApplyFixedControlSprite(_summonButton.Plate, btnSprite,
                    canSummon ? SeasonEconomyUiArt.BattleArenaPaper : SeasonEconomyUiArt.BattleArenaDisabled);

            if (!remaining)
                _summonButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0386));
            else if (!unlocked)
                _summonButton.SetText(UiText.Format(UiTextIds.UI_BATTLE_0387,_state.SummonPetUnlockRound));
            else if (_summonRequestPending)
                _summonButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0388));
            else
                _summonButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0389));

            _summonButton.Label.color = canSummon
                ? SeasonEconomyUiArt.BattleArenaInk
                : QdaoUguiTheme.Html("#F2EFE6");
            _summonButton.SetInteractable(canSummon);

            if (!canSummon && _summonDrawer != null)
                _summonDrawer.gameObject.SetActive(false);
            else if (_summonDrawer != null && _summonDrawer.gameObject.activeSelf)
                RefreshSummonDrawerCards();
        }

        private void OnSummonButtonClicked()
        {
            if (_summonDrawer == null || _state == null || _owner?.Client == null || !_owner.Client.CanSummonStandbyPetNow)
                return;
            bool show = !_summonDrawer.gameObject.activeSelf;
            if (show)
            {
                CloseSubPanels();
                if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
                if (_summonSelectedPetId == 0UL && _state.SelfStandbyPets.Count > 0)
                    _summonSelectedPetId = _state.SelfStandbyPets[0].PetId;
                RefreshSummonDrawerCards();
            }
            _summonDrawer.gameObject.SetActive(show);
        }

        private void OnSummonPetCardClicked(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _summonPetIds.Length) return;
            ulong petId = _summonPetIds[slotIndex];
            if (petId == 0UL) return;
            _summonSelectedPetId = petId;
            RefreshSummonDrawerCards();
        }

        private void RefreshSummonDrawerCards()
        {
            if (_state == null) return;
            var normalSprite = SeasonEconomyUiArt.LoadRankedV4TacticalControl("summon-pet-card-normal");
            var selectedSprite = SeasonEconomyUiArt.LoadRankedV4TacticalControl("summon-pet-card-selected");
            Color selName = QdaoUguiTheme.Html("#FFF4DC");
            Color selStats = QdaoUguiTheme.Html("#FFF1CD");
            Color normName = QdaoUguiTheme.Html("#173522");
            Color normStats = QdaoUguiTheme.Html("#765C3E");

            bool selectedStillValid = false;
            int count = Mathf.Min(_summonPetSlots.Length, _state.SelfStandbyPets.Count);
            for (int i = 0; i < count; i++)
            {
                if (_state.SelfStandbyPets[i].PetId == _summonSelectedPetId)
                {
                    selectedStillValid = true;
                    break;
                }
            }
            if (!selectedStillValid)
                _summonSelectedPetId = count > 0 ? _state.SelfStandbyPets[0].PetId : 0UL;

            for (int i = 0; i < _summonPetSlots.Length; i++)
            {
                var slot = _summonPetSlots[i];
                if (i < count)
                {
                    var opt = _state.SelfStandbyPets[i];
                    _summonPetIds[i] = opt.PetId;
                    bool selected = opt.PetId == _summonSelectedPetId;
                    SeasonEconomyUiArt.ApplyFixedControlSprite(slot.Button.Plate,
                        selected ? selectedSprite : normalSprite,
                        selected ? SeasonEconomyUiArt.BattleArenaJade : SeasonEconomyUiArt.BattleArenaPaper);
                    var petEntry = QdaoPetCatalog.Resolve(opt.PetTableId);
                    var portrait = petEntry != null ? QdaoPetCatalog.LoadPortrait(petEntry.id) : null;
                    slot.Portrait.sprite = portrait;
                    slot.Portrait.gameObject.SetActive(portrait != null);
                    slot.FallbackPlaque.gameObject.SetActive(portrait == null);
                    slot.NameText.text = string.IsNullOrEmpty(opt.DisplayName) ? UiText.Format(UiTextIds.UI_BATTLE_0390,opt.PetTableId) : opt.DisplayName;
                    slot.NameText.color = selected ? selName : normName;
                    slot.StatsText.text = UiText.Format(UiTextIds.UI_BATTLE_0391,opt.Level,opt.Speed);
                    slot.StatsText.color = selected ? selStats : normStats;
                    slot.Button.SetInteractable(!_summonRequestPending);
                    slot.Button.SetVisible(true);
                }
                else
                {
                    _summonPetIds[i] = 0UL;
                    slot.Button.SetVisible(false);
                }
            }
            if (_summonConfirmButton != null)
                _summonConfirmButton.SetInteractable(_summonSelectedPetId != 0UL && !_summonRequestPending);
        }

        private void OnConfirmSummonPetClicked()
        {
            var client = _owner?.Client;
            if (client == null || _state == null || _summonSelectedPetId == 0UL || _summonRequestPending)
                return;
            ulong battleId = _state.BattleId;
            uint round = _lastRound;
            ulong heroId = _myId;
            ulong chosenPetId = _summonSelectedPetId;
            _summonRequestPending = true;
            _submittedActors.Add(heroId);
            if (_summonDrawer != null) _summonDrawer.gameObject.SetActive(false);

            if (!client.SubmitSummonPet(chosenPetId, success =>
            {
                if (_state?.BattleId != battleId || _lastRound != round) return;
                _summonRequestPending = false;
                if (!success) _submittedActors.Remove(heroId);
                SelectNextActorIfNeeded();
                RefreshActionBar();
            }))
            {
                _summonRequestPending = false;
                _submittedActors.Remove(heroId);
                RefreshActionBar();
                return;
            }
            ExitTargetMode();
            SelectNextActorIfNeeded();
            RefreshActionBar();
        }

        private void OnSurrenderClicked()
        {
            if (_owner?.Client == null || !_owner.Client.CanSurrenderNow || _surrenderConfirmStrip == null || _state == null)
                return;
            int allyPlayers = 0;
            for (int i = 0; i < _state.Actors.Count; i++)
            {
                var actor = _state.Actors[i];
                if (actor != null && actor.ActorType == eBattleActorType.BattleActorTypePlayer && actor.TeamIndex == _myTeam)
                    allyPlayers++;
            }
            if (_surrenderConfirmText != null)
            {
                _surrenderConfirmText.text = allyPlayers <= 1
                    ? UiText.Get(UiTextIds.UI_BATTLE_0392)
                    : UiText.Get(UiTextIds.UI_BATTLE_0393);
            }
            _surrenderConfirmStrip.gameObject.SetActive(!_surrenderConfirmStrip.gameObject.activeSelf);
        }

        private void OnConfirmSurrenderClicked()
        {
            if (_surrenderConfirmStrip != null) _surrenderConfirmStrip.gameObject.SetActive(false);
            SendSurrenderVote(true);
        }

        private void SendSurrenderVote(bool agree)
        {
            if (_surrenderRequestPending || _owner?.Client == null) return;
            _surrenderRequestPending = true;
            RefreshSurrenderUi();
            _owner.Client.SurrenderBattle(agree, _ =>
            {
                _surrenderRequestPending = false;
                RefreshSurrenderUi();
            });
        }

        private void RefreshSpectateHeader()
        {
            if (_spectateText == null) return;
            bool readOnly = IsReadOnly;
            _spectateText.gameObject.SetActive(readOnly);
            _stopWatchButton.SetVisible(readOnly);
            if (_spectate)
            {
                _spectateText.text = _observerCount > 0 ? UiText.Format(UiTextIds.UI_BATTLE_0394,_observerCount) : UiText.Get(UiTextIds.UI_BATTLE_0395);
                _stopWatchButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0021));
            }
            else if (_replay)
            {
                _stopWatchButton.SetText(UiText.Get(UiTextIds.UI_BATTLE_0396));
            }
        }

        private UiTextButton CreateReplayButton(string name, Rect rect, string label, Color plate, UnityEngine.Events.UnityAction onClick)
        {
            var button = BattleUiWidgets.CreateTextButton(name, _hudRoot, rect.x, rect.y, rect.width, rect.height,
                label, 22f, plate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(button.Plate, "button_9slice");
            button.Button.onClick.AddListener(onClick);
            return button;
        }

        private void SetReplayControlsVisible(bool visible)
        {
            _replayPrevButton?.SetVisible(visible);
            _replayPauseButton?.SetVisible(visible);
            _replayNextButton?.SetVisible(visible);
            _replaySpeedButton?.SetVisible(visible);
            _replaySkipButton?.SetVisible(visible);
            if (_replayJumpInputPlate != null) _replayJumpInputPlate.gameObject.SetActive(visible);
            _replayJumpButton?.SetVisible(visible);
            _replayStatsButton?.SetVisible(visible);
            _replayOverlay?.SetVisible(visible);
        }

        private void OnReplayJumpClicked()
        {
            if (!_replay) return;
            string raw = (_replayJumpInput != null ? _replayJumpInput.text : string.Empty)?.Trim();
            if (int.TryParse(raw, out int round) && round >= 1)
            {
                _owner?.RequestReplayJumpRound(round);
            }
            else
            {
                _owner?.ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0397), true);
            }
        }

        private bool IsPveBattle()
        {
            if (_state == null) return true;
            return !BattleHudLogic.IsPvp(_state.Actors, _myTeam);
        }

        private bool HasCaptureTarget()
        {
            if (_state == null || !IsPveBattle()) return false;
            foreach (var actor in _state.Actors)
                if (CanCapture(actor)) return true;
            return false;
        }

        private bool CanRecallPet(BattleActorState pet) => FindMyActor()?.ActorId == _myId &&
            pet != null && pet.ActorType == eBattleActorType.BattleActorTypePet && pet.OwnerPlayerId == _myId &&
            pet.Fled && !pet.IsDead && pet.WithdrawUntilRound > 0 && _state != null && _state.RoundIndex >= pet.WithdrawUntilRound;

        private BattleActorState FindRecallablePet()
        {
            if (_state != null) foreach (var actor in _state.Actors) if (CanRecallPet(actor)) return actor;
            return null;
        }

        private string RecallWaitHint()
        {
            if (_state != null) foreach (var actor in _state.Actors)
                if (actor.ActorType == eBattleActorType.BattleActorTypePet && actor.OwnerPlayerId == _myId &&
                    actor.Fled && !actor.IsDead && actor.WithdrawUntilRound > _state.RoundIndex)
                    return UiText.Format(UiTextIds.UI_BATTLE_0398,actor.WithdrawUntilRound - _state.RoundIndex);
            return string.Empty;
        }

        private bool CanCapture(BattleActorState target)
        {
            var owner = FindMyActor();
            return IsPveBattle() && owner != null && target != null &&
                owner.ActorType == eBattleActorType.BattleActorTypePlayer &&
                target.ActorType == eBattleActorType.BattleActorTypeMonster && target.TeamIndex != _myTeam &&
                target.CapturePetTableId != 0 && target.CapturedByPlayerId == 0 &&
                !target.IsDead && !target.Fled && owner.Level >= target.CaptureMinLevel;
        }

        private BattleActorState FindMyActor()
        {
            if (_state == null || _actingId == 0) return null;
            return FindActor(_actingId);
        }

        private bool IsControlled(BattleActorState actor) => actor != null && _myId != 0 &&
            (actor.ActorId == _myId || actor.ActorType == eBattleActorType.BattleActorTypePet && actor.OwnerPlayerId == _myId);

        /// <summary>归玩家指挥的单位:角色,和带技能的宝宝(没技能的宝宝一直由系统出手)。与服务端 SetActorAuto 同口径。</summary>
        private bool IsCommanded(BattleActorState actor)
            => IsControlled(actor) && (actor.ActorId == _myId || actor.SkillRanks.Count > 0);

        /// <summary>角色倒下而宝宝还在场时,自动照样能开关。</summary>
        private bool HasCommandedUnitInBattle()
        {
            if (_state == null) return false;
            foreach (var actor in _state.Actors)
                if (IsCommanded(actor) && !actor.IsDead && !actor.Fled) return true;
            return false;
        }

        /// <summary>「角色」「宠物」键上写出保存着的自动指令。</summary>
        private void RefreshAutoCommandNames(BattleStateS2C state)
        {
            string character = null, pet = null;
            if (state != null)
            {
                foreach (var actor in state.Actors)
                {
                    if (!IsCommanded(actor)) continue;
                    if (actor.ActorId == _myId) character = AutoCommandName(state, actor);
                    else pet ??= AutoCommandName(state, actor);
                }
            }
            _commandRing.SetAutoCommandNames(character, pet);
        }

        /// <summary>这个单位保存着的自动指令叫什么;没存就是系统选技能。</summary>
        private static string AutoCommandName(BattleStateS2C state, BattleActorState actor)
        {
            foreach (var command in state.SelfAutoCommands)
            {
                if (command.ActorType != actor.ActorType || command.PetId != actor.PetId || command.Action == null) continue;
                switch (command.Action.ActionType)
                {
                    case eBattleActionType.BattleActionAttack: return UiText.Get(UiTextIds.UI_BATTLE_0001);
                    case eBattleActionType.BattleActionDefend: return UiText.Get(UiTextIds.UI_ATTRIBUTE_0100);
                    case eBattleActionType.BattleActionSkill:
                    {
                        uint skillId = command.Action.SkillTableId;
                        return Skills.SkillUiRoot.FindPresentation(skillId)?.name ?? Skills.SkillCatalog.Name(skillId);
                    }
                }
            }
            return UiText.Get(UiTextIds.UI_BATTLE_0577);
        }

        private bool IsSubmitted(ulong id) => _submittedActors.Contains(id) ||
            _state != null && _state.PendingActorIds.Count > 0 && !_state.PendingActorIds.Contains(id);

        private void SelectNextActorIfNeeded()
        {
            bool Available(BattleActorState a) => IsControlled(a) && !a.IsDead && !a.Fled && !a.IsAuto && !IsSubmitted(a.ActorId);
            if (Available(FindActor(_actingId)) || _state == null) return;
            foreach (var actor in _state.Actors)
                if (Available(actor)) { _actingId = actor.ActorId; ExitTargetMode(); EnsureSkillCatalog(); return; }
        }

        private void SelectActingActor(ulong id)
        {
            if (IsReadOnly || _playing || _phase != BattlePhase.WaitingAction || !IsControlled(FindActor(id))) return;
            _actingId = id;
            ExitTargetMode();
            EnsureSkillCatalog();
            RefreshActionBar();
        }

        private void EnsureSkillCatalog()
        {
            var actor = FindMyActor();
            var source = MmorpgClient.Game.Skills.SkillBookClient.Instance;
            if (IsReadOnly || source == null || !IsControlled(actor)) return;
            ulong actorId = actor.ActorId;
            source.EnsureBattleCatalog(actor.ActorType == eBattleActorType.BattleActorTypePet ? actor.PetId : 0, success =>
            {
                if (!success || _actingId != actorId) return;
                if (_skillPanel.gameObject.activeSelf) PopulateSkillPanel();
                if (_skillDetailCard != null && _skillDetailCard.IsVisible && _skillDetailCard.CurrentSkillId != 0u)
                {
                    uint id = _skillDetailCard.CurrentSkillId;
                    var me = FindMyActor();
                    bool isPassive = me != null && !me.SkillTableIds.Contains(id) && me.RuntimeSkills.Contains(id);
                    ShowSkillDetail(id, isPassive, _pending == PendingKind.Skill && _pendingSkillId == id);
                }
            });
        }

        private void SetHint(string value)
        {
            if (_hintText != null) _hintText.text = value ?? string.Empty;
        }

        /// <summary>
        /// 双形态战斗布局切换（横屏 2560×1080 问道式圆环 ↔ 竖屏 1080×1920 上敌下我 + 底部 4+3 拇指指令栏）：
        /// 仅在非播片期由 BattleUiRoot 调用；播片中由 ViewportProfileService 延后至回合结束，绝不打断 AckTurnPlayed。
        /// </summary>
        public void ApplyOrientationLayout(Viewport.ViewportSnapshot snapshot)
        {
            if (_root == null) return;
            bool portrait = snapshot.IsPortrait;
            float w = portrait ? BattlePortraitProfile.DesignWidth : QdaoUguiTheme.DesignWidth;
            float h = portrait ? BattlePortraitProfile.DesignHeight : QdaoUguiTheme.DesignHeight;

            SetLayerSize(_root, w, h);
            SetLayerSize(_world, w, h);
            SetLayerSize(_stageRoot, w, h);
            SetLayerSize(_fxLayer, w, h);
            SetLayerSize(_plateLayer, w, h);
            SetLayerSize(_numberLayer, w, h);
            SetLayerSize(_overlayLayer, w, h);
            SetLayerSize(_hudRoot, w, h);

            _commandRing?.ApplyOrientationLayout(portrait);

            float topOffset = portrait ? Mathf.Max(0f, snapshot.LogicalSafeTopInsetPx) : 0f;
            PlaceRect(_timerRoot, OffsetY(portrait ? BattlePortraitProfile.TimerRect : TimerRect, topOffset));
            PlaceRect(_phaseText?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.PhaseRect : new Rect(40f, 98f, 620f, 36f), topOffset));
            PlaceRect(_pendingText?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.PendingRect : PendingTextRect, topOffset));
            PlaceRect(_spectateText?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.SpectateInfoRect : new Rect(40f, 170f, 620f, 40f), topOffset));
            PlaceRect(_channelBanner?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.ChannelBannerRect : ChannelBannerRect, topOffset));
            PlaceRect(_reconnectButton?.Rect, OffsetY(portrait ? BattlePortraitProfile.ReconnectRect : ReconnectRect, topOffset));

            float bottomLift = portrait ? Mathf.Max(0f, snapshot.LogicalSafeBottomInsetPx) : 0f;
            PlaceRect(_targetHintText?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.TargetHintRect : TargetHintRect, -bottomLift));
            PlaceRect(_confirmButton?.Rect, OffsetY(portrait ? BattlePortraitProfile.ConfirmRect : ConfirmRect, -bottomLift));
            PlaceRect(_cancelButton?.Rect, OffsetY(portrait ? BattlePortraitProfile.CancelRect : CancelRect, -bottomLift));
            PlaceRect(_hintText?.rectTransform, OffsetY(portrait ? BattlePortraitProfile.HintRect : HintRect, -bottomLift));
            PlaceRect(_stopWatchButton?.Rect, OffsetY(portrait ? BattlePortraitProfile.StopWatchRect : StopWatchRect, -bottomLift));
            PlaceRect(_surrenderButton?.Rect, OffsetY(portrait ? BattlePortraitProfile.SurrenderRect : SurrenderButtonRect, -bottomLift));
            PlaceRect(_skillPanel, portrait ? BattlePortraitProfile.SkillPanelRect : new Rect(830f, 380f, 900f, 400f));
            _itemBagPanel?.ApplyOrientation();
            _skillDetailCard?.ApplyOrientation(portrait, topOffset, bottomLift);

            // 战斗已打开且非播片态时，立即按新方向重排全员 10v10 阵位与深度缩放
            if (_state != null && !IsPresentingTurn)
                ApplyState(_state);
        }

        private static void SetLayerSize(RectTransform rect, float w, float h)
        {
            if (rect == null) return;
            rect.sizeDelta = new Vector2(w, h);
        }

        private static Rect OffsetY(Rect rect, float deltaY)
            => new Rect(rect.x, rect.y + deltaY, rect.width, rect.height);

        private static void PlaceRect(RectTransform rect, Rect target)
        {
            if (rect == null) return;
            rect.anchoredPosition = new Vector2(target.x, -target.y);
            rect.sizeDelta = new Vector2(target.width, target.height);
        }
    }

    /// <summary>技能元数据对应的目标显示范围，不计算伤害、消耗或施放资格。</summary>
    public static class BattleTargetPresentation
    {
        // BuffTable.BattleOp 的取值，与服务端 BattleEffectOp 一致。
        private const uint BattleOpDamage = 1u;
        private const uint BattleOpRetreatPet = 17u;
        private const uint BattleOpCopyTargetSkill = 26u;
        private const uint BattleOpPrepareCast = 27u;

        /// <summary>
        /// 配置技能在阵营、生死之外的目标限制，与服务端 ConfiguredTargetAllowed 读同一份配表、用同一组规则：
        /// 舍身类不能对自己放，退敌只认宝宝，复制不认首领。只决定点得到谁，能否出手仍由服务端校验。
        /// </summary>
        public static bool AllowsConfiguredTarget(SkillTable skill, System.Func<uint, BuffTable> findBuff,
            ulong actingId, BattleActorState target)
        {
            if (skill == null || skill.BattleModel != 1u || target == null) return true;
            if (skill.HealthCostMode == 2u && target.ActorId == actingId) return false;
            foreach (uint effectId in skill.Effect)
            {
                uint battleOp = findBuff(effectId)?.BattleOp ?? 0u;
                if (battleOp == BattleOpRetreatPet && target.ActorType != eBattleActorType.BattleActorTypePet) return false;
                if (battleOp == BattleOpCopyTargetSkill && target.IsBoss) return false;
            }
            return true;
        }

        /// <summary>
        /// 直接伤害技能一次最多打几个目标，宝宝看 pet_max_targets（与服务端 isMultiTargetSkill 同口径）。
        /// 配置技能没有直伤（含蓄力后直伤）时返回 0：首领试炼的「聚火 / 溅射」折减只作用于直伤。
        /// </summary>
        public static uint DirectDamageTargetCount(SkillTable skill, System.Func<uint, BuffTable> findBuff, bool casterIsPet)
        {
            if (skill == null) return 0u;
            bool dealsDirectDamage = skill.BattleModel != 1u;
            foreach (uint effectId in skill.Effect)
                dealsDirectDamage |= findBuff(effectId)?.BattleOp is BattleOpDamage or BattleOpPrepareCast;
            return !dealsDirectDamage ? 0u : casterIsPet ? skill.PetMaxTargets : skill.MaxTargets;
        }

        public static bool AllowsTarget(string targetTeam, ulong actingId, uint actingTeam,
            ulong targetId, uint targetTeamIndex, bool isDead, bool fled, bool allowDeadTarget = false)
        {
            if (fled || isDead && !allowDeadTarget) return false;
            if (string.Equals(targetTeam, "enemy", System.StringComparison.OrdinalIgnoreCase))
                return targetTeamIndex != actingTeam;
            if (string.Equals(targetTeam, "ally", System.StringComparison.OrdinalIgnoreCase))
                return targetTeamIndex == actingTeam;
            if (string.Equals(targetTeam, "self", System.StringComparison.OrdinalIgnoreCase))
                return actingId != 0 && targetId == actingId;
            // 旧技能和缺少元数据的道具保留既有可选范围，避免因展示目录未同步而不可操作。
            return true;
        }
    }
}
