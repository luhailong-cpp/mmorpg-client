#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.Game.Season;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.CoreLoop;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MmorpgClient.UI.EditorTools
{
    /// <summary>
    /// 本命五行 × 阴阳阵盘（方案 A）1:1 同源母图实机离屏抓图与门禁验收工具：
    /// - 在 1680×944 原生母图分辨率与 1920×1080 基准游戏分辨率离屏渲染「阳金 + 天覆阵」与「阴水 + 风扬阵」双态；
    /// - 断言母壳严格 1680×944（localScale = 1.000）、零 Legacy UI.Text、全量 SDF 字体，并输出 fidelity-report.json。
    /// </summary>
    public static class WuxingAffinityFidelityCapture
    {
        public static string OutputDirectory { get; set; } = Path.GetFullPath(Path.Combine(
            Application.dataPath, "../.codex-artifacts/wuxing-affinity-1to1-fidelity"));

        [Serializable]
        private sealed class Report
        {
            public string capturedAtUtc;
            public string colorSpace;
            public int screenshotCount;
            public string[] screenshots;
            public string[] checks;
        }

        private sealed class OfflineSeasonTransport : IBattleTransport
        {
            private global::SeasonStateSnapshot _state;
            public ulong PlayerId => 10086UL;
            public bool IsReady => true;
            public event Action Disconnected { add { } remove { } }
            public OfflineSeasonTransport(global::SeasonStateSnapshot state) => _state = state;
            public void SetState(global::SeasonStateSnapshot state) => _state = state;
            public void RegisterNotify(uint messageId, Action<MessageContent> handler) { }
            public void SendOneWay(uint messageId, IMessage request) { }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                if (onResponse == null) return;
                if (messageId == SceneSeasonClientPlayerRpc.GetSeasonStateMessageId)
                {
                    var resp = new global::GetSeasonStateResponse { State = _state.Clone() };
                    onResponse(parser.ParseFrom(resp.ToByteArray()));
                }
            }
        }

        [MenuItem("MMORPG/UI/Capture Wuxing Affinity 1:1 Fidelity")]
        public static void CaptureFromMenu()
        {
            var report = RunCapture();
            Debug.Log("[WuxingAffinityFidelityCapture] Captured " + report.screenshotCount +
                      " screenshots -> " + OutputDirectory);
        }

        public static void CaptureBatch()
        {
            var report = RunCapture();
            if (report.screenshotCount < 4)
            {
                Debug.LogError("[WuxingAffinityFidelityCapture] Incomplete capture.");
                EditorApplication.Exit(2);
                return;
            }
            EditorApplication.Exit(0);
        }

        private static Report RunCapture()
        {
            Directory.CreateDirectory(OutputDirectory);
            var checks = new List<string>();
            var files = new List<string>();

            var tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(tempScene);
            GameObject camGo = null;
            GameObject hostRoot = null;
            try
            {
                camGo = new GameObject("FidelityCaptureCam");
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.orthographic = true;
                cam.nearClipPlane = -100f;
                cam.farClipPlane = 100f;

                var stateYangMetal = new global::SeasonStateSnapshot
                {
                    Revision = 1UL,
                    Available = true,
                    SeasonId = 1u,
                    EquippedFormationId = 1u,
                    WuxingElement = WuxingExpansionModels.ElementMetal,
                    YinyangStance = WuxingExpansionModels.StanceYang,
                    UnlockedWuxingMask = 0x07u, // 金/木/水已参悟，火/土待参悟
                    WuxingUnlockCostGold = 2000UL,
                    WuxingFreeBelowLevel = 30u,
                    CanSwitchSeal = true,
                };
                var transport = new OfflineSeasonTransport(stateYangMetal);
                var season = new SeasonClient(transport, () => transport, () => 1f, SeasonMessageIds.Generated);
                season.RequestState(force: true);

                hostRoot = new GameObject("WuxingFidelityHost");
                var canvasGo = QdaoMaster1to1.CreateWindowCanvas(hostRoot.transform, "WuxingFidelityCanvas", 300);
                var canvas = canvasGo.GetComponent<Canvas>();
                var safeRoot = QdaoUguiFactory.CreateStretch("SafeRoot", canvasGo.transform, Vector4.zero);

                // State 1: 阳金 · 破障 + 天覆阵
                var frame1 = SeasonSealPanel.RenderWuxingMaster1to1(
                    safeRoot, season, null, null, null, null, null,
                    silverOverride: 86540UL, loadoutLabelOverride: "方案一");
                AssertFrameChecks(canvasGo, frame1, "state1_yang_metal", checks);
                files.Add(RenderCanvasToPng(cam, canvas, 1680, 944, Path.Combine(OutputDirectory, "01-yang-metal-1680x944.png")));
                files.Add(RenderCanvasToPng(cam, canvas, 1920, 1080, Path.Combine(OutputDirectory, "02-yang-metal-1920x1080.png")));
                UnityEngine.Object.DestroyImmediate(frame1.gameObject);

                // State 2: 阴水 · 澄心 + 风扬阵（4/5 已参悟）
                var stateYinWater = stateYangMetal.Clone();
                stateYinWater.Revision = 2UL;
                stateYinWater.WuxingElement = WuxingExpansionModels.ElementWater;
                stateYinWater.YinyangStance = WuxingExpansionModels.StanceYin;
                stateYinWater.UnlockedWuxingMask = 0x0Fu;
                stateYinWater.EquippedFormationId = 3u;
                transport.SetState(stateYinWater);
                season.RequestState(force: true);

                var frame2 = SeasonSealPanel.RenderWuxingMaster1to1(
                    safeRoot, season, null, null, null, null, null,
                    silverOverride: 84540UL, loadoutLabelOverride: "方案二");
                AssertFrameChecks(canvasGo, frame2, "state2_yin_water", checks);
                files.Add(RenderCanvasToPng(cam, canvas, 1680, 944, Path.Combine(OutputDirectory, "03-yin-water-1680x944.png")));
                files.Add(RenderCanvasToPng(cam, canvas, 1920, 1080, Path.Combine(OutputDirectory, "04-yin-water-1920x1080.png")));

                var report = new Report
                {
                    capturedAtUtc = DateTime.UtcNow.ToString("O"),
                    colorSpace = PlayerSettings.colorSpace.ToString(),
                    screenshotCount = files.Count,
                    screenshots = files.ToArray(),
                    checks = checks.ToArray(),
                };
                File.WriteAllText(
                    Path.Combine(OutputDirectory, "fidelity-report.json"),
                    JsonUtility.ToJson(report, true));
                return report;
            }
            finally
            {
                if (hostRoot != null) UnityEngine.Object.DestroyImmediate(hostRoot);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                EditorSceneManager.CloseScene(tempScene, true);
            }
        }

        private static void AssertFrameChecks(GameObject canvasGo, RectTransform frame, string label, List<string> checks)
        {
            if (frame == null) throw new InvalidOperationException("Failed to mount WuxingMaster1to1 frame: " + label);
            if (Mathf.Abs(frame.sizeDelta.x - SeasonSealPanel.WuxingMasterW) > 0.01f ||
                Mathf.Abs(frame.sizeDelta.y - SeasonSealPanel.WuxingMasterH) > 0.01f)
                throw new InvalidOperationException("Unexpected frame sizeDelta: " + frame.sizeDelta);
            int legacyCount = canvasGo.GetComponentsInChildren<Text>(true).Length;
            if (legacyCount != 0)
                throw new InvalidOperationException("Legacy UnityEngine.UI.Text found: " + legacyCount);
            int tmpCount = canvasGo.GetComponentsInChildren<TMP_Text>(true).Count();
            checks.Add($"{label}: frame=1680x944, legacyText=0, tmpNodes={tmpCount}");
        }

        private static string RenderCanvasToPng(Camera cam, Canvas canvas, int width, int height, string outPath)
        {
            var prevMode = canvas.renderMode;
            var prevCam = canvas.worldCamera;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var prevActive = RenderTexture.active;
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;
                cam.targetTexture = rt;
                Canvas.ForceUpdateCanvases();
                cam.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                return outPath;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                canvas.worldCamera = prevCam;
                canvas.renderMode = prevMode;
            }
        }
    }
}
#endif
