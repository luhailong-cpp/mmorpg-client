#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.SpiritShop;
using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 横竖双版 UI 自动化截屏验收工具（支持 batchmode 无人值守运行）：
/// 输出 1080×1920 标准竖屏、1170×2532 模拟刘海+微信胶囊竖屏与 1920×1080 横屏对照实机渲染截图。
/// </summary>
public static class DualOrientationUiVerification
{
    public static string OutputDirectory { get; set; } = Path.GetFullPath(Path.Combine(
        Application.dataPath, "../.codex-artifacts/dual-orientation-v1-20261203"));

    [MenuItem("MMORPG/UI/Capture dual orientation UI verification")]
    public static void CaptureAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Dual orientation capture requires Edit Mode.");

        Directory.CreateDirectory(OutputDirectory);
        var screenshots = new List<string>();
        try
        {
            CaptureSettingsAndShop(1080, 1920, UiOrientationMode.Portrait, simulateCapsule: false, "01-portrait-1080x1920", screenshots);
            CaptureSettingsAndShop(1170, 2532, UiOrientationMode.Portrait, simulateCapsule: true, "02-portrait-notch-capsule-1170x2532", screenshots);
            CaptureSettingsAndShop(1920, 1080, UiOrientationMode.Landscape, simulateCapsule: false, "03-landscape-1920x1080", screenshots);
            CapturePortraitBattlePreview(1080, 1920, "04-portrait-battle-1080x1920", screenshots);
            Debug.Log("DUAL_ORIENTATION_VERIFICATION_PASS|" + screenshots.Count + " captures|" + OutputDirectory);
        }
        finally
        {
            ViewportProfileService.ResetForTests();
            MiniGameViewportBridge.TestMiniGameHostOverride = null;
            MiniGameViewportBridge.TestInsetsProvider = null;
        }
    }

    private static void CaptureSettingsAndShop(int width, int height, UiOrientationMode mode, bool simulateCapsule, string prefix, List<string> screenshots)
    {
        ViewportProfileService.ResetForTests();
        MiniGameViewportBridge.TestMiniGameHostOverride = simulateCapsule ? (bool?)true : null;
        if (simulateCapsule)
        {
            var safe = new Rect(0f, 102f, width, height - 141f - 102f);
            var capsule = new Rect(width - 282f, height - 246f, 261f, 96f);
            MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(true, width, height, safe, capsule);
        }
        else
        {
            MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(true, width, height, new Rect(0f, 0f, width, height), Rect.zero);
        }
        ViewportProfileService.SetEditorPreviewOverride(mode);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("CaptureCamera", typeof(Camera));
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.11f, 0.21f, 0.19f, 1f);
        cam.orthographic = true;

        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);

        try
        {
            // 1. 城内游戏设置窗口（横屏 ArenaScroll / 竖屏 PortraitDialogCompact）
            var settingsGo = new GameObject("[CitySettingsCapture]");
            var settings = settingsGo.AddComponent<CitySettingsUiRoot>();
            settings.ShowPanel();
            BindAllCanvasesToCamera(scene, cam);
            RenderToPng(cam, rt, tex, Path.Combine(OutputDirectory, prefix + "_settings.png"), screenshots);
            settings.HidePanel();
            UnityEngine.Object.DestroyImmediate(settingsGo);

            // 2. 灵石百宝阁（横屏 ShopTreasure / 竖屏 PortraitShopTreasure）
            var shopCanvasGo = new GameObject("SpiritShopCaptureCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var shopCanvas = shopCanvasGo.GetComponent<Canvas>();
            shopCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            shopCanvas.worldCamera = cam;
            shopCanvas.planeDistance = 10f;
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", shopCanvasGo.transform,
                mode == UiOrientationMode.Portrait ? 1080f : 2560f,
                mode == UiOrientationMode.Portrait ? 1920f : 1080f);
            UiViewportHost.Attach(shopCanvasGo, design, UiViewportLayoutKind.NativeDual);
            var shop = new SpiritShopWindow(design, portraitMode: mode == UiOrientationMode.Portrait);
            shop.Show();
            RenderToPng(cam, rt, tex, Path.Combine(OutputDirectory, prefix + "_spiritshop.png"), screenshots);
            shop.Dispose();
            UnityEngine.Object.DestroyImmediate(shopCanvasGo);
        }
        finally
        {
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }

    private static void CapturePortraitBattlePreview(int width, int height, string prefix, List<string> screenshots)
    {
        ViewportProfileService.ResetForTests();
        MiniGameViewportBridge.TestInsetsProvider = () => new MiniGameViewportInsets(true, width, height, new Rect(0f, 0f, width, height), Rect.zero);
        ViewportProfileService.SetEditorPreviewOverride(UiOrientationMode.Portrait);

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("BattleCaptureCamera", typeof(Camera));
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = QdaoUguiTheme.Letterbox;
        cam.orthographic = true;

        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);

        var canvasGo = new GameObject("BattlePortraitPreviewCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = 10f;
        var design = QdaoUguiFactory.CreateCenteredRect("BattleRoot", canvasGo.transform,
            BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
        UiViewportHost.Attach(canvasGo, design, UiViewportLayoutKind.NativeDual);

        try
        {
            var arena = BattleUiStyle.ResolveArenaBackground();
            if (arena != null)
            {
                float fillW = BattlePortraitProfile.DesignHeight * (QdaoUguiTheme.DesignWidth / QdaoUguiTheme.DesignHeight);
                var bg = QdaoUguiFactory.CreateImage("ArenaBg", design,
                    (BattlePortraitProfile.DesignWidth - fillW) * 0.5f, 0f, fillW, BattlePortraitProfile.DesignHeight, arena);
                bg.preserveAspect = true;
            }
            BattleUiWidgets.CreateStretchPanel("Shade", design, BattleUiStyle.BattleBackdropShade);

            // 绘制 10v10 上敌下我阵位标记 + 底部 4+3 拇指指令栏
            for (int slot = 0; slot < BattleStage.SlotsPerTeam; slot++)
            {
                DrawSlotMarker(design, BattlePortraitProfile.GetSlotPlacement(false, slot).position, "敌" + slot, new Color(0.75f, 0.24f, 0.20f, 0.92f));
                DrawSlotMarker(design, BattlePortraitProfile.GetSlotPlacement(true, slot).position, "我" + slot, new Color(0.16f, 0.56f, 0.42f, 0.92f));
            }
            var ring = new BattleCommandRing(design, null, null);
            ring.ApplyOrientationLayout(true);
            ring.SetState(canAct: true, canFlee: true, autoInteractable: true, autoOn: false, canCapture: true);

            RenderToPng(cam, rt, tex, Path.Combine(OutputDirectory, prefix + ".png"), screenshots);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(canvasGo);
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }

    private static void DrawSlotMarker(RectTransform parent, Vector2 foot, string label, Color color)
    {
        var box = BattleUiWidgets.CreatePanel("Slot_" + label, parent, foot.x - 56f, foot.y - 110f, 112f, 110f, color, false);
        var txt = QdaoUguiFactory.CreateText("Label", box.transform, 0f, 0f, 112f, 110f, label, 28f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);
        txt.fontStyle = FontStyles.Bold;
    }

    private static void BindAllCanvasesToCamera(Scene scene, Camera cam)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var c in root.GetComponentsInChildren<Canvas>(true))
            {
                if (!c.isRootCanvas) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 10f;
            }
        }
    }

    private static void RenderToPng(Camera cam, RenderTexture rt, Texture2D tex, string outputPath, List<string> screenshots)
    {
        Canvas.ForceUpdateCanvases();
        var prev = RenderTexture.active;
        try
        {
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            tex.Apply(false, false);
            File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            screenshots.Add(Path.GetFileName(outputPath));
        }
        finally
        {
            RenderTexture.active = prev;
        }
    }
}
#endif
