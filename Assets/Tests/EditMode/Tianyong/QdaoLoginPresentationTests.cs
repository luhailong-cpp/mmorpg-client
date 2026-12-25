using System.Collections;
using System.Linq;
using System.Reflection;
using MmorpgClient.Game;
using MmorpgClient.Net;
using MmorpgClient.UI;
using MmorpgClient.UI.Ugui;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Ugui
{
    public sealed class QdaoLoginPresentationTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _root, _appHost;
        private QdaoServerSelectView _view;
        private SessionModel _session;
        private AppBootstrap _app;
        private GameClient _game;

        [SetUp]
        public void SetUp()
        {
            _root = Object.Instantiate(Resources.Load<GameObject>("UI/Ugui/Prefabs/QdaoServerSelect"));
            _view = _root.GetComponent<QdaoServerSelectView>();
            _view.PrepareForPreview();
            _view.ShowLanding(true);
            _appHost = new GameObject("LoginPresentationFixture");
            _appHost.SetActive(false);
            _app = _appHost.AddComponent<AppBootstrap>();
            _session = new SessionModel();
            typeof(AppBootstrap).GetField("<Session>k__BackingField", Private).SetValue(_app, _session);
            typeof(QdaoServerSelectView).GetField("_app", Private).SetValue(_view, _app);
            typeof(QdaoServerSelectView).GetMethod("BindEvents", Private).Invoke(_view, null);
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Disconnect();
            if (_game?.World.Root != null) Object.DestroyImmediate(_game.World.Root.gameObject);
            _game = null;
            if (_root != null) Object.DestroyImmediate(_root);
            if (_appHost != null) Object.DestroyImmediate(_appHost);
        }

        // 区服满员处理(2026-11-10):暂停创建新角色的区在副标题上标「暂停创角」,其它标签照旧。
        [Test]
        public void ZoneSubtitle_MarksRoleCreationPaused()
        {
            var subtitle = typeof(QdaoServerSelectView).GetMethod("ZoneSubtitle", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(subtitle, Is.Not.Null, "QdaoServerSelectView.ZoneSubtitle");
            var paused = new ServerListZone { status = "OPEN", load_level = "FULL", create_role_closed = true };
            Assert.That(subtitle.Invoke(null, new object[] { paused }), Is.EqualTo("爆满 · 暂停创角"));
            var recommended = new ServerListZone { status = "OPEN", load_level = "SMOOTH", recommended = true };
            Assert.That(subtitle.Invoke(null, new object[] { recommended }), Is.EqualTo("流畅 · 推荐"));
        }

        [Test]
        public void Landing_PreservesOriginalFixedLetteringAndBothWorkingUtilityEntrypoints()
        {
            var art = Required<Image>("ScreenArtwork");
            Assert.That(art.sprite.rect.width, Is.EqualTo(2560));
            Assert.That(art.sprite.rect.height, Is.EqualTo(1080));
            Assert.That(Required<Image>("EnterGame").sprite.rect.size, Is.EqualTo(new Vector2(733, 167)));
            Assert.That(Required<TMP_Text>("EnterGameText").gameObject.activeInHierarchy, Is.False,
                "The original painted action lettering must not be overprinted by an approximate native font.");
            Assert.That(Required<TMP_Text>("SwitchAccountText").gameObject.activeInHierarchy, Is.False);
            foreach (var name in new[] { "LandingAnnouncement", "LandingSettings" })
            {
                var button = Required<Button>(name);
                Assert.That(button.interactable, Is.True, name);
                Assert.That(button.targetGraphic, Is.TypeOf<Image>(), name);
                Assert.That(button.targetGraphic.raycastTarget, Is.True, name);
                Assert.That(((Image)button.targetGraphic).sprite, Is.Not.Null, name);
            }
        }

        [Test]
        public void Announcements_ShowActualSessionContentAndAnHonestEmptyState()
        {
            _session.Announcements.Add(new AnnouncementItem
                { title = "真实公告标题", content = "真实公告正文 <b>原样显示</b>" });
            Click("LandingAnnouncement");
            Assert.That(Required<RectTransform>("AnnouncementPanel").gameObject.activeSelf, Is.True);
            var body = Required<TMP_Text>("AnnouncementBody");
            Assert.That(body.text, Does.Contain("真实公告标题").And.Contain("真实公告正文"));
            Assert.That(body.richText, Is.False, "Remote announcement content must remain plain text.");
            Click("AnnouncementClose");
            Assert.That(Required<RectTransform>("AnnouncementPanel").gameObject.activeSelf, Is.False);
            _session.Announcements.Clear();
            Click("LandingAnnouncement");
            Assert.That(body.text, Does.Contain("暂无公告"));
            Assert.That(body.text, Does.Not.Contain("真实公告正文"));
        }

        [Test]
        public void UtilityModals_CloseBackToTheUsableLandingPage()
        {
            Click("LandingSettings");
            Assert.That(Required<RectTransform>("SettingsPanel").gameObject.activeSelf, Is.True);
            Assert.That(Required<Button>("SelectServer").interactable, Is.False,
                "A modal must also suspend keyboard navigation to the page behind its pointer blocker.");
            Assert.That(Required<Button>("SwitchAccount").interactable, Is.False);
            Assert.That(Required<Slider>("SettingsVolumeSlider").interactable, Is.True);
            Assert.That(Required<Toggle>("SettingsFullscreen").interactable, Is.True);
            Click("SettingsClose");
            Assert.That(Required<RectTransform>("SettingsPanel").gameObject.activeSelf, Is.False);
            Assert.That(Required<RectTransform>("LoginPage").gameObject.activeSelf, Is.True);
            Assert.That(Required<Button>("SelectServer").interactable, Is.True);
            Assert.That(Required<Button>("SwitchAccount").interactable, Is.True);
            Assert.That(Required<Button>("LandingAnnouncement").interactable, Is.True);
        }

        [Test]
        public void VolumeControl_ChangesActualOutputAndRestoresItsSavedValueWhenReopened()
        {
            const string preference = "Qdao.MasterVolume";
            bool hadPreference = PlayerPrefs.HasKey(preference);
            float saved = PlayerPrefs.GetFloat(preference), output = AudioListener.volume;
            try
            {
                Click("LandingSettings");
                Required<Slider>("SettingsVolumeSlider").value = .37f;
                Assert.That(AudioListener.volume, Is.EqualTo(.37f).Within(.001f));
                var slider = Required<Slider>("SettingsVolumeSlider");
                slider.fillRect.ForceUpdateRectTransforms();
                Assert.That(slider.fillRect.rect.width, Is.EqualTo(470f * .37f).Within(1f),
                    "Slider fill must represent volume without overflowing its track.");
                slider.handleRect.ForceUpdateRectTransforms();
                Assert.That(slider.handleRect.rect.size, Is.EqualTo(new Vector2(42, 42)),
                    "Slider's perpendicular stretch must preserve a round handle.");
                Click("SettingsClose"); Click("LandingSettings");
                Assert.That(Required<Slider>("SettingsVolumeSlider").value, Is.EqualTo(.37f).Within(.001f));
                Assert.That(Required<TMP_Text>("SettingsVolumeValue").text, Is.EqualTo("37%"));
            }
            finally
            {
                AudioListener.volume = output;
                if (hadPreference) PlayerPrefs.SetFloat(preference, saved); else PlayerPrefs.DeleteKey(preference);
                PlayerPrefs.Save();
            }
        }

        // 注销时渠道凭证被拒:没有口令的账号一律提示重新拉起渠道。早先漏了两个小游戏,会落进口令面板,永远注销不了。
        [TestCase(LoginAuthTypes.Passport)]
        [TestCase(LoginAuthTypes.Apple)]
        [TestCase(LoginAuthTypes.Google)]
        [TestCase(LoginAuthTypes.WeChatMiniGame)]
        [TestCase(LoginAuthTypes.DouyinMiniGame)]
        public void RejectedChannelDeletion_OffersTheChannelAgainInsteadOfAPassword(string authType)
        {
            ViewCall("OnDeletionResult", authType, new GatewayAccountDeletionResult { code = GatewayLoginResult.CodeAuthRejected });

            Assert.That(Panel("_accountDialog").activeSelf, Is.True);
            Assert.That(Required<Button>("AccountDialogSecondary").gameObject.activeSelf, Is.True, "可以重试,也可以取消");
            Assert.That(Panel("_credentialPanel").activeSelf, Is.False);
        }

        [Test]
        public void RejectedPasswordDeletion_AsksForThePasswordAgain()
        {
            ViewCall("OnDeletionResult", LoginAuthTypes.Password, new GatewayAccountDeletionResult { code = GatewayLoginResult.CodeAuthRejected });

            Assert.That(Panel("_credentialPanel").activeSelf, Is.True);
            Assert.That(Panel("_accountDialog").activeSelf, Is.False);
        }

        // 排队可能要几小时,进区期间整个界面是锁住的:弹窗跟着显示排位,点「取消排队」当场回到可以操作的登录页。
        [Test]
        public void QueueDialog_ShowsProgressAndCancelReturnsToTheUsableLandingPage()
        {
            EnterQueue();
            ViewCall("SetStatus", "排队中… 第 3 位 / 共 5 人");

            var cancel = Required<Button>("AccountDialogPrimary");
            Assert.That(Panel("_accountDialog").activeSelf, Is.True);
            Assert.That(Required<TMP_Text>("AccountDialogBody").text, Is.EqualTo("排队中… 第 3 位 / 共 5 人"));
            Assert.That(cancel.interactable, Is.True);
            Assert.That(cancel.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("取消排队"));
            Assert.That(Required<Button>("AccountDialogSecondary").gameObject.activeSelf, Is.False);
            Assert.That(Required<Button>("SwitchAccount").interactable, Is.False);

            Click("AccountDialogPrimary");

            Assert.That(_game.IsWaitingInQueue, Is.False, "管线停下");
            Assert.That(Panel("_accountDialog").activeSelf, Is.False);
            Assert.That(Required<TMP_Text>("LoginStatus").text, Is.EqualTo("已取消排队。"));
            Assert.That(Required<Button>("SwitchAccount").interactable, Is.True);
        }

        [Test]
        public void QueueDialog_ClosesByItselfWhenAdmitted()
        {
            EnterQueue();
            GameSet("_queueWaitGen", 0); // 放行

            _view.Tick(0f);

            Assert.That(Panel("_accountDialog").activeSelf, Is.False);
            Assert.That(Required<Button>("SwitchAccount").interactable, Is.False, "还在进区,界面照旧锁着");
        }

        // 排队结束紧接着弹「你之前的账号已注销」,用的是同一个弹窗:收起排队不能把这个提示一起收掉。
        [Test]
        public void QueueDialog_DoesNotCloseTheNoticeThatReplacesIt()
        {
            EnterQueue();
            GameSet("_queueWaitGen", 0);
            var notice = (IEnumerator)ViewCall("ShowPreviousDeletionNotice", ViewGet("_enterRunId"), 1_700_000_000L);
            Assert.That(notice.MoveNext(), Is.True);

            _view.Tick(0f);

            Assert.That(Panel("_accountDialog").activeSelf, Is.True);
            Assert.That(Required<Button>("AccountDialogPrimary").interactable, Is.True);
            Click("AccountDialogPrimary");
            Assert.That(notice.MoveNext(), Is.False, "玩家确认后进区继续");
        }

        // Apple / Google 品牌合规守卫(account-deletion-handoff §3 第 8 步):官方文案、官方底图与标志、同尺寸且高度 >= 44pt(@2x=88px)。
        [Test]
        public void ChannelSignInButtons_FollowAppleAndGoogleBrandCopyAndSizing()
        {
            var apple = Required<Button>("AppleSignInButton");
            var google = Required<Button>("GoogleSignInButton");
            var appleRect = (RectTransform)apple.transform;
            var googleRect = (RectTransform)google.transform;

            Assert.That(appleRect.sizeDelta, Is.EqualTo(googleRect.sizeDelta), "App Review 4.8: Apple 与 Google 按钮必须同尺寸");
            Assert.That(appleRect.sizeDelta.y, Is.GreaterThanOrEqualTo(88f), "Apple HIG: 按钮高度不得低于 44pt(@2x=88px)");

            Assert.That(Required<TMP_Text>("AppleSignInButtonText").text, Is.EqualTo("通过 Apple 登录"));
            Assert.That(Required<TMP_Text>("GoogleSignInButtonText").text, Is.EqualTo("使用 Google 账号登录"));

            Assert.That(apple.GetComponent<Image>().sprite.name, Does.StartWith("apple_signin_button"));
            Assert.That(google.GetComponent<Image>().sprite.name, Does.StartWith("google_signin_button"));
            Assert.That(Required<Image>("AppleSignInButtonIcon").sprite.name, Does.StartWith("apple_logo"));
            Assert.That(Required<Image>("GoogleSignInButtonIcon").sprite.name, Does.StartWith("google_logo"));
        }

        private T Required<T>(string name) where T : Component
        {
            var result = _root.GetComponentsInChildren<T>(true).SingleOrDefault(x => x.name == name);
            Assert.That(result, Is.Not.Null, name);
            return result;
        }
        private void Click(string name) => Required<Button>(name).onClick.Invoke();

        /// <summary>界面处于「正在进区、管线在排队」:只摆出管线对外的状态,不起协程、不发请求。</summary>
        private void EnterQueue()
        {
            _game = new GameClient("http://127.0.0.1:1");
            typeof(AppBootstrap).GetField("<GameClient>k__BackingField", Private).SetValue(_app, _game);
            GameSet("_pipelineGen", 7);
            GameSet("_queueWaitGen", 7);
            typeof(QdaoServerSelectView).GetField("_busy", Private).SetValue(_view, true);
            _view.Tick(0f);
        }

        private GameObject Panel(string field) => ((RectTransform)ViewGet(field)).gameObject;
        private object ViewGet(string field) => typeof(QdaoServerSelectView).GetField(field, Private).GetValue(_view);
        private object ViewCall(string method, params object[] args) =>
            typeof(QdaoServerSelectView).GetMethod(method, Private).Invoke(_view, args);
        private void GameSet(string field, object value) => typeof(GameClient).GetField(field, Private).SetValue(_game, value);
    }
}
