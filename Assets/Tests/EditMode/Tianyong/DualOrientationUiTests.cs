using System.Collections.Generic;
using MmorpgClient.Core;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.SpiritShop;
using MmorpgClient.UI.Viewport;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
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
    }
}
