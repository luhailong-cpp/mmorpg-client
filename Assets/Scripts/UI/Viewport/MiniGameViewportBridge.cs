using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Scripting;

namespace MmorpgClient.UI.Viewport
{
    /// <summary>小游戏宿主真实窗口尺寸、安全区与右上原生胶囊像素矩形（Unity 左下原点）。</summary>
    public readonly struct MiniGameViewportInsets
    {
        public readonly bool Valid;
        public readonly int ScreenWidthPx;
        public readonly int ScreenHeightPx;
        public readonly Rect SafeAreaPx;
        public readonly Rect CapsulePx;

        public MiniGameViewportInsets(bool valid, int screenWidthPx, int screenHeightPx, Rect safeAreaPx, Rect capsulePx)
        {
            Valid = valid;
            ScreenWidthPx = screenWidthPx;
            ScreenHeightPx = screenHeightPx;
            SafeAreaPx = safeAreaPx;
            CapsulePx = capsulePx;
        }
    }

    /// <summary>
    /// 微信/抖音小游戏视口与右上角胶囊桥接（遵循先判 tt 再判 wx 的宿主检测顺序，零托管堆分配）。
    /// 非 WebGL 平台安全回落为空结果，同时暴露单测注入钩子用于 EditMode 确定性回归。
    /// </summary>
    [Preserve]
    public static class MiniGameViewportBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern int MmorpgMiniGameHost();

        [DllImport("__Internal")]
        private static extern int MmorpgMiniGameGetViewportInsets(float[] outValues);

        private static readonly float[] ScratchBuffer = new float[11];
#endif

        /// <summary>仅限 EditMode / QA 测试覆盖：模拟小游戏宿主类型（null=使用真实环境，true=模拟小游戏，false=非小游戏）。</summary>
        public static bool? TestMiniGameHostOverride { get; set; }

        /// <summary>仅限 EditMode / QA 测试覆盖：模拟小游戏窗口安全区与右上胶囊矩形。</summary>
        public static Func<MiniGameViewportInsets?> TestInsetsProvider { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            TestMiniGameHostOverride = null;
            TestInsetsProvider = null;
        }

        public static bool IsMiniGameHost
        {
            get
            {
                if (TestMiniGameHostOverride.HasValue) return TestMiniGameHostOverride.Value;
#if UNITY_WEBGL && !UNITY_EDITOR
                try { return MmorpgMiniGameHost() != 0; }
                catch { return false; }
#else
                return false;
#endif
            }
        }

        /// <summary>小游戏构建构型锁定的方向（由构建宏 MMORPG_MINIGAME_PORTRAIT 决定，默认横屏）。</summary>
        public static UiOrientationMode MiniGameBuildLockedMode
        {
            get
            {
#if MMORPG_MINIGAME_PORTRAIT
                return UiOrientationMode.Portrait;
#else
                return UiOrientationMode.Landscape;
#endif
            }
        }

        public static bool TryGetViewportInsets(out MiniGameViewportInsets insets)
        {
            if (TestInsetsProvider != null)
            {
                var mocked = TestInsetsProvider();
                if (mocked.HasValue && mocked.Value.Valid)
                {
                    insets = mocked.Value;
                    return true;
                }
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                if (MmorpgMiniGameHost() != 0 && MmorpgMiniGameGetViewportInsets(ScratchBuffer) != 0 && ScratchBuffer[0] > 0.5f)
                {
                    int w = Mathf.Max(1, Mathf.RoundToInt(ScratchBuffer[1]));
                    int h = Mathf.Max(1, Mathf.RoundToInt(ScratchBuffer[2]));
                    var safe = new Rect(ScratchBuffer[3], ScratchBuffer[4], ScratchBuffer[5], ScratchBuffer[6]);
                    var cap = new Rect(ScratchBuffer[7], ScratchBuffer[8], ScratchBuffer[9], ScratchBuffer[10]);
                    insets = new MiniGameViewportInsets(true, w, h, safe, cap);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MiniGameViewportBridge] Failed to query host viewport insets: " + ex.Message);
            }
#endif
            insets = default;
            return false;
        }
    }
}
