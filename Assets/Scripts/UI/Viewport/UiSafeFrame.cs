using UnityEngine;

namespace MmorpgClient.UI.Viewport
{
    /// <summary>
    /// 顶栏安全带与微信/抖音右上角原生胶囊硬禁区几何描述（左上原点设计坐标系，y 向下）。
    /// </summary>
    public readonly struct TopHeaderSafeBand
    {
        public readonly float LeftPx;
        public readonly float RightBeforeCapsulePx;
        public readonly float FullSafeRightPx;
        public readonly float TopPx;
        public readonly float BelowCapsuleTopPx;
        public readonly Rect LogicalCapsuleRect;

        public bool HasCapsule => LogicalCapsuleRect.width > 0.5f && LogicalCapsuleRect.height > 0.5f;
        public float WidthBeforeCapsulePx => Mathf.Max(0f, RightBeforeCapsulePx - LeftPx);
        public float FullSafeWidthPx => Mathf.Max(0f, FullSafeRightPx - LeftPx);

        public TopHeaderSafeBand(
            float leftPx,
            float rightBeforeCapsulePx,
            float fullSafeRightPx,
            float topPx,
            float belowCapsuleTopPx,
            Rect logicalCapsuleRect)
        {
            LeftPx = leftPx;
            RightBeforeCapsulePx = rightBeforeCapsulePx;
            FullSafeRightPx = fullSafeRightPx;
            TopPx = topPx;
            BelowCapsuleTopPx = belowCapsuleTopPx;
            LogicalCapsuleRect = logicalCapsuleRect;
        }
    }

    /// <summary>
    /// 任意目标画布宽高下的弹窗安全可用框（左上原点矩形 + 相对画布中心的偏移量）。
    /// 在桌面纯横屏（无刘海、无小游戏胶囊）下 HasActiveInsets 为 false，保持 1:1 零偏移。
    /// </summary>
    public readonly struct CanvasModalSafeFrame
    {
        public readonly Rect SafeTopLeftRect;
        public readonly Vector2 CenterOffset;
        public readonly bool HasActiveInsets;

        public CanvasModalSafeFrame(Rect safeTopLeftRect, Vector2 centerOffset, bool hasActiveInsets)
        {
            SafeTopLeftRect = safeTopLeftRect;
            CenterOffset = centerOffset;
            HasActiveInsets = hasActiveInsets;
        }
    }

    /// <summary>
    /// 全游统一视口安全框计算器：将设备刘海/灵动岛/底部 Home 条与微信/抖音右上角胶囊统一换算为左上原点逻辑安全框。
    /// </summary>
    public static class UiSafeFrame
    {
        public const float DefaultEdgePaddingPx = 16f;
        public const float DefaultCapsuleGapX = 16f;
        public const float DefaultCapsuleGapY = 10f;

