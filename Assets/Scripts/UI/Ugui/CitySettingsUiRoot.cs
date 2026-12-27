using System;
using MmorpgClient.Core;
using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 城内游戏设置浮窗（双形态原生适配：横屏 2560×1080 宽壳 / 竖屏 1080×1920 竖壳）：
    /// - 提供主音量调节、全屏开关（桌面端）与「屏幕方向（横屏 / 竖屏）」手动切换；
    /// - 微信/抖音小游戏单方向硬锁构建自动隐藏屏幕方向切换项；
    /// - 战斗播片期间触发切换时自动延后至战斗结束后生效，绝不断线、绝不丢会话；
    /// - 注册到 CityPanelRegistry 保证与其余城内全屏窗口互斥。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CitySettingsUiRoot : MonoBehaviour
    {
        public static CitySettingsUiRoot Instance { get; private set; }

        public const int CanvasSortingOrder = 198;
        private const string MasterVolumePreference = "Qdao.MasterVolume";
        private const string FullscreenPreference = "Qdao.Fullscreen";

        private GameObject _canvasObject;
        private RectTransform _designRoot;
        private RectTransform _panelRoot;
        private Slider _volumeSlider;
        private TMP_Text _volumeValueText;
        private Toggle _fullscreenToggle;
        private RectTransform _orientationSection;
        private Button _landscapeButton;
        private Button _portraitButton;
        private Image _landscapeImage;
        private Image _portraitImage;
        private TMP_Text _landscapeLabel;
        private TMP_Text _portraitLabel;
        private TMP_Text _orientationStatusText;
        private Button _langZhButton;
        private Button _langEnButton;
        private Image _langZhImage;
        private Image _langEnImage;
        private TMP_Text _langZhLabel;
        private TMP_Text _langEnLabel;
        private TMP_Text _langStatusText;
        private UiOrientationMode _builtMode = UiOrientationMode.Landscape;
        private int _builtLanguageVersion = -1;
        private bool _visible;

        public bool IsPanelVisible => _visible;

        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var go = new GameObject("[CitySettingsUi]");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            go.AddComponent<CitySettingsUiRoot>();
        }

        public static void Open()
        {
            EnsureSpawned();
            Instance?.ShowPanel();
        }

        public static void Toggle()
        {
            EnsureSpawned();
            if (Instance == null) return;
            if (Instance._visible) Instance.HidePanel();
            else Instance.ShowPanel();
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
            CityPanelRegistry.Register(this, HidePanel);
            UiText.LanguageChanged += HandleLanguageChanged;
            EnsureCanvasBuilt();
        }

        private void HandleLanguageChanged(string _)
        {
            if (this == null) return;
            bool wasVisible = _visible;
            DestroyPanelTree();
            if (wasVisible)
            {
                BuildPanel(ViewportProfileService.Current);
                SetVisibleInternal(true);
                RefreshState();
            }
        }

        private void EnsureCanvasBuilt()
        {
            if (_canvasObject != null && _designRoot != null) return;
            if (Instance == null) Instance = this;
            CityPanelRegistry.Register(this, HidePanel);

            _canvasObject = new GameObject("CitySettingsCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasObject.transform.SetParent(transform, false);
            var canvas = _canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;

            _designRoot = QdaoUguiFactory.CreateCenteredRect("DesignRoot", _canvasObject.transform,
                QdaoMaster1to1.WindowCanvasWidth, QdaoMaster1to1.WindowCanvasHeight);
            UiViewportHost.Attach(_canvasObject, null, UiViewportLayoutKind.NativeDual, HandleViewportApplied,
                QdaoMaster1to1.WindowCanvasWidth, QdaoMaster1to1.WindowCanvasHeight, QdaoMaster1to1.WindowCanvasWidth);
        }

        private void HandleViewportApplied(ViewportSnapshot snapshot)
        {
            if (_panelRoot != null && _builtMode != snapshot.Mode)
            {
                bool wasVisible = _visible;
                DestroyPanelTree();
                if (wasVisible)
                {
                    BuildPanel(snapshot);
                    SetVisibleInternal(true);
                }
            }
            else if (_panelRoot != null && _visible)
            {
                RefreshState();
            }
        }

        public void ShowPanel()
        {
            EnsureCanvasBuilt();
            CityPanelRegistry.HideOthers(this);
            var snapshot = ViewportProfileService.Current;
            if (_panelRoot == null || _builtMode != snapshot.Mode || _builtLanguageVersion != UiText.SnapshotVersion)
            {
                DestroyPanelTree();
                BuildPanel(snapshot);
            }
            SetVisibleInternal(true);
            RefreshState();
        }

        public void HidePanel()
        {
            if (!_visible && _panelRoot == null) return;
            PlayerPrefs.Save();
            SetVisibleInternal(false);
        }

        private void SetVisibleInternal(bool visible)
        {
            _visible = visible;
            if (_panelRoot != null) _panelRoot.gameObject.SetActive(visible);
        }

        private void DestroyPanelTree()
        {
            if (_panelRoot != null)
            {
                if (Application.isPlaying) Destroy(_panelRoot.gameObject);
                else DestroyImmediate(_panelRoot.gameObject);
            }
            _panelRoot = null;
            _volumeSlider = null;
            _volumeValueText = null;
            _fullscreenToggle = null;
            _orientationSection = null;
            _landscapeButton = null;
            _portraitButton = null;
            _landscapeImage = null;
            _portraitImage = null;
            _landscapeLabel = null;
            _portraitLabel = null;
            _orientationStatusText = null;
            _langZhButton = null;
            _langEnButton = null;
            _langZhImage = null;
            _langEnImage = null;
            _langZhLabel = null;
            _langEnLabel = null;
            _langStatusText = null;
            _builtLanguageVersion = -1;
        }

        private void BuildPanel(ViewportSnapshot snapshot)
        {
            _builtMode = snapshot.Mode;
            _builtLanguageVersion = UiText.SnapshotVersion;
            bool portrait = snapshot.IsPortrait;
            float w = portrait ? snapshot.DesignWidthPx : QdaoMaster1to1.WindowCanvasWidth;
            float h = portrait ? snapshot.DesignHeightPx : QdaoMaster1to1.WindowCanvasHeight;
            if (_designRoot != null)
            {
                _designRoot.anchoredPosition = Vector2.zero;
                _designRoot.localScale = UnityEngine.Vector3.one;
                _designRoot.sizeDelta = new Vector2(w, h);
            }

            _panelRoot = QdaoUguiFactory.CreateRect("CitySettingsPanel", _designRoot, 0f, 0f, w, h);
            var blocker = QdaoUguiFactory.CreateHitButton("SettingsDimBlocker", _panelRoot, -1000f, -1000f, w + 2000f, h + 2000f);
            var blockerImg = blocker.GetComponent<Image>();
            blockerImg.color = new Color(0.025f, 0.07f, 0.06f, 0.68f);
            blocker.onClick.AddListener(HidePanel);

            float shellH = portrait ? 1240f : 860f;
            float verticalOffset = portrait ? (snapshot.LogicalSafeTopInsetPx - snapshot.LogicalSafeBottomInsetPx) * 0.25f : 0f;
            var preferredKind = portrait ? QdaoWindowShellKind.PortraitDialogCompact : QdaoWindowShellKind.ArenaScroll;
            var mounted = QdaoWindowShellV3.MountCenteredOnFrame(
                _panelRoot, w, h, preferredKind, shellH, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003), HidePanel,
                "CitySettingsShell", "CitySettingsTitle", "CitySettingsClose",
                titleFontMax: portrait ? 40f : 38f, titleFontMin: 22f,
                createCloseButton: true, raycastShell: true, verticalOffset: verticalOffset);

            Rect inner;
            if (mounted.Mounted)
            {
                var m = QdaoWindowShellV3.GetMetrics(preferredKind);
                inner = new Rect(
                    mounted.ShellRect.x + mounted.ShellRect.width * m.ParchmentNx,
                    mounted.ShellRect.y + mounted.ShellRect.height * m.ParchmentNy,
                    mounted.ShellRect.width * m.ParchmentNw,
                    mounted.ShellRect.height * m.ParchmentNh);
            }
            else
            {
                float fw = portrait ? 920f : 1120f;
                float fh = portrait ? 1120f : 780f;
                float fx = (w - fw) * 0.5f;
                float fy = (h - fh) * 0.5f + verticalOffset;
                var fallbackBg = QdaoWindowShellV3.CreatePaperCard(_panelRoot, "SettingsFallbackBg", fx, fy, fw, fh, QdaoUguiTheme.PanelPaper, true);
                fallbackBg.raycastTarget = true;
                var title = QdaoUguiFactory.CreateText("CitySettingsTitle", _panelRoot, fx + 40f, fy + 26f, fw - 120f, 56f,
                    UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003), 38f, QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyEmphasisTypography(title, true);
                var close = QdaoUguiFactory.CreateHitButton("CitySettingsClose", _panelRoot, fx + fw - 84f, fy + 20f, 64f, 64f);
                close.GetComponent<Image>().color = QdaoUguiTheme.SelectedRed;
                close.onClick.AddListener(HidePanel);
                QdaoUguiFactory.CreateText("CloseGlyph", close.transform, 0f, 0f, 64f, 64f, "×", 34f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
                inner = new Rect(fx + 44f, fy + 100f, fw - 88f, fh - 140f);
            }

            float padX = portrait ? 34f : 56f;
            float contentX = inner.x + padX;
            float contentW = Mathf.Max(320f, inner.width - padX * 2f);
            float cursorY = inner.y + (portrait ? 34f : 36f);

            // 1. 主音量行
            float volCardH = portrait ? 140f : 96f;
            QdaoWindowShellV3.CreatePaperCard(_panelRoot, "VolumeCard", contentX, cursorY, contentW, volCardH, QdaoUguiTheme.PanelPaper);
            var volLabel = QdaoUguiFactory.CreateText("VolumeLabel", _panelRoot, contentX + 24f, cursorY + 14f, 180f, 44f,
                UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0001), portrait ? 32f : 30f, QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(volLabel, true);
            float sliderX = portrait ? contentX + 24f : contentX + 220f;
            float sliderY = portrait ? cursorY + 70f : cursorY + 24f;
            float sliderW = portrait ? contentW - 160f : contentW - 360f;
            _volumeSlider = CreateSimpleSlider(_panelRoot, "CitySettingsVolumeSlider", sliderX, sliderY, sliderW, 44f);
            _volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            _volumeValueText = QdaoUguiFactory.CreateText("VolumeValue", _panelRoot, sliderX + sliderW + 16f, sliderY - 4f, 110f, 52f,
                "100%", 28f, QdaoUguiTheme.GuildDeepJade, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(_volumeValueText, true);
            cursorY += volCardH + (portrait ? 22f : 18f);

            // 2. 屏幕方向切换行（横屏 / 竖屏；小游戏单方向构建自动隐藏）
            float orientCardH = portrait ? 228f : 148f;
            _orientationSection = QdaoUguiFactory.CreateRect("OrientationSection", _panelRoot, contentX, cursorY, contentW, orientCardH);
            QdaoWindowShellV3.CreatePaperCard(_orientationSection, "OrientationCard", 0f, 0f, contentW, orientCardH, QdaoUguiTheme.PanelPaper);
            var orientTitle = QdaoUguiFactory.CreateText("OrientationTitle", _orientationSection, 24f, 14f, 260f, 44f,
                UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0002), portrait ? 32f : 30f, QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(orientTitle, true);

            float btnY = portrait ? 70f : 62f;
            float btnH = portrait ? 88f : 64f; // 竖屏 ≥ 88px 满足单手拇指 44pt 规范
            float btnGap = 20f;
            float btnW = portrait ? (contentW - 48f - btnGap) * 0.5f : 220f;
            float btnStartX = portrait ? 24f : 220f;

            _landscapeButton = CreateToggleButton(_orientationSection, "CityOrientationLandscape", btnStartX, btnY, btnW, btnH, UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0003),
                out _landscapeImage, out _landscapeLabel, () => SelectOrientation(UiOrientationPreference.Landscape));
            _portraitButton = CreateToggleButton(_orientationSection, "CityOrientationPortrait", btnStartX + btnW + btnGap, btnY, btnW, btnH, UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0004),
                out _portraitImage, out _portraitLabel, () => SelectOrientation(UiOrientationPreference.Portrait));

            float hintX = portrait ? 24f : btnStartX + btnW * 2f + btnGap + 24f;
            float hintY = portrait ? btnY + btnH + 12f : btnY + 8f;
            float hintW = portrait ? contentW - 48f : Mathf.Max(220f, contentW - hintX - 16f);
            _orientationStatusText = QdaoUguiFactory.CreateText("OrientationStatus", _orientationSection, hintX, hintY, hintW, 44f,
                UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0005), portrait ? 24f : 22f, QdaoUguiTheme.GuildMuted, TextAlignmentOptions.MidlineLeft);
            _orientationStatusText.enableAutoSizing = true;
            _orientationStatusText.fontSizeMin = 18f;
            _orientationStatusText.fontSizeMax = portrait ? 24f : 22f;
            cursorY += orientCardH + (portrait ? 22f : 18f);

            // 2.5 界面语言切换行（简体中文 / English，即时切换全端 UI 与业务配置表语言）
            float langCardH = portrait ? 200f : 132f;
            var langSection = QdaoUguiFactory.CreateRect("LanguageSection", _panelRoot, contentX, cursorY, contentW, langCardH);
            QdaoWindowShellV3.CreatePaperCard(langSection, "LanguageCard", 0f, 0f, contentW, langCardH, QdaoUguiTheme.PanelPaper);
            var langTitle = QdaoUguiFactory.CreateText("LanguageTitle", langSection, 24f, 14f, 260f, 44f,
                UiText.Get(UiTextIds.COMMON_LANGUAGE_SECTION_TITLE), portrait ? 32f : 30f, QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(langTitle, true);

            float langBtnY = portrait ? 68f : 52f;
            float langBtnH = portrait ? 82f : 60f;
            string zhName = UiLanguageCatalog.All[0].NativeDisplayName;
            string enName = UiLanguageCatalog.All.Count > 1
                ? UiLanguageCatalog.All[1].NativeDisplayName
                : "English";
            _langZhButton = CreateToggleButton(langSection, "CityLangZhCn", btnStartX, langBtnY, btnW, langBtnH, zhName,
                out _langZhImage, out _langZhLabel, () => SelectLanguage(UiLanguageCatalog.ZhCn));
            _langEnButton = CreateToggleButton(langSection, "CityLangEn", btnStartX + btnW + btnGap, langBtnY, btnW, langBtnH, enName,
                out _langEnImage, out _langEnLabel, () => SelectLanguage(UiLanguageCatalog.En));

            float langHintY = portrait ? langBtnY + langBtnH + 10f : langBtnY + 8f;
            _langStatusText = QdaoUguiFactory.CreateText("LanguageStatus", langSection, hintX, langHintY, hintW, 44f,
                UiText.Get(UiTextIds.COMMON_LANGUAGE_SWITCH_HINT), portrait ? 24f : 22f, QdaoUguiTheme.GuildMuted, TextAlignmentOptions.MidlineLeft);
            _langStatusText.enableAutoSizing = true;
            _langStatusText.fontSizeMin = 18f;
            _langStatusText.fontSizeMax = portrait ? 24f : 22f;
            cursorY += langCardH + (portrait ? 22f : 18f);

            // 3. 桌面端全屏开关
#if !UNITY_IOS && !UNITY_ANDROID && !UNITY_WEBGL
            float fullCardH = portrait ? 104f : 82f;
            QdaoWindowShellV3.CreatePaperCard(_panelRoot, "FullscreenCard", contentX, cursorY, contentW, fullCardH, QdaoUguiTheme.PanelPaper);
            var toggleRoot = QdaoUguiFactory.CreateRect("CityFullscreenToggle", _panelRoot, contentX + 24f, cursorY + (fullCardH - 56f) * 0.5f, 360f, 56f);
            var box = QdaoUguiFactory.CreateImage("FullscreenBox", toggleRoot, 0f, 4f, 48f, 48f, QdaoCoreFidelityArt.Load("clean_tab"), true);
            if (box.sprite == null) box.color = QdaoUguiTheme.Html("#D7C39A");
            var check = QdaoUguiFactory.CreateImage("FullscreenCheck", toggleRoot, 10f, 14f, 28f, 28f, QdaoCoreFidelityArt.Load("check"), false);
            if (check.sprite == null) check.color = QdaoUguiTheme.GuildDeepJade;
            var fsLabel = QdaoUguiFactory.CreateText("FullscreenLabel", toggleRoot, 68f, 0f, 280f, 56f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0005), 28f, QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(fsLabel, true);
            _fullscreenToggle = toggleRoot.gameObject.AddComponent<Toggle>();
            _fullscreenToggle.targetGraphic = box;
            _fullscreenToggle.graphic = check;
            _fullscreenToggle.onValueChanged.AddListener(OnFullscreenChanged);
#endif

            // 4. 底部确认关闭钮（竖屏位于底部拇指舒适区）
            float closeW = portrait ? Mathf.Min(380f, contentW) : 280f;
            float closeH = portrait ? 88f : 68f;
            float closeX = inner.x + (inner.width - closeW) * 0.5f;
            float closeY = inner.yMax - closeH - (portrait ? 24f : 18f);
            CreateToggleButton(_panelRoot, "CitySettingsConfirmClose", closeX, closeY, closeW, closeH, UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0006),
                out var confirmImg, out var confirmLabel, HidePanel);
            ApplyButtonStyle(confirmImg, confirmLabel, selected: true);
        }

        private void SelectOrientation(UiOrientationPreference preference)
        {
            var result = ViewportProfileService.RequestPreference(preference);
            RefreshState();
            if (_orientationStatusText != null)
            {
                _orientationStatusText.text = result switch
                {
                    OrientationSwitchResult.Applied => preference == UiOrientationPreference.Portrait ? UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0007) : UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0008),
                    OrientationSwitchResult.DeferredUntilIdle => UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0009),
                    OrientationSwitchResult.BlockedByMiniGameHost => UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0010),
                    _ => ViewportProfileService.IsPortrait ? UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0011) : UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0012)
                };
            }
        }

        private void SelectLanguage(string languageCode)
        {
            ClientLocalizationBootstrap.SwitchLanguage(languageCode, this, _ =>
            {
                if (this != null && _visible) RefreshState();
            });
        }

        private void RefreshState()
        {
            if (_langZhImage != null && _langEnImage != null)
            {
                bool isZh = string.Equals(UiText.CurrentLanguage, UiLanguageCatalog.ZhCn, StringComparison.OrdinalIgnoreCase);
                ApplyButtonStyle(_langZhImage, _langZhLabel, selected: isZh);
                ApplyButtonStyle(_langEnImage, _langEnLabel, selected: !isZh);
                if (_langStatusText != null)
                {
                    string displayName = UiLanguageCatalog.TryFind(UiText.CurrentLanguage, out var info)
                        ? info.NativeDisplayName
                        : UiText.CurrentLanguage;
                    _langStatusText.text = UiText.Format(UiTextIds.COMMON_LANGUAGE_SWITCHED_FMT, displayName);
                }
            }

            if (_volumeSlider != null)
            {
                float vol = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePreference, AudioListener.volume));
                _volumeSlider.SetValueWithoutNotify(vol);
                if (_volumeValueText != null) _volumeValueText.text = Mathf.RoundToInt(vol * 100f) + "%";
            }

            if (_fullscreenToggle != null)
            {
                bool fs = Application.isPlaying
                    ? Screen.fullScreen
                    : PlayerPrefs.GetInt(FullscreenPreference, Screen.fullScreen ? 1 : 0) != 0;
                _fullscreenToggle.SetIsOnWithoutNotify(fs);
            }

            if (_orientationSection != null)
            {
                bool canSwitch = ViewportProfileService.CanUserSwitchOrientation;
                _orientationSection.gameObject.SetActive(canSwitch);
                if (canSwitch)
                {
                    bool isPortrait = ViewportProfileService.IsPortrait;
                    ApplyButtonStyle(_landscapeImage, _landscapeLabel, selected: !isPortrait);
                    ApplyButtonStyle(_portraitImage, _portraitLabel, selected: isPortrait);
                    if (_orientationStatusText != null && ViewportProfileService.HasPendingDeferredSwitch)
                        _orientationStatusText.text = UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0013);
                }
            }
        }

        private void OnVolumeChanged(float value)
        {
            value = Mathf.Clamp01(value);
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(MasterVolumePreference, value);
            if (_volumeValueText != null) _volumeValueText.text = Mathf.RoundToInt(value * 100f) + "%";
        }

        private static void OnFullscreenChanged(bool value)
        {
            PlayerPrefs.SetInt(FullscreenPreference, value ? 1 : 0);
            if (Application.isPlaying) Screen.fullScreen = value;
        }

        private static Slider CreateSimpleSlider(UnityEngine.Transform parent, string name, float x, float y, float w, float h)
        {
            var trackSprite = Resources.Load<Sprite>("UI/Ugui/WorldHudV3/exp_strip") ?? QdaoWindowShellV3.LoadPaperCard();
            var fillSprite = Resources.Load<Sprite>("UI/Ugui/WorldHudV3/pill_btn_jade");
            var knobSprite = Resources.Load<Sprite>("UI/Ugui/WorldHudV3/icon_level_taiji");

            var root = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var track = QdaoUguiFactory.CreateImage("Track", root, 0f, h * 0.24f, w, h * 0.52f, trackSprite, true);
            track.type = trackSprite != null && trackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            track.color = trackSprite != null ? Color.white : QdaoUguiTheme.Html("#D7C39A");
            var fillArea = QdaoUguiFactory.CreateRect("FillArea", root, 10f, h * 0.28f, w - 20f, h * 0.44f);
            var fill = QdaoUguiFactory.CreateImage("Fill", fillArea, 0f, 0f, w - 20f, h * 0.44f, fillSprite, false);
            fill.type = fillSprite != null && fillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            fill.color = fillSprite != null ? Color.white : QdaoUguiTheme.Html("#2D7E5E");
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            var handleArea = QdaoUguiFactory.CreateRect("HandleArea", root, 14f, 0f, w - 28f, h);
            var handle = QdaoUguiFactory.CreateImage("Handle", handleArea, 0f, 0f, 38f, h, knobSprite, true);
            handle.preserveAspect = knobSprite != null;
            handle.color = knobSprite != null ? Color.white : QdaoUguiTheme.Html("#C89B42");
            handle.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            handle.rectTransform.anchoredPosition = Vector2.zero;
            handle.rectTransform.sizeDelta = new Vector2(38f, 0f);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            return slider;
        }

        private static Button CreateToggleButton(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string text,
            out Image image,
            out TMP_Text label,
            Action onClick)
        {
            var sprite = TeamStyle.QdaoTeamWindowShell.LoadCommon("win_btn_secondary") ?? QdaoCoreFidelityArt.Load("clean_tab");
            var button = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sprite, out image);
            if (sprite != null)
                image.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            else
                image.color = QdaoUguiTheme.Html("#E8D8B5");
            TeamStyle.QdaoTeamWindowShell.AttachContactShadow(image, -2.5f, 0.14f);
            label = QdaoUguiFactory.CreateText(name + "Label", button.transform, 10f, 0f, w - 20f, h, text, 28f,
                QdaoUguiTheme.GuildRichInk, TextAlignmentOptions.Center);
            label.fontStyle = FontStyles.Normal;
            label.raycastTarget = false;
            QdaoUguiTheme.ApplyEmphasisTypography(label, true);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        private static void ApplyButtonStyle(Image image, TMP_Text label, bool selected)
        {
            if (image != null)
            {
                var sprite = TeamStyle.QdaoTeamWindowShell.LoadCommon(selected ? "win_btn_primary" : "win_btn_secondary")
                    ?? QdaoCoreFidelityArt.Load(selected ? "clean_primary" : "clean_tab");
                if (sprite != null)
                {
                    image.sprite = sprite;
                    image.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    image.color = Color.white;
                }
                else
                {
                    image.color = selected ? QdaoUguiTheme.Html("#1F6B4E") : QdaoUguiTheme.Html("#E8D8B5");
                }
                TeamStyle.QdaoTeamWindowShell.AttachContactShadow(image, -2.5f, selected ? 0.22f : 0.14f, jadeShadow: selected);
            }
            if (label != null)
            {
                label.color = selected ? QdaoUguiTheme.Cream : QdaoUguiTheme.GuildRichInk;
                QdaoUguiTheme.ApplyTypography(label, selected ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
        }

        private void OnDestroy()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
            CityPanelRegistry.Unregister(this);
            DestroyPanelTree();
            if (Instance == this) Instance = null;
        }
    }
}
