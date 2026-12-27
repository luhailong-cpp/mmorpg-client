using TMPro;
using MmorpgClient.Net;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui
{
    public sealed partial class QdaoServerSelectView
    {
        [SerializeField] private RectTransform _landingRoot;
        [SerializeField] private RectTransform _serverRoot;
        [SerializeField] private Button _landingServers;
        [SerializeField] private Button _landingEnter;
        [SerializeField] private Button _landingAccount;
        [SerializeField] private TMP_Text _landingServerText;
        [SerializeField] private TMP_Text _landingStatusText;
        [SerializeField] private TMP_Text _emptyListText;
        [SerializeField] private Image[] _serverBadges;
        [SerializeField] private Image[] _serverChecks;
        [SerializeField] private Image[] _serverRecommendations;
        [SerializeField] private TMP_Text _landingAvailability;
        [SerializeField] private Image _landingServerDot;
        // 账号面板的渠道登录(服务端 docs/design/account-deletion.md §3.3);显隐按平台,见 RefreshVisualState。
        [SerializeField] private Button _appleSignInButton;
        [SerializeField] private Button _googleSignInButton;

        private static string CredentialLoginTitle => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0001);
        private static string CredentialLoginSubmit => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0002);

        private TMP_Text Label(string name, UnityEngine.Transform parent, float x, float y,
            float w, float h, string value, float size = 30f, bool light = false,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value, size,
                light ? QdaoCoreFidelityArt.Ivory : QdaoCoreFidelityArt.Ink, alignment);
            QdaoCoreFidelityArt.ApplyText(label);
            return label;
        }

        private Button ArtButton(string name, UnityEngine.Transform parent, float x, float y,
            float w, float h, string label, string asset, out TMP_Text text)
        {
            var button = QdaoCoreFidelityArt.Button(name, parent, x, y, w, h, asset, out _);
            float sourceHeight = QdaoCoreFidelityArt.Load(asset).rect.height;
            float padding = Mathf.Min(78f * h / sourceHeight, w * 0.18f);
            text = Label(name + "Text", button.transform, padding, 0f, w - padding * 2f, h, label,
                32f, asset.StartsWith("primary"), TextAlignmentOptions.Center);
            QdaoCoreFidelityArt.ApplyText(text);
            return button;
        }

        private void BuildRefreshVisualTree()
        {
            _screenArtSprite = QdaoCoreFidelityArt.Load("login_shell");
            _statusDotSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath);
            _credentialSprite = QdaoCoreFidelityArt.Load("main_frame");
            _credentialCancelSprite = QdaoCoreFidelityArt.Load("tab_normal");
            _credentialSubmitSprite = QdaoCoreFidelityArt.Load("primary_button_normal");
            var backdrop = QdaoUguiFactory.CreateStretch("LetterboxBackdrop", transform, Vector4.zero);
            _backdropImage = backdrop.gameObject.AddComponent<Image>();
            _backdropImage.color = QdaoUguiTheme.Letterbox;
            _backdropImage.raycastTarget = false;
            _contentRoot = QdaoUguiFactory.CreateCenteredRect("ContentRoot", transform, 2560f, 1080f);
            _screenArtImage = QdaoUguiFactory.CreateImage("ScreenArtwork", _contentRoot, 0f, 0f, 2560f, 1080f, _screenArtSprite);
            _serverRoot = QdaoUguiFactory.CreateRect("ServerPage", _contentRoot, 0f, 0f, 2560f, 1080f);
            BuildServerPage();
            _landingRoot = QdaoUguiFactory.CreateRect("LoginPage", _contentRoot, 0f, 0f, 2560f, 1080f);
            BuildLandingPage();
            BuildRefreshCredentialPanel();
            BuildLoginUtilities();
            ShowLanding(true);
        }

        private void BuildLandingPage()
        {
            // Immutable original logo, boy and landscape are in the cleaned shell;
            // real server data and every action remain separate native controls.
            _landingServers = ArtButton("SelectServer", _landingRoot, 230f, 548f, 810f, 100f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003), "login_server_bar", out _landingServerText);
            _landingServerText.rectTransform.anchoredPosition = new Vector2(74f,0);
            _landingServerText.rectTransform.sizeDelta = new Vector2(300,100);
            _landingServerText.alignment=TextAlignmentOptions.MidlineLeft;_landingServerText.fontSize=46;
            QdaoUguiTheme.ApplyEmphasisTypography(_landingServerText, true);
            _landingServerDot=QdaoUguiFactory.CreateImage("CurrentServerDot",_landingServers.transform,364,40,20,20,_statusDotSprite);
            _landingAvailability=Label("CurrentServerAvailability",_landingServers.transform,400,0,150,100,"",41);
            var choose=QdaoCoreFidelityArt.Panel("ChooseServerAction",_landingServers.transform,573,13,211,74,"login_choose");
            Label("ChooseServerActionText",choose.transform,17,0,177,74,UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003),28,true,TextAlignmentOptions.Center);
            choose.gameObject.SetActive(false); // Fixed lettering belongs to the approved source artwork.
            _landingEnter=ArtButton("EnterGame",_landingRoot,272,676,733,167,UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0004),"login_enter",out var enterLabel);
            enterLabel.fontSize=80;QdaoCoreFidelityArt.ApplyText(enterLabel);
            enterLabel.gameObject.SetActive(false);
            _landingAccount=QdaoUguiFactory.CreateHitButton("SwitchAccount",_landingRoot,467,856,340,80);
            _landingAccount.navigation=new Navigation{mode=Navigation.Mode.Automatic};
            Label("SwitchAccountText",_landingAccount.transform,0,0,340,80,UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0005),39,false,TextAlignmentOptions.Center);
            _landingRoot.Find("SwitchAccount/SwitchAccountText").gameObject.SetActive(false);
            _landingAnnouncement=QdaoCoreFidelityArt.Button("LandingAnnouncement",_landingRoot,2200,20,180,185,"login_announcement_original",out _);
            _landingSettings=QdaoCoreFidelityArt.Button("LandingSettings",_landingRoot,2375,20,180,185,"login_settings_original",out _);
            _landingStatusText=Label("LoginStatus",_landingRoot,185,965,860,48,"",30,false,TextAlignmentOptions.Center);
        }
        private void BuildServerPage()
        {
            var serverTitle = Label("ServerTitle", _serverRoot, 397,236,1040,65,UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003),44,true);
            _searchInput = QdaoUguiFactory.CreateInputField("SearchInput", _serverRoot,
                368.36f, 348.94f, 337.89f, 66.34f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0006), 64, QdaoCoreFidelityArt.Load("search_normal"));
            QdaoCoreFidelityArt.Skin(_searchInput.GetComponent<Image>(), "search_normal");
            _searchInput.textComponent.fontSize = 25f;
            ((TMP_Text)_searchInput.placeholder).fontSize = 25f;
            QdaoCoreFidelityArt.ApplyText(_searchInput.textComponent);
            QdaoCoreFidelityArt.ApplyText((TMP_Text)_searchInput.placeholder);
            SetInputInsets(_searchInput, 70f);

            _topButtons = new Button[3]; _topImages = new Image[3];
            _topLabels = new TMP_Text[3]; _topSelectionMarks = new Image[3];
            for (var i = 0; i < 3; i++)
            {
                float x = 840f + i * 302f;
                _topButtons[i] = QdaoCoreFidelityArt.Button("TopTab_" + i, _serverRoot, x, 190f,
                    292f, 82f, "tab_normal", out _topImages[i]);
                _topLabels[i] = Label("TopTabText_" + i, _topButtons[i].transform, 18f, 0f,
                    256f, 82f, TopTabLabels[i], 29f, false, TextAlignmentOptions.Center);
                QdaoCoreFidelityArt.ApplyText(_topLabels[i]);
                _topSelectionMarks[i] = QdaoUguiFactory.CreateImage("TopTabSelection_" + i,
                    _topButtons[i].transform, 29f, 35f, 15f, 15f, QdaoCoreFidelityArt.Load("check"));
                _topSelectionMarks[i].enabled = false;
                // These legacy shortcuts are the same filters as the left rail.
                // Keep their serialized controls for compatibility; expose each filter once.
                _topButtons[i].gameObject.SetActive(false);
            }
            _topDefaultDimmer = QdaoUguiFactory.CreateImage("TopDefaultDimmer", _serverRoot, 0f, 0f, 1f, 1f, null);
            _topDefaultDimmer.enabled = false;
            _categoryButtons = new Button[6]; _categoryImages = new Image[6];
            _categoryTexts = new TMP_Text[6]; _categorySelectionMarks = new Image[6];
            for (var i = 0; i < 6; i++)
            {
                bool auxiliary = i >= 4;
                float width = auxiliary ? 160f : 337.89f;
                float height = auxiliary ? 50f : 70f;
                float x = auxiliary ? 368.36f + (i - 4) * 174f : 368.36f;
                float y = auxiliary ? 842f : new float[]{339,418,495,574}[i] * 1080f / 814f;
                string[] labels = { UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0001), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0002), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0003), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0007), UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0012), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0006) };
                _categoryButtons[i] = QdaoCoreFidelityArt.Button("CategoryArt_" + i, _serverRoot,
                    x, y, width, height, "list_row_normal", out _categoryImages[i]);
                _categoryTexts[i] = Label("CategoryText_" + i, _categoryButtons[i].transform,
                    28f, 0f, width - 56f, height, labels[i], auxiliary ? 23f : 31f,
                    false, TextAlignmentOptions.Center);
                QdaoCoreFidelityArt.ApplyText(_categoryTexts[i]);
                _categorySelectionMarks[i] = QdaoUguiFactory.CreateImage("CategorySelection_" + i,
                    _categoryButtons[i].transform, 12f, height * .5f - 8f, 16f, 16f, QdaoCoreFidelityArt.Load("check"));
                _categorySelectionMarks[i].enabled = false;
            }
            _categoryDefaultDimmer = QdaoUguiFactory.CreateImage("CategoryDefaultDimmer", _serverRoot, 0f, 0f, 1f, 1f, null);
            _categoryDefaultDimmer.enabled = false;
            _serverButtons = new Button[PageSize]; _serverCardImages = new Image[PageSize];
            _serverNames = new TMP_Text[PageSize]; _serverSubtitles = new TMP_Text[PageSize];
            _serverDots = new Image[PageSize]; _serverEmptyCovers = new Image[PageSize];
            _serverBadges = new Image[PageSize];
            _serverChecks = new Image[PageSize];
            _serverRecommendations = new Image[PageSize];
            string[] emblems = { "pagoda", "pagoda", "mountain", "pagoda", "lotus", "water", "peach_spirit", "lotus" };
            for (var i = 0; i < PageSize; i++)
            {
                float x = (i % 2 == 0 ? 576f : 1112f) * 2560f / 1932f, y = (265f + (i / 2) * 98f) * 1080f / 814f;
                _serverButtons[i] = QdaoCoreFidelityArt.Button("ServerCardArt_" + i, _serverRoot,
                    x, y, (i % 2 == 0 ? 487f : 485f) * 2560f / 1932f, 80f * 1080f / 814f, "server_card_wide_normal", out _serverCardImages[i]);
                var parent = _serverButtons[i].transform;
                _serverBadges[i] = QdaoUguiFactory.CreateImage("ServerEmblem_" + i, parent,
                    532f, 6f, 94f, 94f, QdaoCoreFidelityArt.Load("round_badge_" + emblems[i]));
                _serverNames[i] = Label("ServerName_" + i, parent, 56f, 7f, 405f, 51f, "", 38f);
                _serverSubtitles[i] = Label("ServerStatus_" + i, parent, 84f, 61f, 160f, 33f, "", 26f);
                _serverDots[i] = QdaoUguiFactory.CreateImage("ServerDot_" + i, parent, 57f, 70f, 17f, 17f, _statusDotSprite);
                _serverChecks[i] = QdaoUguiFactory.CreateImage("ServerSelected_" + i, parent,
                    12f, 46f, 26f, 26f, QdaoCoreFidelityArt.Load("check"));
                _serverRecommendations[i] = QdaoUguiFactory.CreateImage("ServerRecommended_" + i, parent,
                    439f, 6f, 86f, 34f, QdaoCoreFidelityArt.Load("recommend_badge"));
                Label("ServerRecommendedText", _serverRecommendations[i].transform, 0f, 0f, 86f, 34f,
                    UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0004), 18f, false, TextAlignmentOptions.Center).color = QdaoUguiTheme.Html("#795725");
                _serverEmptyCovers[i] = QdaoUguiFactory.CreateImage("ServerEmptyCover_" + i, parent, 0f, 0f, 1f, 1f, null);
                _serverEmptyCovers[i].enabled = false;
            }
            _emptyListText = Label("EmptyServers", _serverRoot, 830f, 460f, 1220f, 200f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0045), 35f, false, TextAlignmentOptions.Center);
            _emptyListText.textWrappingMode = TextWrappingModes.Normal;
            _prevPageButton = ArtButton("PrevPage", _serverRoot, 768f, 850f, 72f, 40f,
                "〈", "tab_normal", out _prevPageText);
            _nextPageButton = ArtButton("NextPage", _serverRoot, 848f, 850f, 72f, 40f,
                "〉", "tab_normal", out _nextPageText);
            foreach (var text in new[] { _prevPageText, _nextPageText })
            {
                text.fontSize = 24f;
                text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 40f);
            }
            _pageText = Label("PageText", _serverRoot, 930f, 850f, 160f, 40f, "", 26f, false, TextAlignmentOptions.Center);
            _backButton = ArtButton("BackButton", _serverRoot, 1630f, 900f, 195f, 69f,
                UiText.Get(UiTextIds.UI_GAMEPLAY_0140), "tab_normal", out _);
            _lastLoginText = Label("LastLoginText", _serverRoot, 1110f, 854f, 570f, 35f, "", 24f);
            _selectedText = Label("SelectedServerText", _serverRoot, 395f, 911f, 1100f, 45f, "", 35f);
            _statusText = Label("StatusText", _serverRoot, 395f, 1002f, 1750f, 35f, "", 23f);
            _refreshButton = ArtButton("RefreshButton", _serverRoot, 1980f, 850f, 170f, 42f,
                UiText.Get(UiTextIds.UI_BATTLE_0456), "tab_normal", out _refreshText);
            _refreshText.fontSize = 24f;
            _refreshText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 42f);
            _enterButton = ArtButton("EnterButton", _serverRoot, 1850f, 897f, 313f, 74f,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0051), "primary_button_normal", out _enterText);
            _enterText.fontSize = 38f;
        }

        private void BuildRefreshCredentialPanel()
        {
            _credentialPanel = QdaoUguiFactory.CreateRect("CredentialPanel", _contentRoot, 0f, 0f, 2560f, 1080f);
            _credentialBlockerImage = QdaoUguiFactory.CreateImage("CredentialBlocker", _credentialPanel, 0f, 0f, 2560f, 1080f, null, true);
            _credentialBlockerImage.color = new Color(0.025f, 0.07f, 0.06f, 0.78f);
            _credentialImage = QdaoCoreFidelityArt.Panel("CredentialArt", _credentialPanel, 690f, 235f, 1180f, 650f, "main_frame");
            _credentialImage.raycastTarget = true;
            _credentialTitleText = Label("CredentialTitle", _credentialPanel, 950f, 283f, 660f, 78f,
                CredentialLoginTitle, 50f, false, TextAlignmentOptions.Center);
            QdaoCoreFidelityArt.ApplyText(_credentialTitleText);
            Label("AccountLabel", _credentialPanel, 835f, 405f, 150f, 78f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0008), 34f);
            Label("PasswordLabel", _credentialPanel, 835f, 518f, 150f, 78f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0009), 34f);
            _accountInput = QdaoUguiFactory.CreateInputField("AccountInput", _credentialPanel, 990f, 405f,
                700f, 78f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0027), 191, QdaoCoreFidelityArt.Load("clean_search"));
            _passwordInput = QdaoUguiFactory.CreateInputField("PasswordInput", _credentialPanel, 990f, 518f,
                700f, 78f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0028), 1024, QdaoCoreFidelityArt.Load("clean_search"));
            foreach (var input in new[] { _accountInput, _passwordInput })
            {
                QdaoCoreFidelityArt.Skin(input.GetComponent<Image>(), "clean_search");
                input.textComponent.fontSize = 32f;
                ((TMP_Text)input.placeholder).fontSize = 32f;
                QdaoCoreFidelityArt.ApplyText(input.textComponent);
                QdaoCoreFidelityArt.ApplyText((TMP_Text)input.placeholder);
                SetInputInsets(input, 78f);
            }
            _passwordInput.contentType = TMP_InputField.ContentType.Password;
            _credentialCancelButton = ArtButton("CredentialCancelButton", _credentialPanel, 930f, 660f,
                310f, 96f, UiText.Get(UiTextIds.COMMON_CANCEL), "clean_tab", out _credentialCancelText);
            _credentialSubmitButton = ArtButton("CredentialSubmitButton", _credentialPanel, 1320f, 660f,
                310f, 96f, CredentialLoginSubmit, "clean_primary", out _credentialSubmitText);
            _credentialCancelText.fontSize = 34f;
            _credentialSubmitText.fontSize = 34f;
            _credentialSubmitText.color = QdaoCoreFidelityArt.Ivory;
            _credentialStatusText = Label("CredentialStatus", _credentialPanel, 790f, 778f, 980f, 56f,
                "", 30f, false, TextAlignmentOptions.Center);
            // 渠道登录摆在面板下沿之外的同一位置:一个安装包里最多出现其中一个,使用对应平台官方视觉规范控件。
            _appleSignInButton = BuildChannelSignInButton("AppleSignInButton", _credentialPanel,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0010), "apple_signin_button", "apple_logo", Color.white,
                new Color(0.92f, 0.92f, 0.94f));
            _googleSignInButton = BuildChannelSignInButton("GoogleSignInButton", _credentialPanel,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0011), "google_signin_button", "google_logo", QdaoUguiTheme.Html("#1F1F1F"),
                new Color(0.95f, 0.96f, 0.98f));
            _credentialPanel.gameObject.SetActive(false);
        }

        private Button BuildChannelSignInButton(string name, UnityEngine.Transform parent, string label,
            string surfaceAsset, string logoAsset, Color textColor, Color hoverTint)
        {
            var button = ArtButton(name, parent, 980f, 900f, 600f, 90f, label, surfaceAsset, out var text);
            StyleChannelSignInButton(button, surfaceAsset, label, textColor, hoverTint);

            var icon = QdaoUguiFactory.CreateImage(name + "Icon", button.transform, 72f, 23f, 44f, 44f,
                QdaoCoreFidelityArt.Load(logoAsset));
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            text.rectTransform.anchoredPosition = new Vector2(136f, 0f);
            text.rectTransform.sizeDelta = new Vector2(420f, 90f);
            return button;
        }

        private static void StyleChannelSignInButton(Button button, string surfaceAsset, string expectedLabel, Color textColor, Color hoverTint)
        {
            if (button == null) return;
            var image = button.GetComponent<Image>();
            if (image != null) QdaoCoreFidelityArt.Skin(image, surfaceAsset);
            var colors = button.colors;
            colors.highlightedColor = hoverTint;
            colors.selectedColor = hoverTint;
            button.colors = colors;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                if (!string.IsNullOrEmpty(expectedLabel)) label.text = expectedLabel;
                label.fontSize = 34f;
                label.color = textColor;
            }
        }

        private static string CompactAvailability(ServerListZone zone)
        {
            if (zone == null) return string.Empty;
            if (zone.status == "MAINTENANCE") return UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0006);
            if (zone.status == "CLOSED") return UiText.Get(UiTextIds.COMMON_CLOSE);
            if (zone.status == "PREVIEW") return UiText.Get(UiTextIds.UI_GUILD_0378);
            return zone.load_level == "FULL" ? UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0014) : zone.load_level == "BUSY" ? UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0013)
                : zone.load_level == "SMOOTH" ? UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0012) : UiText.Get(UiTextIds.UI_GUILD_0229);
        }

        private void RefreshLandingServer(ServerListZone zone)
        {
            _landingServerText.text = zone == null ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003) : CardDisplayName(zone);
            if (_landingAvailability != null)
                _landingAvailability.text = CompactAvailability(zone);
            if (_landingServerDot != null)
            {
                _landingServerDot.enabled = zone != null;
                if (zone != null) _landingServerDot.color = StatusDotColor(zone);
            }
        }

        private void RefreshCardMarkers(int slot, ServerListZone zone, bool selected, bool closed)
        {
            if (_serverChecks != null && slot < _serverChecks.Length && _serverChecks[slot] != null)
                _serverChecks[slot].enabled = selected && !closed;
            if (_serverRecommendations != null && slot < _serverRecommendations.Length && _serverRecommendations[slot] != null)
            {
                _serverRecommendations[slot].enabled = zone.recommended;
                var caption = _serverRecommendations[slot].GetComponentInChildren<TMP_Text>(true);
                if (caption != null) caption.gameObject.SetActive(zone.recommended);
            }
            // Availability has its own reserved column; selection and recommendation
            // are independent shapes rather than appending text into the status label.
            _serverSubtitles[slot].text = CompactAvailability(zone);
            // Approved eight emblems belong to stable server identities, not the filtered list slot.
            int emblem = zone.zone_id >= 1 && zone.zone_id <= 8 ? (int)zone.zone_id - 1 : 1;
            _serverBadges[slot].sprite = QdaoCoreFidelityArt.Load("exact_server_emblem_" + emblem);
            _serverBadges[slot].enabled = true;
            _serverBadges[slot].color = Color.white;
            _serverBadges[slot].preserveAspect = true;
            if (!_isPortraitLayout)
            {
                _serverBadges[slot].rectTransform.anchoredPosition = new Vector2(543f, -13f);
                _serverBadges[slot].rectTransform.sizeDelta = new Vector2(94,85);
            }
        }

        // ServerPage-only upgrade also works for an already-baked production prefab.
        // LoginPage, credentials, its source assets and its fixed lettering are untouched.
        private void ApplyExactServerPresentation()
        {
            if (_serverRoot == null) return;
            // Mount TeamStyleCommon V2.1 modular shell over scenic sanctuary background, replacing flat server_shell bars
            if (_serverRoot.Find("TeamServerShell") == null)
            {
                var teamShell = QdaoCoreFidelityArt.Panel("TeamServerShell", _serverRoot, 330f, 168f, 1890f, 836f, "main_frame");
                teamShell.raycastTarget = true;
                teamShell.transform.SetAsFirstSibling();
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(teamShell.rectTransform, 1890f, 836f);
                var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
                if (plaqueSp != null)
                {
                    var plaque = QdaoUguiFactory.CreateImage("TeamServerPlaque", teamShell.rectTransform, (1890f - 735f) * 0.5f, -78f, 735f, 136f, plaqueSp, false);
                    plaque.preserveAspect = true;
                    var pTitle = Label("TeamServerPlaqueTitle", plaque.transform, 110f, 46f, 515f, 58f,
                        UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0003), 40f, true, TextAlignmentOptions.Center);
                    QdaoUguiTheme.ApplyTypography(pTitle, QdaoUiTypographyRole.Title);
                }
            }
            var title = _serverRoot.Find("ServerTitle"); if (title != null) title.gameObject.SetActive(false);
            if (_serverRoot.Find("ExactServerHeader") == null)
            {
                var hdr = QdaoUguiFactory.CreateImage("ExactServerHeader", _serverRoot, 366f, 223f, 1748f, 83f,
                    Resources.Load<Sprite>(QdaoCoreFidelityArt.Root + "exact_server_title"), false);
                hdr.color = new Color(1f, 1f, 1f, 0f); // Keep semantic reference for prefab checks while clean TeamServerPlaque renders crisp title
            }
            if (_searchInput != null)
            {
                QdaoCoreFidelityArt.Skin(_searchInput.GetComponent<Image>(), "search_normal");
                if (_searchInput.transform.Find("ExactSearchMagnifier") == null)
                    QdaoUguiFactory.CreateImage("ExactSearchMagnifier", _searchInput.transform, 17f, 20f, 25f, 28f,
                        Resources.Load<Sprite>(QdaoCoreFidelityArt.Root + "exact_server_search_icon"), false);
            }
            if (_credentialImage != null)
            {
                QdaoCoreFidelityArt.Skin(_credentialImage, "main_frame");
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(_credentialImage.rectTransform, 1180f, 650f);
            }
            if (_accountInput != null) QdaoCoreFidelityArt.Skin(_accountInput.GetComponent<Image>(), "clean_search");
            if (_passwordInput != null) QdaoCoreFidelityArt.Skin(_passwordInput.GetComponent<Image>(), "clean_search");
            if (_credentialCancelButton != null) QdaoCoreFidelityArt.Skin(_credentialCancelButton.GetComponent<Image>(), "clean_tab");
            if (_credentialSubmitButton != null) QdaoCoreFidelityArt.Skin(_credentialSubmitButton.GetComponent<Image>(), "clean_primary");
            if (_prevPageButton != null) QdaoCoreFidelityArt.Skin(_prevPageButton.GetComponent<Image>(), "tab_normal");
            if (_nextPageButton != null) QdaoCoreFidelityArt.Skin(_nextPageButton.GetComponent<Image>(), "tab_normal");
            if (_refreshButton != null) QdaoCoreFidelityArt.Skin(_refreshButton.GetComponent<Image>(), "tab_normal");
            if (_backButton != null)
            {
                QdaoCoreFidelityArt.Skin(_backButton.GetComponent<Image>(), "exact_server_back");
                if (!_isPortraitLayout)
                {
                    var rect = (RectTransform)_backButton.transform; rect.anchoredPosition = new Vector2(1623, -897); rect.sizeDelta = new Vector2(205, 76);
                }
                foreach (var label in _backButton.GetComponentsInChildren<TMP_Text>(true))
                {
                    label.gameObject.SetActive(true);
                    label.color = QdaoCoreFidelityArt.Ink;
                }
            }
            if (_enterButton != null)
            {
                QdaoCoreFidelityArt.Skin(_enterButton.GetComponent<Image>(), _busy ? "server_enter" : "exact_server_enter");
                if (!_isPortraitLayout)
                {
                    var rect = (RectTransform)_enterButton.transform; rect.anchoredPosition = new Vector2(1851, -895); rect.sizeDelta = new Vector2(320, 79);
                }
                _enterText.gameObject.SetActive(true);
                _enterText.color = QdaoCoreFidelityArt.Ivory;
            }
            StyleChannelSignInButton(_appleSignInButton, "apple_signin_button", UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0010), Color.white,
                new Color(0.92f, 0.92f, 0.94f));
            StyleChannelSignInButton(_googleSignInButton, "google_signin_button", UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0011),
                QdaoUguiTheme.Html("#1F1F1F"), new Color(0.95f, 0.96f, 0.98f));
        }

        private static void SetInputInsets(TMP_InputField input, float height)
        {
            float scale = height / 84f;
            input.textViewport.offsetMin = new Vector2(70f * scale, 12f * scale);
            input.textViewport.offsetMax = new Vector2(-64f * scale, -12f * scale);
        }

        public void ShowLanding(bool show)
        {
            UpdateScreenArtworkForMode(show);
            if (_landingRoot != null) _landingRoot.gameObject.SetActive(show);
            if (_serverRoot != null) _serverRoot.gameObject.SetActive(!show);
        }

        private void BindRefreshEvents()
        {
            _landingServers.onClick.AddListener(OnLandingServers);
            _landingEnter.onClick.AddListener(OnLandingEnter);
            _landingAccount.onClick.AddListener(OnLandingAccount);
            _appleSignInButton.onClick.AddListener(OnAppleSignInClicked);
            _googleSignInButton.onClick.AddListener(OnGoogleSignInClicked);
            BindPassportEvents();
            BindAccountSessionEvents();
            BindOrientationEvents();
            BindPrivacyEvents();
            BindLoginUtilityEvents();
        }

        private void UnbindRefreshEvents()
        {
            _landingServers.onClick.RemoveListener(OnLandingServers);
            _landingEnter.onClick.RemoveListener(OnLandingEnter);
            _landingAccount.onClick.RemoveListener(OnLandingAccount);
            _appleSignInButton.onClick.RemoveListener(OnAppleSignInClicked);
            _googleSignInButton.onClick.RemoveListener(OnGoogleSignInClicked);
            UnbindPassportEvents();
            UnbindAccountSessionEvents();
            UnbindOrientationEvents();
            UnbindPrivacyEvents();
            UnbindLoginUtilityEvents();
        }

        private void OnLandingServers() { if (!_busy && !LoginUtilityOpen) ShowLanding(false); }
        private void OnLandingAccount()
        {
            if (_busy || LoginUtilityOpen) return;
            ShowCredentialPanel(true, true);
            string idle = FormatSavedSessionIdleStatus();
            SetStatus(string.IsNullOrEmpty(idle) ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWVISUALS_0012) : idle);
        }
        private void OnLandingEnter()
        {
            if (_busy || LoginUtilityOpen) return;
            if (FindRenderedZone(_selectedZoneId) == null) { ShowLanding(false); SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0025)); return; }
            OnEnterClicked();
        }
    }
}
