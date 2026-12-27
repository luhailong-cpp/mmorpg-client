using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MmorpgClient.Core;
using MmorpgClient.Game;
using MmorpgClient.Game.Attribute;
using MmorpgClient.Game.MysteryMerchant;
using MmorpgClient.Game.Social;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Net;
using MmorpgClient.UI;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.BattleScripts;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Jubaozhai;
using MmorpgClient.UI.Ugui.Pet;
using MmorpgClient.UI.Ugui.Rank;
using MmorpgClient.UI.Ugui.Role;
using MmorpgClient.UI.Ugui.Social;
using MmorpgClient.UI.Ugui.SpiritShop;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.UI.Viewport;
using MmorpgClient.World;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class DualOrientationUiTests
    {
        private UiOrientationPreference _savedPreference;

        [SetUp]
        public void SetUp()
        {
            _savedPreference = ClientSettings.UiOrientation;
            ViewportProfileService.ResetForTests();
            MiniGameViewportBridge.TestMiniGameHostOverride = null;
            MiniGameViewportBridge.TestInsetsProvider = null;
            ClientSettings.UiOrientation = UiOrientationPreference.Auto;
        }

        [TearDown]
        public void TearDown()
        {
            ViewportProfileService.ResetForTests();
            MiniGameViewportBridge.TestMiniGameHostOverride = null;
            MiniGameViewportBridge.TestInsetsProvider = null;
            ClientSettings.UiOrientation = _savedPreference;
        }

        [Test]
        public void DefaultOrientation_ResolvesToLandscapeAcrossAllAppPlatforms()
        {
            var mode = ViewportProfileService.ResolveEffectiveMode(
                UiOrientationPreference.Auto,
                isMiniGameHost: false,
                miniGameLockedMode: UiOrientationMode.Portrait,
                editorOverride: null);
            Assert.That(mode, Is.EqualTo(UiOrientationMode.Landscape));
            Assert.That(ViewportProfileService.CurrentMode, Is.EqualTo(UiOrientationMode.Landscape));
            Assert.That(ViewportProfileService.CanUserSwitchOrientation, Is.True);
        }

        [Test]
        public void MiniGameHost_LocksBuildOrientationAndBlocksUserSwitch()
        {
            MiniGameViewportBridge.TestMiniGameHostOverride = true;
            ViewportProfileService.SetTestMiniGameLockedMode(UiOrientationMode.Portrait);
            ViewportProfileService.RefreshSnapshot(forceNotify: true);

            Assert.That(ViewportProfileService.IsPortrait, Is.True);
            Assert.That(ViewportProfileService.CanUserSwitchOrientation, Is.False);
            Assert.That(ViewportProfileService.RequestPreference(UiOrientationPreference.Landscape),
                Is.EqualTo(OrientationSwitchResult.BlockedByMiniGameHost));
            Assert.That(ViewportProfileService.IsPortrait, Is.True);
        }

        [Test]
        public void MiniGameCapsuleAndNotchInsets_MapAccuratelyToPortraitDesignSpace()
        {
            // 模拟 iPhone 1170×2532（刘海 top=141px, Home条 bottom=102px, 微信右上胶囊 261×96px）
            var safe = new Rect(0f, 102f, 1170f, 2532f - 141f - 102f);
            var capsule = new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f);
            var snap = ViewportSnapshot.Create(
                UiOrientationMode.Portrait,
                UiOrientationPreference.Portrait,
                1170, 2532, safe, capsule,
                canUserSwitchOrientation: false,
                isHostLockedOrientation: true,
                generation: 2);

            Assert.That(snap.IsPortrait, Is.True);
            Assert.That(snap.HasMinigameCapsule, Is.True);
            Assert.That(snap.DesignWidthPx, Is.EqualTo(1080f));
            Assert.That(snap.DesignHeightPx, Is.EqualTo(1920f));
            Assert.That(snap.LogicalSafeTopInsetPx, Is.GreaterThan(90f));
            Assert.That(snap.LogicalSafeBottomInsetPx, Is.GreaterThan(60f));
            Assert.That(snap.LogicalCapsuleWidthFromRightPx, Is.GreaterThan(240f));
            Assert.That(snap.LogicalCapsuleBottomFromTopPx, Is.GreaterThan(snap.LogicalSafeTopInsetPx));
        }

        [Test]
        public void DeferSwitchPredicate_DefersDuringBattlePlaybackAndAllowsAfterIdle()
        {
            bool busy = true;
            ViewportProfileService.DeferSwitchPredicate = () => busy;

            var result = ViewportProfileService.RequestPreference(UiOrientationPreference.Portrait);
            Assert.That(result, Is.EqualTo(OrientationSwitchResult.DeferredUntilIdle));
            Assert.That(ViewportProfileService.HasPendingDeferredSwitch, Is.True);
            Assert.That(ViewportProfileService.CurrentMode, Is.EqualTo(UiOrientationMode.Landscape));

            busy = false;
            var second = ViewportProfileService.RequestPreference(UiOrientationPreference.Portrait);
            Assert.That(second, Is.EqualTo(OrientationSwitchResult.Applied));
            Assert.That(ViewportProfileService.IsPortrait, Is.True);
            Assert.That(ViewportProfileService.HasPendingDeferredSwitch, Is.False);
        }

        [Test]
        public void UiViewportHost_SwitchesCanvasScalerAndRestoresExactLandscape()
        {
            var go = new GameObject("ViewportHostTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", go.transform, 2560f, 1080f);
            try
            {
                var scaler = go.GetComponent<CanvasScaler>();
                var host = UiViewportHost.Attach(go, design, UiViewportLayoutKind.PortraitFitWrapper);

                Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(2560f, 1080f)));
                Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.Expand));
                Assert.That(design.localScale, Is.EqualTo(UnityEngine.Vector3.one));

                var portraitSnap = ViewportSnapshot.Create(
                    UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                    1080, 1920, new Rect(0, 0, 1080, 1920), Rect.zero, true, false, 10);
                host.Apply(portraitSnap, force: true);
                Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1080f, 1920f)));
                Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight));
                Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(0f));
                Assert.That(design.localScale.x, Is.InRange(0.38f, 1f));

                var landscapeSnap = ViewportSnapshot.Create(
                    UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                    1920, 1080, new Rect(0, 0, 1920, 1080), Rect.zero, true, false, 11);
                host.Apply(landscapeSnap, force: true);
                Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(2560f, 1080f)));
                Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.Expand));
                Assert.That(design.localScale, Is.EqualTo(UnityEngine.Vector3.one));
                Assert.That(design.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void PortraitShellAssets_LoadFromResourcesWithMeasuredMetrics()
        {
            foreach (var kind in new[]
            {
                QdaoWindowShellKind.PortraitCoreTall,
                QdaoWindowShellKind.PortraitShopTreasure,
                QdaoWindowShellKind.PortraitDialogCompact
            })
            {
                var metrics = QdaoWindowShellV3.GetMetrics(kind);
                Assert.That(metrics.Aspect, Is.InRange(0.55f, 1.0f), kind.ToString());
                Assert.That(metrics.TitleNw, Is.GreaterThan(0.25f), kind.ToString());
                Assert.That(metrics.ParchmentNw, Is.GreaterThan(0.55f), kind.ToString());
                Assert.That(metrics.ParchmentNh, Is.GreaterThan(0.65f), kind.ToString());
                var sprite = QdaoWindowShellV3.LoadSprite(kind);
                Assert.That(sprite, Is.Not.Null, "Missing Resources portrait shell sprite: " + metrics.ResourcePath);
            }
            var dock = Resources.Load<Sprite>("UI/Ugui/WindowShellsV3/Portrait/portrait_hud_dock");
            Assert.That(dock, Is.Not.Null, "Missing Resources portrait_hud_dock sprite");
        }

        [Test]
        public void TianyongCameraController_PortraitCompensationExpandsVerticalZoomWithoutChangingLandscape()
        {
            var camGo = new GameObject("CameraTest", typeof(Camera));
            try
            {
                var cam = camGo.GetComponent<Camera>();
                var controller = new TianyongCameraController(cam, 24f, 55f, 35f);
                Assert.That(controller.ApplyPortraitAspectCompensation(35f, 16f / 9f), Is.EqualTo(35f));
                Assert.That(controller.ApplyPortraitAspectCompensation(35f, 1.2f), Is.EqualTo(35f));
                float portraitZoom = controller.ApplyPortraitAspectCompensation(35f, 9f / 16f);
                Assert.That(portraitZoom, Is.GreaterThan(35f));
                Assert.That(portraitZoom, Is.LessThanOrEqualTo(35f * 2.2f));
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void BattlePortraitProfile_FormationAndThumbCommandsHaveZeroOverlapAndWideSpacing()
        {
            var design = new Rect(0f, 0f, BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
            var enemyPositions = new List<Vector2>();
            var allyPositions = new List<Vector2>();

            for (int slot = 0; slot < BattleStage.SlotsPerTeam; slot++)
            {
                var e = BattlePortraitProfile.GetSlotPlacement(false, slot).position;
                var a = BattlePortraitProfile.GetSlotPlacement(true, slot).position;
                Assert.That(design.Contains(e), Is.True, $"Enemy slot {slot} outside design: {e}");
                Assert.That(design.Contains(a), Is.True, $"Ally slot {slot} outside design: {a}");
                Assert.That(e.y, Is.GreaterThan(BattlePortraitProfile.HudTopBand));
                Assert.That(a.y, Is.LessThan(BattlePortraitProfile.HudBottomBand));
                Assert.That(e.y, Is.LessThan(a.y - 300f), "Enemy team must stay cleanly above ally team");
                enemyPositions.Add(e);
                allyPositions.Add(a);
            }

            var all = new List<Vector2>(enemyPositions);
            all.AddRange(allyPositions);
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                    Assert.That(Vector2.Distance(all[i], all[j]), Is.GreaterThanOrEqualTo(180f),
                        $"Slots {i} and {j} too close in portrait battle");
            }

            var cmdRects = new List<Rect>();
            for (int i = 0; i < 7; i++)
            {
                var r = BattlePortraitProfile.CommandButtonRect(i);
                Assert.That(r.height, Is.GreaterThanOrEqualTo(UiViewportConstants.PortraitMinTouchTargetPx));
                Assert.That(r.xMin >= 0f && r.xMax <= design.width && r.yMin >= BattlePortraitProfile.HudBottomBand && r.yMax <= design.height, Is.True);
                foreach (var prev in cmdRects) Assert.That(prev.Overlaps(r), Is.False);
                cmdRects.Add(r);
            }

            var autoRects = new List<Rect>();
            for (int i = 0; i < 3; i++)
            {
                var r = BattlePortraitProfile.AutoKeyRect(i);
                Assert.That(r.height, Is.GreaterThanOrEqualTo(UiViewportConstants.PortraitMinTouchTargetPx));
                Assert.That(r.xMin >= 0f && r.xMax <= design.width && r.yMin >= BattlePortraitProfile.HudBottomBand && r.yMax <= design.height, Is.True);
                foreach (var prev in autoRects) Assert.That(prev.Overlaps(r), Is.False);
                autoRects.Add(r);
            }
        }

        [Test]
        public void BattleCommandRing_SwitchesOrientationsWithoutLosingCommandCallbacks()
        {
            var host = new GameObject("CmdRingTest", typeof(RectTransform), typeof(Canvas));
            try
            {
                BattleCommand? fired = null;
                var ring = new BattleCommandRing(host.transform, cmd => fired = cmd, _ => { });
                ring.ApplyOrientationLayout(true);
                Assert.That(ring.IsPortraitMode, Is.True);
                var attackBtn = host.transform.Find("CommandRing/Cmd_AttackPlate")?.GetComponentInChildren<Button>(true);
                Assert.That(attackBtn, Is.Not.Null);
                attackBtn.onClick.Invoke();
                Assert.That(fired, Is.EqualTo(BattleCommand.Attack));

                ring.ApplyOrientationLayout(false);
                Assert.That(ring.IsPortraitMode, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void CitySettingsUiRoot_RendersInBothOrientationsAndHidesOrientationOnMiniGame()
        {
            var go = new GameObject("[CitySettingsUiTest]");
            try
            {
                var root = go.AddComponent<CitySettingsUiRoot>();
                root.ShowPanel();
                Assert.That(root.IsPanelVisible, Is.True);
                Assert.That(go.transform.Find("CitySettingsCanvas/DesignRoot/CitySettingsPanel/OrientationSection")?.gameObject.activeSelf, Is.True);

                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);
                Assert.That(root.IsPanelVisible, Is.True);
                Assert.That(go.transform.Find("CitySettingsCanvas/DesignRoot/CitySettingsPanel/OrientationSection")?.gameObject.activeSelf, Is.True);

                MiniGameViewportBridge.TestMiniGameHostOverride = true;
                ViewportProfileService.RefreshSnapshot(forceNotify: true);
                Assert.That(go.transform.Find("CitySettingsCanvas/DesignRoot/CitySettingsPanel/OrientationSection")?.gameObject.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SpiritShopWindow_BuildsNativePortraitAndLandscapeLayoutsWithAllContractButtons()
        {
            var host = new GameObject("SpiritShopDualTest", typeof(RectTransform), typeof(Canvas));
            SpiritShopWindow portraitWin = null;
            SpiritShopWindow landscapeWin = null;
            try
            {
                portraitWin = new SpiritShopWindow(host.transform, portraitMode: true);
                Assert.That(portraitWin.IsPortrait, Is.True);
                Assert.That(portraitWin.Root.Find("SpiritShopFrame/" + SpiritShopWindow.CloseButtonName), Is.Not.Null);
                Assert.That(portraitWin.Root.Find("SpiritShopFrame/" + SpiritShopWindow.RefreshButtonName), Is.Not.Null);
                Assert.That(portraitWin.Root.Find("SpiritShopFrame/" + SpiritShopWindow.RechargeButtonName), Is.Not.Null);

                landscapeWin = new SpiritShopWindow(host.transform, portraitMode: false);
                Assert.That(landscapeWin.IsPortrait, Is.False);
                Assert.That(landscapeWin.Root.Find("SpiritShopFrame/" + SpiritShopWindow.CloseButtonName), Is.Not.Null);
            }
            finally
            {
                portraitWin?.Dispose();
                landscapeWin?.Dispose();
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void MiniGameHost_AutoDetectsPortraitAndLandscapeFromRealWindowGeometryWithoutMacro()
        {
            MiniGameViewportBridge.TestMiniGameHostOverride = true;
            // 不注入 SetTestMiniGameLockedMode，直接验证默认通用包按微信/抖音宿主真实窗口宽高裁决方向
            MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(
                valid: true,
                screenWidthPx: 1170,
                screenHeightPx: 2532,
                safeAreaPx: new Rect(0f, 102f, 1170f, 2289f),
                capsulePx: new Rect(888f, 2286f, 261f, 96f));
            ViewportProfileService.RefreshSnapshot(forceNotify: true);

            Assert.That(ViewportProfileService.IsPortrait, Is.True, "竖屏小游戏窗口必须自动判定为 Portrait");
            Assert.That(ViewportProfileService.CanUserSwitchOrientation, Is.False);

            // 验证主城 WorldHudLayout 在 ScreenSpaceOverlay 下严格服从同一份 ViewportSnapshot，绝不劈叉
            var hudGo = new GameObject("HudOverlaySyncTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            try
            {
                var canvas = hudGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var rootRt = (RectTransform)hudGo.transform;
                var panelRt = QdaoUguiFactory.CreateRect("CategoryPanel", rootRt, 0f, 0f, 680f, 420f);
                var tabs = new Button[5];
                for (int i = 0; i < tabs.Length; i++)
                {
                    var tabGo = new GameObject($"Tab_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                    tabGo.transform.SetParent(rootRt, false);
                    tabs[i] = tabGo.GetComponent<Button>();
                }
                var locationPaper = new GameObject("LocationPaper", typeof(RectTransform));
                var layout = new WorldHudLayout(rootRt, panelRt, tabs, locationPaper);
                layout.Rebuild(6, locationAvailable: true, categoryOpen: false);
                Assert.That(layout.IsPortraitMode, Is.True);

                // 切换模拟宿主为横屏小游戏窗口
                MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(
                    valid: true,
                    screenWidthPx: 2532,
                    screenHeightPx: 1170,
                    safeAreaPx: new Rect(141f, 63f, 2250f, 1107f),
                    capsulePx: new Rect(2240f, 1040f, 261f, 96f));
                ViewportProfileService.RefreshSnapshot(forceNotify: true);

                Assert.That(ViewportProfileService.IsLandscape, Is.True);
                layout.Rebuild(6, locationAvailable: true, categoryOpen: false);
                Assert.That(layout.IsPortraitMode, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(hudGo);
            }
        }

        [Test]
        public void BattleScreen_PortraitFull10v10AndAllSubPanels_StayInsideScreenAndClearOfMiniGameCapsule()
        {
            var viewports = new[]
            {
                // 1. 标准 1080×1920 竖屏
                ViewportSnapshot.Create(
                    UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                    1080, 1920, new Rect(0f, 0f, 1080f, 1920f), Rect.zero, true, false, 20),
                // 2. iPhone 灵动岛 + Home条 + 微信/抖音右上角原生胶囊
                ViewportSnapshot.Create(
                    UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                    1170, 2532,
                    new Rect(0f, 102f, 1170f, 2532f - 141f - 102f),
                    new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f),
                    false, true, 21),
                // 3. 宽短竖屏 1080×1620
                ViewportSnapshot.Create(
                    UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                    1080, 1620, new Rect(0f, 0f, 1080f, 1620f),
                    new Rect(1080f - 240f - 18f, 1620f - 24f - 84f, 240f, 84f),
                    false, true, 22),
            };

            ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);
            var canvasGo = new GameObject("PortraitBattleBoundsTest", typeof(RectTransform), typeof(Canvas));
            var rootRect = QdaoUguiFactory.CreateRect("BattleRoot", canvasGo.transform, 0f, 0f,
                BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
            try
            {
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var canvasRt = (RectTransform)canvasGo.transform;
                canvasRt.anchorMin = canvasRt.anchorMax = new Vector2(0f, 1f);
                canvasRt.pivot = new Vector2(0f, 1f);
                canvasRt.sizeDelta = new Vector2(BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);

                var screen = new BattleScreen(null, rootRect);
                var state = BuildFull10v10BattleState();

                foreach (var snap in viewports)
                {
                    MiniGameViewportBridge.TestMiniGameHostOverride = snap.HasMinigameCapsule;
                    MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(
                        true, snap.ScreenWidthPx, snap.ScreenHeightPx, snap.SafeAreaPx, snap.MinigameCapsulePx);
                    ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);

                    screen.Open(state, myPlayerId: 1UL);
                    screen.ApplyOrientationLayout(snap);
                    var orderIds = new List<ulong>();
                    for (ulong id = 1; id <= 20; id++) orderIds.Add(id);
                    var hud = (RectTransform)rootRect.Find("BattleScreen/Hud");
                    Assert.That(hud, Is.Not.Null);

                    // 连续 Tick 验证绝不发生 ApplyTopSafety 把 Timer/BanStrip 刷回 2560 横屏坐标的回归
                    screen.Tick();
                    screen.Tick();

                    // 验证小队卡层级路径保留（DevAutoPilot 验收契约）且全部 5 张小队卡落在 [0..1080] 内
                    var partyRoot = (RectTransform)hud.Find("PartyCards");
                    Assert.That(partyRoot, Is.Not.Null);
                    Assert.That(partyRoot.Find("Card_1/Portrait"), Is.Not.Null);
                    for (int c = 0; c < partyRoot.childCount; c++)
                    {
                        var cardRt = (RectTransform)partyRoot.GetChild(c);
                        Rect box = ToTopLeftRect(cardRt);
                        AssertInsidePortraitScreen(box, $"PartyCard[{c}]@{snap.ScreenWidthPx}x{snap.ScreenHeightPx}");
                    }

                    // 校验行动预告条满 20 单位全部在 [0..1080] 内
                    for (int i = 0; i < 20; i++)
                    {
                        Rect tr = BattleActionOrderBar.PortraitTileRect(20, i);
                        Assert.That(tr.xMin >= 0f && tr.xMax <= BattlePortraitProfile.DesignWidth, Is.True,
                            $"PortraitOrderTile[{i}] overflow: {tr}");
                    }

                    // 顶栏核心控件与右上角小游戏胶囊零碰撞且 100% 在屏内
                    Rect capsuleLogical = UiSafeFrame.ComputeLogicalCapsuleRect(snap);
                    foreach (string topWidget in new[]
                    {
                        "RoundFrame", "BattleLogPlate", "ActionTimer", "Phase", "Pending",
                        "ChannelBanner", "ChannelReconnectPlate", "BattleBanStrip", "BattleBanStripDetail",
                        "BattleBanRevealBanner", "SpectatorPrepBanner", "ShowcaseEntranceBanner",
                        "WinStreakBanner", "TacticalPrepPanel", "PrepBanPanel", "SkillPanel",
                        "SurrenderConfirmStrip", "SurrenderVoteStrip", "TacticalPingBar",
                        "ConfirmActionPlate", "CancelActionPlate", "TargetHint", "Hint",
                        "QuickParryBtnPlate", "SurrenderBtnPlate", "StopWatchPlate",
                    })
                    {
                        var tf = hud.Find(topWidget) as RectTransform;
                        if (tf == null) continue;
                        Rect box = ToTopLeftRect(tf);
                        AssertInsidePortraitScreen(box, $"{topWidget}@{snap.ScreenWidthPx}x{snap.ScreenHeightPx}");
                        if (capsuleLogical.width > 0.5f && (topWidget == "RoundFrame" || topWidget == "BattleLogPlate" || topWidget == "ActionTimer" || topWidget == "ChannelReconnectPlate"))
                        {
                            Assert.That(box.Overlaps(capsuleLogical), Is.False,
                                $"{topWidget} {box} collided with mini-game capsule {capsuleLogical}");
                        }
                    }

                    // 校验技能关闭钮、状态详情卡与战前变阵全部子槽位均在父框与屏幕内
                    var skillPanel = (RectTransform)hud.Find("SkillPanel");
                    var skillClose = (RectTransform)(skillPanel.Find("SkillClosePlate") ?? skillPanel.Find("SkillClose"));
                    Assert.That(skillClose.anchoredPosition.x + skillClose.sizeDelta.x, Is.LessThanOrEqualTo(skillPanel.sizeDelta.x));

                    var statusCard = (RectTransform)hud.Find("UnitStatusPopup/StatusCard");
                    AssertInsidePortraitScreen(ToTopLeftRect(statusCard), "UnitStatusPopup/StatusCard");

                    var prepPanel = (RectTransform)hud.Find("TacticalPrepPanel");
                    Rect prepBox = ToTopLeftRect(prepPanel);
                    for (int i = 0; i < 4; i++)
                    {
                        var seal = (RectTransform)(prepPanel.Find($"PrepSeal_{i}Plate") ?? prepPanel.Find($"PrepSeal_{i}"));
                        Rect sr = OffsetChildRect(prepBox, ToTopLeftRect(seal));
                        AssertInsidePortraitScreen(sr, $"PrepSeal_{i}");
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        var pet = (RectTransform)(prepPanel.Find($"PrepPet_{i}Plate") ?? prepPanel.Find($"PrepPet_{i}"));
                        Rect pr = OffsetChildRect(prepBox, ToTopLeftRect(pet));
                        AssertInsidePortraitScreen(pr, $"PrepPet_{i}");
                    }

                    // 校验极左 / 极右边缘暴击飘字与名牌跟随器的屏幕边界硬钳制
                    screen.Presenter.Numbers.Show(new Vector2(-40f, 300f), 999999L, NumberKind.Crit);
                    screen.Presenter.Numbers.Show(new Vector2(1140f, 300f), 999999L, NumberKind.Crit);
                    var numLayer = (RectTransform)rootRect.Find("BattleScreen/World/Numbers");
                    for (int i = 0; i < numLayer.childCount; i++)
                    {
                        var nr = (RectTransform)numLayer.GetChild(i);
                        if (!nr.gameObject.activeSelf) continue;
                        float cx = nr.anchoredPosition.x;
                        float halfW = nr.sizeDelta.x * 0.5f;
                        Assert.That(cx - halfW >= 0f && cx + halfW <= BattlePortraitProfile.DesignWidth, Is.True,
                            $"DamageNumber[{i}] escaped portrait width: center={cx} halfW={halfW}");
                    }
                    screen.Presenter.Numbers.Clear();
                }

                // 验证 Portrait -> Landscape 往返切换零几何漂移
                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Landscape);
                var landSnap = ViewportSnapshot.Create(
                    UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                    1920, 1080, new Rect(0f, 0f, 1920f, 1080f), Rect.zero, true, false, 30);
                screen.ApplyOrientationLayout(landSnap);
                screen.Tick();

                var hudLand = (RectTransform)rootRect.Find("BattleScreen/Hud");
                var timerLand = (RectTransform)hudLand.Find("ActionTimer");
                Assert.That(timerLand.anchoredPosition.x, Is.EqualTo(BattleScreen.TimerRect.x).Within(0.5f));
                var worldLand = (RectTransform)rootRect.Find("BattleScreen/World");
                Assert.That(worldLand.localScale, Is.EqualTo(UnityEngine.Vector3.one));
                Assert.That(worldLand.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        private static BattleStateS2C BuildFull10v10BattleState()
        {
            var state = new BattleStateS2C
            {
                BattleId = 88001UL,
                RoundIndex = 3u,
                Outcome = eBattleOutcome.BattleOutcomeOngoing,
                SurrenderUnlockRound = 2u,
                PrepState = new BattlePrepState
                {
                    Active = true,
                    DurationSeconds = 15u,
                    SkillBanSlotsPerTeam = 3u,
                    SkillProtectSlotsPerTeam = 1u,
                },
            };
            for (uint s = 1; s <= 4; s++)
                state.PrepState.SelfAvailableSeals.Add(new BattlePrepSealOption { SealId = 100u + s, EffectId = s });
            for (uint p = 1; p <= 6; p++)
                state.PrepState.SelfAvailablePets.Add(new BattlePrepPetOption { PetId = p, PetTableId = p, Level = 60u, Speed = 300u, MaxHealth = 4000UL });
            for (uint k = 0; k < 20; k++)
                state.PrepState.BanCandidateSkillIds.Add(10101u + k);

            for (uint slot = 0; slot < 10; slot++)
            {
                ulong allyId = slot + 1UL;
                bool isPlayer = slot < 5;
                var ally = new BattleActorState
                {
                    ActorId = allyId,
                    TeamIndex = 0u,
                    FormationSlot = slot,
                    ActorType = isPlayer ? eBattleActorType.BattleActorTypePlayer : eBattleActorType.BattleActorTypePet,
                    OwnerPlayerId = isPlayer ? 0UL : (allyId - 5UL),
                    Name = isPlayer ? $"道友{allyId}" : $"灵兽{allyId - 5UL}",
                    Level = 65u,
                    MaxHealth = 5000UL,
                    MaxMana = 2400UL,
                    Attributes = new BaseAttributesComp { Health = 4200UL, Mana = 1800UL },
                };
                ally.SkillTableIds.Add(10101u);
                ally.SkillTableIds.Add(10102u);
                ally.SkillTableIds.Add(10103u);
                ally.SkillTableIds.Add(10104u);
                state.Actors.Add(ally);

                ulong enemyId = slot + 101UL;
                state.Actors.Add(new BattleActorState
                {
                    ActorId = enemyId,
                    TeamIndex = 1u,
                    FormationSlot = slot,
                    ActorType = eBattleActorType.BattleActorTypeMonster,
                    Name = $"妖灵{slot + 1}",
                    Level = 65u,
                    MaxHealth = 8000UL,
                    MaxMana = 3000UL,
                    Attributes = new BaseAttributesComp { Health = 6500UL, Mana = 2000UL },
                });
            }
            return state;
        }

        [Test]
        public void UiSafeFrame_AndModalFitters_PreserveCleanLandscapeAndClearMiniGameCapsuleInPortrait()
        {
            var cleanLand = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                1920, 1080, new Rect(0f, 0f, 1920f, 1080f), Rect.zero, true, false, 100);
            var cleanSafe = UiSafeFrame.ComputeCanvasModalSafeFrame(cleanLand, 1920f, 1080f);
            Assert.That(cleanSafe.HasActiveInsets, Is.False, "桌面纯横屏必须零偏移零缩放");
            Assert.That(cleanSafe.CenterOffset, Is.EqualTo(Vector2.zero));

            // 模拟 iPhone 1170×2532（刘海 141px、Home条 102px、微信右上角胶囊 261×96px），MatchWidthOrHeight=0 下画布高 2337.23px
            float tallCanvasH = 2532f * (1080f / 1170f);
            var tallPortrait = ViewportSnapshot.Create(
                UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                1170, 2532,
                new Rect(0f, 102f, 1170f, 2532f - 141f - 102f),
                new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f),
                false, true, 101);
            Rect capsuleOnCanvas = UiSafeFrame.ComputeCanvasCapsuleRect(tallPortrait, 1080f, tallCanvasH);
            var tallSafe = UiSafeFrame.ComputeCanvasModalSafeFrame(tallPortrait, 1080f, tallCanvasH);
            Assert.That(tallSafe.HasActiveInsets, Is.True);
            Assert.That(tallSafe.SafeTopLeftRect.yMin, Is.GreaterThan(capsuleOnCanvas.yMax),
                "弹窗安全区上沿必须严格位于小游戏胶囊底边之下");

            var canvasGo = CreateTestViewportCanvas("SafeFitModalTest", 1920f, 1080f, out var designStretch);
            try
            {
                var canvasRt = (RectTransform)canvasGo.transform;
                var modalFrame = QdaoUguiFactory.CreateCenteredRect("TestModal", designStretch, 1000f, 1520f);
                var plaque = QdaoUguiFactory.CreateRect("TitlePlaque", modalFrame, 230f, -58f, 540f, 100f);
                var closeBtn = QdaoUguiFactory.CreateRect("CloseBtn", modalFrame, 1000f - 84f, -48f, 104f, 108f);
                var tassel = QdaoUguiFactory.CreateRect("CloseTassel", modalFrame, 1000f - 20f, 35f, 62f, 142f);
                var fit = QdaoMaster1to1.AttachSafeFit(modalFrame, 1913f, 1020f);

                var gameplayFrame = QdaoUguiFactory.CreateCenteredRect("GameplayModal", designStretch, 1932f, 814f);
                var gpFit = gameplayFrame.gameObject.AddComponent<GameplayDesignFit>();

                // 1. 纯净桌面横屏 1920×1080：1:1 原生零偏移
                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Landscape);
                Canvas.ForceUpdateCanvases();
                fit.Fit(force: true);
                gpFit.Fit();
                Assert.That(modalFrame.localScale.x, Is.EqualTo(1f).Within(0.002f));
                Assert.That(modalFrame.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(gameplayFrame.localScale.x, Is.EqualTo(1f).Within(0.001f));
                Assert.That(gameplayFrame.anchoredPosition, Is.EqualTo(Vector2.zero));

                // 2. 小游戏长竖屏 1170×2532（含刘海 + Home 条 + 右上角胶囊）
                MiniGameViewportBridge.TestMiniGameHostOverride = true;
                MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(
                    true, 1170, 2532,
                    new Rect(0f, 102f, 1170f, 2532f - 141f - 102f),
                    new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f));
                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);
                canvasRt.sizeDelta = new Vector2(1080f, tallCanvasH);
                Canvas.ForceUpdateCanvases();

                fit.Configure(1000f, 1520f);
                gpFit.Fit();
                Canvas.ForceUpdateCanvases();

                Rect capRect = UiSafeFrame.ComputeCanvasCapsuleRect(ViewportProfileService.Current, 1080f, tallCanvasH);
                foreach (var part in new[] { modalFrame, plaque, closeBtn, tassel, gameplayFrame })
                {
                    Rect worldBox = GetCanvasTopLeftRect(canvasRt, part);
                    AssertInsideCanvas(worldBox, 1080f, tallCanvasH, part.name);
                    Assert.That(worldBox.Overlaps(capRect), Is.False,
                        $"{part.name} {worldBox} overlapped mini-game capsule {capRect}");
                }

                // 3. 切回桌面纯净横屏：完全恢复零偏移
                MiniGameViewportBridge.TestMiniGameHostOverride = null;
                MiniGameViewportBridge.TestInsetsProvider = null;
                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Landscape);
                canvasRt.sizeDelta = new Vector2(1920f, 1080f);
                Canvas.ForceUpdateCanvases();
                fit.Configure(1913f, 1020f);
                gpFit.Fit();
                Assert.That(modalFrame.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(gameplayFrame.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void LoginAndRoleFlow_NativePortraitLayouts_StayInBoundsClearCapsuleAndRestoreLandscape()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            float tallCanvasH = 2532f * (1080f / 1170f);
            var portraitSnap = ViewportSnapshot.Create(
                UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                1170, 2532,
                new Rect(0f, 102f, 1170f, 2532f - 141f - 102f),
                new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f),
                false, true, 120);
            var landSnap = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                2560, 1080, new Rect(0f, 0f, 2560f, 1080f), Rect.zero, true, false, 121);

            // ── 1. 登录与选服（QdaoServerSelectView） ──────────────────────
            var loginCanvasGo = CreateTestViewportCanvas("LoginDualTestCanvas", 2560f, 1080f, out _);
            var appHost = new GameObject("LoginPortraitFixture");
            appHost.SetActive(false);
            try
            {
                var canvasRt = (RectTransform)loginCanvasGo.transform;
                var prefab = Resources.Load<GameObject>("UI/Ugui/Prefabs/QdaoServerSelect");
                Assert.That(prefab, Is.Not.Null);
                var instance = Object.Instantiate(prefab, loginCanvasGo.transform, false);
                var view = instance.GetComponent<QdaoServerSelectView>();
                view.PrepareForPreview();
                view.ShowLanding(true);
                var app = appHost.AddComponent<AppBootstrap>();
                var session = new SessionModel();
                typeof(AppBootstrap).GetField("<Session>k__BackingField", flags).SetValue(app, session);
                typeof(QdaoServerSelectView).GetField("_app", flags).SetValue(view, app);
                typeof(QdaoServerSelectView).GetMethod("BindEvents", flags).Invoke(view, null);

                var contentRoot = (RectTransform)instance.transform.Find("ContentRoot");
                var host = UiViewportHost.Attach(loginCanvasGo, contentRoot, UiViewportLayoutKind.NativeDual,
                    snap => view.ApplyViewportLayout(snap));

                RectTransform FindRt(string n) => instance.GetComponentsInChildren<RectTransform>(true).First(t => t.name == n);
                Vector2 origAnnPos = FindRt("LandingAnnouncement").anchoredPosition;
                Vector2 origEnterPos = FindRt("EnterGame").anchoredPosition;
                Vector2 origEnterSize = FindRt("EnterGame").sizeDelta;
                Assert.That(FindRt("EnterGameText").gameObject.activeInHierarchy, Is.False);

                // 切换至 1170×2532 小游戏竖屏
                canvasRt.sizeDelta = new Vector2(1080f, tallCanvasH);
                host.Apply(portraitSnap, force: true);
                Canvas.ForceUpdateCanvases();

                Rect capRect = UiSafeFrame.ComputeCanvasCapsuleRect(portraitSnap, 1080f, tallCanvasH);
                Assert.That(FindRt("EnterGameText").gameObject.activeInHierarchy, Is.True, "竖屏登录须启用无烘焙叠字动态按钮文案");
                Assert.That(FindRt("ScreenArtwork").GetComponent<Image>().sprite.name, Is.Not.EqualTo("login_shell"));

                foreach (string btnName in new[] { "LandingAnnouncement", "LandingSettings", "SelectServer", "EnterGame", "SwitchAccount" })
                {
                    Rect box = GetCanvasTopLeftRect(canvasRt, FindRt(btnName));
                    AssertInsideCanvas(box, 1080f, tallCanvasH, "LoginLanding/" + btnName);
                    Assert.That(box.Overlaps(capRect), Is.False, $"LoginLanding/{btnName} overlapped capsule {capRect}");
                }

                // 打开选区大面板
                view.ShowLanding(false);
                view.ApplyViewportLayout(portraitSnap);
                Canvas.ForceUpdateCanvases();
                var serverPageRt = FindRt("ServerPage");
                var serverShellRt = FindRt("TeamServerShell");
                Rect panelBox = GetCanvasTopLeftRect(canvasRt, serverShellRt);
                AssertInsideCanvas(panelBox, 1080f, tallCanvasH, "Login/TeamServerShell");
                Assert.That(panelBox.Overlaps(capRect), Is.False);
                AssertActiveButtonsInsideAndClearCapsule(canvasRt, serverPageRt, 1080f, tallCanvasH, capRect, "Login/ServerPage");

                // 打开账号登录弹窗，验证 Apple / Google 官方登录按钮物理触控高度达标且零出屏
                view.ShowLanding(true);
                var credPanelRt = FindRt("CredentialPanel");
                credPanelRt.gameObject.SetActive(true);
                var appleRt = instance.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "AppleSignInButton");
                if (appleRt != null) appleRt.gameObject.SetActive(true);
                view.ApplyViewportLayout(portraitSnap);
                Canvas.ForceUpdateCanvases();
                Rect credBox = GetCanvasTopLeftRect(canvasRt, FindRt("CredentialArt"));
                AssertInsideCanvas(credBox, 1080f, tallCanvasH, "Login/CredentialArt");
                Assert.That(credBox.Overlaps(capRect), Is.False);
                AssertActiveButtonsInsideAndClearCapsule(canvasRt, credPanelRt, 1080f, tallCanvasH, capRect, "Login/CredentialPanel");
                if (appleRt != null)
                {
                    Rect appleBox = GetCanvasTopLeftRect(canvasRt, appleRt);
                    Assert.That(appleBox.height, Is.GreaterThanOrEqualTo(68f), "Apple 登录按钮竖屏缩放后仍须满足 ≥44pt 触控高度");
                }
                credPanelRt.gameObject.SetActive(false);

                // 往返恢复 2560×1080 横屏原图
                canvasRt.sizeDelta = new Vector2(2560f, 1080f);
                host.Apply(landSnap, force: true);
                Canvas.ForceUpdateCanvases();
                Assert.That(FindRt("LandingAnnouncement").anchoredPosition.x, Is.EqualTo(origAnnPos.x).Within(0.5f));
                Assert.That(FindRt("EnterGame").anchoredPosition, Is.EqualTo(origEnterPos));
                Assert.That(FindRt("EnterGame").sizeDelta, Is.EqualTo(origEnterSize));
                Assert.That(FindRt("EnterGameText").gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(loginCanvasGo);
                Object.DestroyImmediate(appHost);
            }

            // ── 2. 选角与创角（RoleFlowUi） ───────────────────────────────
            var prevRoleInstance = RoleFlowUi.Instance;
            var roleHostGo = new GameObject("RolePortraitFixture");
            try
            {
                var roleUi = roleHostGo.AddComponent<RoleFlowUi>();
                typeof(RoleFlowUi).GetMethod("BuildCanvas", flags).Invoke(roleUi, null);
                var players = new List<AccountSimplePlayer>
                {
                    new AccountSimplePlayer { PlayerId = 1001UL, ClassId = 1u, Gender = 1u, Name = "清风道长" },
                    new AccountSimplePlayer { PlayerId = 1002UL, ClassId = 2u, Gender = 2u, Name = "明月仙子" },
                };
                typeof(RoleFlowUi).GetField("_players", flags).SetValue(roleUi, players);
                var roleCanvasGo = (GameObject)typeof(RoleFlowUi).GetField("_canvasGo", flags).GetValue(roleUi);
                roleCanvasGo.SetActive(true);
                var roleCanvas = roleCanvasGo.GetComponent<Canvas>();
                roleCanvas.renderMode = RenderMode.WorldSpace;
                var roleCanvasRt = (RectTransform)roleCanvasGo.transform;
                roleCanvasRt.anchorMin = roleCanvasRt.anchorMax = roleCanvasRt.pivot = new Vector2(0.5f, 0.5f);
                roleCanvasRt.position = UnityEngine.Vector3.zero;
                roleCanvasRt.localScale = UnityEngine.Vector3.one;
                roleCanvasRt.sizeDelta = new Vector2(2560f, 1080f);

                var designRoot = (RectTransform)typeof(RoleFlowUi).GetField("_designRoot", flags).GetValue(roleUi);
                var leftShell = (RectTransform)designRoot.Find("RoleLeftTeamShell");
                var rightShell = (RectTransform)designRoot.Find("RoleRightTeamShell");
                Vector2 origLeftPos = leftShell.anchoredPosition;
                Vector2 origLeftSize = leftShell.sizeDelta;

                typeof(RoleFlowUi).GetMethod("ShowSelectMode", flags).Invoke(roleUi, null);
                var roleVpHost = roleCanvasGo.GetComponent<UiViewportHost>();
                roleCanvasRt.sizeDelta = new Vector2(1080f, tallCanvasH);
                roleVpHost.Apply(portraitSnap, force: true);
                Canvas.ForceUpdateCanvases();

                Rect capRect = UiSafeFrame.ComputeCanvasCapsuleRect(portraitSnap, 1080f, tallCanvasH);
                Assert.That(rightShell.gameObject.activeSelf, Is.False);
                AssertActiveButtonsInsideAndClearCapsule(roleCanvasRt, designRoot, 1080f, tallCanvasH, capRect, "RoleSelect");

                typeof(RoleFlowUi).GetMethod("ShowCreateMode", flags).Invoke(roleUi, null);
                roleUi.ApplyViewportLayout(portraitSnap);
                Canvas.ForceUpdateCanvases();
                AssertActiveButtonsInsideAndClearCapsule(roleCanvasRt, designRoot, 1080f, tallCanvasH, capRect, "RoleCreate");

                // 恢复横屏
                roleCanvasRt.sizeDelta = new Vector2(2560f, 1080f);
                roleVpHost.Apply(landSnap, force: true);
                Canvas.ForceUpdateCanvases();
                Assert.That(rightShell.gameObject.activeSelf, Is.True);
                Assert.That(leftShell.anchoredPosition.x, Is.EqualTo(origLeftPos.x).Within(0.5f));
                Assert.That(leftShell.sizeDelta, Is.EqualTo(origLeftSize));
            }
            finally
            {
                Object.DestroyImmediate(roleHostGo);
                typeof(RoleFlowUi).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.SetValue(null, prevRoleInstance);
            }
        }

        [Test]
        public void CitySystemWindows_NativePortraitLayouts_StayInsideScreenClearCapsuleAndRestoreLandscape()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            CurrentMapCatalog.ReloadDeliveries();

            var portraitSpecs = new[]
            {
                (
                    CanvasW: 1080f,
                    CanvasH: 1920f,
                    Snap: ViewportSnapshot.Create(
                        UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                        1080, 1920,
                        new Rect(0f, 64f, 1080f, 1920f - 64f - 48f),
                        new Rect(1080f - 240f - 18f, 1920f - 36f - 84f, 240f, 84f),
                        false, true, 201)
                ),
                (
                    CanvasW: 1080f,
                    CanvasH: 2532f * (1080f / 1170f),
                    Snap: ViewportSnapshot.Create(
                        UiOrientationMode.Portrait, UiOrientationPreference.Portrait,
                        1170, 2532,
                        new Rect(0f, 102f, 1170f, 2532f - 141f - 102f),
                        new Rect(1170f - 261f - 21f, 2532f - 150f - 96f, 261f, 96f),
                        false, true, 202)
                ),
            };

            var landSnap = ViewportSnapshot.Create(
                UiOrientationMode.Landscape, UiOrientationPreference.Landscape,
                1920, 1080, new Rect(0f, 0f, 1920f, 1080f), Rect.zero, true, false, 210);

            var canvasGo = CreateTestViewportCanvas("CityWindowsDualTestCanvas", 1920f, 1080f, out var windowDesign);
            var attrOwnerGo = new GameObject("AttrOwnerInactive");
            attrOwnerGo.SetActive(false);
            var petOwnerGo = new GameObject("PetOwnerInactive");
            petOwnerGo.SetActive(false);
            CommerceWindow commerce = null;
            FriendWindow friendWin = null;
            try
            {
                var canvasRt = (RectTransform)canvasGo.transform;

                // 构建全部二期原生竖屏升级窗口
                var rankWin = new RankWindow(windowDesign);
                rankWin.Show(null);

                var channelWin = new SceneChannelWindow(windowDesign);
                var lines = new List<SceneChannelLine>();
                for (uint i = 1; i <= 24; i++)
                    lines.Add(new SceneChannelLine(100UL + i, i, 20u, i % 2 == 0 ? SceneChannelLoad.Busy : SceneChannelLoad.Smooth, i == 1u));
                channelWin.SetView(new SceneChannelPanelView
                {
                    Lines = lines,
                    Context = new SceneChannelSwitchContext { Connected = true, HasDirectory = true, SwitchEnabled = true },
                });
                channelWin.Show();

                var merchantWin = new MysteryMerchantWindow(windowDesign, () => 10f);
                var goods = new List<global::MysteryMerchantGoodsInfo>();
                for (uint g = 1; g <= 6; g++)
                {
                    goods.Add(new global::MysteryMerchantGoodsInfo
                    {
                        GoodsId = g, ItemConfigId = 100u + g, ItemCount = 5u,
                        Price = 200UL * g, OriginalPrice = 400UL * g, DiscountPercent = 50u, LimitCount = 3u,
                    });
                }
                merchantWin.SetView(new MysteryMerchantShopView
                {
                    Presence = MysteryMerchantPresence.Here, RoundId = 1UL, ChannelNo = 1u,
                    Ready = true, RemainingMs = 600_000, Goods = goods, Balances = new List<ulong> { 5000UL },
                });
                merchantWin.Show();

                var scriptWin = new BattleScriptWindow(windowDesign);
                scriptWin.Show(null);

                var travelWin = new CityTravelWindow(windowDesign);
                travelWin.SetDestinations(CityTravelUiRoot.CreateDestinations());
                travelWin.Show(1u, "spring");

                var attrOwner = attrOwnerGo.AddComponent<AttributeUiRoot>();
                attrOwner.enabled = false;
                var attrPanel = new AttributePanel(attrOwner, windowDesign);
                attrPanel.Root.gameObject.SetActive(true);

                var petOwner = petOwnerGo.AddComponent<PetUiRoot>();
                petOwner.enabled = false;
                var petPanel = new PetPanel(petOwner, windowDesign);
                petPanel.Root.gameObject.SetActive(true);

                var teamWin = new TeamWindow(windowDesign);
                var teamState = new TeamUiState(() => 0f);
                var teamSnap = new TeamSnapshot { TeamId = 88UL, LeaderId = 1UL, LocalPlayerId = 1UL, Version = 1UL, Capacity = 5 };
                for (ulong m = 1; m <= 3; m++)
                    teamSnap.Members.Add(new TeamRole { PlayerId = m, Name = "队员" + m, Level = 50u, IsOnline = true });
                teamState.Sync(teamSnap, null, true, true, TeamAction.None, 0UL, 0UL, "");
                teamWin.SetState(teamState);
                teamWin.Show();

                var inviteWin = new TeamInvitationWindow(windowDesign);
                inviteWin.SetState(teamState);
                inviteWin.Show();
                inviteWin.SetCandidates(TeamInvitationSource.Friends, new[]
                {
                    new TeamRole { PlayerId = 31UL, Name = "仙友甲", Level = 45u, IsOnline = true },
                    new TeamRole { PlayerId = 32UL, Name = "仙友乙", Level = 48u, IsOnline = true },
                }, false, "");

                friendWin = new FriendWindow(windowDesign);
                friendWin.Show(FriendLists.Friends);

                commerce = new CommerceWindow(windowDesign, () => null);
                commerce.Root.gameObject.SetActive(true);

                var rankFrame = (RectTransform)rankWin.Root.Find("RankFrame");
                var channelFrame = (RectTransform)windowDesign.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "SceneChannelFrame");
                var merchantFrame = (RectTransform)windowDesign.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "MysteryMerchantFrame");
                var scriptFrame = (RectTransform)scriptWin.Root.Find("BattleScriptFrame");
                var teamFrame = (RectTransform)teamWin.Root.Find("TeamFrame");
                var inviteFrame = (RectTransform)inviteWin.Root.Find("TeamInvitationFrame");
                var friendFrame = (RectTransform)friendWin.Root.Find("FriendFrame");
                var commerceFrame = (RectTransform)commerce.Root.Find("CommerceFrame");

                Vector2 origRankSize = rankFrame.sizeDelta;
                Vector2 origTeamSize = teamFrame.sizeDelta;
                Vector2 origAttrSize = attrPanel.Root.sizeDelta;
                Vector2 origPetSize = petPanel.Root.sizeDelta;
                Vector2 origCommerceSize = commerceFrame.sizeDelta;

                // 遍历 1080×1920 与 1170×2532 两种带胶囊竖屏规格逐窗核验
                foreach (var spec in portraitSpecs)
                {
                    MiniGameViewportBridge.TestMiniGameHostOverride = true;
                    MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(
                        true, spec.Snap.ScreenWidthPx, spec.Snap.ScreenHeightPx, spec.Snap.SafeAreaPx, spec.Snap.MinigameCapsulePx);
                    ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);

                    canvasRt.sizeDelta = new Vector2(spec.CanvasW, spec.CanvasH);
                    Canvas.ForceUpdateCanvases();

                    rankWin.ApplyViewportLayout(spec.Snap);
                    channelWin.ApplyViewportLayout(spec.Snap);
                    merchantWin.ApplyViewportLayout(spec.Snap);
                    scriptWin.ApplyViewportLayout(spec.Snap);
                    travelWin.ApplyViewportLayout(spec.Snap);
                    attrPanel.ApplyViewportLayout(spec.Snap);
                    petPanel.ApplyViewportLayout(spec.Snap);
                    teamWin.ApplyViewportLayout(spec.Snap);
                    inviteWin.ApplyViewportLayout(spec.Snap);
                    friendWin.ApplyViewportLayout(spec.Snap);
                    commerce.ApplyViewportLayout(spec.Snap);
                    Canvas.ForceUpdateCanvases();

                    Rect capRect = UiSafeFrame.ComputeCanvasCapsuleRect(spec.Snap, spec.CanvasW, spec.CanvasH);
                    string tag = $"@{spec.Snap.ScreenWidthPx}x{spec.Snap.ScreenHeightPx}";

                    foreach (var pair in new (string Name, RectTransform Frame)[]
                    {
                        ("RankWindow", rankFrame),
                        ("SceneChannelWindow", channelFrame),
                        ("MysteryMerchantWindow", merchantFrame),
                        ("BattleScriptWindow", scriptFrame),
                        ("AttributePanel", attrPanel.Root),
                        ("PetPanel", petPanel.Root),
                        ("TeamWindow", teamFrame),
                        ("TeamInvitationWindow", inviteFrame),
                        ("FriendWindow", friendFrame),
                        ("CommerceWindow", commerceFrame),
                    })
                    {
                        Assert.That(pair.Frame.localScale.x, Is.GreaterThanOrEqualTo(0.85f),
                            $"{pair.Name}{tag} 必须走原生高可读竖屏而非 0.42x 横版硬缩");
                        Rect frameBox = GetCanvasTopLeftRect(canvasRt, pair.Frame);
                        AssertInsideCanvas(frameBox, spec.CanvasW, spec.CanvasH, pair.Name + tag);
                        Assert.That(frameBox.Overlaps(capRect), Is.False,
                            $"{pair.Name}{tag} 主框 {frameBox} 与小游戏胶囊 {capRect} 重叠");
                        AssertActiveButtonsInsideAndClearCapsule(canvasRt, pair.Frame, spec.CanvasW, spec.CanvasH, capRect, pair.Name + tag);
                    }

                    // 世界地图（上半屏等比绘景 + 下半屏 1.0x 原生抽屉 + 右上 1.0x 关闭钮）
                    var travelClose = (RectTransform)travelWin.Root.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "CloseCityTravel");
                    var travelDrawer = (RectTransform)travelWin.Root.GetComponentsInChildren<RectTransform>(true).First(t => t.name == "WorldTravelOptions");
                    Rect closeBox = GetCanvasTopLeftRect(canvasRt, travelClose);
                    Rect drawerBox = GetCanvasTopLeftRect(canvasRt, travelDrawer);
                    AssertInsideCanvas(closeBox, spec.CanvasW, spec.CanvasH, "CityTravel/Close" + tag);
                    AssertInsideCanvas(drawerBox, spec.CanvasW, spec.CanvasH, "CityTravel/Drawer" + tag);
                    Assert.That(closeBox.Overlaps(capRect), Is.False, $"CityTravel/Close{tag} collided with capsule {capRect}");
                    Assert.That(drawerBox.Overlaps(capRect), Is.False);
                }

                // ── 核验激励广告悬浮入口（RewardedAdSlot1HudBtn）竖屏不再飞出 x=2010 屏外 ──
                var prevNav = WorldHudNavigation.Instance;
                var prevAd = RewardedAdUiRoot.Instance;
                if (prevAd == null)
                {
                    var adHost = new GameObject("RewardedAdPortraitTest");
                    adHost.SetActive(false);
                    try
                    {
                        var adRoot = adHost.AddComponent<RewardedAdUiRoot>();
                        typeof(RewardedAdUiRoot).GetMethod("Awake", flags).Invoke(adRoot, null);
                        var slot1Btn = (Button)typeof(RewardedAdUiRoot).GetField("_slot1HudButton", flags).GetValue(adRoot);
                        var slot1Rt = (RectTransform)slot1Btn.transform;

                        typeof(RewardedAdUiRoot).GetMethod("ApplyHudViewportLayout", flags).Invoke(adRoot, new object[] { portraitSpecs[1].Snap });
                        Rect slot1Portrait = ToTopLeftRect(slot1Rt);
                        AssertInsidePortraitScreen(slot1Portrait, "RewardedAdSlot1HudBtn@Portrait");
                        Rect capLogical = UiSafeFrame.ComputeLogicalCapsuleRect(portraitSpecs[1].Snap);
                        Assert.That(slot1Portrait.Overlaps(capLogical), Is.False);

                        typeof(RewardedAdUiRoot).GetMethod("ApplyHudViewportLayout", flags).Invoke(adRoot, new object[] { landSnap });
                        Assert.That(slot1Rt.anchoredPosition.x, Is.EqualTo(2010f).Within(0.5f));
                        typeof(RewardedAdUiRoot).GetMethod("OnDestroy", flags)?.Invoke(adRoot, null);
                    }
                    finally
                    {
                        Object.DestroyImmediate(adHost);
                        if (WorldHudNavigation.Instance != null && WorldHudNavigation.Instance != prevNav)
                            Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
                    }
                }

                // ── 往返切回 1920×1080 纯净横屏：所有窗口 100% 恢复原始尺寸与零偏移 ──
                MiniGameViewportBridge.TestMiniGameHostOverride = null;
                MiniGameViewportBridge.TestInsetsProvider = null;
                ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Landscape);
                canvasRt.sizeDelta = new Vector2(1920f, 1080f);
                Canvas.ForceUpdateCanvases();

                rankWin.ApplyViewportLayout(landSnap);
                channelWin.ApplyViewportLayout(landSnap);
                merchantWin.ApplyViewportLayout(landSnap);
                scriptWin.ApplyViewportLayout(landSnap);
                travelWin.ApplyViewportLayout(landSnap);
                attrPanel.ApplyViewportLayout(landSnap);
                petPanel.ApplyViewportLayout(landSnap);
                teamWin.ApplyViewportLayout(landSnap);
                inviteWin.ApplyViewportLayout(landSnap);
                friendWin.ApplyViewportLayout(landSnap);
                commerce.ApplyViewportLayout(landSnap);
                Canvas.ForceUpdateCanvases();

                Assert.That(rankFrame.sizeDelta, Is.EqualTo(origRankSize));
                Assert.That(teamFrame.sizeDelta, Is.EqualTo(origTeamSize));
                Assert.That(attrPanel.Root.sizeDelta, Is.EqualTo(origAttrSize));
                Assert.That(petPanel.Root.sizeDelta, Is.EqualTo(origPetSize));
                Assert.That(commerceFrame.sizeDelta, Is.EqualTo(origCommerceSize));
                Assert.That(rankFrame.anchoredPosition, Is.EqualTo(Vector2.zero));
                Assert.That(teamFrame.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
                friendWin?.Dispose();
                commerce?.Dispose();
                Object.DestroyImmediate(attrOwnerGo);
                Object.DestroyImmediate(petOwnerGo);
                CurrentMapCatalog.ReloadDeliveries();
            }
        }

        private static GameObject CreateTestViewportCanvas(string name, float canvasW, float canvasH, out RectTransform designStretch)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.position = UnityEngine.Vector3.zero;
            rt.localScale = UnityEngine.Vector3.one;
            rt.sizeDelta = new Vector2(canvasW, canvasH);
            designStretch = QdaoUguiFactory.CreateStretch("WindowDesignRoot", go.transform, Vector4.zero);
            return go;
        }

        private static Rect GetCanvasTopLeftRect(RectTransform canvasRt, RectTransform target)
        {
            var c = new UnityEngine.Vector3[4];
            var t = new UnityEngine.Vector3[4];
            canvasRt.GetWorldCorners(c);
            target.GetWorldCorners(t);
            float sx = Mathf.Max(0.0001f, (c[2].x - c[1].x) / Mathf.Max(1f, canvasRt.rect.width));
            float sy = Mathf.Max(0.0001f, (c[1].y - c[0].y) / Mathf.Max(1f, canvasRt.rect.height));
            return new Rect(
                (t[1].x - c[1].x) / sx,
                (c[1].y - t[1].y) / sy,
                (t[2].x - t[1].x) / sx,
                (t[1].y - t[0].y) / sy);
        }

        private static void AssertInsideCanvas(Rect box, float canvasW, float canvasH, string label)
        {
            Assert.That(box.xMin >= -1.5f && box.xMax <= canvasW + 1.5f, Is.True,
                $"{label} escaped canvas X [0..{canvasW}]: {box}");
            Assert.That(box.yMin >= -1.5f && box.yMax <= canvasH + 1.5f, Is.True,
                $"{label} escaped canvas Y [0..{canvasH}]: {box}");
        }

        private static void AssertActiveButtonsInsideAndClearCapsule(
            RectTransform canvasRt,
            RectTransform scopeRoot,
            float canvasW,
            float canvasH,
            Rect capsuleRect,
            string scopeName)
        {
            foreach (var btn in scopeRoot.GetComponentsInChildren<Button>(false))
            {
                if (btn == null || !btn.gameObject.activeInHierarchy) continue;
                // 跳过处于 ScrollRect 裁剪视口内的溢出列表项（仅校验视口自身与非裁剪区按钮，或裁剪在视口内的可见项）
                var mask = btn.GetComponentInParent<RectMask2D>() != null
                    ? (Component)btn.GetComponentInParent<RectMask2D>()
                    : btn.GetComponentInParent<Mask>();
                if (mask != null && mask.transform.IsChildOf(scopeRoot))
                {
                    Rect maskBox = GetCanvasTopLeftRect(canvasRt, (RectTransform)mask.transform);
                    AssertInsideCanvas(maskBox, canvasW, canvasH, $"{scopeName}/Viewport({mask.name})");
                    Assert.That(maskBox.Overlaps(capsuleRect), Is.False,
                        $"{scopeName}/Viewport({mask.name}) {maskBox} overlapped capsule {capsuleRect}");
                    continue;
                }
                var rt = btn.transform as RectTransform;
                if (rt == null || rt.rect.width <= 1f || rt.rect.height <= 1f) continue;
                Rect box = GetCanvasTopLeftRect(canvasRt, rt);
                AssertInsideCanvas(box, canvasW, canvasH, $"{scopeName}/{btn.name}");
                if (capsuleRect.width > 0.5f)
                {
                    Assert.That(box.Overlaps(capsuleRect), Is.False,
                        $"{scopeName}/{btn.name} {box} overlapped mini-game capsule {capsuleRect}");
                }
            }
        }

        private static Rect ToTopLeftRect(RectTransform rt)
        {
            return new Rect(rt.anchoredPosition.x, -rt.anchoredPosition.y, rt.sizeDelta.x, rt.sizeDelta.y);
        }

        private static Rect OffsetChildRect(Rect parent, Rect child)
        {
            return new Rect(parent.x + child.x, parent.y + child.y, child.width, child.height);
        }

        private static void AssertInsidePortraitScreen(Rect box, string label)
        {
            Assert.That(box.xMin >= -0.5f && box.xMax <= BattlePortraitProfile.DesignWidth + 0.5f, Is.True,
                $"{label} escaped portrait X [0..1080]: {box}");
            Assert.That(box.yMin >= -0.5f && box.yMax <= BattlePortraitProfile.DesignHeight + 0.5f, Is.True,
                $"{label} escaped portrait Y [0..1920]: {box}");
        }
    }
}
