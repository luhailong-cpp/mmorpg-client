namespace MmorpgClient.UI.Viewport
{
    /// <summary>客户端当前生效的物理/逻辑界面方向形态。</summary>
    public enum UiOrientationMode
    {
        Landscape = 0,
        Portrait = 1
    }

    /// <summary>设置页发起方向切换时的同步结论。</summary>
    public enum OrientationSwitchResult
    {
        Unchanged = 0,
        Applied = 1,
        DeferredUntilIdle = 2,
        BlockedByMiniGameHost = 3
    }

    /// <summary>画布视口适配策略种类。</summary>
    public enum UiViewportLayoutKind
    {
        /// <summary>双版原生画布：横屏 2560×1080 Expand，竖屏 1080×1920 MatchWidthOrHeight。</summary>
        NativeDual = 0,
        /// <summary>兼容既有 2560×1080 窗口：横屏零改动，竖屏自动按安全区居中适配并避让刘海与小游戏胶囊。</summary>
        PortraitFitWrapper = 1,
        /// <summary>由外部布局器自管 CanvasScaler（如 WorldHudLayout 逐像素缩放），仅接收快照变更回调。</summary>
        ExternalManaged = 2
    }

    /// <summary>横竖双版 UI 与大世界相机共用的权威基准常量（单位显式标注）。</summary>
    public static class UiViewportConstants
    {
        public const float LandscapeDesignWidthPx = 2560f;
        public const float LandscapeDesignHeightPx = 1080f;
        public const float LandscapeHudBaseWidthPx = 1920f;
        public const float LandscapeHudBaseHeightPx = 1080f;

        public const float PortraitDesignWidthPx = 1080f;
        public const float PortraitDesignHeightPx = 1920f;
        public const float PortraitReferenceAspect = PortraitDesignWidthPx / PortraitDesignHeightPx; // 0.5625

        /// <summary>竖屏 1080 逻辑宽下对应 Apple HIG ≥ 44pt 的最小触控热区像素。</summary>
        public const float PortraitMinTouchTargetPx = 88f;

        /// <summary>切屏过渡宣纸幕布时长（毫秒）。</summary>
        public const float OrientationTransitionDurationMs = 200f;

        /// <summary>大世界横屏基准纵横比（16:9）与竖屏水平视野保留系数。</summary>
        public const float LandscapeBaselineAspect = 16f / 9f;
        public const float PortraitCameraHorizontalRetention = 0.62f;
        public const float MinCameraAspectClamp = 0.42f;
    }
}
