using System;
using MmorpgClient.Game.Onboarding;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Localization;
using MmorpgClient.UI.Share;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.CoreLoop;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.TrialJournal;
using MmorpgClient.UI.Viewport;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Onboarding
{
    /// <summary>
    /// 新手四步非阻塞情景弱引导与 8 条路牌任务（Mission 18..25）一键直达 UI 宿主：
    /// - 零黑屏锁死遮罩、零红手点屏幕拦截，全部可点击区域仅限引导胶囊与小气泡自身；
    /// - 所有阶段完全由 <see cref="StarterOnboardingModels.Evaluate"/> 从服务端权威快照纯函数推导；
    /// - 严格跟随 (PlayerId, GateConnectionIdentity) 会话边界对称订阅/退订，支持横屏 2560×1080 与竖屏 1080×1920 双形态安全区；
    /// - 微信/抖音小游戏分享口令（#DUEL: / #TJC: / #BR:）冷热启动期间自动静默礼让。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StarterOnboardingUiRoot : MonoBehaviour
    {
        public static StarterOnboardingUiRoot Instance { get; private set; }

        public const int CityGuideSortingOrder = 142;
        public const int BattleGuideSortingOrder = 206;
        private const string PrefsKeyPrefix = "qdao.onboarding.v1.";
        private const string V3ArtRoot = "UI/Ugui/WorldHudV3/";

        private PlayerFeaturesClient _boundFeatures;
        private ulong _playerId;
        private object _connectionIdentity;
        private StarterDismissBits _dismissBits;
        private bool _autoAcceptRequested;
        private bool _autoTrackApplied;
        private bool _wasActiveStarterThisSession;
        private ulong _sawQuickParryBattleId;
        private uint _sawQuickParryRoundIndex;
        private global::EquipmentMaterialRewardSnapshot _cachedMaterialReward;
        private GetEquipmentCraftRulesResponse _cachedCraftRules;
        private StarterOnboardingDecision _currentDecision;

        private Canvas _cityCanvas;
        private RectTransform _cityDesignRoot;
        private RectTransform _cityPillRoot;
        private RectTransform _cityIconRect;
        private TMP_Text _cityPromptText;
        private Button _cityActionButton;
        private TMP_Text _cityActionLabel;
        private Button _cityDismissButton;
        private string _lastCityPrompt = string.Empty;
        private string _lastCityAction = string.Empty;

        private Canvas _battleCanvas;
        private RectTransform _battleDesignRoot;
        private RectTransform _battleCalloutRoot;
        private TMP_Text _battlePromptText;
        private Button _battleDismissButton;
        private TMP_Text _battleDismissLabel;
        private string _lastBattlePrompt = string.Empty;
        private string _lastBattleAction = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();

        public static void EnsureSpawned()
        {
            if (AppBootstrap.IsOfflinePreviewOrShowcaseScene()) return;
            if (Instance != null) return;
            var host = new GameObject("[StarterOnboardingUi]");
            DontDestroyOnLoad(host);
            host.AddComponent<StarterOnboardingUiRoot>();
        }

        /// <summary>执行 8 条一次性路牌任务（Mission 18..25）的一键前往路由。</summary>
        public static void ExecuteMissionNavigation(MissionNavigationTarget target)
        {
            if (!target.IsValid) return;
            if (BattleUiRoot.Instance?.IsBattleLayerVisible == true) return;

            switch (target.Kind)
            {
                case MissionNavigationKind.OpenBossTrialNormal:
                    CoreGameplayUiRoot.Instance?.OpenBossTrials(target.BossTrialKind != 0u ? target.BossTrialKind : 1u);
                    break;

                case MissionNavigationKind.OpenTrialJournalWildBoss:
                    TrialJournalUiRoot.EnsureSpawned();
                    TrialJournalUiRoot.Instance?.Open(focusEntryId: target.JournalEntryId);
                    break;

                case MissionNavigationKind.OpenWorldMapHabitat:
                {
                    var travel = CityTravelUiRoot.Instance;
                    if (travel != null && travel.Window?.IsVisible != true)
                        travel.Toggle();
                    break;
                }

                case MissionNavigationKind.OpenMissionClaim:
                    GameplayUiRoot.Instance?.OpenMission(target.Scope, target.MissionId);
                    break;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            Instance = this;
            BuildCanvases();
        }

        private void OnEnable()
        {
            UiText.LanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
            UnbindSession();
        }

        private void OnDestroy()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
            UnbindSession();
            if (Instance == this) Instance = null;
        }

        private void HandleLanguageChanged(string _)
        {
            _lastCityPrompt = string.Empty;
            _lastCityAction = string.Empty;
            _lastBattlePrompt = string.Empty;
            _lastBattleAction = string.Empty;
        }

        private void Update()
        {
            var game = AppBootstrap.Instance?.GameClient;
            bool sessionReady = game != null && game.InGame && game.IsGateReady &&
                game.PlayerId != 0ul && game.Features != null;
            if (!sessionReady)
            {
                if (_boundFeatures != null || _playerId != 0ul)
                    UnbindSession();
                SetVisible(cityVisible: false, battleVisible: false);
                return;
            }

            if (!ReferenceEquals(_boundFeatures, game.Features) ||
                _playerId != game.PlayerId ||
                !ReferenceEquals(_connectionIdentity, game.GateConnectionIdentity))
            {
                BindSession(game.Features, game.PlayerId, game.GateConnectionIdentity);
            }

            EvaluateAndRender();
        }

        private void BindSession(PlayerFeaturesClient features, ulong playerId, object connectionIdentity)
        {
            UnbindSession();
            _boundFeatures = features;
            _playerId = playerId;
            _connectionIdentity = connectionIdentity;
            _dismissBits = LoadDismissBits(playerId);
            _autoAcceptRequested = false;
            _autoTrackApplied = false;
            _wasActiveStarterThisSession = false;
            _sawQuickParryBattleId = 0ul;
            _sawQuickParryRoundIndex = 0u;

            if (_boundFeatures != null)
            {
                _boundFeatures.OnChanged += HandleFeaturesChanged;
                RefreshCachedFeatureSnapshots();
                RequestInitialSnapshotsOnce();
            }
        }

        private void UnbindSession()
        {
            if (_boundFeatures != null)
                _boundFeatures.OnChanged -= HandleFeaturesChanged;

            _boundFeatures = null;
            _playerId = 0ul;
            _connectionIdentity = null;
            _dismissBits = StarterDismissBits.None;
            _autoAcceptRequested = false;
            _autoTrackApplied = false;
            _wasActiveStarterThisSession = false;
            _sawQuickParryBattleId = 0ul;
            _sawQuickParryRoundIndex = 0u;
            _cachedMaterialReward = null;
            _cachedCraftRules = null;
            _currentDecision = default;
            SetVisible(cityVisible: false, battleVisible: false);
        }

        private void HandleFeaturesChanged()
        {
            RefreshCachedFeatureSnapshots();
        }

        private void RefreshCachedFeatureSnapshots()
        {
            if (_boundFeatures == null)
            {
                _cachedMaterialReward = null;
                _cachedCraftRules = null;
                return;
            }
            _cachedMaterialReward = _boundFeatures.EquipmentMaterialReward;
            _cachedCraftRules = _boundFeatures.EquipmentCraftRules;
        }

        private void RequestInitialSnapshotsOnce()
        {
            if (_boundFeatures == null) return;
            if (_boundFeatures.Equipment == null && !_boundFeatures.EquipmentLoading)
                _boundFeatures.RequestEquipment();
            if (_boundFeatures.CharacterBag == null && !_boundFeatures.BagLoading)
                _boundFeatures.RequestBag(PlayerFeaturesClient.CharacterBagType);
            if (_cachedMaterialReward == null && !_boundFeatures.MaterialRewardLoading)
                _boundFeatures.RequestEquipmentMaterialReward();
            if (_cachedCraftRules == null && !_boundFeatures.EquipmentCraftRulesLoading)
                _boundFeatures.RequestEquipmentCraftRules();
        }

        private void EvaluateAndRender()
        {
            if (_boundFeatures == null || _playerId == 0ul)
            {
                SetVisible(cityVisible: false, battleVisible: false);
                return;
            }

            StarterBattleContext battleCtx = default;
            bool battleLayerVisible = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            var activeScreen = BattleUiRoot.Instance?.ActiveBattleScreen;
            if (battleLayerVisible && activeScreen != null)
                activeScreen.TryBuildOnboardingBattleContext(out battleCtx);

            if (!battleCtx.InPlayableBattle)
            {
                _sawQuickParryBattleId = 0ul;
                _sawQuickParryRoundIndex = 0u;
            }
            else if (battleCtx.QuickParryVisible)
            {
                _sawQuickParryBattleId = battleCtx.BattleId;
                _sawQuickParryRoundIndex = battleCtx.RoundIndex;
            }

            bool sawQuickParryThisRound = battleCtx.InPlayableBattle &&
                battleCtx.BattleId != 0ul &&
                _sawQuickParryBattleId == battleCtx.BattleId &&
                _sawQuickParryRoundIndex == battleCtx.RoundIndex;

            bool hasPendingDeepLink = MiniGameDeepLinkCoordinator.Instance?.HasPendingOrRecentIntent ?? false;
            bool cityModalOpen = GameplayInputGate.HasActiveModalBlocker || battleLayerVisible;
            int trackedCount = _boundFeatures.MissionTracking?.TrackedKeys.Count ?? 0;

            var decision = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: hasPendingDeepLink,
                cityModalOpen: cityModalOpen,
                trackedMissionCount: trackedCount,
                missions: _boundFeatures.Missions,
                equipmentBag: _boundFeatures.Equipment,
                characterBag: _boundFeatures.CharacterBag,
                materialReward: _cachedMaterialReward,
                craftRules: _cachedCraftRules,
                battle: battleCtx,
                dismissBits: _dismissBits,
                sawQuickParryThisRound: sawQuickParryThisRound);

            _currentDecision = decision;

            if (decision.NewlyCompletedBits.HasAny)
                AddDismissBits(decision.NewlyCompletedBits.Bits);

            bool coreSnapshotsReady = _boundFeatures.Equipment != null &&
                _boundFeatures.Missions != null &&
                _cachedMaterialReward != null;

            if (coreSnapshotsReady && !decision.IsGraduated)
            {
                _wasActiveStarterThisSession = true;
            }
            else if (_wasActiveStarterThisSession &&
                     decision.IsGraduated &&
                     StarterOnboardingModels.HasWornFormalEquipment(_boundFeatures.Equipment) &&
                     (_dismissBits & StarterDismissBits.GraduationToastShown) == 0u)
            {
                AddDismissBits(StarterDismissBits.GraduationToastShown);
                ShowGraduationToast();
            }

            if (decision.ShouldAutoAcceptStarterMission &&
                !_autoAcceptRequested &&
                !_boundFeatures.MissionsLoading &&
                !_boundFeatures.BusyMissionAction)
            {
                _autoAcceptRequested = true;
                _boundFeatures.AcceptMission(
                    StarterOnboardingModels.PlayerMissionScope,
                    StarterOnboardingModels.StarterMissionId);
            }

            if (decision.ShouldAutoTrackStarterMission && !_autoTrackApplied)
            {
                var starterMission = StarterOnboardingModels.FindPlayerMission(
                    _boundFeatures.Missions,
                    StarterOnboardingModels.StarterMissionId);
                if (starterMission != null && _boundFeatures.MissionTracking.Track(starterMission))
                    _autoTrackApplied = true;
            }

            bool showBattle = decision.HasVisiblePrompt && decision.IsBattlePrompt;
            bool showCity = decision.HasVisiblePrompt && !decision.IsBattlePrompt;

            if (showCity)
            {
                if (!string.Equals(_lastCityPrompt, decision.PromptText, StringComparison.Ordinal))
                {
                    _lastCityPrompt = decision.PromptText;
                    if (_cityPromptText != null) _cityPromptText.text = decision.PromptText;
                }
                if (!string.Equals(_lastCityAction, decision.ActionLabel, StringComparison.Ordinal))
                {
                    _lastCityAction = decision.ActionLabel;
                    if (_cityActionLabel != null) _cityActionLabel.text = decision.ActionLabel;
                }
            }

            if (showBattle)
            {
                if (!string.Equals(_lastBattlePrompt, decision.PromptText, StringComparison.Ordinal))
                {
                    _lastBattlePrompt = decision.PromptText;
                    if (_battlePromptText != null) _battlePromptText.text = decision.PromptText;
                }
                if (!string.Equals(_lastBattleAction, decision.ActionLabel, StringComparison.Ordinal))
                {
                    _lastBattleAction = decision.ActionLabel;
                    if (_battleDismissLabel != null) _battleDismissLabel.text = decision.ActionLabel;
                }
            }

            SetVisible(cityVisible: showCity, battleVisible: showBattle);
        }

        private void HandleCityActionClicked()
        {
            switch (_currentDecision.Stage)
            {
                case StarterStage.EnterFirstBossTrial:
                case StarterStage.SecondTrialForWeapon:
                    CoreGameplayUiRoot.Instance?.OpenBossTrials(1u);
                    break;

                case StarterStage.ClaimMaterialQuota:
                    GameplayUiRoot.Instance?.OpenEquipmentMaterials();
                    break;

                case StarterStage.ClaimStarterMission:
                    if (_boundFeatures != null && !_boundFeatures.BusyMissionAction && !_boundFeatures.MissionsLoading)
                    {
                        _boundFeatures.ClaimMissionReward(
                            StarterOnboardingModels.PlayerMissionScope,
                            StarterOnboardingModels.StarterMissionId);
                    }
                    else
                    {
                        GameplayUiRoot.Instance?.OpenMission(
                            StarterOnboardingModels.PlayerMissionScope,
                            StarterOnboardingModels.StarterMissionId);
                    }
                    break;

                case StarterStage.CraftFirstWeapon:
                    GameplayUiRoot.Instance?.OpenStarterWeaponCraft(_currentDecision.TargetRecipeConfigId);
                    break;

                case StarterStage.EquipFirstWeapon:
                    if (_currentDecision.TargetItemId != 0ul && _boundFeatures != null && !_boundFeatures.BusyEquip)
                        _boundFeatures.EquipItem(_currentDecision.TargetItemId);
                    else
                        GameplayUiRoot.Instance?.OpenBag();
                    break;
            }
        }

        private void HandleCityDismissClicked()
        {
            AddDismissBits(StarterDismissBits.CityGuideDismissed);
            SetVisible(cityVisible: false, battleVisible: _battleCalloutRoot != null && _battleCalloutRoot.gameObject.activeSelf);
        }

        private void HandleBattleDismissClicked()
        {
            if (_currentDecision.Stage == StarterStage.BattleQuickParry)
                AddDismissBits(StarterDismissBits.BattleQuickParryDone);
            else if (_currentDecision.Stage == StarterStage.BattleDualCommandCharacter ||
                     _currentDecision.Stage == StarterStage.BattleDualCommandPet)
                AddDismissBits(StarterDismissBits.BattleDualCommandDone);

            SetVisible(cityVisible: _cityPillRoot != null && _cityPillRoot.gameObject.activeSelf, battleVisible: false);
        }

        private static void ShowGraduationToast()
        {
            string message = UiText.Get(UiTextIds.GAME_ONBOARD_GRADUATED_TOAST);
            if (CoreGameplayUiRoot.Instance != null)
                CoreGameplayUiRoot.Instance.ShowToast(message);
            else
                BattleUiRoot.Instance?.ShowToast(message);
        }

        private void AddDismissBits(StarterDismissBits bits)
        {
            if (bits == StarterDismissBits.None) return;
            StarterDismissBits merged = _dismissBits | bits;
            if (merged == _dismissBits) return;
            _dismissBits = merged;
            SaveDismissBits(_playerId, _dismissBits);
        }

        private static StarterDismissBits LoadDismissBits(ulong playerId)
        {
            if (playerId == 0ul) return StarterDismissBits.None;
            int raw = PlayerPrefs.GetInt(PrefsKeyPrefix + playerId, 0);
            return (StarterDismissBits)(uint)raw;
        }

        private static void SaveDismissBits(ulong playerId, StarterDismissBits bits)
        {
            if (playerId == 0ul) return;
            PlayerPrefs.SetInt(PrefsKeyPrefix + playerId, unchecked((int)(uint)bits));
            PlayerPrefs.Save();
        }

        private void BuildCanvases()
        {
            var pillSprite = Resources.Load<Sprite>(V3ArtRoot + "progress_pill")
                ?? QdaoWindowShellV3.LoadPaperCard();
            var jadeBtnSprite = Resources.Load<Sprite>(V3ArtRoot + "pill_btn_jade")
                ?? QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/win_btn_primary");
            var secondaryBtnSprite = QdaoUguiTheme.TryLoadSprite("UI/Ugui/TeamStyleCommon/win_btn_secondary")
                ?? Resources.Load<Sprite>(V3ArtRoot + "side_collapse_btn");
            var crystalSprite = Resources.Load<Sprite>(V3ArtRoot + "icon_progress_crystal")
                ?? CoreLoopUiArt.Load("badge");

            // 1. 主城顶部非阻塞轻引导胶囊（sortingOrder = 142，无全屏遮罩，不抢地面移动/镜头点击）
            _cityCanvas = CreateOverlayCanvas("StarterCityGuideCanvas", CityGuideSortingOrder, out _cityDesignRoot, ApplyCityViewportLayout);
            _cityPillRoot = QdaoUguiFactory.CreateRect("StarterCityGuidePill", _cityDesignRoot, 680f, 22f, 1200f, 64f);
            var cityBg = _cityPillRoot.gameObject.AddComponent<Image>();
            cityBg.sprite = pillSprite;
            cityBg.type = pillSprite != null && pillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            cityBg.color = pillSprite != null ? Color.white : new Color(0.95f, 0.92f, 0.85f, 0.96f);
            cityBg.raycastTarget = true;

            var iconImg = QdaoUguiFactory.CreateImage("GuideIcon", _cityPillRoot, 44f, 14f, 36f, 36f, crystalSprite, false);
            iconImg.preserveAspect = true;
            _cityIconRect = iconImg.rectTransform;

            _cityPromptText = CoreLoopUiArt.Text("GuidePromptText", _cityPillRoot, 90f, 8f, 856f, 48f,
                string.Empty, 20f, CoreLoopUiArt.DeepJade, bold: true, wrap: true, alignment: TextAlignmentOptions.MidlineLeft);
            _cityPromptText.enableAutoSizing = true;
            _cityPromptText.fontSizeMin = 13f;
            _cityPromptText.fontSizeMax = 20f;
            _cityPromptText.raycastTarget = false;

            _cityActionButton = QdaoUguiFactory.CreateArtButton("GuideActionBtn", _cityPillRoot, 958f, 11f, 168f, 42f,
                jadeBtnSprite, out var actionArt);
            actionArt.type = jadeBtnSprite != null && jadeBtnSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            actionArt.color = jadeBtnSprite != null ? Color.white : CoreLoopUiArt.Jade;
            _cityActionButton.onClick.AddListener(HandleCityActionClicked);
            _cityActionLabel = CoreLoopUiArt.Text("Label", _cityActionButton.transform, 8f, 0f, 152f, 42f,
                string.Empty, 19f, CoreLoopUiArt.Ivory, bold: true, wrap: false, alignment: TextAlignmentOptions.Center);
            _cityActionLabel.enableAutoSizing = true;
            _cityActionLabel.fontSizeMin = 13f;
            _cityActionLabel.fontSizeMax = 19f;
            _cityActionLabel.raycastTarget = false;

            _cityDismissButton = QdaoUguiFactory.CreateArtButton("GuideDismissBtn", _cityPillRoot, 1136f, 15f, 34f, 34f,
                secondaryBtnSprite, out var dismissArt);
            dismissArt.type = secondaryBtnSprite != null && secondaryBtnSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            dismissArt.color = secondaryBtnSprite != null ? new Color(1f, 1f, 1f, 0.92f) : new Color(0.90f, 0.86f, 0.76f, 0.92f);
            _cityDismissButton.onClick.AddListener(HandleCityDismissClicked);
            var closeText = CoreLoopUiArt.Text("CloseGlyph", _cityDismissButton.transform, 0f, 0f, 34f, 34f,
                "×", 22f, CoreLoopUiArt.Ink, bold: true, wrap: false, alignment: TextAlignmentOptions.Center);
            closeText.raycastTarget = false;

            // 2. 战斗局内非阻塞气泡（sortingOrder = 206，底板 raycastTarget = false，仅「知道了」按钮接收点击）
            _battleCanvas = CreateOverlayCanvas("StarterBattleGuideCanvas", BattleGuideSortingOrder, out _battleDesignRoot, ApplyBattleViewportLayout);
            _battleCalloutRoot = QdaoUguiFactory.CreateRect("StarterBattleCallout", _battleDesignRoot, 1460f, 838f, 580f, 78f);
            var battleBg = _battleCalloutRoot.gameObject.AddComponent<Image>();
            battleBg.sprite = pillSprite;
            battleBg.type = pillSprite != null && pillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            battleBg.color = pillSprite != null ? new Color(1f, 1f, 1f, 0.96f) : new Color(0.96f, 0.93f, 0.84f, 0.96f);
            battleBg.raycastTarget = false;

            _battlePromptText = CoreLoopUiArt.Text("BattleGuideText", _battleCalloutRoot, 26f, 8f, 426f, 62f,
                string.Empty, 18f, CoreLoopUiArt.DeepJade, bold: true, wrap: true, alignment: TextAlignmentOptions.MidlineLeft);
            _battlePromptText.enableAutoSizing = true;
            _battlePromptText.fontSizeMin = 12f;
            _battlePromptText.fontSizeMax = 18f;
            _battlePromptText.raycastTarget = false;

            _battleDismissButton = QdaoUguiFactory.CreateArtButton("BattleGuideGotItBtn", _battleCalloutRoot, 460f, 19f, 96f, 40f,
                jadeBtnSprite, out var gotItArt);
            gotItArt.type = jadeBtnSprite != null && jadeBtnSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            gotItArt.color = jadeBtnSprite != null ? Color.white : CoreLoopUiArt.Jade;
            _battleDismissButton.onClick.AddListener(HandleBattleDismissClicked);
            _battleDismissLabel = CoreLoopUiArt.Text("Label", _battleDismissButton.transform, 6f, 0f, 84f, 40f,
                string.Empty, 17f, CoreLoopUiArt.Ivory, bold: true, wrap: false, alignment: TextAlignmentOptions.Center);
            _battleDismissLabel.enableAutoSizing = true;
            _battleDismissLabel.fontSizeMin = 12f;
            _battleDismissLabel.fontSizeMax = 17f;
            _battleDismissLabel.raycastTarget = false;

            ApplyCityViewportLayout(ViewportProfileService.Current);
            ApplyBattleViewportLayout(ViewportProfileService.Current);
            SetVisible(cityVisible: false, battleVisible: false);
        }

        private Canvas CreateOverlayCanvas(
            string canvasName,
            int sortingOrder,
            out RectTransform designRoot,
            Action<ViewportSnapshot> onViewportApplied)
        {
            var canvasGo = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UiViewportConstants.LandscapeDesignWidthPx, UiViewportConstants.LandscapeDesignHeightPx);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            designRoot = QdaoUguiFactory.CreateCenteredRect(
                canvasName + "Design",
                canvasGo.transform,
                UiViewportConstants.LandscapeDesignWidthPx,
                UiViewportConstants.LandscapeDesignHeightPx);
            UiViewportHost.Attach(canvasGo, designRoot, UiViewportLayoutKind.NativeDual, onViewportApplied);
            return canvas;
        }

        private void ApplyCityViewportLayout(ViewportSnapshot snapshot)
        {
            if (_cityPillRoot == null) return;
            if (snapshot.IsPortrait)
            {
                float topY = Mathf.Max(
                    150f,
                    Mathf.Max(snapshot.LogicalSafeTopInsetPx, snapshot.LogicalCapsuleBottomFromTopPx) + 116f);
                PlaceTopLeft(_cityPillRoot, 32f, topY, 1016f, 80f);
                PlaceTopLeft(_cityIconRect, 30f, 22f, 36f, 36f);
                if (_cityPromptText != null) PlaceTopLeft(_cityPromptText.rectTransform, 76f, 10f, 686f, 60f);
                if (_cityActionButton != null)
                {
                    PlaceTopLeft((RectTransform)_cityActionButton.transform, 772f, 16f, 176f, 48f);
                    if (_cityActionLabel != null) PlaceTopLeft(_cityActionLabel.rectTransform, 8f, 0f, 160f, 48f);
                }
                if (_cityDismissButton != null)
                    PlaceTopLeft((RectTransform)_cityDismissButton.transform, 958f, 21f, 38f, 38f);
            }
            else
            {
                float topY = Mathf.Max(22f, snapshot.LogicalSafeTopInsetPx + 10f);
                PlaceTopLeft(_cityPillRoot, 680f, topY, 1200f, 64f);
                PlaceTopLeft(_cityIconRect, 44f, 14f, 36f, 36f);
                if (_cityPromptText != null) PlaceTopLeft(_cityPromptText.rectTransform, 90f, 8f, 856f, 48f);
                if (_cityActionButton != null)
                {
                    PlaceTopLeft((RectTransform)_cityActionButton.transform, 958f, 11f, 168f, 42f);
                    if (_cityActionLabel != null) PlaceTopLeft(_cityActionLabel.rectTransform, 8f, 0f, 152f, 42f);
                }
                if (_cityDismissButton != null)
                    PlaceTopLeft((RectTransform)_cityDismissButton.transform, 1136f, 15f, 34f, 34f);
            }
        }

        private void ApplyBattleViewportLayout(ViewportSnapshot snapshot)
        {
            if (_battleCalloutRoot == null) return;
            if (snapshot.IsPortrait)
            {
                float bottomLift = Mathf.Max(0f, snapshot.LogicalSafeBottomInsetPx);
                PlaceTopLeft(_battleCalloutRoot, 110f, 1336f - bottomLift, 860f, 92f);
                if (_battlePromptText != null) PlaceTopLeft(_battlePromptText.rectTransform, 28f, 10f, 676f, 72f);
                if (_battleDismissButton != null)
                {
                    PlaceTopLeft((RectTransform)_battleDismissButton.transform, 716f, 22f, 118f, 48f);
                    if (_battleDismissLabel != null) PlaceTopLeft(_battleDismissLabel.rectTransform, 6f, 0f, 106f, 48f);
                }
            }
            else
            {
                PlaceTopLeft(_battleCalloutRoot, 1460f, 838f, 580f, 78f);
                if (_battlePromptText != null) PlaceTopLeft(_battlePromptText.rectTransform, 26f, 8f, 426f, 62f);
                if (_battleDismissButton != null)
                {
                    PlaceTopLeft((RectTransform)_battleDismissButton.transform, 460f, 19f, 96f, 40f);
                    if (_battleDismissLabel != null) PlaceTopLeft(_battleDismissLabel.rectTransform, 6f, 0f, 84f, 40f);
                }
            }
        }

        private static void PlaceTopLeft(RectTransform rect, float x, float y, float w, float h)
        {
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private void SetVisible(bool cityVisible, bool battleVisible)
        {
            if (_cityPillRoot != null && _cityPillRoot.gameObject.activeSelf != cityVisible)
                _cityPillRoot.gameObject.SetActive(cityVisible);
            if (_cityCanvas != null && _cityCanvas.enabled != cityVisible)
                _cityCanvas.enabled = cityVisible;

            if (_battleCalloutRoot != null && _battleCalloutRoot.gameObject.activeSelf != battleVisible)
                _battleCalloutRoot.gameObject.SetActive(battleVisible);
            if (_battleCanvas != null && _battleCanvas.enabled != battleVisible)
                _battleCanvas.enabled = battleVisible;
        }
    }
}
