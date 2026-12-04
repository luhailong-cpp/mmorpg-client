using System;
using MmorpgClient.Core;
using UnityEngine;

namespace MmorpgClient.UI.Viewport
{
    /// <summary>
    /// 跨模块只读不可变视口快照（遵循 Actor 不可变消息边界）。
    /// 所有坐标单位显式区分物理像素（Px）与当前画布逻辑设计像素（DesignPx）。
    /// </summary>
    public readonly struct ViewportSnapshot : IEquatable<ViewportSnapshot>
    {
        public readonly UiOrientationMode Mode;
        public readonly UiOrientationPreference Preference;
        public readonly int ScreenWidthPx;
        public readonly int ScreenHeightPx;
        public readonly Rect SafeAreaPx;
        public readonly Rect MinigameCapsulePx;
        public readonly float DesignWidthPx;
        public readonly float DesignHeightPx;
        public readonly float LogicalSafeLeftInsetPx;
        public readonly float LogicalSafeRightInsetPx;
        public readonly float LogicalSafeTopInsetPx;
        public readonly float LogicalSafeBottomInsetPx;
        public readonly float LogicalCapsuleWidthFromRightPx;
        public readonly float LogicalCapsuleBottomFromTopPx;
        public readonly bool CanUserSwitchOrientation;
        public readonly bool IsHostLockedOrientation;
        public readonly int Generation;

        public bool IsPortrait => Mode == UiOrientationMode.Portrait;
        public bool IsLandscape => Mode == UiOrientationMode.Landscape;
        public float ScreenAspect => ScreenHeightPx > 0 ? (float)ScreenWidthPx / ScreenHeightPx : UiViewportConstants.LandscapeBaselineAspect;
        public bool HasMinigameCapsule => MinigameCapsulePx.width > 0.5f && MinigameCapsulePx.height > 0.5f;

        /// <summary>左上原点逻辑安全矩形（基于当前 DesignWidthPx × DesignHeightPx）。</summary>
        public Rect LogicalSafeRect => new Rect(
            LogicalSafeLeftInsetPx,
            LogicalSafeTopInsetPx,
            Mathf.Max(1f, DesignWidthPx - LogicalSafeLeftInsetPx - LogicalSafeRightInsetPx),
            Mathf.Max(1f, DesignHeightPx - LogicalSafeTopInsetPx - LogicalSafeBottomInsetPx));

        public ViewportSnapshot(
            UiOrientationMode mode,
            UiOrientationPreference preference,
            int screenWidthPx,
            int screenHeightPx,
            Rect safeAreaPx,
            Rect minigameCapsulePx,
            float designWidthPx,
            float designHeightPx,
            float logicalSafeLeftInsetPx,
            float logicalSafeRightInsetPx,
            float logicalSafeTopInsetPx,
            float logicalSafeBottomInsetPx,
            float logicalCapsuleWidthFromRightPx,
            float logicalCapsuleBottomFromTopPx,
            bool canUserSwitchOrientation,
            bool isHostLockedOrientation,
            int generation)
        {
            Mode = mode;
            Preference = preference;
            ScreenWidthPx = screenWidthPx;
            ScreenHeightPx = screenHeightPx;
            SafeAreaPx = safeAreaPx;
            MinigameCapsulePx = minigameCapsulePx;
            DesignWidthPx = designWidthPx;
            DesignHeightPx = designHeightPx;
            LogicalSafeLeftInsetPx = logicalSafeLeftInsetPx;
            LogicalSafeRightInsetPx = logicalSafeRightInsetPx;
            LogicalSafeTopInsetPx = logicalSafeTopInsetPx;
            LogicalSafeBottomInsetPx = logicalSafeBottomInsetPx;
            LogicalCapsuleWidthFromRightPx = logicalCapsuleWidthFromRightPx;
            LogicalCapsuleBottomFromTopPx = logicalCapsuleBottomFromTopPx;
            CanUserSwitchOrientation = canUserSwitchOrientation;
            IsHostLockedOrientation = isHostLockedOrientation;
            Generation = generation;
        }

        /// <summary>纯函数构造视口快照，供运行期服务与 EditMode 单测共用。</summary>
        public static ViewportSnapshot Create(
            UiOrientationMode mode,
            UiOrientationPreference preference,
            int screenWidthPx,
            int screenHeightPx,
            Rect safeAreaPx,
            Rect minigameCapsulePx,
            bool canUserSwitchOrientation,
            bool isHostLockedOrientation,
            int generation)
        {
            int w = Mathf.Max(1, screenWidthPx);
            int h = Mathf.Max(1, screenHeightPx);
            Rect full = new Rect(0f, 0f, w, h);

            Rect clampedSafe = (safeAreaPx.width > 0f && safeAreaPx.height > 0f)
                ? Rect.MinMaxRect(
                    Mathf.Clamp(safeAreaPx.xMin, 0f, w),
                    Mathf.Clamp(safeAreaPx.yMin, 0f, h),
                    Mathf.Clamp(safeAreaPx.xMax, 0f, w),
                    Mathf.Clamp(safeAreaPx.yMax, 0f, h))
                : full;
            if (clampedSafe.width < 1f || clampedSafe.height < 1f)
                clampedSafe = full;

            Rect clampedCap = (minigameCapsulePx.width > 0.5f && minigameCapsulePx.height > 0.5f)
                ? Rect.MinMaxRect(
                    Mathf.Clamp(minigameCapsulePx.xMin, 0f, w),
                    Mathf.Clamp(minigameCapsulePx.yMin, 0f, h),
                    Mathf.Clamp(minigameCapsulePx.xMax, 0f, w),
                    Mathf.Clamp(minigameCapsulePx.yMax, 0f, h))
                : Rect.zero;

            float designW = mode == UiOrientationMode.Portrait
                ? UiViewportConstants.PortraitDesignWidthPx
                : UiViewportConstants.LandscapeDesignWidthPx;
            float designH = mode == UiOrientationMode.Portrait
                ? UiViewportConstants.PortraitDesignHeightPx
                : UiViewportConstants.LandscapeDesignHeightPx;

            // 将物理像素内边距映射到当前方向的逻辑设计空间
            float pxToLogicalX = designW / w;
            float pxToLogicalY = designH / h;

            float leftInset = clampedSafe.xMin * pxToLogicalX;
            float rightInset = (w - clampedSafe.xMax) * pxToLogicalX;
            float topInset = (h - clampedSafe.yMax) * pxToLogicalY;
            float bottomInset = clampedSafe.yMin * pxToLogicalY;

            float capFromRight = 0f;
            float capBottomFromTop = 0f;
            if (clampedCap.width > 0.5f && clampedCap.height > 0.5f)
            {
                capFromRight = Mathf.Max(0f, (w - clampedCap.xMin) * pxToLogicalX);
                capBottomFromTop = Mathf.Max(0f, (h - clampedCap.yMin) * pxToLogicalY);
            }

            return new ViewportSnapshot(
                mode,
                preference,
                w,
                h,
                clampedSafe,
                clampedCap,
                designW,
                designH,
                leftInset,
                rightInset,
                topInset,
                bottomInset,
                capFromRight,
                capBottomFromTop,
                canUserSwitchOrientation,
                isHostLockedOrientation,
                generation);
        }

        public bool GeometricallyEquals(ViewportSnapshot other)
        {
            return Mode == other.Mode
                && Preference == other.Preference
                && ScreenWidthPx == other.ScreenWidthPx
                && ScreenHeightPx == other.ScreenHeightPx
                && SafeAreaPx == other.SafeAreaPx
                && MinigameCapsulePx == other.MinigameCapsulePx
                && CanUserSwitchOrientation == other.CanUserSwitchOrientation
                && IsHostLockedOrientation == other.IsHostLockedOrientation;
        }

        public bool Equals(ViewportSnapshot other) => GeometricallyEquals(other) && Generation == other.Generation;
        public override bool Equals(object obj) => obj is ViewportSnapshot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Mode * 397 ^ ScreenWidthPx;
                hash = hash * 397 ^ ScreenHeightPx;
                hash = hash * 397 ^ SafeAreaPx.GetHashCode();
                hash = hash * 397 ^ MinigameCapsulePx.GetHashCode();
                hash = hash * 397 ^ Generation;
                return hash;
            }
        }
    }
}
