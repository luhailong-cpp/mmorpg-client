using System;
using System.Text;
using MmorpgClient.Core;
using MmorpgClient.Game;
using MmorpgClient.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui
{
    public sealed partial class QdaoServerSelectView
    {
        private const string MasterVolumePreference = "Qdao.MasterVolume";
        private const string FullscreenPreference = "Qdao.Fullscreen";
        [SerializeField] private Button _landingAnnouncement, _landingSettings;
        [SerializeField] private RectTransform _announcementPanel, _settingsPanel;
        [SerializeField] private TMP_Text _announcementBody, _settingsVolumeValue;
        [SerializeField] private ScrollRect _announcementScroll;
        [SerializeField] private Button _announcementClose, _settingsClose;
        [SerializeField] private Slider _settingsVolumeSlider;
        [SerializeField] private Toggle _settingsFullscreen;
        // 账号注销(服务端 docs/design/account-deletion.md §4.2~§4.4):设置面板里的入口,与注销 / 冷静期 / 提示共用的一个账号弹窗。
        [SerializeField] private Button _settingsDeleteAccount;
        [SerializeField] private RectTransform _accountDialog;
        [SerializeField] private TMP_Text _accountDialogTitle, _accountDialogBody, _accountDialogPrimaryText, _accountDialogSecondaryText;
        [SerializeField] private Toggle _accountDialogAcknowledge;
        [SerializeField] private Button _accountDialogPrimary, _accountDialogSecondary;
        private Action _accountDialogPrimaryAction, _accountDialogSecondaryAction;
        // 账号面板正用作注销前的重新认证:提交与渠道按钮都改为申请注销,不进区。
        private bool _credentialForDeletion;
        // 进区管线停在「之前的账号已注销」提示上:_busy 仍为 true,只放开弹窗自己的按钮。
        private bool _entryNoticeOpen;
        // 进区管线在排队:弹窗显示排位,只有「取消排队」一个按钮(SyncQueueDialog)。
        private bool _queueDialogOpen;
        private bool AccountDialogLive => !_busy || _entryNoticeOpen || _queueDialogOpen;

        // 冷静期按负责人定案的 7 天写(§9);服务端改 AccountDirectory.DeletionCoolingOff 时这里同步。完成时刻以应答为准。
        private static string AccountDeletionTerms => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0023);
        private static string AppleRevokeHint => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0001);

        private bool LoginUtilityOpen => (_announcementPanel != null && _announcementPanel.gameObject.activeSelf)
            || (_settingsPanel != null && _settingsPanel.gameObject.activeSelf)
            || AccountDialogOpen || _passportWaitingOpen || PrivacyConsentOpen;

        private bool AccountDialogOpen => _accountDialog != null && _accountDialog.gameObject.activeSelf;

        private RectTransform UtilityPanel(string name, string title)
        {
            var root = QdaoUguiFactory.CreateRect(name, _contentRoot, 0, 0, 2560, 1080);
            var blocker = QdaoUguiFactory.CreateImage(name + "Blocker", root, 0, 0, 2560, 1080, null, true);
            blocker.color = new Color(.025f, .07f, .06f, .72f);
            var frame = QdaoCoreFidelityArt.Panel(name + "Frame", root, 690, 235, 1180, 650, "main_frame");
            frame.raycastTarget = true;
            Label(name + "Title", root, 820, 282, 920, 78, title, 48, false, TextAlignmentOptions.Center);
            return root;
        }

        private void BuildLoginUtilities()
        {
            _announcementPanel = UtilityPanel("AnnouncementPanel", UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0002));
            var viewport = QdaoUguiFactory.CreateRect("AnnouncementViewport", _announcementPanel, 825, 391, 910, 328);
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear; hit.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            _announcementBody = Label("AnnouncementBody", viewport, 0, 0, 910, 328, "", 31);
            _announcementBody.alignment = TextAlignmentOptions.TopLeft;
            _announcementBody.textWrappingMode = TextWrappingModes.Normal;
            _announcementBody.overflowMode = TextOverflowModes.Overflow;
            _announcementScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _announcementScroll.viewport = viewport;
            _announcementScroll.content = _announcementBody.rectTransform;
            _announcementScroll.horizontal = false;
            _announcementScroll.vertical = true;
            _announcementScroll.movementType = ScrollRect.MovementType.Clamped;
            _announcementClose = ArtButton("AnnouncementClose", _announcementPanel, 1120, 767, 320, 80,
                UiText.Get(UiTextIds.COMMON_CLOSE), "clean_tab", out _);
            _announcementPanel.gameObject.SetActive(false);

            _settingsPanel = UtilityPanel("SettingsPanel", UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003));
            Label("SettingsVolumeLabel", _settingsPanel, 845, 421, 180, 65, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0004), 34);
            var sliderRoot = QdaoUguiFactory.CreateRect("SettingsVolumeSlider", _settingsPanel, 1050, 430, 520, 50);
            var track = QdaoCoreFidelityArt.Panel("VolumeTrack", sliderRoot, 0, 0, 520, 50, "clean_search");
            track.raycastTarget = true;
            var fillArea = QdaoUguiFactory.CreateRect("VolumeFillArea", sliderRoot, 25, 17, 470, 16);
            var fill = QdaoUguiFactory.CreateImage("VolumeFill", fillArea, 0, 0, 470, 16, null);
            fill.color = QdaoUguiTheme.Html("#419B76");
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;
            var handleArea = QdaoUguiFactory.CreateRect("VolumeHandleArea", sliderRoot, 25, 4, 470, 42);
            var handle = QdaoUguiFactory.CreateImage("VolumeHandle", handleArea, 0, 4, 42, 42, _statusDotSprite, true);
            handle.color = QdaoUguiTheme.Html("#E7C96E");
            handle.rectTransform.pivot = new Vector2(.5f, .5f);
            handle.rectTransform.anchorMin = handle.rectTransform.anchorMax = new Vector2(0, .5f);
            handle.rectTransform.anchoredPosition = Vector2.zero;
            // Slider stretches the perpendicular anchors on every refresh.
            // The area's height supplies the handle height; keep its extra height zero.
            handle.rectTransform.sizeDelta = new Vector2(42, 0);
            _settingsVolumeSlider = sliderRoot.gameObject.AddComponent<Slider>();
            _settingsVolumeSlider.fillRect = fill.rectTransform;
            _settingsVolumeSlider.handleRect = handle.rectTransform;
            _settingsVolumeSlider.targetGraphic = handle;
            _settingsVolumeSlider.minValue = 0; _settingsVolumeSlider.maxValue = 1;
            _settingsVolumeValue = Label("SettingsVolumeValue", _settingsPanel, 1610, 420, 130, 65, "", 30);

            var toggleRoot = QdaoUguiFactory.CreateRect("SettingsFullscreen", _settingsPanel, 1050, 548, 480, 64);
            var box = QdaoCoreFidelityArt.Panel("FullscreenBox", toggleRoot, 0, 0, 64, 64, "clean_tab");
            box.raycastTarget = true;
            var check = QdaoUguiFactory.CreateImage("FullscreenCheck", toggleRoot, 18, 16, 30, 30,
                QdaoCoreFidelityArt.Load("check"));
            Label("FullscreenLabel", toggleRoot, 92, 0, 310, 64, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0005), 34);
            _settingsFullscreen = toggleRoot.gameObject.AddComponent<Toggle>();
            _settingsFullscreen.targetGraphic = box; _settingsFullscreen.graphic = check;
            Label("SettingsAccountLabel", _settingsPanel, 845, 652, 180, 65, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0006), 34);
            _settingsDeleteAccount = ArtButton("SettingsDeleteAccount", _settingsPanel, 1050, 650, 300, 70,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007), "clean_tab", out _);
            _settingsClose = ArtButton("SettingsClose", _settingsPanel, 1120, 767, 320, 80,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0008), "clean_tab", out _);
            _settingsPanel.gameObject.SetActive(false);

            // 标题、正文、按钮文字都在运行时按用途填(ShowAccountDialog)。
            _accountDialog = UtilityPanel("AccountDialog", UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007));
            _accountDialogTitle = _accountDialog.Find("AccountDialogTitle").GetComponent<TMP_Text>();
            _accountDialogBody = Label("AccountDialogBody", _accountDialog, 825, 380, 910, 290, "", 28);
            _accountDialogBody.alignment = TextAlignmentOptions.TopLeft;
            _accountDialogBody.textWrappingMode = TextWrappingModes.Normal;
            _accountDialogBody.enableAutoSizing = true; // 注销说明最长,字号在 20~28 之间自适应,不出框
            _accountDialogBody.fontSizeMin = 20;
            _accountDialogBody.fontSizeMax = 28;
            var ackRoot = QdaoUguiFactory.CreateRect("AccountDialogAcknowledge", _accountDialog, 845, 688, 900, 56);
            var ackBox = QdaoCoreFidelityArt.Panel("AccountDialogAcknowledgeBox", ackRoot, 0, 0, 56, 56, "clean_tab");
            ackBox.raycastTarget = true;
            var ackCheck = QdaoUguiFactory.CreateImage("AccountDialogAcknowledgeCheck", ackRoot, 14, 13, 28, 28,
                QdaoCoreFidelityArt.Load("check"));
            Label("AccountDialogAcknowledgeLabel", ackRoot, 76, 0, 800, 56, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0009), 28);
            _accountDialogAcknowledge = ackRoot.gameObject.AddComponent<Toggle>();
            _accountDialogAcknowledge.targetGraphic = ackBox; _accountDialogAcknowledge.graphic = ackCheck;
            _accountDialogAcknowledge.isOn = false;
            _accountDialogSecondary = ArtButton("AccountDialogSecondary", _accountDialog, 930, 767, 310, 80,
                UiText.Get(UiTextIds.COMMON_CANCEL), "clean_tab", out _accountDialogSecondaryText);
            _accountDialogPrimary = ArtButton("AccountDialogPrimary", _accountDialog, 1320, 767, 310, 80,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0010), "clean_primary", out _accountDialogPrimaryText);
            _accountDialogPrimaryText.color = QdaoCoreFidelityArt.Ivory;
            _accountDialog.gameObject.SetActive(false);
        }

        private void BindLoginUtilityEvents()
        {
            _landingAnnouncement.onClick.AddListener(OnLandingAnnouncement);
            _landingSettings.onClick.AddListener(OnLandingSettings);
            _announcementClose.onClick.AddListener(CloseLoginUtilities);
            _settingsClose.onClick.AddListener(CloseLoginUtilities);
            _settingsVolumeSlider.onValueChanged.AddListener(OnMasterVolumeChanged);
            _settingsFullscreen.onValueChanged.AddListener(OnFullscreenChanged);
            _settingsDeleteAccount.onClick.AddListener(OnSettingsDeleteAccount);
            _accountDialogPrimary.onClick.AddListener(OnAccountDialogPrimary);
            _accountDialogSecondary.onClick.AddListener(OnAccountDialogSecondary);
            _accountDialogAcknowledge.onValueChanged.AddListener(OnAccountDialogAcknowledged);
            if (Application.isPlaying)
            {
                AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePreference, AudioListener.volume));
                if (PlayerPrefs.HasKey(FullscreenPreference))
                    Screen.fullScreen = PlayerPrefs.GetInt(FullscreenPreference) != 0;
            }
        }

        private void UnbindLoginUtilityEvents()
        {
            _landingAnnouncement.onClick.RemoveListener(OnLandingAnnouncement);
            _landingSettings.onClick.RemoveListener(OnLandingSettings);
            _announcementClose.onClick.RemoveListener(CloseLoginUtilities);
            _settingsClose.onClick.RemoveListener(CloseLoginUtilities);
            _settingsVolumeSlider.onValueChanged.RemoveListener(OnMasterVolumeChanged);
            _settingsFullscreen.onValueChanged.RemoveListener(OnFullscreenChanged);
            _settingsDeleteAccount.onClick.RemoveListener(OnSettingsDeleteAccount);
            _accountDialogPrimary.onClick.RemoveListener(OnAccountDialogPrimary);
            _accountDialogSecondary.onClick.RemoveListener(OnAccountDialogSecondary);
            _accountDialogAcknowledge.onValueChanged.RemoveListener(OnAccountDialogAcknowledged);
        }

        private void OnLandingAnnouncement()
        {
            if (_busy || LoginUtilityOpen || (_credentialPanel != null && _credentialPanel.gameObject.activeSelf)) return;
            var text = new StringBuilder();
            var announcements = _app?.Session?.Announcements;
            if (announcements != null)
                foreach (var item in announcements)
                {
                    if (item == null) continue;
                    if (text.Length > 0) text.Append("\n\n");
                    if (!string.IsNullOrWhiteSpace(item.title)) text.AppendLine(item.title);
                    text.Append(item.content ?? string.Empty);
                }
            _announcementBody.text = text.Length == 0 ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0011) : text.ToString();
            _announcementBody.richText = false;
            float height = _announcementBody.GetPreferredValues(_announcementBody.text, 910, Mathf.Infinity).y;
            _announcementBody.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(328, height + 8));
            _announcementBody.rectTransform.anchoredPosition = Vector2.zero;
            _announcementPanel.gameObject.SetActive(true);
            _announcementScroll.verticalNormalizedPosition = 1;
            RefreshVisualState(); FocusUtility(_announcementClose);
        }

        private void OnLandingSettings()
        {
            if (_busy || LoginUtilityOpen || (_credentialPanel != null && _credentialPanel.gameObject.activeSelf)) return;
            float volume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePreference, AudioListener.volume));
            _settingsVolumeSlider.SetValueWithoutNotify(volume);
            _settingsVolumeValue.text = Mathf.RoundToInt(volume * 100) + "%";
            _settingsFullscreen.SetIsOnWithoutNotify(Application.isPlaying ? Screen.fullScreen
                : PlayerPrefs.GetInt(FullscreenPreference, Screen.fullScreen ? 1 : 0) != 0);
            RefreshOrientationSettingsUi();
            _settingsPanel.gameObject.SetActive(true);
            RefreshVisualState(); FocusUtility(_settingsVolumeSlider);
        }

        private void OnMasterVolumeChanged(float value)
        {
            if (_busy) return;
            value = Mathf.Clamp01(value);
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(MasterVolumePreference, value);
            _settingsVolumeValue.text = Mathf.RoundToInt(value * 100) + "%";
        }

        private void OnFullscreenChanged(bool value)
        {
            if (_busy) return;
            PlayerPrefs.SetInt(FullscreenPreference, value ? 1 : 0);
            if (Application.isPlaying) Screen.fullScreen = value;
        }

        private void CloseLoginUtilities()
        {
            if (_busy) return;
            if (PrivacyConsentOpen) return; // 协议弹窗只能点「同意」或「不同意」,Esc 关不掉(§3.9)
            // 账号弹窗按它的次要按钮收起(Esc 走这里):冷静期弹窗即「退出」,其余即取消 / 关闭。
            if (AccountDialogOpen) { OnAccountDialogSecondary(); return; }
            bool settings = _settingsPanel.gameObject.activeSelf;
            if (settings) PlayerPrefs.Save();
            _announcementPanel.gameObject.SetActive(false);
            _settingsPanel.gameObject.SetActive(false);
            RefreshVisualState(); FocusUtility(settings ? _landingSettings : _landingAnnouncement);
        }

        private static void FocusUtility(Selectable target)
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(target != null ? target.gameObject : null);
        }

        private void RefreshLoginUtilityState()
        {
            bool blocked = LoginUtilityOpen || (_credentialPanel != null && _credentialPanel.gameObject.activeSelf);
            if (blocked)
            {
                _landingServers.interactable = false;
                _landingEnter.interactable = false;
                _landingAccount.interactable = false;
            }
            _landingAnnouncement.interactable = !_busy && !blocked;
            _landingSettings.interactable = !_busy && !blocked;
            _announcementClose.interactable = !_busy;
            _settingsClose.interactable = !_busy;
            _settingsVolumeSlider.interactable = !_busy;
            _settingsFullscreen.interactable = !_busy;
            _settingsDeleteAccount.interactable = !_busy;
            _accountDialogSecondary.interactable = AccountDialogLive;
            _accountDialogAcknowledge.interactable = AccountDialogLive;
            _accountDialogPrimary.interactable = AccountDialogLive &&
                (!_accountDialogAcknowledge.gameObject.activeSelf || _accountDialogAcknowledge.isOn);
        }

        // ── 账号弹窗 ─────────────────────────────────────────────

        /// <summary>
        /// 通用账号弹窗:标题、正文、一或两个按钮。不传的按钮动作即关闭弹窗;不传 secondary 就只有居中的主按钮;
        /// acknowledge = 主按钮要先勾选「已阅读」才可点(注销说明,§4.2 第 1 步的勾选确认)。
        /// </summary>
        private void ShowAccountDialog(string title, string body, string primary, Action onPrimary,
            string secondary = null, Action onSecondary = null, bool acknowledge = false)
        {
            _queueDialogOpen = false; // 同一个弹窗改作他用
            _accountDialogTitle.text = title;
            _accountDialogBody.text = body;
            _accountDialogPrimaryText.text = primary;
            _accountDialogPrimaryAction = onPrimary ?? CloseAccountDialog;
            _accountDialogSecondaryAction = onSecondary ?? CloseAccountDialog;
            bool twoButtons = secondary != null;
            _accountDialogSecondary.gameObject.SetActive(twoButtons);
            if (twoButtons) _accountDialogSecondaryText.text = secondary;
            // 两个按钮时与面板的「取消 / 登录」同排;一个时居中(框宽 1180 从 690 起)
            ((RectTransform)_accountDialogPrimary.transform).anchoredPosition = new Vector2(twoButtons ? 1320f : 1125f, -767f);
            _accountDialogAcknowledge.gameObject.SetActive(acknowledge);
            _accountDialogAcknowledge.SetIsOnWithoutNotify(false);
            _accountDialog.gameObject.SetActive(true);
            RefreshVisualState();
            FocusUtility(_accountDialogPrimary);
        }

        private void ShowAccountMessage(string title, string body) => ShowAccountDialog(title, body, UiText.Get(UiTextIds.COMMON_CONFIRM), null);

        private void CloseAccountDialog()
        {
            _queueDialogOpen = false;
            _accountDialog.gameObject.SetActive(false);
            RefreshVisualState();
        }

        // ── 排队 ────────────────────────────────────────────────

        /// <summary>
        /// 开服时排队可能要几小时,而进区期间整个界面是锁住的:排队时盖一个弹窗,显示排位并给「取消排队」,不必杀进程才能退出。
        /// 每帧对一次状态,放行、失败、断线都会自己收起。
        /// </summary>
        private void SyncQueueDialog()
        {
            bool waiting = _busy && (_app?.GameClient?.IsWaitingInQueue ?? false);
            if (waiting == _queueDialogOpen) return;
            if (!waiting) { CloseAccountDialog(); return; }
            var zone = FindZone(_selectedZoneId);
            ShowAccountDialog(zone == null ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0050) : CardDisplayName(zone),
                _landingStatusText.text, UiText.Get(UiTextIds.UI_BATTLE_0043), CancelQueuedEntry);
            _queueDialogOpen = true;
            RefreshLoginUtilityState();
            FocusUtility(null); // 不默认选中:等着的时候随手按一下回车,不该把队取消掉
        }

        /// <summary>
        /// 放弃这一次进区。排队时还没有 gate 连接,<see cref="GameClient.Disconnect"/> 只是让管线停下。
        /// 已登录的令牌留着:想继续排,再点一次「进入」就能接上原来的位置。
        /// </summary>
        private void CancelQueuedEntry()
        {
            _enterRunId++;
            _busy = false;
            _app.GameClient.Disconnect();
            CloseAccountDialog();
            SetStatus(UiText.Get(UiTextIds.GAME_CORELOOP_0005));
        }

        private void OnAccountDialogPrimary()
        {
            if (!AccountDialogLive || !AccountDialogOpen) return;
            if (_accountDialogAcknowledge.gameObject.activeSelf && !_accountDialogAcknowledge.isOn) return;
            _accountDialogPrimaryAction?.Invoke();
        }

        private void OnAccountDialogSecondary()
        {
            if (!AccountDialogLive || !AccountDialogOpen) return;
            _accountDialogSecondaryAction?.Invoke();
        }

        private void OnAccountDialogAcknowledged(bool _) => RefreshLoginUtilityState();

        // ── 账号注销(服务端 docs/design/account-deletion.md §4.2) ─────────

        private void OnSettingsDeleteAccount()
        {
            if (_busy || !_settingsPanel.gameObject.activeSelf || _app?.GameClient == null) return;
            CloseLoginUtilities();
            bool apple = ClientSettings.LastLoginMethod == LoginAuthTypes.Apple;
            ShowAccountDialog(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007), apple ? AccountDeletionTerms + AppleRevokeHint : AccountDeletionTerms,
                UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0010), BeginDeletionReauth, UiText.Get(UiTextIds.COMMON_CANCEL), null, acknowledge: true);
        }

        /// <summary>
        /// 确认之后重新认证(重新认证就是二次确认):渠道账号没有口令,重新拉起渠道(小游戏是向宿主重新要一次登录 code),
        /// 落到口令面板就永远注销不了;其余重输账号口令。
        /// </summary>
        private void BeginDeletionReauth()
        {
            CloseAccountDialog();
            string method = ClientSettings.LastLoginMethod;
            if (LoginAuthTypes.IsChannel(method))
            {
                RequestChannelDeletion(method);
                return;
            }
            OpenDeletionCredentialPanel(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0012));
        }

        // 账号面板切到注销用途:口令要重输,不用内存里上次登录的那份。面板上的渠道按钮也照样可用。
        private void OpenDeletionCredentialPanel(string status)
        {
            ShowCredentialPanel(true, true);
            SetCredentialForDeletion(true);
            _passwordInput.SetTextWithoutNotify(string.Empty);
            SetStatus(status);
        }

        private void SetCredentialForDeletion(bool deletion)
        {
            _credentialForDeletion = deletion;
            _credentialTitleText.text = deletion ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0013) : CredentialLoginTitle;
            _credentialSubmitText.text = deletion ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0010) : CredentialLoginSubmit;
        }

        private void SubmitPasswordDeletion()
        {
            var account = (_accountInput.text ?? string.Empty).Trim();
            var password = _passwordInput.text ?? string.Empty;
            if (account.Length == 0 || password.Length == 0)
            {
                SetStatus(account.Length == 0 ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0027) : UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0028));
                return;
            }
            ShowCredentialPanel(false);
            SubmitDeletion(LoginCredential.ForPassword(account, password), null);
        }

        /// <summary>渠道账号重新拉起 SDK 取新凭据;Apple 连同这次授权的 authorization_code 一起送,login 换票后立刻撤销(§8,定案 B)。</summary>
        private void RequestChannelDeletion(string authType)
        {
            if (_busy || _app?.GameClient == null) return;
            ShowCredentialPanel(false);
            _busy = true;
            int runId = ++_enterRunId;
            if (authType == LoginAuthTypes.Passport) ShowPassportWaitingDialog(true);
            else RefreshVisualState();
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0043));
            RequestChannel(authType, result =>
            {
                if (this == null) return;
                if (authType == LoginAuthTypes.Passport && _passportWaitingOpen) ShowPassportWaitingDialog(false);
                if (runId != _enterRunId) return;
                if (!result.Ok)
                {
                    _busy = false;
                    RefreshVisualState();
                    if (authType == LoginAuthTypes.Passport) HandlePassportSignInFailure(result.Error, forDeletion: true);
                    else SetStatus(PlatformSignIn.DescribeFailure(result.Error));
                    return;
                }
                SubmitDeletion(LoginCredential.ForThirdParty(authType, result.IdentityToken),
                    authType == LoginAuthTypes.Apple ? result.AuthorizationCode : null);
            });
        }

        private void SubmitDeletion(LoginCredential credential, string authorizationCode)
        {
            _busy = true;
            int runId = ++_enterRunId;
            RefreshVisualState();
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0014));
            _app.Run(_app.GameClient.RequestAccountDeletion(DeletionZoneId(), credential, authorizationCode,
                r =>
                {
                    if (this == null || runId != _enterRunId) return;
                    _busy = false;
                    SetStatus(string.Empty);
                    OnDeletionResult(credential.AuthType, r);
                },
                err =>
                {
                    if (this == null || runId != _enterRunId) return;
                    _busy = false;
                    SetStatus(string.Empty);
                    Debug.LogWarning($"[QdaoUgui] account deletion request: {err}");
                    ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007), UiText.Get(UiTextIds.GAME_JIANGHU_0080));
                }));
        }

        private void OnDeletionResult(string authType, GatewayAccountDeletionResult r)
        {
            var step = GameClient.ClassifyAccountDeletion(r);
            if (step == GameClient.AccountDeletionStep.Scheduled)
            {
                ClearLocalAccountState(authType);
                ShowLanding(true);
                ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0015),
                    UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0016,GameClient.FormatAccountDeletionTime(r.execute_after)));
                return;
            }
            if (step == GameClient.AccountDeletionStep.Blocked)
            {
                ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0017), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0018) + GameClient.DescribeAccountDeletionBlockers(r.blockers));
                return;
            }
            if (step == GameClient.AccountDeletionStep.Reauthorize || step == GameClient.AccountDeletionStep.CredentialRejected)
            {
                if (!LoginAuthTypes.IsChannel(authType))
                {
                    OpenDeletionCredentialPanel(UiText.Get(UiTextIds.GAME_GAMECLIENT_0056));
                    return;
                }
                // 渠道令牌一次性:重新拉起 SDK 取新的,不重发用过的(§3.4)。
                ShowAccountDialog(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007),
                    step == GameClient.AccountDeletionStep.Reauthorize ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0019) : UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0020),
                    UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0021), () => { CloseAccountDialog(); RequestChannelDeletion(authType); }, UiText.Get(UiTextIds.COMMON_CANCEL));
                return;
            }
            if (step == GameClient.AccountDeletionStep.AlreadyExecuting) ClearLocalAccountState(authType);
            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0007), step switch
            {
                GameClient.AccountDeletionStep.AlreadyExecuting => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0022),
                GameClient.AccountDeletionStep.RateLimited => UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0040),
                _ => UiText.Get(UiTextIds.GAME_JIANGHU_0080),
            });
        }

        /// <summary>注销已受理:清掉本地令牌与内存里的口令,Google 再清凭据状态;冷静期内重新登录走完整流程,可以撤销。</summary>
        private void ClearLocalAccountState(string authType)
        {
            var session = _app.Session;
            session.Password = string.Empty;
            session.AccessToken = null;
            session.RefreshToken = null;
            _passwordInput.SetTextWithoutNotify(string.Empty);
            _app.GameClient.SetTokens(null, null, 0);
            ClientAuthStorage.RememberedSession.Clear();
            ClientSettings.LastLoginMethod = string.Empty;
            if (authType == LoginAuthTypes.Google) PlatformSignIn.ClearGoogleCredentialState();
        }

        // zone_id 只用来选路(各区 login 共用同一地域的目录,§5.2):当前选中的区,没有就用最近进过的区。
        private uint DeletionZoneId() => _selectedZoneId != 0 ? _selectedZoneId : ClientSettings.ZoneId;
    }
}