        /// <summary>
        /// 计算当前视口快照下微信/抖音右上角原生胶囊在左上原点设计坐标系中的禁区矩形（无胶囊时返回 Rect.zero）。
        /// </summary>
        public static Rect ComputeLogicalCapsuleRect(ViewportSnapshot snapshot)
        {
            if (!snapshot.HasMinigameCapsule || snapshot.ScreenWidthPx <= 0 || snapshot.ScreenHeightPx <= 0)
                return Rect.zero;

            float designW = snapshot.DesignWidthPx > 0f ? snapshot.DesignWidthPx : UiViewportConstants.LandscapeDesignWidthPx;
            float designH = snapshot.DesignHeightPx > 0f ? snapshot.DesignHeightPx : UiViewportConstants.LandscapeDesignHeightPx;
            float sx = designW / snapshot.ScreenWidthPx;
            float sy = designH / snapshot.ScreenHeightPx;

            Rect capPx = snapshot.MinigameCapsulePx;
            float x = capPx.xMin * sx;
            float y = (snapshot.ScreenHeightPx - capPx.yMax) * sy;
            float w = capPx.width * sx;
            float h = capPx.height * sy;
            return new Rect(x, Mathf.Max(0f, y), Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        /// <summary>
        /// 计算顶栏安全带：第一行控件若位于 BelowCapsuleTopPx 之上，右边界不得超过 RightBeforeCapsulePx；
        /// 全宽横条或右上角控件必须从 BelowCapsuleTopPx 起排布，数学上保证与小游戏胶囊零重叠。
        /// </summary>
        public static TopHeaderSafeBand ComputeTopHeaderSafeBand(
            ViewportSnapshot snapshot,
            float edgePaddingPx = DefaultEdgePaddingPx,
            float capsuleGapX = DefaultCapsuleGapX,
            float capsuleGapY = DefaultCapsuleGapY)
        {
            float designW = snapshot.DesignWidthPx > 0f ? snapshot.DesignWidthPx : UiViewportConstants.LandscapeDesignWidthPx;
            float left = snapshot.LogicalSafeLeftInsetPx + edgePaddingPx;
            float fullRight = Mathf.Max(left + 64f, designW - snapshot.LogicalSafeRightInsetPx - edgePaddingPx);
            float top = snapshot.LogicalSafeTopInsetPx;

            Rect capLogical = ComputeLogicalCapsuleRect(snapshot);
            float rightBeforeCap = fullRight;
            float belowCapTop = top;
            if (capLogical.width > 0.5f && capLogical.height > 0.5f)
            {
                rightBeforeCap = Mathf.Clamp(capLogical.xMin - capsuleGapX, left, fullRight);
                belowCapTop = Mathf.Max(top, capLogical.yMax + capsuleGapY);
            }

            return new TopHeaderSafeBand(left, rightBeforeCap, fullRight, top, belowCapTop, capLogical);
        }

        /// <summary>
        /// 计算小游戏右上角胶囊在任意目标画布尺寸 (canvasWidth × canvasHeight，左上原点) 下的禁区矩形。
        /// </summary>
        public static Rect ComputeCanvasCapsuleRect(ViewportSnapshot snapshot, float canvasWidth, float canvasHeight)
        {
            if (!snapshot.HasMinigameCapsule || snapshot.ScreenWidthPx <= 0 || snapshot.ScreenHeightPx <= 0
                || canvasWidth <= 1f || canvasHeight <= 1f)
                return Rect.zero;

            float sx = canvasWidth / snapshot.ScreenWidthPx;
            float sy = canvasHeight / snapshot.ScreenHeightPx;
            Rect capPx = snapshot.MinigameCapsulePx;
            return new Rect(
                capPx.xMin * sx,
                Mathf.Max(0f, (snapshot.ScreenHeightPx - capPx.yMax) * sy),
                Mathf.Max(0f, capPx.width * sx),
                Mathf.Max(0f, capPx.height * sy));
        }

        /// <summary>
        /// 计算任意弹窗画布 (canvasWidth × canvasHeight) 的安全可用矩形与中心偏移：
        /// - 桌面纯横屏（无刘海/Home条且无小游戏胶囊）：HasActiveInsets = false，零缩放零偏移；
        /// - 竖屏或带刘海/胶囊视口：顶部严格避让 max(刘海, 胶囊底边)，底部避让 Home 条，左右保留安全边距。
        /// </summary>
        public static CanvasModalSafeFrame ComputeCanvasModalSafeFrame(
            ViewportSnapshot snapshot,
            float canvasWidth,
            float canvasHeight,
            float marginX = DefaultEdgePaddingPx,
            float marginY = DefaultEdgePaddingPx,
            float capsuleGapY = DefaultCapsuleGapY)
        {
            if (canvasWidth <= 1f || canvasHeight <= 1f)
                return new CanvasModalSafeFrame(new Rect(0f, 0f, canvasWidth, canvasHeight), Vector2.zero, false);

            bool hasSafeInsets = snapshot.LogicalSafeLeftInsetPx > 0.5f
                || snapshot.LogicalSafeRightInsetPx > 0.5f
                || snapshot.LogicalSafeTopInsetPx > 0.5f
                || snapshot.LogicalSafeBottomInsetPx > 0.5f;

            if (!snapshot.IsPortrait && !hasSafeInsets && !snapshot.HasMinigameCapsule)
                return new CanvasModalSafeFrame(new Rect(0f, 0f, canvasWidth, canvasHeight), Vector2.zero, false);

            int sw = Mathf.Max(1, snapshot.ScreenWidthPx);
            int sh = Mathf.Max(1, snapshot.ScreenHeightPx);
            float sx = canvasWidth / sw;
            float sy = canvasHeight / sh;

            Rect safePx = (snapshot.SafeAreaPx.width > 0f && snapshot.SafeAreaPx.height > 0f)
                ? snapshot.SafeAreaPx
                : new Rect(0f, 0f, sw, sh);

            float left = Mathf.Clamp(safePx.xMin * sx, 0f, canvasWidth * 0.35f) + marginX;
            float right = Mathf.Clamp((sw - safePx.xMax) * sx, 0f, canvasWidth * 0.35f) + marginX;
            float top = Mathf.Clamp((sh - safePx.yMax) * sy, 0f, canvasHeight * 0.35f);
            if (snapshot.HasMinigameCapsule)
            {
                float capBottomFromTop = Mathf.Max(0f, (sh - snapshot.MinigameCapsulePx.yMin) * sy) + capsuleGapY;
                top = Mathf.Max(top, Mathf.Min(capBottomFromTop, canvasHeight * 0.35f));
            }
            top += marginY;
            float bottom = Mathf.Clamp(safePx.yMin * sy, 0f, canvasHeight * 0.30f) + marginY;

            float availW = Mathf.Max(160f, canvasWidth - left - right);
            float availH = Mathf.Max(160f, canvasHeight - top - bottom);
            var safeRect = new Rect(left, top, availW, availH);

            float offsetX = (left + availW * 0.5f) - canvasWidth * 0.5f;
            float offsetY = canvasHeight * 0.5f - (top + availH * 0.5f);
            return new CanvasModalSafeFrame(safeRect, new Vector2(offsetX, offsetY), true);
        }

        /// <summary>
        /// 计算居中未缩放父容器（全画布 Stretch 根或 NativeDual 1080×1920 DesignRoot）在自身局部空间中的安全可用框；
        /// 若父容器已被 PortraitFitWrapper 缩放过，则返回 false 避免二次重复缩放。
        /// </summary>
        public static bool TryComputeParentModalSafeFrame(
            ViewportSnapshot snapshot,
            RectTransform parent,
            RectTransform rootCanvasRt,
            out CanvasModalSafeFrame parentSafeFrame)
        {
            parentSafeFrame = default;
            if (parent == null || rootCanvasRt == null) return false;

            float cw = rootCanvasRt.rect.width;
            float ch = rootCanvasRt.rect.height;
            float pw = parent.rect.width;
            float ph = parent.rect.height;
            if (cw <= 100f || ch <= 100f || pw <= 100f || ph <= 100f) return false;

            // 若父容器自身已被 PortraitFitWrapper 等比缩过，不再重复套安全框
            float rootScaleX = Mathf.Abs(rootCanvasRt.lossyScale.x);
            float parentScaleX = Mathf.Abs(parent.lossyScale.x);
            if (rootScaleX > 0.0001f && Mathf.Abs(parentScaleX / rootScaleX - 1f) > 0.02f)
                return false;

            var canvasSafe = ComputeCanvasModalSafeFrame(snapshot, cw, ch);
            if (!canvasSafe.HasActiveInsets) return false;

            if (Mathf.Abs(pw - cw) <= 4f && Mathf.Abs(ph - ch) <= 4f)
            {
                parentSafeFrame = canvasSafe;
                return true;
            }

            // 居中未缩放 DesignRoot（如 1170×2532 长屏下 1080×2337 画布内的 1080×1920 WindowRoot）
            float dx = (cw - pw) * 0.5f;
            float dy = (ch - ph) * 0.5f;
            float xMin = Mathf.Clamp(canvasSafe.SafeTopLeftRect.xMin - dx, 0f, pw);
            float yMin = Mathf.Clamp(canvasSafe.SafeTopLeftRect.yMin - dy, 0f, ph);
            float xMax = Mathf.Clamp(canvasSafe.SafeTopLeftRect.xMax - dx, xMin, pw);
            float yMax = Mathf.Clamp(canvasSafe.SafeTopLeftRect.yMax - dy, yMin, ph);
            float availW = Mathf.Max(160f, xMax - xMin);
            float availH = Mathf.Max(160f, yMax - yMin);
            var localRect = new Rect(xMin, yMin, availW, availH);
            var localOffset = new Vector2(
                (xMin + availW * 0.5f) - pw * 0.5f,
                ph * 0.5f - (yMin + availH * 0.5f));
            parentSafeFrame = new CanvasModalSafeFrame(localRect, localOffset, true);
            return true;
        }
    }

    /// <summary>
    /// 屏幕边界硬钳制纯函数集（零 GC、脱离场景相机即可在 EditMode 完整单测）：
    /// 用于战场头顶名牌、伤害/暴击飘字、单位状态详情浮卡等动态投影层，确保任意冲刺与震动帧 100% 不出屏。
    /// </summary>
    public static class ScreenBoundsClamper
    {
        /// <summary>将左上原点矩形 (x, y, w, h) 硬钳制在目标安全边界内；若控件宽/高于可用区则自动居中。</summary>
        public static Rect ClampTopLeftRect(Rect rect, Rect bounds, float paddingPx = 16f)
        {
            float minX = bounds.xMin + paddingPx;
            float maxX = bounds.xMax - paddingPx;
            float minY = bounds.yMin + paddingPx;
            float maxY = bounds.yMax - paddingPx;

            float availW = maxX - minX;
            float availH = maxY - minY;

            float x = availW <= rect.width
                ? bounds.center.x - rect.width * 0.5f
                : Mathf.Clamp(rect.x, minX, maxX - rect.width);

            float y = availH <= rect.height
                ? bounds.center.y - rect.height * 0.5f
                : Mathf.Clamp(rect.y, minY, maxY - rect.height);

            return new Rect(x, y, rect.width, rect.height);
        }

        /// <summary>将中心点（左上原点 y 向下）按峰值视觉尺寸硬钳制在安全边界内。</summary>
        public static Vector2 ClampCenterTopDown(
            Vector2 centerTopDown,
            Vector2 visualSize,
            Rect bounds,
            float paddingPx = 16f)
        {
            float halfW = Mathf.Max(0f, visualSize.x * 0.5f);
            float halfH = Mathf.Max(0f, visualSize.y * 0.5f);

            float minX = bounds.xMin + paddingPx + halfW;
            float maxX = bounds.xMax - paddingPx - halfW;
            float minY = bounds.yMin + paddingPx + halfH;
            float maxY = bounds.yMax - paddingPx - halfH;

            float cx = minX > maxX ? bounds.center.x : Mathf.Clamp(centerTopDown.x, minX, maxX);
            float cy = minY > maxY ? bounds.center.y : Mathf.Clamp(centerTopDown.y, minY, maxY);
            return new Vector2(cx, cy);
        }
    }
}
