using System.Collections;
using System.Collections.Generic;
using MmorpgClient.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.FestivalBeast;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.CoreLoop;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.TrialJournal;
using MmorpgClient.UI.Ugui.Tweening;
using MmorpgClient.World.Tianyong;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 回合战斗 UI 总根(UGUI 悬浮层):
    ///   - 自建独立 Canvas(sortingOrder 高于 QdaoUgui 主画布);
    ///   - 持有排队面板、挑战弹窗、全屏战斗屏、结算屏、提示 toast;
    ///   - 只调用/订阅 BattleClient API 契约(Game/Battle/BattleClient.cs,NET 路实现),
    ///     实例解析集中在 <see cref="ResolveBattleClient"/> 一处;
    ///   - 重连:Phase 由 None 直接变 WaitingAction/Resolving 时自动打开战斗屏;
    ///   - OnTurnResult 事件流播完后调用 AckTurnPlayed();
    ///   - 观战(SpectateClient):入口面板 + 复用 BattleScreen 的只读模式;
    ///     观战回合播放不 Ack(只读流无该契约),新回合直接抢占旧播放;
    ///   - 战斗直连(turn-based §22 D74):开局直连未就绪时不弹 toast(底部提示 / 相位文字 / 超过宽限期的横幅已在说明),
    ///     就绪再补「战斗开始!」;常驻横幅与「重新连接」由 BattleScreen 按 BattleClient 状态轮询显示,
    ///     战斗屏开着时连不上不再 toast;屏没开时(大厅重连后直连起不来)toast 一次;
    ///     屏没开而本人仍有对局时,主城入口借作「连接战斗中…」/「重新连接战斗」/「返回战斗」(见 DecideEntryMode);
    ///     直连就绪补拉回来的权威状态由 Update 按引用比较交给已开的战斗屏(补拉不经回合播放,相位也可能不变)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleUiRoot : MonoBehaviour
    {
        public static BattleUiRoot Instance { get; private set; }

        /// <summary>
        /// 全局 toast 文字矩形(设计坐标,y 向下;ToastRoot 在战斗层之上)。战斗屏内的居中常驻提示
        /// (直连横幅 <see cref="BattleScreen.ChannelBannerRect"/>)必须让开这一带,否则 toast 期间叠字。
        /// </summary>
        public static readonly Rect ToastRect = new Rect(680f, 150f, 1200f, 56f);
        public static readonly Rect CharacterDetailsRect = new Rect(40f, 994f, 180f, 54f);
        public static readonly Rect PetDetailsRect = new Rect(236f, 994f, 180f, 54f);

        private AppBootstrap _app;
        private BattleClient _client;
        private bool _clientBound;
        private SpectateClient _spectate;
        private bool _spectateBound;
        private Game.GameClient _boundGameClient;
        private PlayerFeaturesClient _boundFeatures;
        private bool _stopping;

        private GameObject _canvasGo;
        private RectTransform _hudRoot;      // 主城入口按钮，独立排序 140
        private RectTransform _windowRoot;
        private GameObject _battleLayerGo;   // 全屏底 + 战斗屏
        private RectTransform _battleRoot;
        private Image _sceneDimImage;
        private Image _sceneBaguaImage;
        private UnityEngine.Transform _hiddenActorWorldRoot;
        private RectTransform _bannerRoot;   // 场景非阻断轻量战果浮条层（无暗罩、不挡场景操作）
        private RectTransform _modalResultRoot;
        private RectTransform _modalPopupRoot;
        private RectTransform _toastRoot;
        private Image _modalDim;
        private TMP_Text _toastText;

        /// <summary>播片期间延后方向切换，动作播完再触发；之后等「回合结束」的几秒可以切，否则全员自动时一直没有空档。</summary>
        public bool IsSwitchDeferred => _playing && _battleScreen != null && _battleScreen.IsPresentingTurn;

        private UiTextButton _entryButton;
        private BattleEntryMode _entryMode = BattleEntryMode.Battle;   // 「战斗」入口当前的用途(见 DecideEntryMode)
        private UiTextButton _spectateEntryButton;
        private UiTextButton _reportEntryButton;
        private UiTextButton _characterDetailsButton, _petDetailsButton;
        private BattleQueuePanel _queuePanel;
        // 这一次排队是随队伍被带入的(队伍补位匹配)时,记下采纳时写进排队面板状态行的说明;否则为 null。
        // 排队结束时要把那句话换掉,而 BattleClient 在发相位事件之前就清了 QueueAdopted,到那时已经读不到。
        private string _adoptedQueueHint;
        private SpectatePanel _spectatePanel;
        private BattleReportPanel _reportPanel;
        private BattleChallengePopup _challengePopup;
        private BattleScreen _battleScreen;
        private BattleResultBanner _resultBanner;
        private BattleResultPanel _resultPanel;
        // 近期战斗结果补弹(服务端 docs/design/battle-result-recovery.md §7):补查到的、玩家还没看过的结果在这里排队,
        // 空闲时(没有战斗屏、观战屏,也没有结算面板在显示)逐个弹,确认一局再弹下一局;弹出时告诉补查客户端,由它确认已读。
        private BattleResultRecoveryClient _recovery;
        private BattleReportClient _reports;
        private readonly Queue<PlayerBattleResult> _recoveredResults = new Queue<PlayerBattleResult>();
        private ulong _recoveredShowingId; // 结算面板上正在显示的补弹局;0 = 没有(面板空着,或显示的是现场结算)

        private bool _battleOpen;
        private bool _playing;
        private bool _resultShowing;
        private bool _bannerShowing;
        private BattleEndS2C _lastBannerEnd;
        private uint _lastBannerTeam;
        private BattleEndS2C _pendingEnd;
        private Coroutine _playCo;
        private Coroutine _toastCo;
        // 直连就绪时要补的 toast(开局未就绪 →「战斗开始!」;判定连不上后恢复 →「已重新连接…」);null = 不补
        private string _channelReadyToast;

        // 观战屏状态(与参战流程分离:两条播放链互不复用协程句柄)
        private bool _spectateOpen;
        private bool _spectatePlaying;
        private Coroutine _spectatePlayCo;
        private TurnResultS2C _spectatePlayingResult; // 播放被新回合抢占时用其 State 收尾
        private SpectateEndS2C _pendingSpectateEnd;

        // 战报回放状态(离线只读播放,不依赖战斗直连)
        private bool _replayOpen;
        private BattleReplayPlayer _replayPlayer;
        private Coroutine _replayPlayCo;

        /// <summary>供子面板取 BattleClient(可能为 null:NET 路尚未初始化)。</summary>
        public BattleClient Client => _client;
        public BattleMatchEntryClient MatchEntry => Team.TeamUiRoot.Instance?.MatchEntry;

        /// <summary>供子面板取 SpectateClient(可能为 null:NET 路尚未初始化)。</summary>
        public SpectateClient Spectate => _spectate;

        /// <summary>供子面板取 BattleReportClient(可能为 null:NET 路尚未初始化)。</summary>
        public BattleReportClient Reports => _reports;

        /// <summary>供切磋倒计时弹窗取装备流派协调器（仅进房前可用）。</summary>
        internal PlayerFeaturesClient Features => _boundFeatures;

        /// <summary>战斗层(参战屏、观战屏或战报回放屏)正在显示；资料窗口据此进入战斗只读状态。</summary>
        public bool IsBattleLayerVisible => _battleOpen || _spectateOpen || _replayOpen;
        /// <summary>当前是否处于实时观战屏（不含参战与离线回放，供锦标赛观战喝彩浮条精准挂载）。</summary>
        public bool IsSpectating => _spectateOpen;
        internal BattleScreen ActiveBattleScreen => _battleOpen ? _battleScreen : null;

        /// <summary>核心玩法 HUD 的可见单位角标入口；只更新表现，不改战斗状态。</summary>
        public void SetCoreLoopActorMarkers(ulong telegraphTargetId, ulong protectedGuardActorId)
        {
            if (_battleOpen) _battleScreen?.SetCoreLoopActorMarkers(telegraphTargetId, protectedGuardActorId);
        }

        // ── 生命周期 ────────────────────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            EnsureSpawned();
        }

        /// <summary>场景屏入口调用,保证战斗 UI 层存在(重复调用无副作用)。</summary>
        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var go = new GameObject("[BattleUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<BattleUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            MmorpgClient.Game.UiDomainEvents.ToastRequested += HandleToastRequested;
            Viewport.ViewportProfileService.DeferSwitchPredicate = () => Instance != null && Instance.IsSwitchDeferred;
        }

        private void Update()
        {
            if (_stopping) return;
            EnsureBound();
            if (!HasLiveCanvas) return;

            // 兜底自愈:重连补拉完成但事件时序错位时,按 Phase+State 打开战斗屏
            // (观战屏开着时不抢:观战与排队/战斗由服务端 D11 互斥,不该同时发生)
            if (_clientBound && _client != null && !_battleOpen && !_spectateOpen && _client.State != null &&
                (_client.Phase == BattlePhase.WaitingAction || _client.Phase == BattlePhase.Resolving))
            {
                EnsureBattleOpen();
            }
            ResyncOpenBattleScreen();

            _queuePanel?.Tick();
            _challengePopup?.Tick();
            _battleScreen?.Tick();
            RefreshEntryVisibility();
        }

        /// <summary>
        /// 战斗屏已开时补刷权威状态。直连就绪时 BattleClient 用 GetBattleState 补拉(turn-based §22 D74:
        /// 未就绪期间的回合结果被服务端丢弃、不补发),补拉结果只改 BattleClient.State,没有事件把它交给屏。
        /// 不补刷的话,已提交后断线、恢复时已进下一回合的玩家会停在旧回合:「已提交」、按钮全灰,
        /// 只能等服务端超时默认出手。判定见 <see cref="BattleHudLogic.NeedsScreenResync"/>。
        /// </summary>
        private void ResyncOpenBattleScreen()
        {
            if (_stopping || !HasLiveCanvas || !_clientBound || _client == null || _battleScreen == null) return;
            var state = _client.State;
            if (!BattleHudLogic.NeedsScreenResync(_battleOpen, _playing, _client.Phase, state, _battleScreen.CurrentState))
                return;
            _battleScreen.ApplyState(state);
        }

        private bool HasLiveCanvas => _canvasGo != null && _battleRoot != null && _battleLayerGo != null &&
            _modalResultRoot != null && _modalPopupRoot != null;

        private void OnEnable()
        {
            _stopping = false;
            UiText.LanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            _stopping = true;
            UiText.LanguageChanged -= HandleLanguageChanged;
            if (_sceneDimImage != null) RealtimeTween.Kill(_sceneDimImage.gameObject);
            if (_sceneBaguaImage != null) RealtimeTween.Kill(_sceneBaguaImage.gameObject);
            SyncWorldActorsForBattle(false);
            UnbindClient();
            if (_spectate?.Phase == SpectatePhase.Ended) _spectate.AckEnd();
            UnbindSpectate();
            UnbindGameClient();
            StopAllCoroutines();
            _playCo = _toastCo = _spectatePlayCo = _replayPlayCo = null;
            _playing = _spectatePlaying = false;
            HideResultBannerOnly();
            _replayPlayer = null;
            _replayOpen = false;
        }

        private void HandleLanguageChanged(string _)
        {
            if (_stopping) return;
            _challengePopup?.RefreshLocalizedTexts();
        }

        private void OnDestroy()
        {
            MmorpgClient.Game.UiDomainEvents.ToastRequested -= HandleToastRequested;
            OnDisable();
            _queuePanel?.Hide();
            _spectatePanel?.Hide();
            _battleScreen?.Dispose();
            _battleScreen = null;
            if (Instance == this)
            {
                Viewport.ViewportProfileService.DeferSwitchPredicate = null;
                Instance = null;
            }
        }

        private void UnbindGameClient()
        {
            if (_boundFeatures != null)
            {
                _boundFeatures.OnChanged -= HandleFeaturesChanged;
                _boundFeatures.OnEquipLoadoutSwitched -= HandleEquipLoadoutSwitched;
                _boundFeatures = null;
            }
            if (_boundGameClient != null)
            {
                _boundGameClient.OnDisconnected -= HandleDisconnected;
                SyncWorldActorsForBattle(false);
                _boundGameClient = null;
            }
        }

        // ── 绑定 ────────────────────────────────────────────

        private void EnsureBound()
        {
            if (_stopping) return;
            if (_app == null)
            {
                _app = FindAnyObjectByType<AppBootstrap>();
                if (_app == null) { BindSources(null, null, null); return; }
            }
            if (_canvasGo == null) BuildCanvas();
            var game = _app.GameClient;
            BindSources(game != null ? ResolveBattleClient() : null,
                game != null ? ResolveSpectateClient() : null, game);
        }

        private void BindSources(BattleClient client, SpectateClient spectate, Game.GameClient game)
        {
            bool battleChanged = !ReferenceEquals(_client, client) || _clientBound != (client != null);
            bool spectateChanged = !ReferenceEquals(_spectate, spectate) || _spectateBound != (spectate != null);
            if (battleChanged || spectateChanged || !ReferenceEquals(_boundGameClient, game)) HandleDisconnected();
            if (battleChanged)
            {
                UnbindClient();
                _client = client;
                if (client != null)
                {
                    BindClient();
                    _clientBound = true;
                }
            }
            if (spectateChanged)
            {
                UnbindSpectate();
                _spectate = spectate;
                if (spectate != null)
                {
                    BindSpectate();
                    _spectateBound = true;
                }
            }
            if (!ReferenceEquals(_boundGameClient, game))
            {
                UnbindGameClient();
                _boundGameClient = game;
                if (_boundGameClient != null)
                {
                    _boundGameClient.OnDisconnected += HandleDisconnected;
                    _boundFeatures = _boundGameClient.Features;
                    if (_boundFeatures != null)
                    {
                        _boundFeatures.OnChanged += HandleFeaturesChanged;
                        _boundFeatures.OnEquipLoadoutSwitched += HandleEquipLoadoutSwitched;
                    }
                    if (IsBattleLayerVisible) SyncWorldActorsForBattle(true);
                }
            }
        }

        private void HandleFeaturesChanged()
        {
            if (_stopping) return;
            if (_challengePopup != null && _challengePopup.IsVisible)
                _challengePopup.RefreshLoadoutBar();
        }

        private void HandleEquipLoadoutSwitched(SwitchEquipLoadoutResponse response)
        {
            if (_stopping) return;
            if (_challengePopup != null && _challengePopup.IsVisible)
            {
                ShowToast(EquipLoadoutModel.BuildSwitchToast(response));
                _challengePopup.RefreshLoadoutBar();
            }
        }

        /// <summary>
        /// 解析 BattleClient 单例(契约:挂接方式与 GameClient 现有模式一致)。
        /// UI 路只在此一处取实例;若 NET 路以其他方式暴露实例,仅需改本方法。
        /// </summary>
        private static BattleClient ResolveBattleClient() => BattleClient.Instance;

        /// <summary>解析 SpectateClient 单例(挂接方式照 ResolveBattleClient)。</summary>
        private static SpectateClient ResolveSpectateClient() => SpectateClient.Instance;

        private void BindClient()
        {
            _client.OnPhaseChanged += HandlePhaseChanged;
            _client.OnBattleStart += HandleBattleStart;
            _client.OnTurnResult += HandleTurnResult;
            _client.OnBattleEnd += HandleBattleEnd;
            _client.OnChallengeInvite += HandleChallengeInvite;
            _client.OnChallengeResult += HandleChallengeResult;
            _client.OnQueueStatus += HandleQueueStatus;
            _client.OnAutoStateChanged += HandleAutoStateChanged;
            _client.OnSurrenderVoteChanged += HandleSurrenderVoteChanged;
            _client.OnBattlePrepChanged += HandleBattlePrepChanged;
            _client.OnTeamPingsChanged += HandleTeamPingsChanged;
            _client.OnError += HandleClientError;
            _client.OnBattleChannelReady += HandleBattleChannelReady;
            _client.OnBattleChannelFailed += HandleBattleChannelFailed;
            _client.OnBattleVoidNotice += HandleBattleVoidNotice;
            // 补查客户端与战报客户端均在 GameClient 构造时挂接,生命周期与 BattleClient 一致,随它一起绑。
            _recovery = BattleResultRecoveryClient.Instance;
            if (_recovery != null) _recovery.OnRecoveredResult += HandleRecoveredResult;
            _reports = BattleReportClient.Instance;
            if (_reports != null)
            {
                _reports.OnListUpdated += HandleBattleReportList;
                _reports.OnReplayLoaded += HandleBattleReplayLoaded;
                _reports.OnError += HandleBattleReportError;
            }
        }

        private void UnbindClient()
        {
            _clientBound = false;
            if (_recovery != null)
            {
                _recovery.OnRecoveredResult -= HandleRecoveredResult;
                _recovery = null;
            }
            if (_reports != null)
            {
                _reports.OnListUpdated -= HandleBattleReportList;
                _reports.OnReplayLoaded -= HandleBattleReplayLoaded;
                _reports.OnError -= HandleBattleReportError;
                _reports = null;
            }
            if (_client == null) return;
            _client.OnPhaseChanged -= HandlePhaseChanged;
            _client.OnBattleStart -= HandleBattleStart;
            _client.OnTurnResult -= HandleTurnResult;
            _client.OnBattleEnd -= HandleBattleEnd;
            _client.OnChallengeInvite -= HandleChallengeInvite;
            _client.OnChallengeResult -= HandleChallengeResult;
            _client.OnQueueStatus -= HandleQueueStatus;
            _client.OnAutoStateChanged -= HandleAutoStateChanged;
            _client.OnSurrenderVoteChanged -= HandleSurrenderVoteChanged;
            _client.OnBattlePrepChanged -= HandleBattlePrepChanged;
            _client.OnTeamPingsChanged -= HandleTeamPingsChanged;
            _client.OnError -= HandleClientError;
            _client.OnBattleChannelReady -= HandleBattleChannelReady;
            _client.OnBattleChannelFailed -= HandleBattleChannelFailed;
            _client.OnBattleVoidNotice -= HandleBattleVoidNotice;
            _client = null;
        }

        private void BindSpectate()
        {
            _spectate.OnPhaseChanged += HandleSpectatePhaseChanged;
            _spectate.OnSpectateState += HandleSpectateState;
            _spectate.OnSpectateTurn += HandleSpectateTurn;
            _spectate.OnSpectateEnd += HandleSpectateEnd;
            _spectate.OnListUpdated += HandleSpectateList;
            _spectate.OnError += HandleSpectateError;
        }

        private void UnbindSpectate()
        {
            _spectateBound = false;
            if (_spectate == null) return;
            _spectate.OnPhaseChanged -= HandleSpectatePhaseChanged;
            _spectate.OnSpectateState -= HandleSpectateState;
            _spectate.OnSpectateTurn -= HandleSpectateTurn;
            _spectate.OnSpectateEnd -= HandleSpectateEnd;
            _spectate.OnListUpdated -= HandleSpectateList;
            _spectate.OnError -= HandleSpectateError;
            _spectate = null;
        }

        // ── Canvas 构建(缩放参数与 QdaoUguiRuntime 保持一致:Expand) ──

        private void BuildCanvas()
        {
            EnsureEventSystem();

            _canvasGo = new GameObject(
                "[BattleUgui]",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200; // QdaoUgui 主画布是 100,战斗层压在其上
            // 战斗屏 20 个单位常驻呼吸缩放:pixelPerfect 会把 ±2% 缩放吸附成整像素台阶,
            // 且每个动画元素都要做像素吸附;Unity 文档也不建议对动画 UI 开启
            canvas.pixelPerfect = false;

            var scaler = _canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            // Expand:2560×1080 设计面在任何更窄比例(1920×1080 / 1920×1200 / 手机 19.5:9)下都不裁横向,
            // 只在上下多出空间(BattleUiLayout.VisibleDesignRect);右下命令环/取消自动/角色卡等按绝对
            // 设计坐标铺到 x=2520 的控件因此始终可见。MatchWidthOrHeight 0.5 在 1920×1080 会把两侧各裁 171px
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;

            // 层级(兄弟顺序即绘制顺序):HUD < 战斗全屏 < 模态 < toast
            _hudRoot = CreateDesignRoot("HudRoot", _canvasGo.transform);
            QdaoUguiFactory.ConfigureHudCanvas(_hudRoot);
            _windowRoot = CreateDesignRoot("WindowRoot", _canvasGo.transform);

            _battleLayerGo = new GameObject("BattleLayer", typeof(RectTransform));
            var battleLayerRect = (RectTransform)_battleLayerGo.transform;
            battleLayerRect.SetParent(_canvasGo.transform, false);
            Stretch(battleLayerRect);
            // 问道式实景战斗：保留当前大世界地图，铺全屏径向暗角暖黑蒙皮并吸收空白点击，不切专用战斗底图也不加黑边。
            var dimColor = new Color(
                BattleUiStyle.BattleBackdropShade.r,
                BattleUiStyle.BattleBackdropShade.g,
                BattleUiStyle.BattleBackdropShade.b,
                BattleUiStyle.BattleBackdropEdgeAlpha);
            _sceneDimImage = BattleUiWidgets.CreateStretchPanel(
                "BattleBackdropShade", battleLayerRect, dimColor, raycastTarget: true);
            _sceneDimImage.sprite = BattleUiStyle.ResolveSceneDimVignetteSprite();
            _sceneDimImage.type = Image.Type.Simple;
            _sceneDimImage.preserveAspect = false;
            _battleRoot = CreateDesignRoot("BattleRoot", battleLayerRect);

            _bannerRoot = CreateDesignRoot("BannerRoot", _canvasGo.transform);

            var modalLayer = new GameObject("ModalLayer", typeof(RectTransform));
            var modalRect = (RectTransform)modalLayer.transform;
            modalRect.SetParent(_canvasGo.transform, false);
            Stretch(modalRect);
            _modalDim = BattleUiWidgets.CreateStretchPanel("ModalDim", modalRect, BattleUiStyle.ModalDim);
            _modalResultRoot = CreateDesignRoot("ResultRoot", modalRect);
            _modalPopupRoot = CreateDesignRoot("PopupRoot", modalRect);

            _toastRoot = CreateDesignRoot("ToastRoot", _canvasGo.transform);

            // ── 内容 ──
            _entryButton = BattleUiWidgets.CreateFramedTextButton("BattleEntry", _hudRoot,
                BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(0),
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, UiText.Get(UiTextIds.UI_BATTLE_0422), BattleUiStyle.HudEntryFontSize,
                BattleUiStyle.HudEntryAccentPlate, BattleUiStyle.HudEntryAccentFrame, BattleUiStyle.HudEntryText,
                BattleUiStyle.HudEntryFrame);
            _entryButton.Button.onClick.AddListener(OnEntryClicked);
            _entryButton.SetVisible(false);
            WorldHudNavigation.Register(WorldHudEntry.Battle, _entryButton.Rect, _entryButton.Button, _entryButton.Label);

            _spectateEntryButton = BattleUiWidgets.CreateFramedTextButton("SpectateEntry", _hudRoot,
                BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(1),
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, UiText.Get(UiTextIds.GAME_BATTLE_0179), BattleUiStyle.HudEntryFontSize,
                BattleUiStyle.HudEntryPlate, BattleUiStyle.HudEntryFrameColor, BattleUiStyle.HudEntryText,
                BattleUiStyle.HudEntryFrame);
            _spectateEntryButton.Button.onClick.AddListener(OnSpectateEntryClicked);
            _spectateEntryButton.SetVisible(false);
            WorldHudNavigation.Register(WorldHudEntry.Spectate, _spectateEntryButton.Rect, _spectateEntryButton.Button, _spectateEntryButton.Label);

            _reportEntryButton = BattleUiWidgets.CreateFramedTextButton("BattleReportEntry", _hudRoot,
                BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(2),
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, UiText.Get(UiTextIds.UI_BATTLE_0423), BattleUiStyle.HudEntryFontSize,
                BattleUiStyle.HudEntryPlate, BattleUiStyle.HudEntryFrameColor, BattleUiStyle.HudEntryText,
                BattleUiStyle.HudEntryFrame);
            _reportEntryButton.Button.onClick.AddListener(OnReportEntryClicked);
            _reportEntryButton.SetVisible(false);
            WorldHudNavigation.Register(WorldHudEntry.BattleReport, _reportEntryButton.Rect, _reportEntryButton.Button, _reportEntryButton.Label);

            _queuePanel = new BattleQueuePanel(this, _windowRoot);
            _spectatePanel = new SpectatePanel(this, _windowRoot);
            _reportPanel = new BattleReportPanel(this, _windowRoot);
            var baguaSprite = BattleArtCatalog.LoadSceneBaguaOverlay();
            _sceneBaguaImage = QdaoUguiFactory.CreateImage(
                "BattleSceneBagua", _battleRoot, 310f, 185f, 1900f, 790f, baguaSprite, raycastTarget: false);
            _sceneBaguaImage.preserveAspect = true;
            _sceneBaguaImage.color = BattleUiStyle.BattleBaguaTint;
            if (baguaSprite == null) _sceneBaguaImage.gameObject.SetActive(false);
            _battleScreen = new BattleScreen(this, _battleRoot);
            _characterDetailsButton = CreateDetailsButton("BattleCharacterDetails", CharacterDetailsRect, UiText.Get(UiTextIds.UI_BATTLE_0018), () =>
            {
                Attribute.AttributeUiRoot.EnsureSpawned();
                Attribute.AttributeUiRoot.Instance.OpenPanel();
            });
            _petDetailsButton = CreateDetailsButton("BattlePetDetails", PetDetailsRect, UiText.Get(UiTextIds.UI_BATTLE_0019), () =>
            {
                Pet.PetUiRoot.EnsureSpawned();
                Pet.PetUiRoot.Instance.OpenPage(Pet.PetCultivationPage.EntryPoints);
            });
            _resultBanner = new BattleResultBanner(_bannerRoot, OnBannerDismissed, OnBannerOpenDetail,
                OnBannerQuickAction);
            _resultPanel = new BattleResultPanel(_modalResultRoot, OnResultConfirmed, OnRecoveredWatchReplay,
                OnOpenTrialJournalFromResult, ShareBattleReplay);
            _challengePopup = new BattleChallengePopup(this, _modalPopupRoot);

            _toastText = QdaoUguiFactory.CreateText("Toast", _toastRoot,
                ToastRect.x, ToastRect.y, ToastRect.width, ToastRect.height,
                string.Empty, 26f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);

            _battleLayerGo.SetActive(false);
            _battleLayerGo.AddComponent<GameplayInputBlocker>();
            Viewport.UiViewportHost.Attach(_canvasGo, null, Viewport.UiViewportLayoutKind.NativeDual, HandleBattleViewportApplied);
            RefreshModalDim();
        }

        private void HandleBattleViewportApplied(Viewport.ViewportSnapshot snapshot)
        {
            if (_battleRoot == null) return;
            bool portrait = snapshot.IsPortrait;
            float w = portrait ? BattlePortraitProfile.DesignWidth : QdaoUguiTheme.DesignWidth;
            float h = portrait ? BattlePortraitProfile.DesignHeight : QdaoUguiTheme.DesignHeight;

            _battleRoot.sizeDelta = new Vector2(w, h);
            _battleRoot.localScale = UnityEngine.Vector3.one;

            if (_sceneBaguaImage != null)
            {
                var rt = _sceneBaguaImage.rectTransform;
                if (portrait)
                {
                    rt.anchoredPosition = new Vector2(30f, -570f);
                    rt.sizeDelta = new Vector2(1020f, 510f);
                }
                else
                {
                    rt.anchoredPosition = new Vector2(310f, -185f);
                    rt.sizeDelta = new Vector2(1900f, 790f);
                }
            }

            if (_characterDetailsButton != null && _petDetailsButton != null)
            {
                if (portrait)
                {
                    float lift = Mathf.Max(0f, snapshot.LogicalSafeBottomInsetPx);
                    _characterDetailsButton.Rect.anchoredPosition = new Vector2(654f, -(1368f - lift));
                    _characterDetailsButton.Rect.sizeDelta = new Vector2(186f, 54f);
                    _petDetailsButton.Rect.anchoredPosition = new Vector2(854f, -(1368f - lift));
                    _petDetailsButton.Rect.sizeDelta = new Vector2(192f, 54f);
                }
                else
                {
                    _characterDetailsButton.Rect.anchoredPosition = new Vector2(CharacterDetailsRect.x, -CharacterDetailsRect.y);
                    _characterDetailsButton.Rect.sizeDelta = new Vector2(CharacterDetailsRect.width, CharacterDetailsRect.height);
                    _petDetailsButton.Rect.anchoredPosition = new Vector2(PetDetailsRect.x, -PetDetailsRect.y);
                    _petDetailsButton.Rect.sizeDelta = new Vector2(PetDetailsRect.width, PetDetailsRect.height);
                }
            }

            // 排队/观战/战报/结算/挑战弹窗直接铺满当前方向逻辑视口（横屏 2560×1080 / 竖屏 1080×1920），
            // 由各居中弹窗自身的 QdaoMaster1to1Fit 按真实窗口宽度安全缩放（竖屏约 0.80x~1.00x 清晰满宽，杜绝旧版统一压至 0.52x 邮票字）。
            ApplyAdaptiveWindowRoot(_windowRoot, w, h);
            ApplyAdaptiveWindowRoot(_modalResultRoot, w, h);
            ApplyAdaptiveWindowRoot(_modalPopupRoot, w, h);
            ApplyModalRootFit(_bannerRoot, snapshot);
            ApplyModalRootFit(_toastRoot, snapshot);

            _battleScreen?.ApplyOrientationLayout(snapshot);
        }

        private static void ApplyAdaptiveWindowRoot(RectTransform root, float designW, float designH)
        {
            if (root == null) return;
            root.sizeDelta = new Vector2(designW, designH);
            root.localScale = UnityEngine.Vector3.one;
            root.anchoredPosition = Vector2.zero;
        }

        private static void ApplyModalRootFit(RectTransform root, Viewport.ViewportSnapshot snapshot)
        {
            if (root == null) return;
            root.sizeDelta = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            if (!snapshot.IsPortrait)
            {
                root.localScale = UnityEngine.Vector3.one;
                root.anchoredPosition = Vector2.zero;
                return;
            }
            float availW = Mathf.Max(320f, BattlePortraitProfile.DesignWidth - 32f);
            float scale = Mathf.Clamp(availW / 2000f, 0.40f, 1f);
            root.localScale = new UnityEngine.Vector3(scale, scale, 1f);
            root.anchoredPosition = Vector2.zero;
        }

        private UiTextButton CreateDetailsButton(string name, Rect rect, string label, UnityEngine.Events.UnityAction open)
        {
            var button = BattleUiWidgets.CreateTextButton(name, _battleRoot, rect.x, rect.y, rect.width, rect.height,
                label, 24f, BattleUiStyle.ButtonPlate, BattleUiStyle.ButtonText);
            BattleRoundCounter.ApplyNineSlice(button.Plate, "button_9slice");
            BattleFidelityArt.Button(button.Button);
            button.Button.onClick.AddListener(open);
            button.SetVisible(false);
            return button;
        }

        private static RectTransform CreateDesignRoot(string name, UnityEngine.Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void EnsureEventSystem()
        {
            // 场上可能没有 EventSystem 时按 QdaoUguiRuntime 的约定补建。
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("[EventSystem]", typeof(EventSystem), typeof(StandaloneInputModule));
            go.transform.SetParent(transform, false);
        }

        // ── BattleClient 事件 ───────────────────────────────

        private void HandlePhaseChanged(BattlePhase phase)
        {
            switch (phase)
            {
                case BattlePhase.Queued:
                    _queuePanel?.SetQueueing(true);
                    _queuePanel?.Show();
                    // 随队伍被带进队列(队伍补位匹配):面板上没有「我点了哪个档」的上下文,说明文案由带入方给。
                    _adoptedQueueHint = _client != null && _client.QueueAdopted ? _client.AdoptedQueueHint : null;
                    if (_adoptedQueueHint != null) _queuePanel?.SetStatus(_adoptedQueueHint);
                    break;
                case BattlePhase.Preparing:
                    _queuePanel?.SetQueueing(false);
                    _queuePanel?.Hide();
                    ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0424));
                    break;
                case BattlePhase.WaitingAction:
                case BattlePhase.Resolving:
                    // 正常开局与重连(None 直接跳到 WaitingAction/Resolving)都在此打开战斗屏
                    _queuePanel?.SetQueueing(false);
                    _queuePanel?.Hide();
                    EndAdoptedQueueHint(UiText.Get(UiTextIds.UI_BATTLE_0425)); // 可能是凑满开战,也可能是排队中应战切磋开打
                    EnsureBattleOpen();
                    if (_battleOpen) _battleScreen.OnPhaseChanged(phase);
                    break;
                case BattlePhase.Ended:
                    if (_battleOpen) _battleScreen.OnPhaseChanged(phase);
                    break;
                case BattlePhase.None:
                    _queuePanel?.SetQueueing(false);
                    EndAdoptedQueueHint(UiText.Get(UiTextIds.UI_BATTLE_0425));
                    _channelReadyToast = null; // 本局已收尾:不再补「战斗开始 / 已重新连接」
                    // 退出战斗回到场景绝不依赖结算 UI:只要最后一回合演出未在播且无待消费终局包，立刻收起战斗屏回到场景。
                    if (!_playing && _pendingEnd == null)
                        CloseBattle();
                    ShowNextRecoveredResult(); // 回到空闲:排着的补弹结果可以弹了
                    break;
            }
            if (_challengePopup != null && _challengePopup.IsVisible)
                _challengePopup.RefreshLoadoutBar();
        }

        /// <summary>
        /// 被带入的排队到此为止:排队面板状态行若还停在采纳时的说明,换成 text。
        /// 「匹配已取消」的推送与排队轮询的结果谁先到不一定 —— 状态行已被取消原因改写过(ShowQueueNotice)就不覆盖。
        /// </summary>
        private void EndAdoptedQueueHint(string text)
        {
            if (_adoptedQueueHint == null) return;
            if (_queuePanel != null && _queuePanel.StatusText == _adoptedQueueHint) _queuePanel.SetStatus(text);
            _adoptedQueueHint = null;
        }

        /// <summary>
        /// 队伍补位匹配的提示(TeamUiRoot 转来的推送文案):弹一次 toast。ended = 这次匹配已结束(队友取消 / 系统撤单),
        /// 同时写进排队面板状态行 —— 队员收到它时队伍面板通常没开,只写在那边没人看得到。
        /// </summary>
        public void ShowQueueNotice(string message, bool ended)
        {
            if (string.IsNullOrEmpty(message)) return;
            ShowToast(message);
            if (ended) _queuePanel?.SetStatus(message);
        }

        private void HandleBattleStart(BattleStartS2C start)
        {
            _pendingEnd = null;
            _resultShowing = false;
            _recoveredShowingId = 0; // 开新局收起了面板上的补弹局:它弹出时已经确认过,不再排回去
            HideResultBannerOnly();
            CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            _resultPanel?.Hide();
            RefreshModalDim();
            var startState = start?.State ?? _client?.State;
            OpenBattle(startState);
            // 开局包经大厅到,直连这时通常还在握手(turn-based §22 D74):「战斗开始!」推迟到就绪再弹。
            // 未就绪期间不弹「正在连接」toast —— 底部提示与相位文字已在说明,超过宽限期还有横幅,同句两处只是噪音
            string startToast = startState?.PrepState != null && startState.PrepState.Active
                ? UiText.Get(UiTextIds.UI_BATTLE_0426)
                : UiText.Get(UiTextIds.UI_BATTLE_0427);
            bool channelReady = _client == null || _client.IsBattleChannelReady;
            _channelReadyToast = channelReady ? null : startToast;
            if (channelReady) ShowToast(startToast);
        }

        private void HandleBattleChannelReady()
        {
            // 横幅收起 / 出手按钮解灰由 BattleScreen 每帧轮询完成,这里只补一条提示
            if (_channelReadyToast == null) return;
            string message = _channelReadyToast;
            _channelReadyToast = null;
            ShowToast(message);
        }

        private void HandleBattleChannelFailed(string message)
        {
            // 之后若恢复(手动重连 / 重连提示补签成功),就绪时告诉玩家已经连上
            _channelReadyToast = UiText.Get(UiTextIds.UI_BATTLE_0428);
            // 战斗屏开着:常驻横幅 +「重新连接」已写明原因,不再 toast 同一件事。
            // 屏没开(大厅重连后直连起不来,相位停在 None):toast 一次引起注意,主城入口随之变为「重新连接战斗」
            if (!_battleOpen) ShowToast(message, true);
        }

        private void HandleBattleVoidNotice(string message)
        {
            // 空闲时才会收到(BattleClient.OnBattleVoidNotice):上一局在玩家不在场时被作废,没有战斗屏可收尾,
            // 也不弹结算面板,提示一句、写进排队面板状态行(开着的话)即可。不是错误,不按错误着色。
            ShowToast(message);
            if (_queuePanel != null && _queuePanel.IsVisible) _queuePanel.SetStatus(message);
        }

        private void HandleTurnResult(TurnResultS2C result)
        {
            EnsureBattleOpen();
            // 重连竞态:本地 State 还没补拉到,但 TurnResultS2C 自带结算后权威
            // 状态,直接用它开屏,不丢这回合的表现。
            if (!_battleOpen && result?.State != null)
                OpenBattle(result.State);
            if (!_battleOpen)
            {
                // 实在开不了屏(连 result.State 都没有):立刻 Ack,
                // 避免 BattleClient 卡死在 Resolving 等一个永远不来的播放完成。
                _client?.AckTurnPlayed();
                return;
            }
            if (_playCo != null) StopCoroutine(_playCo);
            _playCo = StartCoroutine(CoPlayTurn(result));
        }

        private IEnumerator CoPlayTurn(TurnResultS2C result)
        {
            _playing = true;
            yield return _battleScreen.CoPlayTurn(result);
            _playing = false;
            _playCo = null;

            // 契约:UI 播完回合表现后必须 Ack,BattleClient 才会回 WaitingAction
            _client?.AckTurnPlayed();

            if (_pendingEnd != null)
            {
                var end = _pendingEnd;
                _pendingEnd = null;
                CompleteBattleAndShowResult(end);
            }
            else if (_client != null && _client.Phase == BattlePhase.None)
            {
                CloseBattle();
            }
        }

        private void HandleBattleEnd(BattleEndS2C end)
        {
            if (_playing)
            {
                // 最后一回合的表现还在播,播完再退回场景并展示战果
                _pendingEnd = end;
                return;
            }
            CompleteBattleAndShowResult(end);
        }

        private void HandleChallengeInvite(Match.ChallengeInviteS2C invite)
        {
            _challengePopup?.Show(invite);
        }

        /// <summary>供开放式 1V1 切磋分享卡（#DUEL:id# / ?share=duel&amp;id=id）弹出标准应战窗口。</summary>
        public void ShowOpenChallengeInvite(Match.ChallengeInviteS2C invite)
        {
            if (invite == null || _challengePopup == null) return;
            _challengePopup.Show(invite);
            RefreshModalDim();
        }

        /// <summary>将指定 battleId 签发为 14 天可分享战报卡（#BR:share_id#），并在小游戏拉起带 query 分享或复制口令。</summary>
        public void ShareBattleReplay(ulong battleId)
        {
            if (battleId == 0ul) return;
            var reports = _reports ?? BattleReportClient.Instance;
            if (reports == null)
            {
                ShowToast(UiText.Get(UiTextIds.UI_SOCIAL_0146), true);
                return;
            }
            reports.CreateBattleShareCard(battleId,
                card =>
                {
                    string title = MmorpgClient.Game.Share.MiniGameDeepLinkModels.FormatBattleReportShareTitle(
                        card.OwnerName, card.TotalRounds, card.UnderdogDeficitPct);
                    string query = MmorpgClient.Game.Share.MiniGameDeepLinkModels.BuildQueryString(
                        MmorpgClient.Game.Share.DeepLinkShareKind.BattleReport, card.ShareId);
                    string draft = MmorpgClient.Game.Share.MiniGameDeepLinkModels.FormatBattleReportChatDraft(card);
                    MmorpgClient.Net.MiniGameShareBridge.ShareOrCopy(title, query, draft, out string toast);
                    ShowToast(toast);
                },
                err =>
                {
                    if (!string.IsNullOrEmpty(err))
                        ShowToast(err, true);
                });
        }

        private void HandleChallengeResult(Match.ChallengeResultS2C result)
        {
            string message = result != null && result.Accepted
                ? UiText.Get(UiTextIds.UI_BATTLE_0429)
                : UiText.Get(UiTextIds.UI_BATTLE_0430);
            ShowToast(message);
            _queuePanel?.SetStatus(message);
        }

        private void HandleQueueStatus(Match.GetQueueStatusResponse status)
        {
            _queuePanel?.ApplyStatus(status);
        }

        private void HandleClientError(string message)
        {
            // 直连未就绪时出手被本地拒绝的两条文案本身就是状态说明,不加「错误:」前缀;连接中不按错误着色
            if (message == BattleClient.BattleChannelConnectingText)
                ShowToast(message);
            else if (message == BattleClient.BattleChannelFailedText)
                ShowToast(message, true);
            else
                ShowToast(UiText.Format(UiTextIds.UI_BATTLE_0431,message), true);
            if (_queuePanel != null && _queuePanel.IsVisible)
                _queuePanel.SetStatus(message);
        }

        private void HandleAutoStateChanged(bool isAuto)
        {
            if (_battleOpen) _battleScreen?.OnAutoStateChanged(isAuto);
        }

        private void HandleSurrenderVoteChanged(BattleSurrenderVoteState vote)
        {
            if (!_battleOpen || _battleScreen == null) return;
            _battleScreen.OnSurrenderVoteChanged(vote);
            uint round = _client?.State?.RoundIndex ?? 0u;
            if (vote != null && !vote.Active && !vote.Passed && vote.NextAllowedRound > round)
                ShowToast(UiText.Format(UiTextIds.UI_BATTLE_0432,vote.NextAllowedRound));
        }

        private void HandleBattlePrepChanged(BattlePrepState prep)
        {
            if (!_battleOpen || _battleScreen == null) return;
            _battleScreen.OnBattlePrepChanged(prep);
        }

        private void HandleTeamPingsChanged(IReadOnlyList<BattleTacticalPing> pings)
        {
            if (!_battleOpen || _battleScreen == null) return;
            _battleScreen.OnTeamPingsChanged(pings);
        }

        // ── SpectateClient 事件 ─────────────────────────────

        private void HandleSpectatePhaseChanged(SpectatePhase phase)
        {
            switch (phase)
            {
                case SpectatePhase.Requesting:
                    _spectatePanel?.SetStatus(UiText.Get(UiTextIds.UI_BATTLE_0433));
                    break;
                case SpectatePhase.Watching:
                    _spectatePanel?.Hide();
                    break;
                case SpectatePhase.None:
                    // 主动退出/首帧超时/断线都收敛到 None:观战屏兜底关闭。
                    // 正常结束路径(Ended → AckEnd → None)此时屏已在 FinishSpectate 关过,幂等。
                    AbortSpectatePlayback();
                    CloseSpectate();
                    break;
            }
        }

        private void HandleSpectateState(SpectateStateS2C ev)
        {
            if (ev?.State == null) return;
            bool wasOpen = _spectateOpen;
            EnsureSpectateOpen(ev.State, ev.ObserverCount);
            if (wasOpen && _spectateOpen)
            {
                // 补帧(重发的全量快照):不重开屏,直接全量刷新
                _battleScreen.ApplyState(ev.State);
                _battleScreen.SetObserverCount(ev.ObserverCount);
            }
        }

        private void HandleSpectateTurn(TurnResultS2C result)
        {
            if (result == null) return;
            // 竞速兜底:首帧事件丢失但回合流已到,用 result.State 开屏(照 HandleTurnResult 惯例)
            if (!_spectateOpen && result.State != null)
                EnsureSpectateOpen(result.State, _spectate?.ObserverCount ?? 0);
            if (!_spectateOpen) return;

            // 观战流无 Ack 契约,服务端不等播放:新回合抢占旧播放,先用旧回合权威 State 收尾
            if (_spectatePlayCo != null)
            {
                StopCoroutine(_spectatePlayCo);
                _spectatePlayCo = null;
                _battleScreen.AbortPlayback();
                if (_spectatePlayingResult?.State != null)
                    _battleScreen.ApplyState(_spectatePlayingResult.State);
            }
            _spectatePlayingResult = result;
            _spectatePlayCo = StartCoroutine(CoPlaySpectateTurn(result));
        }

        private IEnumerator CoPlaySpectateTurn(TurnResultS2C result)
        {
            _spectatePlaying = true;
            yield return _battleScreen.CoPlayTurn(result);
            _spectatePlaying = false;
            _spectatePlayCo = null;
            _spectatePlayingResult = null;

            if (_pendingSpectateEnd != null)
            {
                var end = _pendingSpectateEnd;
                _pendingSpectateEnd = null;
                FinishSpectate(end);
            }
        }

        private void HandleSpectateEnd(SpectateEndS2C end)
        {
            if (_spectatePlaying)
            {
                // 最后一回合表现还在播,播完再收尾
                _pendingSpectateEnd = end;
                return;
            }
            FinishSpectate(end);
        }

        private void FinishSpectate(SpectateEndS2C end)
        {
            ShowToast(DescribeSpectateEnd(end));
            CloseSpectate();
            _spectate?.AckEnd(); // 契约:UI 收尾后必须 Ack,Ended → None
        }

        private static string DescribeSpectateEnd(SpectateEndS2C end) => SpectateClient.DescribeEndReason(end);

        private void HandleSpectateList(Match.ListWatchableBattlesResponse resp)
        {
            _spectatePanel?.ApplyList(resp);
        }

        private void HandleSpectateError(string message)
        {
            ShowToast(UiText.Format(UiTextIds.UI_BATTLE_0434,message), true);
            if (_spectatePanel != null && _spectatePanel.IsVisible)
                _spectatePanel.SetStatus(message);
        }

        /// <summary>观战屏「退出观战」入口(BattleScreen 只依赖 BattleUiRoot,不直连 SpectateClient)。</summary>
        public void RequestStopSpectate()
        {
            // 本地立即回 None(SpectateClient 契约)→ HandleSpectatePhaseChanged 关屏
            _spectate?.StopWatch();
        }

        private void EnsureSpectateOpen(BattleStateS2C state, uint observerCount)
        {
            if (_spectateOpen || state == null || _battleScreen == null) return;
            if (_battleOpen) return; // 参战屏优先:迟到的观战帧宁可丢弃也不抢屏
            if (_replayOpen) CloseReplay();
            _spectateOpen = true;
            HideResultBannerOnly();
            _spectatePanel?.Hide();
            _reportPanel?.Hide();
            _queuePanel?.Hide();
            SetBattleLayerActive(true);
            _battleScreen.OpenSpectate(state, observerCount);
        }

        private void CloseSpectate()
        {
            _pendingSpectateEnd = null;
            // 挂起的 166 被开战 / 回放清掉时也要 Ack,否则停在 Ended,入口与养成写操作一直被挡(AckEnd 幂等)
            if (_spectate?.Phase == SpectatePhase.Ended) _spectate.AckEnd();
            if (!_spectateOpen) return;
            _spectateOpen = false;
            _battleScreen?.Close();
            // 战斗层与参战 / 回放流程共用:仅都没占用时才熄灯
            if (_battleLayerGo != null && !_battleOpen && !_replayOpen) SetBattleLayerActive(false);
            ShowNextRecoveredResult(); // 观战收屏也是回到空闲
        }

        private void AbortSpectatePlayback()
        {
            if (_spectatePlayCo != null) { StopCoroutine(_spectatePlayCo); _spectatePlayCo = null; }
            _spectatePlaying = false;
            _spectatePlayingResult = null;
            _pendingSpectateEnd = null;
        }

        // ── 战报回放(BattleReportClient + BattleReplayPlayer) ──

        private void HandleBattleReportList(IReadOnlyList<Match.BattleReportSummary> reports)
        {
            _reportPanel?.ApplyList(reports, _reports?.PlayerId ?? _client?.MyPlayerId ?? 0);
        }

        private void HandleBattleReplayLoaded(BattleReplay replay)
        {
            _reportPanel?.RefreshInteractable();
            StartReplay(replay);
        }

        /// <summary>供万象残局坊等外部业务模块直接播放已解码的权威录像（只读复用战报回放屏）。</summary>
        public void PlayExternalReplay(BattleReplay replay)
        {
            if (replay == null) return;
            StartReplay(replay);
        }

        private void HandleBattleReportError(string message)
        {
            _reportPanel?.RefreshInteractable();
            ShowToast(message, true);
            if (_reportPanel != null && _reportPanel.IsVisible)
                _reportPanel.SetStatus(message);
        }

        private void StartReplay(BattleReplay replay)
        {
            if (replay?.StartState == null || _battleScreen == null || !HasLiveCanvas) return;
            if (_battleOpen)
            {
                ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0435), true);
                return;
            }
            if (_spectateOpen)
            {
                AbortSpectatePlayback();
                CloseSpectate();
            }
            if (_spectate != null && (_spectate.Phase == SpectatePhase.Requesting || _spectate.Phase == SpectatePhase.Watching))
                _spectate.StopWatch();
            else if (_spectate?.Phase == SpectatePhase.Ended)
                _spectate.AckEnd();
            if (_replayOpen)
            {
                AbortReplayPlayback();
                _battleScreen.Close();
                _replayOpen = false;
            }

            _reportPanel?.Hide();
            _spectatePanel?.Hide();
            _queuePanel?.Hide();
            HideResultBannerOnly();

            _replayPlayer = new BattleReplayPlayer(replay);
            var analysis = BattleReplayAnalyzer.Analyze(replay);
            ulong myId = _reports?.PlayerId ?? _client?.MyPlayerId ?? 0;
            uint viewerTeam = _replayPlayer.ResolveViewerTeam(myId);
            var startState = _replayPlayer.SeekToRound(1);

            _replayOpen = true;
            SetBattleLayerActive(true);
            _battleScreen.OpenReplay(startState, myId, viewerTeam, FormatReplayHeader(_replayPlayer), _replayPlayer.TableVersionWarning, analysis);
            if (!string.IsNullOrEmpty(_replayPlayer.TableVersionWarning))
                ShowToast(_replayPlayer.TableVersionWarning);
            SyncReplayHud();
            _replayPlayCo = StartCoroutine(CoRunReplayLoop());
        }

        private IEnumerator CoRunReplayLoop()
        {
            while (_replayOpen && _replayPlayer != null)
            {
                while (_replayOpen && _replayPlayer != null && _replayPlayer.IsPaused)
                    yield return null;

                if (!_replayOpen || _replayPlayer == null) yield break;

                if (!_replayPlayer.TryNextRound(out var turn))
                {
                    FinishReplay();
                    yield break;
                }

                SyncReplayHud();
                yield return _battleScreen.CoPlayReplayTurn(turn, _replayPlayer.SpeedScale);
            }
        }

        private void FinishReplay()
        {
            _replayPlayCo = null;
            if (!_replayOpen || _replayPlayer == null || _battleScreen == null) return;
            var finalState = _replayPlayer.FinalDisplayState();
            if (finalState != null) _battleScreen.ApplyState(finalState);
            SyncReplayHud();
            ulong myId = _reports?.PlayerId ?? _client?.MyPlayerId ?? 0;
            ShowToast(_replayPlayer.BuildEndingBanner(myId));
        }

        private void AbortReplayPlayback()
        {
            if (_replayPlayCo != null) { StopCoroutine(_replayPlayCo); _replayPlayCo = null; }
            _battleScreen?.AbortPlayback();
        }

        private void CloseReplay()
        {
            AbortReplayPlayback();
            _replayPlayer = null;
            if (!_replayOpen) return;
            _replayOpen = false;
            _battleScreen?.Close();
            if (_battleLayerGo != null && !_battleOpen && !_spectateOpen) SetBattleLayerActive(false);
            ShowNextRecoveredResult();
        }

        private void SyncReplayHud()
        {
            if (!_replayOpen || _replayPlayer == null || _battleScreen == null) return;
            ulong myId = _reports?.PlayerId ?? _client?.MyPlayerId ?? 0;
            int shownRound = _replayPlayer.RecordedRounds == 0 ? 0 : Mathf.Max(1, _replayPlayer.CurrentRoundNumber);
            string phaseText = _replayPlayer.IsFinished
                ? _replayPlayer.BuildEndingBanner(myId)
                : _replayPlayer.IsPaused
                    ? UiText.Format(UiTextIds.UI_BATTLE_0436,shownRound,_replayPlayer.RecordedRounds)
                    : UiText.Format(UiTextIds.UI_BATTLE_0437,shownRound,_replayPlayer.RecordedRounds);
            string hint = !string.IsNullOrEmpty(_replayPlayer.TableVersionWarning)
                ? _replayPlayer.TableVersionWarning
                : _replayPlayer.IsFinished
                    ? UiText.Get(UiTextIds.UI_BATTLE_0438)
                    : UiText.Get(UiTextIds.UI_BATTLE_0439);
            _battleScreen.UpdateReplayHud(phaseText, FormatReplayHeader(_replayPlayer), hint,
                _replayPlayer.SpeedScale, _replayPlayer.IsPaused,
                _replayPlayer.CurrentRoundNumber, _replayPlayer.RecordedRounds, _replayPlayer.IsFinished);
        }

        private static string FormatReplayHeader(BattleReplayPlayer player)
        {
            if (player == null) return UiText.Get(UiTextIds.UI_BATTLE_0225);
            string mode = BattleReportClient.ModeName((Match.MatchMode)player.Replay.MatchMode);
            return UiText.Format(UiTextIds.UI_BATTLE_0440,mode,player.RecordedRounds);
        }

        private void SeekReplayTo(int roundNumber)
        {
            if (!_replayOpen || _replayPlayer == null || _battleScreen == null) return;
            AbortReplayPlayback();
            var snapshot = _replayPlayer.SeekToRound(roundNumber);
            if (snapshot != null) _battleScreen.ApplyState(snapshot);
            SyncReplayHud();
            _replayPlayCo = StartCoroutine(CoRunReplayLoop());
        }

        public void RequestReplayPrevRound()
        {
            if (!_replayOpen || _replayPlayer == null || _replayPlayer.RecordedRounds == 0) return;
            int target = _replayPlayer.IsFinished
                ? _replayPlayer.RecordedRounds
                : Mathf.Max(1, _replayPlayer.CurrentRoundNumber - 1);
            SeekReplayTo(target);
        }

        public void RequestReplayNextRound()
        {
            if (!_replayOpen || _replayPlayer == null || _replayPlayer.RecordedRounds == 0) return;
            int target = Mathf.Min(_replayPlayer.RecordedRounds, Mathf.Max(1, _replayPlayer.CurrentRoundNumber) + 1);
            SeekReplayTo(target);
        }

        public void RequestReplayJumpRound(int roundNumber)
        {
            if (!_replayOpen || _replayPlayer == null || _replayPlayer.RecordedRounds == 0) return;
            SeekReplayTo(roundNumber);
        }

        public void RequestReplayTogglePause()
        {
            if (!_replayOpen || _replayPlayer == null || _replayPlayer.IsFinished) return;
            _replayPlayer.TogglePause();
            SyncReplayHud();
        }

        public void RequestReplayCycleSpeed()
        {
            if (!_replayOpen || _replayPlayer == null || _battleScreen == null) return;
            float speed = _replayPlayer.CycleSpeed();
            _battleScreen.SetReplaySpeed(speed);
            SyncReplayHud();
        }

        public void RequestReplaySkip()
        {
            if (!_replayOpen || _replayPlayer == null || _battleScreen == null) return;
            AbortReplayPlayback();
            var finalState = _replayPlayer.SkipToEnd();
            if (finalState != null) _battleScreen.ApplyState(finalState);
            SyncReplayHud();
            ulong myId = _reports?.PlayerId ?? _client?.MyPlayerId ?? 0;
            ShowToast(_replayPlayer.BuildEndingBanner(myId));
        }

        public void RequestExitReplay()
        {
            CloseReplay();
        }

        private void HandleDisconnected()
        {
            // 断线:战斗态整体作废(重连后由 NotifyBattleReconnect → 直连补签就绪 → 补拉恢复)
            _pendingEnd = null;
            _resultShowing = false;
            HideResultBannerOnly();
            // 排着的补弹结果作废:还没弹出的没有确认,下次落地补查会再交出来。
            _recoveredShowingId = 0;
            _recoveredResults.Clear();
            _channelReadyToast = null;
            if (_playCo != null) { StopCoroutine(_playCo); _playCo = null; }
            _playing = false;
            AbortSpectatePlayback();
            if (_replayPlayCo != null) { StopCoroutine(_replayPlayCo); _replayPlayCo = null; }
            _replayPlayer = null;
            // 退出Play时原生画布可能已经销毁；先清托管播放态，不能再调用控件。
            if (_stopping || !HasLiveCanvas)
            {
                _battleOpen = _spectateOpen = _replayOpen = false;
                SyncWorldActorsForBattle(false);
                return;
            }
            _battleScreen?.AbortPlayback();
            CloseBattle();
            // 观战与回放态同样收起(SpectateClient 断线自身也会回 None,此处是 UI 侧兜底)
            CloseSpectate();
            CloseReplay();
            _spectatePanel?.Hide();
            _reportPanel?.Hide();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            _resultPanel?.Hide();
            _queuePanel?.SetQueueing(false);
            _queuePanel?.Hide();
            _challengePopup?.HideSilently();
            RefreshModalDim();
        }

        // ── 战斗屏开关 ──────────────────────────────────────

        private void EnsureBattleOpen()
        {
            if (_battleOpen) return;
            var state = _client?.State;
            if (state == null)
            {
                // 重连兜底补拉:直连未就绪时 BattleClient 不发请求,等直连就绪自己补拉(同局在途去重)
                _client?.RequestState();
                return;
            }
            OpenBattle(state);
        }

        private void OpenBattle(BattleStateS2C state)
        {
            if (state == null || _battleScreen == null) return;
            // 极端时序兜底:参战开局必然晚于观战清退(D11 互斥 + Kafka 同 key 有序),
            // 观战屏或战报回放若还开着先收掉,避免两条流程抢同一个 BattleScreen
            if (_spectateOpen)
            {
                AbortSpectatePlayback();
                CloseSpectate();
            }
            // LOBBY 档只有软互斥(§15.1):客户端开战必须自己退订(352),否则 gate 继续推 158,战斗结束后观战屏会被重新拉起
            if (_spectate != null && _spectate.Delivery == Match.eSpectateDelivery.SpectateDeliveryLobby &&
                (_spectate.Phase == SpectatePhase.Requesting || _spectate.Phase == SpectatePhase.Watching))
                _spectate.StopWatch();
            else if (_spectate?.Phase == SpectatePhase.Ended)
                _spectate.AckEnd();
            if (_replayOpen) CloseReplay();
            HideResultBannerOnly();
            _battleOpen = true;
            SetBattleLayerActive(true);
            _battleScreen.Open(state, _client?.MyPlayerId ?? 0);
            _battleScreen.OnPhaseChanged(_client?.Phase ?? BattlePhase.None);
            GameAudioService.NotifyBattleStarted(IsBossOrRankedBattle(state));
            _queuePanel?.Hide();
            _reportPanel?.Hide();
        }

        private static bool IsBossOrRankedBattle(BattleStateS2C state)
        {
            if (state == null) return false;
            if (state.BossTrialKind != 0u) return true;
            if (state.PrepState != null && state.PrepState.Active) return true;
            if (state.Actors != null)
            {
                for (int i = 0; i < state.Actors.Count; i++)
                {
                    if (state.Actors[i] != null && state.Actors[i].IsBoss) return true;
                }
            }
            return false;
        }

        private void CloseBattle()
        {
            // 战斗层被观战屏或战报回放占用时,参战流程无屏可关(误关会拆掉画面)
            if ((_spectateOpen || _replayOpen) && !_battleOpen) return;
            if (!_battleOpen && (_battleLayerGo == null || !_battleLayerGo.activeSelf)) return;
            _battleOpen = false;
            _battleScreen?.Close();
            GameAudioService.NotifyBattleEnded();
            if (_battleLayerGo != null) SetBattleLayerActive(false);
        }

        private void SetBattleLayerActive(bool active)
        {
            if (_battleLayerGo != null && _battleLayerGo.activeSelf != active)
            {
                if (active) CityPanelRegistry.HideOthers(null);
                _battleLayerGo.SetActive(active);
                if (active) AnimateSceneDimIn();
                else
                {
                    if (_sceneDimImage != null) RealtimeTween.Kill(_sceneDimImage.gameObject);
                    if (_sceneBaguaImage != null) RealtimeTween.Kill(_sceneBaguaImage.gameObject);
                }
            }
            SyncWorldActorsForBattle(active);
        }

        private void AnimateSceneDimIn()
        {
            var targetDim = new Color(
                BattleUiStyle.BattleBackdropShade.r,
                BattleUiStyle.BattleBackdropShade.g,
                BattleUiStyle.BattleBackdropShade.b,
                BattleUiStyle.BattleBackdropEdgeAlpha);
            var targetBagua = BattleUiStyle.BattleBaguaTint;

            if (_sceneDimImage != null)
            {
                var go = _sceneDimImage.gameObject;
                RealtimeTween.Kill(go);
                if (!Application.isPlaying)
                {
                    _sceneDimImage.color = targetDim;
                }
                else
                {
                    _sceneDimImage.color = new Color(targetDim.r, targetDim.g, targetDim.b, 0f);
                    RealtimeTween.To(0f, targetDim.a, 0.22f).SetEase(RealtimeEase.CubicOut).SetIgnoreEngineTimeScale(true)
                        .SetTarget(go)
                        .OnUpdate((RealtimeTweenCallback1)(t =>
                        {
                            if (_sceneDimImage == null) { RealtimeTween.Kill(go); return; }
                            _sceneDimImage.color = new Color(targetDim.r, targetDim.g, targetDim.b, t.Value.x);
                        }));
                }
            }

            if (_sceneBaguaImage != null && _sceneBaguaImage.sprite != null)
            {
                var baguaGo = _sceneBaguaImage.gameObject;
                RealtimeTween.Kill(baguaGo);
                if (!Application.isPlaying)
                {
                    _sceneBaguaImage.color = targetBagua;
                }
                else
                {
                    _sceneBaguaImage.color = new Color(targetBagua.r, targetBagua.g, targetBagua.b, 0f);
                    RealtimeTween.To(0f, targetBagua.a, 0.26f).SetEase(RealtimeEase.CubicOut).SetIgnoreEngineTimeScale(true)
                        .SetTarget(baguaGo)
                        .OnUpdate((RealtimeTweenCallback1)(t =>
                        {
                            if (_sceneBaguaImage == null) { RealtimeTween.Kill(baguaGo); return; }
                            _sceneBaguaImage.color = new Color(targetBagua.r, targetBagua.g, targetBagua.b, t.Value.x);
                        }));
                }
            }
        }

        private void SyncWorldActorsForBattle(bool battleActive)
        {
            if (battleActive)
            {
                var worldRoot = _boundGameClient?.World?.Root;
                if (worldRoot == null) return;
                if (_hiddenActorWorldRoot != null && !ReferenceEquals(_hiddenActorWorldRoot, worldRoot))
                {
                    _hiddenActorWorldRoot.gameObject.SetActive(true);
                    _hiddenActorWorldRoot = null;
                }
                if (_hiddenActorWorldRoot == null && worldRoot.gameObject.activeSelf)
                {
                    worldRoot.gameObject.SetActive(false);
                    _hiddenActorWorldRoot = worldRoot;
                }
                return;
            }

            if (_hiddenActorWorldRoot != null)
            {
                _hiddenActorWorldRoot.gameObject.SetActive(true);
                _hiddenActorWorldRoot = null;
            }
        }

        /// <summary>
        /// 战斗结束收尾（方式 A）：
        /// 1. 退出战斗屏回到场景绝不依赖结算 UI —— 先无条件 <see cref="CloseBattle"/>；
        /// 2. 排位由 RankedUiRoot 在场景上接管专属结算（不打开本画布的 ModalDim）；
        /// 3. 非排位在场景上弹出不挡走路与操作的轻量战果浮条（3 秒自动淡出，可随时点「详情」展开完整面板）。
        /// </summary>
        private void CompleteBattleAndShowResult(BattleEndS2C end)
        {
            uint localTeam = _battleScreen?.MyTeamIndex ?? 0;
            CloseBattle();

            if (end == null)
            {
                _client?.AckBattleEnd();
                ShowNextRecoveredResult();
                return;
            }

            if (MmorpgClient.Game.UiDomainEvents.TryInterceptRankedBattleEnd(end, localTeam))
            {
                CoreGameplayUiRoot.Instance?.HideBattleSettlement();
                FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
                HideResultBannerOnly();
                _resultShowing = true;
                _recoveredShowingId = 0;
                _resultPanel?.Hide();
                RefreshModalDim();
                _recovery?.NoteShown(end.BattleId);
                return;
            }

            _resultShowing = false;
            _recoveredShowingId = 0; // 现场结算盖过面板上的补弹局:它弹出时已经确认过,不再排回去
            CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            _resultPanel?.Hide();
            RefreshModalDim();

            // 现场战果展示过,也要确认已读;否则下次落地补查还会把这一局再弹一次(设计 §7 第 5 条)。
            _recovery?.NoteShown(end.BattleId);

            if (_resultBanner == null || !HasLiveCanvas)
            {
                _client?.AckBattleEnd();
                ShowNextRecoveredResult();
                return;
            }

            _lastBannerEnd = end;
            _lastBannerTeam = localTeam;
            _bannerShowing = true;
            bool isFestivalBeast = FestivalBeastModels.ExtractSettlement(end) != null;
            var summary = BattleResultBannerModel.Build(end, localTeam, isFestivalBeast);
            _resultBanner.Show(summary);
        }

        private void HideResultBannerOnly()
        {
            _bannerShowing = false;
            _lastBannerEnd = null;
            _lastBannerTeam = 0;
            _resultBanner?.Hide();
        }

        private void OnBannerDismissed()
        {
            _bannerShowing = false;
            _lastBannerEnd = null;
            _lastBannerTeam = 0;
            // 契约:浮条淡出或收起后 Ack(连续战斗开着时 BattleClient 自动按记忆重排)
            _client?.AckBattleEnd();
            ShowNextRecoveredResult();
        }

        private void OnBannerOpenDetail()
        {
            var end = _lastBannerEnd;
            uint localTeam = _lastBannerTeam;
            _bannerShowing = false;
            _lastBannerEnd = null;
            _lastBannerTeam = 0;
            if (end == null || _resultPanel == null)
            {
                _client?.AckBattleEnd();
                ShowNextRecoveredResult();
                return;
            }
            _resultShowing = true;
            _recoveredShowingId = 0;
            bool festivalRewardVisible = FestivalBeast.FestivalBeastUiRoot.Instance?.ShowBattleSettlement(_resultPanel.Root, end) ?? false;
            bool coreRewardVisible = !festivalRewardVisible &&
                (CoreGameplayUiRoot.Instance?.ShowBattleSettlement(_resultPanel.Root) ?? false);
            if (festivalRewardVisible) CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            _resultPanel.ShowDetail(end, localTeam, festivalRewardVisible || coreRewardVisible);
            RefreshModalDim();
        }

        private void OnBannerQuickAction(BattleResultQuickActionKind action, uint trialJournalEntryId)
        {
            switch (action)
            {
                case BattleResultQuickActionKind.OpenDetailForPuzzle:
                case BattleResultQuickActionKind.OpenDetailForFestival:
                    OnBannerOpenDetail();
                    return;
                case BattleResultQuickActionKind.OpenTrialJournal:
                    if (_client != null && _client.ContinuousBattle) _client.ContinuousBattle = false;
                    OnBannerDismissed();
                    if (trialJournalEntryId != 0u)
                    {
                        TrialJournalUiRoot.EnsureSpawned();
                        TrialJournalUiRoot.Instance?.Open(focusEntryId: trialJournalEntryId);
                    }
                    return;
                case BattleResultQuickActionKind.AllocateAttributes:
                    if (_client != null && _client.ContinuousBattle) _client.ContinuousBattle = false;
                    OnBannerDismissed();
                    Attribute.AttributeUiRoot.EnsureSpawned();
                    Attribute.AttributeUiRoot.Instance?.OpenPanel(true);
                    return;
                default:
                    OnBannerDismissed();
                    return;
            }
        }

        /// <summary>由接管排位结算的 RankedUiRoot 在玩家点击「返回」或「同规模再排」后调用，完成收屏与 AckBattleEnd。</summary>
        public void FinishInterceptedBattleResult(bool fromRecovery)
        {
            _resultShowing = false;
            RefreshModalDim();
            if (fromRecovery || _recoveredShowingId != 0)
            {
                _recoveredShowingId = 0;
                ShowNextRecoveredResult();
                return;
            }
            CloseBattle();
            _client?.AckBattleEnd();
            ShowNextRecoveredResult();
        }

        private void OnResultConfirmed()
        {
            _resultShowing = false;
            CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            _resultPanel?.Hide();
            RefreshModalDim();
            if (_recoveredShowingId != 0)
            {
                // 补弹的结果:没有战斗屏要收,也没有现场终局要确认(AckBattleEnd 只管当前这一局)。
                _recoveredShowingId = 0;
                ShowNextRecoveredResult();
                return;
            }
            CloseBattle();
            // 契约:结算面板收起后必须 Ack(连续战斗开着时 BattleClient 自动按记忆重排)
            _client?.AckBattleEnd();
            ShowNextRecoveredResult();
        }

        private void HandleRecoveredResult(PlayerBattleResult result)
        {
            if (result == null || result.BattleId == 0 || result.BattleId == _recoveredShowingId) return;
            foreach (var queued in _recoveredResults)
                if (queued.BattleId == result.BattleId) return;
            _recoveredResults.Enqueue(result);
            ShowNextRecoveredResult();
        }

        /// <summary>
        /// 空闲时弹下一局补查到的结果。战斗屏、观战屏开着,回合表现还在播,或已经有结算面板(现场的或补弹的)在显示时先不弹:
        /// 相位回到空闲、观战收屏、或玩家确认了面板之后再弹。
        /// </summary>
        private void OnRecoveredWatchReplay(ulong battleId)
        {
            if (battleId == 0 || _reports == null) return;
            bool wasLiveEnd = _recoveredShowingId == 0;
            _resultShowing = false;
            _recoveredShowingId = 0;
            CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            _resultPanel?.Hide();
            RefreshModalDim();
            if (wasLiveEnd)
            {
                if (_client != null && _client.ContinuousBattle)
                    _client.ContinuousBattle = false;
                CloseBattle();
                _client?.AckBattleEnd();
            }
            if (_reports.FetchReplay(battleId))
            {
                ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0107));
            }
        }

        private void ShowNextRecoveredResult()
        {
            if (_resultPanel == null || _resultShowing || _bannerShowing || _battleOpen || _spectateOpen || _replayOpen || _playing || _pendingEnd != null) return;
            if (_client != null && _client.Phase != BattlePhase.None) return;
            if (_recoveredResults.Count == 0) return;
            var result = _recoveredResults.Dequeue();
            CoreGameplayUiRoot.Instance?.HideBattleSettlement();
            FestivalBeast.FestivalBeastUiRoot.Instance?.HideBattleSettlement();
            if (MmorpgClient.Game.UiDomainEvents.TryInterceptRankedRecoveredResult(result))
            {
                _resultShowing = true;
                _recoveredShowingId = result.BattleId;
                RefreshModalDim();
                _recovery?.NoteShown(result.BattleId);
                return;
            }
            _resultPanel.ShowRecovered(result);
            if (FestivalBeast.FestivalBeastUiRoot.Instance?.ShowRecoveredBattleSettlement(_resultPanel?.Root, result) == true)
            {
                _resultPanel.SetCoreSettlementVisible(true);
            }
            // 画布已随退出 Play / 换场景销毁时面板弹不出来:这一局没有真正展示,不确认,下次落地补查再交。
            if (!_resultPanel.IsVisible) return;
            _resultShowing = true;
            _recoveredShowingId = result.BattleId;
            RefreshModalDim();
            _recovery?.NoteShown(result.BattleId);
        }

        /// <summary>核心材料卡快捷领取先按正常结算路径确认并回主城。</summary>
        public void FinishCoreSettlementForMaterialClaim()
        {
            if (!_resultShowing || _resultPanel == null || !_resultPanel.IsVisible) return;
            OnResultConfirmed();
        }

        /// <summary>结算页「看试炼志」：先走正常结算确认回场景，再直达对应关卡格。</summary>
        private void OnOpenTrialJournalFromResult(uint entryId)
        {
            if (entryId == 0u) return;
            if (_client != null && _client.ContinuousBattle) _client.ContinuousBattle = false;
            OnResultConfirmed();
            TrialJournalUiRoot.EnsureSpawned();
            TrialJournalUiRoot.Instance?.Open(focusEntryId: entryId);
        }

        // ── HUD ─────────────────────────────────────────────

        private void OnEntryClicked()
        {
            if (ReturnToOwnBattle()) return; // 还有一局没打完:不开排队面板(排队会被服务端以在战斗中拒绝)
            if (_queuePanel == null) return;
            if (!_queuePanel.IsVisible && _client != null)
                _queuePanel.SetQueueing(_client.Phase == BattlePhase.Queued);
            _queuePanel.Toggle();
        }

        /// <summary>回到本人还没打完的那一局(「战斗」入口与帮战窗口的「回到帮战对局」共用)。返回 false = 没有要回的对局。</summary>
        public bool ReturnToOwnBattle()
        {
            switch (CurrentEntryMode())
            {
                case BattleEntryMode.Connecting:
                    ShowToast(EntryLabel(BattleEntryMode.Connecting)); // 已经在连,等着就行
                    return true;
                case BattleEntryMode.Reconnect:
                    // 先弹提示再重连:补签结果可能同步回来,失败 toast 要盖在「正在重新连接」之上,而不是反过来。
                    // 重连发出后 IsBattleChannelFailed 立即清零,入口随之转为不可点的「连接战斗中…」(DecideEntryMode)
                    ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0441));
                    _client.RetryBattleChannel();
                    return true;
                case BattleEntryMode.ReturnToBattle:
                    // 同理先弹提示:补拉若以非传输错误失败,会经 OnError 弹「拉取战斗状态失败」,要盖在这条之上。
                    // 同局补拉在途时 RequestState 去重、不叠发(在途的那次最迟到直连调用超时 15s 收尾,之后可再点);
                    // 拉到进行中的权威态 → 相位变为 WaitingAction / Resolving → HandlePhaseChanged 开屏,入口随之隐藏
                    ShowToast(UiText.Get(UiTextIds.UI_BATTLE_0442));
                    _client.RequestState();
                    return true;
                default:
                    return false;
            }
        }

        private void OnSpectateEntryClicked()
        {
            if (_spectatePanel == null) return;
            _spectatePanel.Toggle();
            if (_spectatePanel.IsVisible) _spectatePanel.RefreshList();
        }

        private void OnReportEntryClicked()
        {
            if (_reportPanel == null) return;
            _reportPanel.Toggle();
            if (_reportPanel.IsVisible) _reportPanel.RefreshList();
        }

        private void RefreshEntryVisibility()
        {
            if (_stopping || !HasLiveCanvas || _entryButton == null) return;
            bool inGame = _app != null && _app.GameClient != null && _app.GameClient.InGame;
            bool canViewDetails = inGame && _app.GameClient.IsGateReady && IsBattleLayerVisible && !_resultShowing;
            _characterDetailsButton?.SetVisible(canViewDetails);
            _petDetailsButton?.SetVisible(canViewDetails);
            bool spectating = _spectateBound && _spectate != null && _spectate.Phase != SpectatePhase.None;
            bool visible = _clientBound && _client != null && inGame && !_battleOpen && !_spectateOpen && !_replayOpen && !spectating;
            _entryButton.SetVisible(visible);
            var entryMode = CurrentEntryMode();
            if (entryMode != _entryMode)
            {
                _entryMode = entryMode;
                _entryButton.SetText(EntryLabel(entryMode));
                _entryButton.SetInteractable(entryMode != BattleEntryMode.Connecting);
            }
            // 观战入口在「战斗」条件之上再要求不在排队/战斗任何相位
            // (D11 服务端互斥,入口先行隐藏避免必败请求;直连连不上 / 连接中(含大厅重连后恢复中)/ 待返回的那局也算在战斗中,
            //  这几种情况下相位都停在 None,只能按入口用途判)
            bool spectateVisible = visible && _spectateBound && _client.Phase == BattlePhase.None
                                   && entryMode == BattleEntryMode.Battle;
            _spectateEntryButton?.SetVisible(spectateVisible);
            bool reportVisible = visible && _reports != null;
            _reportEntryButton?.SetVisible(reportVisible);
            if (!visible && !inGame)
            {
                _queuePanel?.Hide();
                _spectatePanel?.Hide();
                _reportPanel?.Hide();
            }
        }

        /// <summary>按当前绑定的 BattleClient 实时状态取入口用途;未绑定时恒为「战斗」(入口本就隐藏)。</summary>
        private BattleEntryMode CurrentEntryMode()
        {
            if (!_clientBound || _client == null) return BattleEntryMode.Battle;
            return DecideEntryMode(_battleOpen, _client.HasActiveBattle, _client.IsBattleChannelReady,
                _client.IsBattleChannelFailed, _client.Phase);
        }

        /// <summary>
        /// 主城「战斗」入口的用途(turn-based §22 D74;纯函数,EditMode 直接测)。大厅重连后(NotifyBattleReconnect)
        /// 权威状态要经直连补拉,补拉没成之前相位停在 None、战斗屏开不了,屏上的横幅与「重新连接」也就无处显示,所以借用入口:
        ///   - 战斗屏已开(入口本就隐藏)→ 「战斗」;
        ///   - 直连已判定连不上 → 可点的「重新连接战斗」;
        ///   - 本人仍有对局(<see cref="BattleClient.HasActiveBattle"/>)而直连未就绪 → 不可点的「连接战斗中…」:
        ///     覆盖大厅重连后到首次就绪 / 失败之间,以及从入口点了重连、结果未回(补签 + 建连可能 10s 以上)两段窗口,
        ///     免得玩家点开排队面板后被服务端以在战斗中拒绝;
        ///   - 本人仍有对局、直连已就绪而相位仍是 None → 可点的「返回战斗」(手动兜底,点了 RequestState 补拉并开新一轮重拉预算):
        ///     就绪时那次补拉以传输错误失败(链路仍就绪时的 rpc 超时等)后,BattleClient 会按 1s / 2s / 4s(±20%)
        ///     有上限地退避自动重拉(每轮 <see cref="BattleClient.MaxStatePullRetries"/> 次),期间经直连到的回合结果仍被相位闸(None)丢弃;
        ///     入口覆盖退避等待期间,以及本轮预算用完而链路不断(不会再有就绪事件开新一轮)之后。
        ///     这里不能用不可点的「连接战斗中…」:预算用完后那就是一条不可点的死路,玩家到本局结束都回不到战斗。
        ///     正常情况下它只在就绪补拉在途的一个 RTT 内闪现(之后开屏、入口隐藏),连点由 RequestState 同局去重兜住;
        ///   - 其余 → 「战斗」(排队)。
        /// 全部读 BattleClient 的实时状态,UI 不另存标记:就绪 / 失败 / 收场 / 断线都由它收敛,入口不会卡在不可点。
        /// </summary>
        /// <param name="battleOpen">参战战斗屏已开。</param>
        /// <param name="hasActiveBattle"><see cref="BattleClient.HasActiveBattle"/>。</param>
        /// <param name="channelReady"><see cref="BattleClient.IsBattleChannelReady"/>。</param>
        /// <param name="channelFailed"><see cref="BattleClient.IsBattleChannelFailed"/>。</param>
        /// <param name="phase"><see cref="BattleClient.Phase"/>。</param>
        public static BattleEntryMode DecideEntryMode(bool battleOpen, bool hasActiveBattle, bool channelReady,
                                                      bool channelFailed, BattlePhase phase)
        {
            if (battleOpen) return BattleEntryMode.Battle;
            if (channelFailed) return BattleEntryMode.Reconnect;
            if (!hasActiveBattle) return BattleEntryMode.Battle;
            if (!channelReady) return BattleEntryMode.Connecting;
            return phase == BattlePhase.None ? BattleEntryMode.ReturnToBattle : BattleEntryMode.Battle;
        }

        private static string EntryLabel(BattleEntryMode mode)
        {
            switch (mode)
            {
                case BattleEntryMode.Reconnect: return UiText.Get(UiTextIds.UI_BATTLE_0443);
                case BattleEntryMode.Connecting: return UiText.Get(UiTextIds.UI_BATTLE_0444);
                case BattleEntryMode.ReturnToBattle: return UiText.Get(UiTextIds.UI_BATTLE_0445);
                default: return UiText.Get(UiTextIds.UI_BATTLE_0422);
            }
        }

        /// <summary>主城「战斗」入口的用途,见 <see cref="DecideEntryMode"/>。</summary>
        public enum BattleEntryMode : byte
        {
            /// <summary>「战斗」:打开排队面板。</summary>
            Battle,
            /// <summary>「重新连接战斗」:本局直连已判定连不上,点了立即补签重建。</summary>
            Reconnect,
            /// <summary>「连接战斗中…」(不可点):本人仍有对局,直连正在补签 / 建连(含入口发起的重连)。</summary>
            Connecting,
            /// <summary>「返回战斗」:本人仍有对局、直连已就绪而权威状态还没拉到(相位 None),点了补拉。</summary>
            ReturnToBattle,
        }

        private void HideTransientPanels()
        {
            _queuePanel?.Hide();
            _spectatePanel?.Hide();
            _reportPanel?.Hide();
            _challengePopup?.HideSilently();
            RefreshModalDim();
        }

        /// <summary>
        /// 模态遮罩 = 切磋挑战弹窗或本画布的完整结算详情/补弹面板可见。
        /// 场景轻量战果浮条不开启暗罩（不挡走路操作）；排位结算（RankedUiRoot，sortingOrder 188）自带遮罩，
        /// 绝不打开本画布（sortingOrder 200）的暗罩去反盖它。
        /// </summary>
        public void RefreshModalDim()
        {
            if (_modalDim == null) return;
            bool visible = (_challengePopup != null && _challengePopup.IsVisible)
                || (_resultPanel != null && _resultPanel.IsVisible);
            if (_modalDim.gameObject.activeSelf != visible)
                _modalDim.gameObject.SetActive(visible);
        }

        // ── toast ───────────────────────────────────────────

        private void HandleToastRequested(MmorpgClient.Game.ToastNoticeEvent ev)
        {
            if (_stopping) return;
            ShowToast(ev.Message, ev.IsError);
        }

        public void ShowToast(string message, bool isError = false)
        {
            if (_toastText == null) return;
            _toastText.text = message ?? string.Empty;
            var color = isError ? BattleUiStyle.DamageText : QdaoUguiTheme.Cream;
            color.a = 1f;
            _toastText.color = color;
            if (_toastCo != null) StopCoroutine(_toastCo);
            _toastCo = StartCoroutine(CoToast());
        }

        private IEnumerator CoToast()
        {
            yield return new WaitForSecondsRealtime(2.2f);
            const float fade = 0.5f;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < fade)
            {
                if (_toastText == null) yield break;
                var color = _toastText.color;
                color.a = 1f - (Time.realtimeSinceStartup - start) / fade;
                _toastText.color = color;
                yield return null;
            }
            if (_toastText != null) _toastText.text = string.Empty;
            _toastCo = null;
        }
    }
}
