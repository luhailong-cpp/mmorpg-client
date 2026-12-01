#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Jianghu;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Jianghu;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MmorpgClient.UI.EditorTools
{
    /// <summary>
    /// 天墉生死擂 1:1 同源母图实机离屏抓图与门禁验收工具：
    /// - 以 1672×941 原生母图分辨率与 1920×1080 基准游戏分辨率离屏渲染「下达战书 / 江湖恩怨录 / 帮派恩怨墙 / 清风洗尘弹窗」全部 4 态；
    /// - 断言颜色空间为 Gamma、母壳严格 1672×941（scale = 1.000）、零 Legacy UI.Text、全量主楷体 SDF，并输出 fidelity-report.json。
    /// </summary>
    public static class JianghuDuelFidelityCapture
    {
        public static string OutputDirectory { get; set; } = Path.GetFullPath(Path.Combine(
            Application.dataPath, "../.codex-artifacts/jianghu-duel-1to1-fidelity"));

        [Serializable]
        private sealed class Report
        {
            public string capturedAtUtc;
            public string colorSpace;
            public int screenshotCount;
            public string[] screenshots;
            public string[] checks;
        }

        private sealed class OfflineJianghuTransport : IBattleTransport
        {
            private readonly Dictionary<uint, Action<MessageContent>> _notifies = new();
            public ulong PlayerId => 10086UL;
            public bool IsReady => true;
            public event Action Disconnected { add { } remove { } }
            public void RegisterNotify(uint messageId, Action<MessageContent> handler) => _notifies[messageId] = handler;
            public void SendOneWay(uint messageId, IMessage request) { }

            public void PushSampleInvites()
            {
                const ulong nowMs = 1790000000000UL;
                var inv1 = new global::Match.JianghuDuelInviteView
                {
                    DuelInviteId = 9001UL,
                    WritTier = global::Match.JianghuWritTier.GoldItem,
                    TeamSize = 3u,
                    State = global::Match.JianghuDuelInviteState.PendingTarget,
                    ChallengerCaptainId = 20001UL,
                    ChallengerCaptainName = "松风道长",
                    TargetCaptainId = PlayerId,
                    TargetCaptainName = "云游子",
                    ServerTimeMs = nowMs,
                    ConfirmDeadlineMs = nowMs + 42000UL,
                };
                inv1.ChallengerMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 20001UL, Name = "松风道长", Confirmed = true });
                inv1.ChallengerMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 20003UL, Name = "墨竹", Confirmed = true });
                inv1.ChallengerMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 20004UL, Name = "清溪", Confirmed = false });
                Push(MatchServiceRpc.NotifyJianghuDuelInviteMessageId, new global::Match.JianghuDuelInviteS2C { Invite = inv1 });

                var inv2 = new global::Match.JianghuDuelInviteView
                {
                    DuelInviteId = 9002UL,
                    WritTier = global::Match.JianghuWritTier.Silver,
                    TeamSize = 2u,
                    State = global::Match.JianghuDuelInviteState.AwaitingTargetTeam,
                    ChallengerCaptainId = 20005UL,
                    ChallengerCaptainName = "竹影",
                    TargetCaptainId = 20006UL,
                    TargetCaptainName = "凌霄",
                    ServerTimeMs = nowMs,
                    ConfirmDeadlineMs = nowMs + 19000UL,
                };
                inv2.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = 20006UL, Name = "凌霄", Confirmed = true });
                inv2.TargetMembers.Add(new global::Match.JianghuDuelMemberView { PlayerId = PlayerId, Name = "云游子", Confirmed = false });
                Push(MatchServiceRpc.NotifyJianghuDuelInviteMessageId, new global::Match.JianghuDuelInviteS2C { Invite = inv2 });
            }

            private void Push(uint messageId, IMessage payload)
            {
                if (_notifies.TryGetValue(messageId, out var handler))
                {
                    handler(new MessageContent
                    {
                        MessageId = messageId,
                        SerializedMessage = payload.ToByteString(),
                    });
                }
            }

            public void Call<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser,
                Action<TResp> onResponse, Action<string> onError) where TResp : IMessage<TResp>
            {
                if (onResponse == null) return;
                const ulong nowMs = 1790000000000UL;
                if (messageId == SceneJianghuClientPlayerRpc.GetJianghuProfileMessageId)
                {
                    var resp = new global::GetJianghuProfileResponse
                    {
                        Profile = new global::JianghuProfileView
                        {
                            ServerTimeMs = nowMs,
                            HasActiveDefeatMark = true,
                            DefeatMarkExpiresAtMs = nowMs + 1122000UL,
                            DefeatMarkWinnerId = 20002UL,
                            DefeatMarkWinnerName = "云游子",
                            SilverBalance = 86540UL,
                            GoldWritItemCount = 3u,
                            ClearCharmItemCount = 2u,
                            SilverWritCost = 500UL,
                            SilverClearCost = 1000UL,
                            DuelRefuseStrangers = false,
                        },
                    };
                    onResponse(parser.ParseFrom(resp.ToByteArray()));
                }
                else if (messageId == MatchServiceRpc.ListJianghuGrudgesMessageId)
                {
                    var resp = new global::Match.ListJianghuGrudgesResponse { ServerTimeMs = nowMs };
                    var g1 = new global::Match.JianghuGrudgeEntry
                    {
                        PeerPlayerId = 100861UL, PeerName = "清风散人", Wins = 7u, Losses = 3u, Draws = 1u,
                        WinStreak = 4u, PeerOnline = true,
                    };
                    g1.RecentLogs.Add(new global::Match.JianghuGrudgeBattleLogEntry
                    {
                        BattleId = 77001UL, WritTier = global::Match.JianghuWritTier.GoldItem, TeamSize = 3u,
                        OutcomeForSelf = 1u, TotalRounds = 6u,
                    });
                    resp.Grudges.Add(g1);

                    var g2 = new global::Match.JianghuGrudgeEntry
                    {
                        PeerPlayerId = 204719UL, PeerName = "云岫客", Wins = 3u, Losses = 5u, Draws = 2u,
                        LoseStreak = 2u, PeerOnline = false,
                    };
                    g2.RecentLogs.Add(new global::Match.JianghuGrudgeBattleLogEntry
                    {
                        BattleId = 77002UL, WritTier = global::Match.JianghuWritTier.Silver, TeamSize = 1u,
                        OutcomeForSelf = 2u, TotalRounds = 4u,
                    });
                    resp.Grudges.Add(g2);

                    var g3 = new global::Match.JianghuGrudgeEntry
                    {
                        PeerPlayerId = 600128UL, PeerName = "长风子", Wins = 4u, Losses = 4u, Draws = 3u,
                        PeerOnline = true,
                    };
                    g3.RecentLogs.Add(new global::Match.JianghuGrudgeBattleLogEntry
                    {
                        BattleId = 77003UL, WritTier = global::Match.JianghuWritTier.Silver, TeamSize = 3u,
                        OutcomeForSelf = 3u, TotalRounds = 8u,
                    });
                    resp.Grudges.Add(g3);
                    onResponse(parser.ParseFrom(resp.ToByteArray()));
                }
                else if (messageId == GuildServiceRpc.GetGuildJianghuGrudgeWallMessageId)
                {
                    var resp = new global::Guildpb.GetGuildJianghuGrudgeWallResponse { GuildId = 501UL };
                    resp.Rivals.Add(new global::Guildpb.GuildJianghuRivalSummaryView { RivalGuildId = 601UL, RivalGuildName = "苍梧盟", Wins = 12u, Losses = 7u, Draws = 2u });
                    resp.Rivals.Add(new global::Guildpb.GuildJianghuRivalSummaryView { RivalGuildId = 602UL, RivalGuildName = "归云阁", Wins = 8u, Losses = 8u, Draws = 4u });
                    resp.Rivals.Add(new global::Guildpb.GuildJianghuRivalSummaryView { RivalGuildId = 603UL, RivalGuildName = "玄鹤堂", Wins = 5u, Losses = 9u, Draws = 1u });

                    resp.RecentRecords.Add(new global::Guildpb.GuildJianghuGrudgeRecordView { BattleId = 88001UL, OutcomeForGuild = 1u, RivalGuildId = 601UL, RivalGuildName = "苍梧盟", WritTier = (uint)global::Match.JianghuWritTier.GoldItem, TeamSize = 3u, OurCaptainName = "清风道长", RivalCaptainName = "苍梧子", TotalRounds = 6u });
                    resp.RecentRecords.Add(new global::Guildpb.GuildJianghuGrudgeRecordView { BattleId = 88002UL, OutcomeForGuild = 2u, RivalGuildId = 602UL, RivalGuildName = "归云阁", WritTier = (uint)global::Match.JianghuWritTier.Silver, TeamSize = 1u, OurCaptainName = "灵溪", RivalCaptainName = "归云客", TotalRounds = 4u });
                    resp.RecentRecords.Add(new global::Guildpb.GuildJianghuGrudgeRecordView { BattleId = 88003UL, OutcomeForGuild = 3u, RivalGuildId = 603UL, RivalGuildName = "玄鹤堂", WritTier = (uint)global::Match.JianghuWritTier.GoldItem, TeamSize = 3u, OurCaptainName = "长风", RivalCaptainName = "玄鹤子", TotalRounds = 8u });
                    onResponse(parser.ParseFrom(resp.ToByteArray()));
                }
            }
        }

        [MenuItem("MMORPG/UI/Capture JianghuDuel 1:1 Fidelity")]
        public static void CaptureAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("JianghuDuelFidelityCapture requires Edit Mode.");
            if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene("Assets/Scenes/Bootstrap.unity", OpenSceneMode.Single);

            Directory.CreateDirectory(OutputDirectory);
            var checks = new List<string>();
            var captured = new List<string>();

            Require(QualitySettings.activeColorSpace == ColorSpace.Gamma,
                "Expected Gamma ColorSpace (0), got " + QualitySettings.activeColorSpace);
            checks.Add("PASS: QualitySettings.activeColorSpace == Gamma");

            // 1. 原始母图 1672×941 1:1 零缩放抓图（可直接与 01~04-approved.png 逐像素叠图验收）
            CaptureAtResolution(1672, 941, checks, captured);
            // 2. 1920×1080 标准发布分辨率 1:1 抓图
            CaptureAtResolution(1920, 1080, checks, captured);

            var report = new Report
            {
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                colorSpace = QualitySettings.activeColorSpace.ToString(),
                screenshotCount = captured.Count,
                screenshots = captured.ToArray(),
                checks = checks.ToArray(),
            };
            File.WriteAllText(Path.Combine(OutputDirectory, "fidelity-report.json"), JsonUtility.ToJson(report, true));
            Debug.Log("JIANGHU_DUEL_1TO1_FIDELITY_PASSED|" + captured.Count + "|" + OutputDirectory);
        }

        private static void CaptureAtResolution(int width, int height, List<string> checks, List<string> captured)
        {
            var previousScene = SceneManager.GetActiveScene();
            var previousTarget = RenderTexture.active;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            RenderTexture rt = null;
            Texture2D tex = null;
            JianghuDuelWindow window = null;
            JianghuClient client = null;
            bool tweenStarted = false;

            try
            {
                SceneManager.SetActiveScene(scene);
                var cam = new GameObject("JianghuFidelityCamera").AddComponent<Camera>();
                cam.enabled = false;
                cam.transform.position = new UnityEngine.Vector3(0f, 0f, -10f);
                cam.orthographic = true;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 100f;
                cam.cullingMask = 1 << 31;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = width == 1672 ? new Color(0f, 0f, 0f, 0f) : QdaoUguiTheme.Letterbox;

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                cam.targetTexture = rt;
                tex = new Texture2D(width, height, TextureFormat.ARGB32, false, false);

                RealtimeTween.BeginEditorCapture();
                tweenStarted = true;

                var canvasGo = new GameObject("JianghuFidelityCanvas", typeof(RectTransform),
                    typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 2f;
                canvas.pixelPerfect = true;

                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
                scaler.referencePixelsPerUnit = 100f;

                var transport = new OfflineJianghuTransport();
                float clock = 100f;
                client = new JianghuClient(transport, () => transport, () => clock);
                window = new JianghuDuelWindow(canvasGo.transform, _ => { }, _ => { });
                window.Bind(client);
                transport.PushSampleInvites();
                window.Show(JianghuWindowTab.Challenge);

                void Prepare()
                {
                    foreach (var go in scene.GetRootGameObjects())
                    {
                        foreach (var child in go.GetComponentsInChildren<UnityEngine.Transform>(true))
                            child.gameObject.layer = 31;
                        foreach (var c in go.GetComponentsInChildren<Canvas>(true))
                        {
                            c.renderMode = RenderMode.ScreenSpaceCamera;
                            c.worldCamera = cam;
                            c.planeDistance = 2f;
                        }
                    }
                    Canvas.ForceUpdateCanvases();
                    foreach (var label in canvasGo.GetComponentsInChildren<TMP_Text>(true))
                        label.ForceMeshUpdate(true, true);
                    Canvas.ForceUpdateCanvases();
                }

                void Audit(string tag)
                {
                    Require(Mathf.Approximately(window.Frame.rect.width, JianghuDuelWindow.MasterWidth) &&
                            Mathf.Approximately(window.Frame.rect.height, JianghuDuelWindow.MasterHeight),
                        $"{tag}: Frame expected 1672x941, got {window.Frame.rect.width}x{window.Frame.rect.height}");
                    Require(Mathf.Approximately(window.Frame.localScale.x, 1f) && Mathf.Approximately(window.Frame.localScale.y, 1f),
                        $"{tag}: Frame scale expected 1.000, got {window.Frame.localScale}");
                    Require(window.Root.GetComponentsInChildren<Text>(true).Length == 0,
                        $"{tag}: Legacy UnityEngine.UI.Text found inside JianghuDuelWindow");
                    var labels = window.Root.GetComponentsInChildren<TMP_Text>(false);
                    foreach (var l in labels)
                    {
                        Require(QdaoUguiTheme.IsPrimaryCalligraphyFont(l.font),
                            $"{tag}: Non-calligraphy TMP font on {l.name}: {l.font?.name}");
                    }
                    checks.Add($"PASS: [{width}x{height}] {tag} — master=1672x941 (scale=1.000), legacyText=0, tmpLabels={labels.Length}");
                }

                void Shoot(string prefix)
                {
                    RealtimeTween.AdvanceEditorCapture(1f);
                    Prepare();
                    Audit(prefix);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
                    tex.Apply(false, false);
                    string outPath = Path.Combine(OutputDirectory, $"{prefix}_{width}x{height}.png");
                    File.WriteAllBytes(outPath, tex.EncodeToPNG());
                    captured.Add(outPath);
                }

                void ClickButton(string name)
                {
                    var btn = window.Root.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
                    btn.onClick.Invoke();
                }

                Shoot("01-challenge");

                ClickButton("JianghuTab_1");
                Shoot("02-grudges");

                ClickButton("JianghuTab_2");
                Shoot("03-guild-wall");

                ClickButton("JianghuTab_0");
                ClickButton("JianghuOpenClearModal");
                Shoot("04-clear-modal");
            }
            finally
            {
                if (tweenStarted) RealtimeTween.EndEditorCapture();
                window?.Dispose();
                client?.Dispose();
                RenderTexture.active = previousTarget;
                if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
                if (previousScene.IsValid()) SceneManager.SetActiveScene(previousScene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
#endif
