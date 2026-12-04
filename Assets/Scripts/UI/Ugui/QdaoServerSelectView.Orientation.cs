using MmorpgClient.Core;
using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 登录设置面板的「屏幕方向（横屏 / 竖屏）」切换扩展：
    /// - 不改动烘焙 QdaoServerSelect.prefab，在 Initialize 阶段挂载到 _settingsPanel 既有的留白带（y=492..544）；
    /// - 微信/抖音小游戏单方向硬锁构建自动隐藏本行，杜绝无效假按钮；
    /// - 切换后交由 ViewportProfileService 持久化并受控重建全仓 UI 视口，绝不丢登录态。
    /// </summary>
    public sealed partial class QdaoServerSelectView
    {
        private RectTransform _settingsOrientationRow;
        private Button _settingsOrientationLandscapeButton;
        private Button _settingsOrientationPortraitButton;
        private Image _settingsOrientationLandscapeImage;
        private Image _settingsOrientationPortraitImage;
        private TMP_Text _settingsOrientationLandscapeLabel;
        private TMP_Text _settingsOrientationPortraitLabel;
        private TMP_Text _settingsOrientationHint;
        private bool _orientationEventsBound;

        private void EnsureOrientationSettingsUi()
        {
            if (_settingsPanel == null || _settingsOrientationRow != null) return;

            _settingsOrientationRow = QdaoUguiFactory.CreateRect("SettingsOrientationRow", _settingsPanel, 845f, 492f, 920f, 52f);
            var rowLabel = Label("SettingsOrientationLabel", _settingsOrientationRow, 0f, 0f, 180f, 52f, UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0002), 32f);
            rowLabel.raycastTarget = false;

            _settingsOrientationLandscapeButton = ArtButton(
                "SettingsOrientationLandscape",
                _settingsOrientationRow,
                205f, 0f, 160f, 52f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0001),
                "clean_tab",
                out _settingsOrientationLandscapeLabel);
            _settingsOrientationLandscapeImage = _settingsOrientationLandscapeButton.GetComponent<Image>();
            _settingsOrientationLandscapeLabel.fontSize = 26f;

            _settingsOrientationPortraitButton = ArtButton(
                "SettingsOrientationPortrait",
                _settingsOrientationRow,
                383f, 0f, 160f, 52f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0002),
                "clean_tab",
                out _settingsOrientationPortraitLabel);
            _settingsOrientationPortraitImage = _settingsOrientationPortraitButton.GetComponent<Image>();
            _settingsOrientationPortraitLabel.fontSize = 26f;

            _settingsOrientationHint = Label(
                "SettingsOrientationHint",
                _settingsOrientationRow,
                560f, 0f, 360f, 52f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0003),
                22f);
            _settingsOrientationHint.color = QdaoUguiTheme.MutedBrown;
            _settingsOrientationHint.raycastTarget = false;

            RefreshOrientationSettingsUi();
        }

        private void BindOrientationEvents()
        {
            if (_orientationEventsBound) UnbindOrientationEvents();
            if (_settingsOrientationLandscapeButton != null)
                _settingsOrientationLandscapeButton.onClick.AddListener(OnSelectLandscapeOrientation);
            if (_settingsOrientationPortraitButton != null)
                _settingsOrientationPortraitButton.onClick.AddListener(OnSelectPortraitOrientation);
            ViewportProfileService.OnViewportChanged += HandleLoginViewportChanged;
            _orientationEventsBound = true;
            RefreshOrientationSettingsUi();
        }

        private void UnbindOrientationEvents()
        {
            if (!_orientationEventsBound) return;
            if (_settingsOrientationLandscapeButton != null)
                _settingsOrientationLandscapeButton.onClick.RemoveListener(OnSelectLandscapeOrientation);
            if (_settingsOrientationPortraitButton != null)
                _settingsOrientationPortraitButton.onClick.RemoveListener(OnSelectPortraitOrientation);
            ViewportProfileService.OnViewportChanged -= HandleLoginViewportChanged;
            _orientationEventsBound = false;
        }

        private void HandleLoginViewportChanged(ViewportSnapshot snapshot)
        {
            if (this == null) return;
            RefreshOrientationSettingsUi();
        }

        private void OnSelectLandscapeOrientation()
        {
            if (_busy) return;
            ApplyOrientationPreferenceFromLoginSettings(UiOrientationPreference.Landscape);
        }

        private void OnSelectPortraitOrientation()
        {
            if (_busy) return;
            ApplyOrientationPreferenceFromLoginSettings(UiOrientationPreference.Portrait);
        }

        private void ApplyOrientationPreferenceFromLoginSettings(UiOrientationPreference preference)
        {
            var result = ViewportProfileService.RequestPreference(preference);
            RefreshOrientationSettingsUi();
            if (_settingsOrientationHint != null)
            {
                _settingsOrientationHint.text = result switch
                {
                    OrientationSwitchResult.Applied => preference == UiOrientationPreference.Portrait
                        ? UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0007)
                        : UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0008),
                    OrientationSwitchResult.DeferredUntilIdle => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0004),
                    OrientationSwitchResult.BlockedByMiniGameHost => UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0010),
                    _ => ViewportProfileService.IsPortrait ? UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0011) : UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0012)
                };
            }
        }

        private void RefreshOrientationSettingsUi()
        {
            if (_settingsOrientationRow == null) return;
            bool canSwitch = ViewportProfileService.CanUserSwitchOrientation;
            _settingsOrientationRow.gameObject.SetActive(canSwitch);
            if (!canSwitch) return;

            bool isPortrait = ViewportProfileService.IsPortrait;
            ApplyOrientationToggleVisual(
                _settingsOrientationLandscapeButton,
                _settingsOrientationLandscapeImage,
                _settingsOrientationLandscapeLabel,
                selected: !isPortrait);
            ApplyOrientationToggleVisual(
                _settingsOrientationPortraitButton,
                _settingsOrientationPortraitImage,
                _settingsOrientationPortraitLabel,
                selected: isPortrait);

            if (_settingsOrientationHint != null && string.IsNullOrEmpty(_settingsOrientationHint.text))
                _settingsOrientationHint.text = isPortrait ? UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0011) : UiText.Get(UiTextIds.UI_CITYSETTINGSUIROOT_0012);
        }

        private static void ApplyOrientationToggleVisual(Button button, Image image, TMP_Text label, bool selected)
        {
            if (button == null || image == null || label == null) return;
            var sprite = QdaoCoreFidelityArt.Load(selected ? "clean_primary" : "clean_tab");
            if (sprite != null) image.sprite = sprite;
            label.color = selected ? QdaoCoreFidelityArt.Ivory : QdaoCoreFidelityArt.Ink;
            button.interactable = true;
        }
    }
}
