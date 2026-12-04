using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 登录与选区界面（<c>QdaoServerSelect.prefab</c>）的全量多语言读表与实时热切换扩展：
    /// - 烘焙预制体里所有静态 <see cref="TMP_Text"/> 在 <see cref="Initialize"/> 与 <see cref="UiText.LanguageChanged"/> 时
    ///   均自动覆写为 <see cref="UiText.Get"/>，确保无任何烘焙硬编码中文残留；
    /// - 在登录设置面板（<c>_settingsPanel</c>）右侧留白区动态挂载「界面语言（简体中文 / English）」即时切换入口。
    /// </summary>
    public sealed partial class QdaoServerSelectView
    {
        private RectTransform _settingsLanguageRow;
        private TMP_Text _settingsLanguageLabel;
        private Button _settingsLangZhButton;
        private Button _settingsLangEnButton;
        private Image _settingsLangZhImage;
        private Image _settingsLangEnImage;
        private TMP_Text _settingsLangZhLabel;
        private TMP_Text _settingsLangEnLabel;
        private bool _localizationEventsBound;

        private void EnsureLanguageSettingsUi()
        {
            if (_settingsPanel == null || _settingsLanguageRow != null) return;

            // Place cleanly on the open right half of the account row (y=650, x=1385..1765, well inside frame x=690..1870).
            _settingsLanguageRow = QdaoUguiFactory.CreateRect("SettingsLanguageRow", _settingsPanel, 1385f, 650f, 380f, 70f);
            _settingsLanguageLabel = Label(
                "SettingsLanguageLabel",
                _settingsLanguageRow,
                0f, 0f, 100f, 70f,
                UiText.Get(UiTextIds.COMMON_LANGUAGE_LABEL),
                28f);
            _settingsLanguageLabel.enableAutoSizing = true;
            _settingsLanguageLabel.fontSizeMin = 20f;
            _settingsLanguageLabel.fontSizeMax = 28f;
            _settingsLanguageLabel.raycastTarget = false;

            _settingsLangZhButton = ArtButton(
                "SettingsLanguageZhCn",
                _settingsLanguageRow,
                104f, 9f, 132f, 52f,
                UiLanguageCatalog.All[0].NativeDisplayName,
                "clean_tab",
                out _settingsLangZhLabel);
            _settingsLangZhImage = _settingsLangZhButton.GetComponent<Image>();
            _settingsLangZhLabel.fontSize = 22f;
            _settingsLangZhLabel.enableAutoSizing = true;
            _settingsLangZhLabel.fontSizeMin = 16f;
            _settingsLangZhLabel.fontSizeMax = 22f;

            _settingsLangEnButton = ArtButton(
                "SettingsLanguageEn",
                _settingsLanguageRow,
                244f, 9f, 132f, 52f,
                UiLanguageCatalog.All.Count > 1
                    ? UiLanguageCatalog.All[1].NativeDisplayName
                    : "English",
                "clean_tab",
                out _settingsLangEnLabel);
            _settingsLangEnImage = _settingsLangEnButton.GetComponent<Image>();
            _settingsLangEnLabel.fontSize = 22f;
            _settingsLangEnLabel.enableAutoSizing = true;
            _settingsLangEnLabel.fontSizeMin = 16f;
            _settingsLangEnLabel.fontSizeMax = 22f;

            RefreshLanguageSettingsUi();
        }

        private void BindLocalizationEvents()
        {
            if (_localizationEventsBound) UnbindLocalizationEvents();
            if (_settingsLangZhButton != null)
                _settingsLangZhButton.onClick.AddListener(OnSelectChineseLanguage);
            if (_settingsLangEnButton != null)
                _settingsLangEnButton.onClick.AddListener(OnSelectEnglishLanguage);
            UiText.LanguageChanged += HandleLoginLanguageChanged;
            _localizationEventsBound = true;
            ApplyLocalizedPrefabTexts();
            RefreshLanguageSettingsUi();
        }

        private void UnbindLocalizationEvents()
        {
            if (!_localizationEventsBound) return;
            if (_settingsLangZhButton != null)
                _settingsLangZhButton.onClick.RemoveListener(OnSelectChineseLanguage);
            if (_settingsLangEnButton != null)
                _settingsLangEnButton.onClick.RemoveListener(OnSelectEnglishLanguage);
            UiText.LanguageChanged -= HandleLoginLanguageChanged;
            _localizationEventsBound = false;
        }

        private void OnSelectChineseLanguage()
        {
            if (_busy) return;
            ClientLocalizationBootstrap.SwitchLanguage(UiLanguageCatalog.ZhCn, this);
        }

        private void OnSelectEnglishLanguage()
        {
            if (_busy) return;
            ClientLocalizationBootstrap.SwitchLanguage(UiLanguageCatalog.En, this);
        }

        private void HandleLoginLanguageChanged(string _)
        {
            if (this == null) return;
            ApplyLocalizedPrefabTexts();
            RefreshLanguageSettingsUi();
            RefreshOrientationSettingsUi();
            RefreshVisualState();
        }

        private void RefreshLanguageSettingsUi()
        {
            if (_settingsLanguageRow == null) return;
            bool isZh = string.Equals(UiText.CurrentLanguage, UiLanguageCatalog.ZhCn, System.StringComparison.OrdinalIgnoreCase);
            ApplyOrientationToggleVisual(_settingsLangZhButton, _settingsLangZhImage, _settingsLangZhLabel, selected: isZh);
            ApplyOrientationToggleVisual(_settingsLangEnButton, _settingsLangEnImage, _settingsLangEnLabel, selected: !isZh);
        }

        /// <summary>
        /// 将烘焙预制体 <c>QdaoServerSelect.prefab</c> 中的全部静态文字同步为当前语种的多语言表内容。
        /// </summary>
        public void ApplyLocalizedPrefabTexts()
        {
            // 1. Server select page
            SetChildText(_serverRoot, "ServerTitle", UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003);
            SetPlaceholder(_searchInput, UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0006);
            if (_emptyListText != null)
                _emptyListText.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0045);

            var topLabels = TopTabLabels;
            if (_topLabels != null)
            {
                for (int i = 0; i < _topLabels.Length && i < topLabels.Length; i++)
                {
                    if (_topLabels[i] != null) _topLabels[i].text = topLabels[i];
                }
            }

            uint[] catIds =
            {
                UiTextIds.UI_QDAOSERVERSELECTVIEW_0001,
                UiTextIds.UI_QDAOSERVERSELECTVIEW_0002,
                UiTextIds.UI_QDAOSERVERSELECTVIEW_0003,
                UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0007,
                UiTextIds.GAME_WORLDTRAVEL_0012,
                UiTextIds.UI_QDAOSERVERSELECTVIEW_0006,
            };
            if (_categoryTexts != null)
            {
                for (int i = 0; i < _categoryTexts.Length && i < catIds.Length; i++)
                {
                    if (_categoryTexts[i] != null) _categoryTexts[i].text = UiText.Get(catIds[i]);
                }
            }

            if (_serverRecommendations != null)
            {
                string recText = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0004);
                for (int i = 0; i < _serverRecommendations.Length; i++)
                {
                    if (_serverRecommendations[i] == null) continue;
                    var t = _serverRecommendations[i].transform.Find("ServerRecommendedText")?.GetComponent<TMP_Text>();
                    if (t != null) t.text = recText;
                }
            }

            SetButtonText(_backButton, UiTextIds.UI_GAMEPLAY_0140);
            if (_refreshText != null) _refreshText.text = UiText.Get(UiTextIds.UI_BATTLE_0456);
            if (_enterText != null) _enterText.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0051);

            // 2. Landing page
            if (_landingServers != null)
                SetChildText(_landingServers.transform, "ChooseServerAction/ChooseServerActionText", UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003);
            SetButtonText(_landingEnter, UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0004);
            SetButtonText(_landingAccount, UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0005);

            // 3. Credential dialog
            SetChildText(_credentialPanel, "AccountLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0008);
            SetChildText(_credentialPanel, "PasswordLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0009);
            SetPlaceholder(_accountInput, UiTextIds.UI_QDAOSERVERSELECTVIEW_0027);
            SetPlaceholder(_passwordInput, UiTextIds.UI_QDAOSERVERSELECTVIEW_0028);
            if (_credentialTitleText != null && !_credentialForDeletion)
                _credentialTitleText.text = CredentialLoginTitle;
            if (_credentialCancelText != null)
                _credentialCancelText.text = UiText.Get(UiTextIds.COMMON_CANCEL);
            if (_credentialSubmitText != null && !_credentialForDeletion)
                _credentialSubmitText.text = CredentialLoginSubmit;
            SetButtonText(_appleSignInButton, UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0010);
            SetButtonText(_googleSignInButton, UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0011);

            // 4. Announcement / Settings / Account dialogs
            SetChildText(_announcementPanel, "AnnouncementPanelTitle", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0002);
            SetButtonText(_announcementClose, UiTextIds.COMMON_CLOSE);

            SetChildText(_settingsPanel, "SettingsPanelTitle", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003);
            SetChildText(_settingsPanel, "SettingsVolumeLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0004);
            if (_settingsFullscreen != null)
                SetChildText(_settingsFullscreen.transform, "FullscreenLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0005);
            SetChildText(_settingsPanel, "SettingsAccountLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0006);
            SetButtonText(_settingsDeleteAccount, UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007);
            SetButtonText(_settingsClose, UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0008);

            if (_accountDialogAcknowledge != null)
                SetChildText(_accountDialogAcknowledge.transform, "AccountDialogAcknowledgeLabel", UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0009);

            // 5. Dynamic orientation + language rows inside SettingsPanel
            if (_settingsOrientationRow != null)
                SetChildText(_settingsOrientationRow, "SettingsOrientationLabel", UiTextIds.UI_CITYSETTINGSUIROOT_0002);
            if (_settingsOrientationLandscapeLabel != null)
                _settingsOrientationLandscapeLabel.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0001);
            if (_settingsOrientationPortraitLabel != null)
                _settingsOrientationPortraitLabel.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0002);
            if (_settingsOrientationHint != null)
                _settingsOrientationHint.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWORIENTATION_0003);
            if (_settingsLanguageLabel != null)
                _settingsLanguageLabel.text = UiText.Get(UiTextIds.COMMON_LANGUAGE_LABEL);
        }

        private static void SetChildText(UnityEngine.Transform root, string path, uint textId)
        {
            if (root == null) return;
            var child = root.Find(path);
            if (child == null) return;
            var tmp = child.GetComponent<TMP_Text>();
            if (tmp != null) tmp.text = UiText.Get(textId);
        }

        private static void SetButtonText(Button button, uint textId)
        {
            if (button == null) return;
            var tmp = button.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) tmp.text = UiText.Get(textId);
        }

        private static void SetPlaceholder(TMP_InputField input, uint textId)
        {
            if (input == null) return;
            if (input.placeholder is TMP_Text tmp)
                tmp.text = UiText.Get(textId);
        }
    }
}
