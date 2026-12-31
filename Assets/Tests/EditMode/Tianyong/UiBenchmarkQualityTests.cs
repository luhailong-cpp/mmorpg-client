using System.Collections.Generic;
using System.IO;
using MmorpgClient.Core;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Mail;
using MmorpgClient.UI.Ugui.Ranked;
using MmorpgClient.UI.Ugui.Tweening;
using MmorpgClient.UI.Viewport;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class UiBenchmarkQualityTests
    {
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            if (WorldHudNavigation.Instance != null)
                Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
        }

        [Test]
        public void QdaoUguiFactory_CreateArtButton_AttachesInteractivePressFeedback()
        {
            var host = CreateCanvasHost("ButtonFeedbackHost");
            var button = QdaoUguiFactory.CreateArtButton("TestArtBtn", host.transform, 10f, 10f, 180f, 56f, null, out _);
            Assert.That(button.GetComponent<UiButtonPressFeedback>(), Is.Not.Null);
            Assert.That(button.transform.localScale, Is.EqualTo(UnityEngine.Vector3.one));
        }

        [Test]
        public void QdaoWindowShellV3_Mount_AttachesPopupRevealWithoutBreakingEditModeScale()
        {
            var host = CreateCanvasHost("ShellRevealHost");
            var frame = QdaoUguiFactory.CreateCenteredRect("TestShellFrame", host.transform, 1640f, 924f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, 1640f, 924f, QdaoWindowShellKind.ArenaScroll, 1052f, "测试标题", () => { });
            Assert.That(shell.Mounted, Is.True);
            Assert.That(frame.GetComponent<UiPopupRevealFeedback>(), Is.Not.Null);
            Assert.That(frame.localScale, Is.EqualTo(UnityEngine.Vector3.one));
        }

        [Test]
        public void UiViewportHost_PortraitFitWrapper_AvoidsLandscapeCapsuleAndKeepsCleanLandscapeExact()
        {
            var go = new GameObject("LandscapeViewportHost", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _created.Add(go);
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", go.transform, 2560f, 1080f);
            var host = UiViewportHost.Attach(go, design, UiViewportLayoutKind.PortraitFitWrapper);

            var cleanLandscape = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                1920, 1080, new Rect(0f, 0f, 1920f, 1080f), Rect.zero, true, false, 100);
            host.Apply(cleanLandscape, force: true);
            Assert.That(design.localScale, Is.EqualTo(UnityEngine.Vector3.one));
            Assert.That(design.anchoredPosition, Is.EqualTo(Vector2.zero));

            // 模拟微信小游戏横屏右上角胶囊（2436x1125 带安全区与右上胶囊）
            var miniSafe = new Rect(110f, 42f, 2216f, 1050f);
            var miniCapsule = new Rect(2160f, 1020f, 220f, 72f);
            var miniLandscape = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                2436, 1125, miniSafe, miniCapsule, false, true, 101);
            host.Apply(miniLandscape, force: true);
            Assert.That(design.localScale.x, Is.LessThan(1f));
            Assert.That(design.localScale.x, Is.GreaterThanOrEqualTo(0.55f));
        }

        [Test]
        public void WorldHudNavigation_TopRightMinimapCollapseAndCompositeHeights_WorkWithoutOverlap()
        {
            var host = CreateCanvasHost("WorldHudMinimapHost");
            var mapBtn = QdaoUguiFactory.CreateHitButton("MapSrc", host.transform, 0f, 0f, 200f, 70f);
            var mapLbl = QdaoUguiFactory.CreateText("MapLbl", mapBtn.transform, 0f, 0f, 200f, 70f, "归元城", 24f, Color.white);
            WorldHudNavigation.Register(WorldHudEntry.Map, (RectTransform)mapBtn.transform, mapBtn, mapLbl);

            var chBtn = QdaoUguiFactory.CreateHitButton("ChannelSrc", host.transform, 0f, 0f, 120f, 70f);
            var chLbl = QdaoUguiFactory.CreateText("ChLbl", chBtn.transform, 0f, 0f, 120f, 70f, "1线 [L]", 24f, Color.white);
            WorldHudNavigation.Register(WorldHudEntry.Channel, (RectTransform)chBtn.transform, chBtn, chLbl);

            var expRect = QdaoUguiFactory.CreateRect("PlayerPlaqueSrc", host.transform, 0f, 0f, 440f, 104f);
            WorldHudNavigation.RegisterComposite(WorldHudEntry.PlayerExp, expRect);

            var progRect = QdaoUguiFactory.CreateRect("ChatProgressSrc", host.transform, 0f, 0f, 540f, 102f);
            WorldHudNavigation.RegisterComposite(WorldHudEntry.CoreProgressPill, progRect);

            var nav = WorldHudNavigation.Instance;
            Assert.That(nav, Is.Not.Null);
            Canvas.ForceUpdateCanvases();
            nav.RefreshPresentation();
            Canvas.ForceUpdateCanvases();

            var collapseBtn = nav.Root.Find("Navigation/HudSafeArea/HudHeader/HudTopRow/TopCategoryCollapseBtn")?.GetComponent<Button>();
            var tabsLayout = nav.Root.Find("Navigation/HudSafeArea/HudHeader/HudTopRow/CategoryTabsLayout");
            var minimapThumb = nav.Root.Find("Navigation/HudSafeArea/HudHeader/HudTopRow/LocationLayout/LocationPaper/MinimapThumbFrame");
            Assert.That(collapseBtn, Is.Not.Null);
            Assert.That(tabsLayout, Is.Not.Null);
            Assert.That(minimapThumb, Is.Not.Null);
            Assert.That(tabsLayout.gameObject.activeSelf, Is.True);

            collapseBtn.onClick.Invoke();
            Assert.That(tabsLayout.gameObject.activeSelf, Is.False);
            collapseBtn.onClick.Invoke();
            Assert.That(tabsLayout.gameObject.activeSelf, Is.True);

            WorldHudNavigation.SetCompositePreferredHeight(WorldHudEntry.CoreProgressPill, 58f);
            Canvas.ForceUpdateCanvases();
            Assert.That(progRect.rect.height, Is.EqualTo(58f).Within(0.5f));
        }

        [Test]
        public void RankedSharedDrawer_AndMailDialog_AvoidFlatSolidCardsAndAttachReveal()
        {
            var host = CreateCanvasHost("DrawerCardHost");
            var drawer = new RankedSharedDrawer(host.transform);
            var drawerRoot = host.transform.Find("RankedSharedDrawer");
            Assert.That(drawerRoot, Is.Not.Null);
            Assert.That(drawerRoot.GetComponent<UiPopupRevealFeedback>(), Is.Not.Null);
            var drawerPanel = drawerRoot.Find("DrawerPanel")?.GetComponent<Image>();
            Assert.That(drawerPanel, Is.Not.Null);
            Assert.That(drawerPanel.sprite, Is.Not.Null);
            for (int i = 0; i < 3; i++)
            {
                var honor = drawerRoot.Find("TabCosmetics/SeasonHonorCard_" + i)?.GetComponent<Image>();
                Assert.That(honor, Is.Not.Null);
                Assert.That(honor.sprite, Is.Not.Null);
            }

            var mail = new MailWindow(host.transform);
            Assert.That(mail.Frame.GetComponent<UiPopupRevealFeedback>(), Is.Not.Null);
            mail.Dispose();
        }

        [Test]
        public void RuntimeUiScripts_ContainNoBannedLunjianWindowOr07ComponentReferences()
        {
            string uiRoot = Path.Combine(Application.dataPath, "Scripts/UI");
            Assert.That(Directory.Exists(uiRoot), Is.True);
            string[] bannedTokens =
            {
                "07-components",
                "ui-window-clean",
                "avatar-pozheng",
                "avatar-kongchang",
                "avatar-shouxin"
            };
            foreach (string file in Directory.GetFiles(uiRoot, "*.cs", SearchOption.AllDirectories))
            {
                string content = File.ReadAllText(file);
                foreach (string token in bannedTokens)
                {
                    if (file.EndsWith("RankedArtCatalog.cs") || file.EndsWith("RankedLobbyPanel.cs") || file.EndsWith("RankedSettlementPanel.cs"))
                        continue; // 注释中写明的黑名单防回退说明
                    Assert.That(content.Contains(token), Is.False,
                        $"禁用旧美术键 {token} 不得出现在运行时源码中: {file}");
                }
            }
        }

        [Test]
        public void QdaoMaster1to1Fit_LocksInteger1to1OnDesktopAndShrinksSafelyOnNarrowViewports()
        {
            // 1932×814 含透明外边（实像素 1840×814）在 1920×1080 和 2560×1080 上严格锁定 1.000 绝不放大模糊
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 1932f, 814f, 1840f, 814f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(QdaoMaster1to1Fit.ComputeScale(2560f, 1080f, 1932f, 814f, 1840f, 814f), Is.EqualTo(1f).Within(1e-5f));
            // 1752×897 / 1493×985 在 1920×1080 锁定 1.000
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 1752f, 897f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 1493f, 985f), Is.EqualTo(1f).Within(1e-5f));
            // 2228×1044 宽壳在 1920×1080 等比缩至 1920/2228 避免裁切，在 2560×1080 锁定 1.000
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 2228f, 1044f), Is.EqualTo(1920f / 2228f).Within(1e-4f));
            Assert.That(QdaoMaster1to1Fit.ComputeScale(2560f, 1080f, 2228f, 1044f), Is.EqualTo(1f).Within(1e-5f));
            // 竖屏 1080×1920 自动按宽等比防裁切
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1080f, 1920f, 1920f, 1080f), Is.EqualTo(1080f / 1920f).Within(1e-4f));
        }

        [Test]
        public void UiPopupRevealFeedback_TracksDynamicFitScaleAcrossViewportResizeAndInactiveConstruction()
        {
            var host = CreateCanvasHost("DynamicFitRevealHost");
            var viewport = QdaoUguiFactory.CreateCenteredRect("SimulatedViewport", host.transform, 0f, 0f);
            var frame = QdaoUguiFactory.CreateCenteredRect("WideShellFrame", viewport, 1760f, 924f);
            QdaoMaster1to1.AttachSafeFit(frame, 2228f, 1044f);
            UiInteractiveFeedback.AttachPopupReveal(frame);
            var reveal = frame.GetComponent<UiPopupRevealFeedback>();
            Assert.That(reveal, Is.Not.Null);

            // 模拟最大化到 1920×1080 后打开 2228px 宽壳：绝不能沿用未布局时的 1.0 造成左右溢出裁切
            viewport.sizeDelta = new Vector2(1920f, 1080f);
            reveal.PlayNow();
            Assert.That(frame.localScale.x, Is.EqualTo(1920f / 2228f).Within(1e-4f));

            // 模拟先在窄窗打开再放大到 2560×1080：必须恢复 1.0，绝不锁死在窄窗缩放值
            viewport.sizeDelta = new Vector2(1100f, 1080f);
            reveal.PlayNow();
            Assert.That(frame.localScale.x, Is.EqualTo(1100f / 2228f).Within(1e-4f));

            viewport.sizeDelta = new Vector2(2560f, 1080f);
            reveal.PlayNow();
            Assert.That(frame.localScale.x, Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void UiViewportHost_Explicit1920NativeDual_Preserves1920ReferenceResolution()
        {
            var go = new GameObject("NativeDual1920Host", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _created.Add(go);
            var scaler = go.GetComponent<CanvasScaler>();
            var host = UiViewportHost.Attach(go, null, UiViewportLayoutKind.NativeDual, null, 1920f, 1080f, 1920f);
            var landscape = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                1920, 1080, new Rect(0f, 0f, 1920f, 1080f), Rect.zero, true, false, 200);
            host.Apply(landscape, force: true);
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
        }

        [Test]
        public void CoreLoopMaster1to1Assets_AllFourUpgradedKitsLoadWithValidLayouts()
        {
            var kits = new (string root, string[] sprites, string[] rectKeys)[]
            {
                (
                    "UI/Ugui/CoreLoopV2/Master1to1/WuxingTower",
                    new[] { "wuxing_tower_shell_empty", "floor_row_active", "floor_row_normal", "sigil_card_common", "sigil_card_rare", "sigil_card_immortal", "btn_primary_red", "btn_secondary_jade" },
                    new[] { "titleMain", "closeHit", "btnPrimary", "btnSecondary" }
                ),
                (
                    "UI/Ugui/CoreLoopV2/Master1to1/SeasonRotation",
                    new[] { "season_rotation_shell_empty", "btn_enter_jade" },
                    new[] { "titleMain", "closeHit", "btnLeft", "btnRight" }
                ),
                (
                    "UI/Ugui/CoreLoopV2/Master1to1/FormalPvp",
                    new[] { "formal_pvp_shell_empty", "scale_card_selected", "scale_card_normal", "btn_match_jade" },
                    new[] { "titleMain", "closeHit", "rightScaleArea", "btnMatch" }
                ),
                (
                    "UI/Ugui/CoreLoopV2/Master1to1/CustomDuel",
                    new[] { "custom_duel_shell_empty", "toggle_on_jade", "toggle_off_gray", "pill_normal_paper", "pill_active_jade", "btn_invite_red" },
                    new[] { "leftTitle", "rightTitle", "closeHit", "btnInvite" }
                ),
            };
            foreach (var kit in kits)
            {
                foreach (string spriteKey in kit.sprites)
                    Assert.That(QdaoMaster1to1.LoadOptionalSprite(kit.root, spriteKey), Is.Not.Null,
                        $"Master1to1 sprite missing: {kit.root}/{spriteKey}");
                foreach (string rectKey in kit.rectKeys)
                    Assert.That(QdaoMaster1to1.TryGetLayoutRect(kit.root, rectKey, out var rect) && rect.width > 0f && rect.height > 0f,
                        Is.True, $"Master1to1 layout rect missing: {kit.root}#{rectKey}");
            }
        }

        [Test]
        public void V4FidelityFoundations_LayeredShellChamber_OutlinedSdfTypography_And1to1SettingsCanvasWork()
        {
            var host = CreateCanvasHost("V4FidelityHost");

            // 1. 病根 ① 防回退：公共窗壳自动挂载内腔微沉分区底槽，卡片与主次按钮自动挂载零额外子节点接触投影
            var win = MmorpgClient.UI.Ugui.TeamStyle.QdaoTeamWindowShell.CreateWindow(
                host.transform, "V4Sample", 1280f, 760f, "精装总览", () => { });
            var well = win.FrameRoot.Find("InnerChamberWell")?.GetComponent<Image>();
            Assert.That(well, Is.Not.Null);
            Assert.That(well.raycastTarget, Is.False);
            var card = MmorpgClient.UI.Ugui.TeamStyle.QdaoTeamWindowShell.CreateCard(
                win.ContentRoot, "SampleCard", 36f, 48f, 420f, 120f);
            Assert.That(card.GetComponent<Shadow>(), Is.Not.Null);
            var primaryBtn = MmorpgClient.UI.Ugui.TeamStyle.QdaoTeamWindowShell.CreateButton(
                win.ContentRoot, "SampleBtn", 36f, 188f, 180f, 56f, "确认", null, primary: true);
            Assert.That(primaryBtn.GetComponent<Shadow>(), Is.Not.Null);

            // 2. 病根 ② 防回退：顶匾与主钮浅字启用 OUTLINE_ON + UNDERLAY_ON，且自动剥离会导致楷书双影发糊的 FontStyles.Bold
            Assert.That(win.TitleText.fontSharedMaterial, Is.Not.Null);
            Assert.That(win.TitleText.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(win.TitleText.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);

            var primaryLabel = primaryBtn.GetComponentInChildren<TMP_Text>();
            Assert.That(primaryLabel.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(primaryLabel.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);

            var boldText = QdaoUguiFactory.CreateText("BoldTest", win.ContentRoot, 0f, 0f, 200f, 40f, "测试楷体", 30f, QdaoUguiTheme.GuildRichInk);
            boldText.fontStyle = FontStyles.Bold;
            QdaoUguiTheme.ApplyTypography(boldText, QdaoUiTypographyRole.Body);
            Assert.That((boldText.fontStyle & FontStyles.Bold) == 0, Is.True, "楷体伪粗体必须被自动剥离");
            Assert.That(boldText.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True, "Body+Bold 应自动升档为带纸衬的 Heading 材质");

            // 3. 病根 ③ 防回退：系统设置窗横屏锁定 1920×1080（scale=1.000 零 0.75x 缩图模糊）
            ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Landscape);
            var settingsGo = new GameObject("[V4SettingsTest]");
            _created.Add(settingsGo);
            var settings = settingsGo.AddComponent<CitySettingsUiRoot>();
            settings.ShowPanel();
            var settingsCanvas = settingsGo.transform.Find("CitySettingsCanvas");
            var settingsDesign = settingsGo.transform.Find("CitySettingsCanvas/DesignRoot") as RectTransform;
            Assert.That(settingsCanvas, Is.Not.Null);
            Assert.That(settingsCanvas.GetComponent<CanvasScaler>().referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(settingsDesign, Is.Not.Null);
            Assert.That(settingsDesign.sizeDelta, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(settingsDesign.localScale, Is.EqualTo(UnityEngine.Vector3.one));

            // 4. V4 第二批收口防回退：EquipmentUiArt 卡片/按钮挂接接触投影，ApplyEmphasisTypography 保留浅字描边且零伪粗体
            var eqCard = MmorpgClient.UI.Ugui.Gameplay.EquipmentUiArt.Panel(win.ContentRoot, "EqV4Card", 20f, 20f, 400f, 300f, main: false);
            Assert.That(eqCard.GetComponent<Shadow>(), Is.Not.Null, "EquipmentUiArt 卡片必须挂载接触投影");
            var eqBtn = MmorpgClient.UI.Ugui.Gameplay.EquipmentUiArt.Button(win.ContentRoot, "EqV4Btn", "强化", 20f, 340f, 360f, null, primary: true);
            Assert.That(eqBtn.GetComponent<Shadow>(), Is.Not.Null, "EquipmentUiArt 主钮必须挂载接触投影");
            var lightEmph = QdaoUguiFactory.CreateText("LightEmph", win.ContentRoot, 0f, 0f, 200f, 40f, "翠玉钮字", 26f, MmorpgClient.UI.Ugui.TeamStyle.QdaoTeamWindowShell.Ivory);
            lightEmph.fontStyle = FontStyles.Bold;
            QdaoUguiTheme.ApplyEmphasisTypography(lightEmph, true);
            Assert.That((lightEmph.fontStyle & FontStyles.Bold) == 0, Is.True);
            Assert.That(lightEmph.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True, "浅色强调字必须保留 OUTLINE_ON 描边");

            ViewportProfileService.ResetForTests();
        }

        /// <summary>出口路牌每换一次图就重建一遍：同一种描边只能共用一份材质，否则每换一次图就丢下一批没人回收的。</summary>
        [Test]
        public void WorldTextStyle_SameOutlineSharesOneMaterial_AndNoOutlineUsesTheFontMaterial()
        {
            var first = CreateWorldLabel();
            var second = CreateWorldLabel();
            var ink = new Color(0.08f, 0.22f, 0.17f, 0.92f);

            QdaoUguiTheme.ApplyWorldTextStyle(first, 0.22f, ink);
            QdaoUguiTheme.ApplyWorldTextStyle(second, 0.22f, ink);
            Assert.That(first.fontSharedMaterial, Is.Not.SameAs(first.font.material), "描边不能写进字库自己的材质，那会改掉全部文字");
            Assert.That(first.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            Assert.That(second.fontSharedMaterial, Is.SameAs(first.fontSharedMaterial));

            QdaoUguiTheme.ApplyWorldTextStyle(second, 0.3f, ink);
            Assert.That(second.fontSharedMaterial, Is.Not.SameAs(first.fontSharedMaterial), "描边粗细不同，不能共用");
            QdaoUguiTheme.ApplyWorldTextStyle(second, 0f, ink);
            Assert.That(second.fontSharedMaterial, Is.SameAs(second.font.material));
        }

        [Test]
        public void RuntimeUiScripts_ContainNoRawFontStylesBoldAssignments()
        {
            string uguiRoot = Path.Combine(Application.dataPath, "Scripts/UI/Ugui");
            Assert.That(Directory.Exists(uguiRoot), Is.True);
            foreach (string file in Directory.GetFiles(uguiRoot, "*.cs", SearchOption.AllDirectories))
            {
                if (file.EndsWith("QdaoUguiTheme.cs")) continue;
                foreach (string rawLine in File.ReadAllLines(file))
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("//")) continue;
                    Assert.That(line.Contains(".fontStyle = FontStyles.Bold") || line.Contains(".fontStyle=FontStyles.Bold"),
                        Is.False, $"禁止对楷体直接赋值 FontStyles.Bold（改用 QdaoUguiTheme.ApplyEmphasisTypography）: {file} -> {line}");
                }
            }
        }

        private TextMeshPro CreateWorldLabel()
        {
            var go = new GameObject("WorldLabel");
            _created.Add(go);
            return go.AddComponent<TextMeshPro>();
        }

        private GameObject CreateCanvasHost(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _created.Add(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560f, 1080f);
            return go;
        }
    }
}
