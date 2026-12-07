using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MmorpgClient.Editor
{
    /// <summary>
    /// 组队实时语音出包合规门禁（对齐 docs/design/team-voice-channel.md §1.3 &amp; §4）：
    /// 1. 未定义 MMORPG_ENABLE_LIVEKIT_SDK（首审默认纯无实时语音 SDK 包）时，扫描导出的 iOS / Android 工程，
    ///    若意外残留 NSMicrophoneUsageDescription / LiveKit / android.permission.RECORD_AUDIO，
    ///    立即中断出包并报 BuildFailedException，避免无对应入口却声明麦克风权限触发商店拒审；
    /// 2. 显式开启 MMORPG_ENABLE_LIVEKIT_SDK 时，强制核验 iOS Info.plist 已配置非空 NSMicrophoneUsageDescription，
    ///    Android 清单已声明 android.permission.RECORD_AUDIO，杜绝缺隐私文案崩溃或拒审。
    /// </summary>
    public sealed class TeamVoiceBuildGuard : IPostprocessBuildWithReport
    {
        public int callbackOrder => 205;

        private static readonly string[] ForbiddenIosTokens =
        {
            "NSMicrophoneUsageDescription",
            "LiveKit",
            "liblivekit_ffi",
        };

        private static readonly string[] ForbiddenAndroidTokens =
        {
            "android.permission.RECORD_AUDIO",
            "io.livekit",
            "liblivekit_ffi",
        };

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null) return;
            var target = report.summary.platform;
            string outputPath = report.summary.outputPath;
            if (string.IsNullOrEmpty(outputPath)) return;

            bool voiceSdkEnabled = IsNativeLiveKitEnabled();
            if (target == BuildTarget.iOS)
            {
                VerifyIosBuild(outputPath, voiceSdkEnabled);
            }
            else if (target == BuildTarget.Android)
            {
                VerifyAndroidBuild(outputPath, voiceSdkEnabled);
            }
        }

        private static bool IsNativeLiveKitEnabled()
        {
#if MMORPG_ENABLE_LIVEKIT_SDK
            return true;
#else
            return false;
#endif
        }

        private static void VerifyIosBuild(string outputPath, bool voiceSdkEnabled)
        {
            string plistPath = Path.Combine(outputPath, "Info.plist");
            string pbxPath = Path.Combine(outputPath, "Unity-iPhone.xcodeproj", "project.pbxproj");
            string plist = File.Exists(plistPath) ? File.ReadAllText(plistPath) : string.Empty;
            string pbx = File.Exists(pbxPath) ? File.ReadAllText(pbxPath) : string.Empty;

            if (!voiceSdkEnabled)
            {
                foreach (string token in ForbiddenIosTokens)
                {
                    if (plist.IndexOf(token, StringComparison.Ordinal) >= 0
                        || pbx.IndexOf(token, StringComparison.Ordinal) >= 0)
                    {
                        throw new BuildFailedException(
                            $"[TeamVoiceBuildGuard] MMORPG_ENABLE_LIVEKIT_SDK is disabled, "
                            + $"but iOS build contains unexpected voice/mic token: '{token}'.");
                    }
                }
                Debug.Log("[TeamVoiceBuildGuard] iOS build verified: zero unexpected LiveKit/microphone leakage.");
                return;
            }

            if (plist.IndexOf("NSMicrophoneUsageDescription", StringComparison.Ordinal) < 0)
            {
                throw new BuildFailedException(
                    "[TeamVoiceBuildGuard] MMORPG_ENABLE_LIVEKIT_SDK is enabled for iOS, "
                    + "but Info.plist is missing NSMicrophoneUsageDescription.");
            }
        }

        private static void VerifyAndroidBuild(string outputPath, bool voiceSdkEnabled)
        {
            if (!Directory.Exists(outputPath)) return;
            var manifests = Directory.GetFiles(outputPath, "AndroidManifest.xml", SearchOption.AllDirectories);

            if (!voiceSdkEnabled)
            {
                foreach (string file in manifests)
                {
                    string content = File.ReadAllText(file);
                    foreach (string token in ForbiddenAndroidTokens)
                    {
                        if (content.IndexOf(token, StringComparison.Ordinal) >= 0)
                        {
                            throw new BuildFailedException(
                                $"[TeamVoiceBuildGuard] MMORPG_ENABLE_LIVEKIT_SDK is disabled, "
                                + $"but Android manifest '{file}' contains unexpected voice token '{token}'.");
                        }
                    }
                }
                Debug.Log("[TeamVoiceBuildGuard] Android build verified: zero unexpected LiveKit/RECORD_AUDIO leakage.");
                return;
            }

            bool hasRecordAudio = false;
            foreach (string file in manifests)
            {
                if (File.ReadAllText(file).IndexOf("android.permission.RECORD_AUDIO", StringComparison.Ordinal) >= 0)
                {
                    hasRecordAudio = true;
                    break;
                }
            }
            if (!hasRecordAudio)
            {
                throw new BuildFailedException(
                    "[TeamVoiceBuildGuard] MMORPG_ENABLE_LIVEKIT_SDK is enabled for Android, "
                    + "but no AndroidManifest.xml declares android.permission.RECORD_AUDIO.");
            }
        }
    }
}
