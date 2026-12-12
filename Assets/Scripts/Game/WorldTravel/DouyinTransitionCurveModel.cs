using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    public enum DouyinTransitionStyle
    {
        /// <summary>陆路 / 渡口方向推镜惯性流转（沿出口方向顺滑滑推 + 动态模糊 + 有机噪声羽化融合）。</summary>
        DirectionalFlow = 0,
        /// <summary>地宫 / 云坛 / 远距传送中心推镜穿越（中心放大吸入 + 径向速度模糊 + 旋纹融开）。</summary>
        RadialZoomThrough = 1,
    }

    /// <summary>单帧抖音式过渡算法输出参数（同时驱动 GPU 着色器与新图镜头惯性接续）。</summary>
    public readonly struct DouyinTransitionFrame
    {
        public float Progress { get; }
        public float SlideAmount { get; }
        public float MotionBlurStrength { get; }
        public float OutgoingZoomScale { get; }
        public float IncomingCameraGlideRemaining { get; }
        public float IncomingCameraZoomBoost { get; }

        public DouyinTransitionFrame(
            float progress,
            float slideAmount,
            float motionBlurStrength,
            float outgoingZoomScale,
            float incomingCameraGlideRemaining,
            float incomingCameraZoomBoost)
        {
            Progress = progress;
            SlideAmount = slideAmount;
            MotionBlurStrength = motionBlurStrength;
            OutgoingZoomScale = outgoingZoomScale;
            IncomingCameraGlideRemaining = incomingCameraGlideRemaining;
            IncomingCameraZoomBoost = incomingCameraZoomBoost;
        }
    }

    /// <summary>
    /// 抖音式场景过渡物理曲线与移动向量预测预热算法（纯 C#、零 UnityEngine 依赖、可完全单测）：
    /// - 联网等服回包阶段：连续前向微推进呼吸（零卡顿、零跳变）；
    /// - 目标图落地阶段：速度钟形曲线驱动方向/径向动态模糊、柔和推镜缩放与镜头惯性衔接；
    /// - 预加载算法：按角色移动方向点积提前 28m 预测玩家即将走入的出口，优先静默预热目标邻图。
    /// </summary>
    public static class DouyinTransitionCurveModel
    {
        public const float DefaultDirectionalDurationSeconds = 0.62f;
        public const float DefaultRadialDurationSeconds = 0.72f;
        public const float PredictiveLookaheadMeters = 28.0f;
        public const float PredictiveHeadingCosineMin = 0.35f;

        public static DouyinTransitionStyle ResolveStyleForPortalKind(int portalKind)
            => portalKind == 3 || portalKind == 4
                ? DouyinTransitionStyle.RadialZoomThrough
                : DouyinTransitionStyle.DirectionalFlow;

        public static float DefaultDurationSeconds(DouyinTransitionStyle style)
            => style == DouyinTransitionStyle.RadialZoomThrough
                ? DefaultRadialDurationSeconds
                : DefaultDirectionalDurationSeconds;

        /// <summary>
        /// 切图等待期（如联网等待 EnterScene 回包期间）的柔和前向惯性预推：
        /// 渐进收敛到温和上限，让画面持续保持动势而非僵死等待。
        /// </summary>
        public static DouyinTransitionFrame EvaluateWaitingDrift(float elapsedSeconds, DouyinTransitionStyle style)
        {
            float t = Math.Max(0f, elapsedSeconds);
            float easeSlide = 1f - (float)Math.Exp(-t * 3.4d);
            float easeZoom = 1f - (float)Math.Exp(-t * 2.8d);
            float easeBlur = 1f - (float)Math.Exp(-t * 4.2d);

            float maxWaitSlide = style == DouyinTransitionStyle.RadialZoomThrough ? 0.04f : 0.09f;
            float maxWaitZoom = style == DouyinTransitionStyle.RadialZoomThrough ? 0.06f : 0.028f;
            float maxWaitBlur = style == DouyinTransitionStyle.RadialZoomThrough ? 0.18f : 0.14f;

            return new DouyinTransitionFrame(
                progress: 0f,
                slideAmount: maxWaitSlide * easeSlide,
                motionBlurStrength: maxWaitBlur * easeBlur,
                outgoingZoomScale: 1f + maxWaitZoom * easeZoom,
                incomingCameraGlideRemaining: 1f,
                incomingCameraZoomBoost: style == DouyinTransitionStyle.RadialZoomThrough ? 0.075f : 0.05f);
        }

        /// <summary>
        /// 目标新图已就绪后的主过渡算法曲线（p ∈ [0, 1]）：
        /// 从等待期衔接点 (startSlide, startZoom) 连续起跑，零跳变、中段流畅提速带动态模糊、末段柔和阻尼落定。
        /// </summary>
        public static DouyinTransitionFrame EvaluateMorph(
            float normalizedProgress,
            DouyinTransitionStyle style,
            float startSlide = 0f,
            float startZoom = 1f)
        {
            float p = Clamp01(normalizedProgress);
            float inv = 1f - p;

            // 抖音式柔和变速 S-Out 曲线：起步顺滑、中段有力、收尾丝滑无急刹
            float smooth = p * p * (3f - 2f * p);
            float easeOutCubic = 1f - inv * inv * inv;
            float slideFactor = 0.45f * smooth + 0.55f * easeOutCubic;

            float targetSlide = style == DouyinTransitionStyle.RadialZoomThrough ? 0.25f : 1.0f;
            float clampedStartSlide = Math.Max(0f, Math.Min(startSlide, targetSlide));
            float slideAmount = clampedStartSlide + (targetSlide - clampedStartSlide) * slideFactor;

            // 速度钟形曲线 sin(pi * p)^1.35：起止严格归零，中段平滑达峰驱动动态模糊
            float bell = p <= 0f || p >= 1f
                ? 0f
                : (float)Math.Pow(Math.Sin(Math.PI * p), 1.35d);
            float blurPeak = style == DouyinTransitionStyle.RadialZoomThrough ? 0.92f : 0.78f;
            float blurStrength = bell * blurPeak;

            float targetZoom = style == DouyinTransitionStyle.RadialZoomThrough ? 1.24f : 1.075f;
            float clampedStartZoom = Math.Max(1f, Math.Min(startZoom, targetZoom));
            float outgoingZoom = clampedStartZoom + (targetZoom - clampedStartZoom) * easeOutCubic;

            // 新图实景镜头惯性余量：严格从 1 -> 0 三次方衰减，收尾归零回归 1:1 线性跟镜
            float glideRemaining = inv * inv * inv;
            float maxZoomBoost = style == DouyinTransitionStyle.RadialZoomThrough ? 0.075f : 0.05f;
            float incomingZoomBoost = maxZoomBoost * glideRemaining;

            return new DouyinTransitionFrame(
                progress: p,
                slideAmount: slideAmount,
                motionBlurStrength: blurStrength,
                outgoingZoomScale: outgoingZoom,
                incomingCameraGlideRemaining: glideRemaining,
                incomingCameraZoomBoost: incomingZoomBoost);
        }

        /// <summary>把地图出口方位字符串映射为屏幕 XY 方向向量（用于 GPU 推镜方向与镜头滑入方向）。</summary>
        public static (float x, float y) DirectionToScreenVector(string exitDirection)
        {
            return exitDirection switch
            {
                "North" => (0f, 1f),
                "South" => (0f, -1f),
                "East" => (1f, 0f),
                "West" => (-1f, 0f),
                "Northeast" => (0.70710678f, 0.70710678f),
                "Northwest" => (-0.70710678f, 0.70710678f),
                "Southeast" => (0.70710678f, -0.70710678f),
                "Southwest" => (-0.70710678f, -0.70710678f),
                _ => (0f, 1f),
            };
        }

        /// <summary>
        /// 类抖音方向速度预测预加载算法：
        /// 结合玩家当前速度/行进朝向向量与各出口相对方位，提前最多 28m 预测并选中玩家即将走入的出口进行静默预热，
        /// 避免对身后无关出口做无效预加载。
        /// </summary>
        public static uint EvaluatePredictivePrewarm(
            double playerUnityX,
            double playerUnityZ,
            double velocityX,
            double velocityZ,
            IReadOnlyList<WorldPortalEdge> outgoingPortals,
            Func<WorldPortalEdge, bool> isEdgeOpen = null,
            float lookaheadMeters = PredictiveLookaheadMeters)
        {
            if (outgoingPortals == null || outgoingPortals.Count == 0) return 0u;

            double speed = Math.Sqrt(velocityX * velocityX + velocityZ * velocityZ);
            bool hasHeading = speed > 0.35d;
            double hx = hasHeading ? velocityX / speed : 0d;
            double hz = hasHeading ? velocityZ / speed : 0d;

            uint bestPortalId = 0u;
            double bestScore = double.NegativeInfinity;

            for (int i = 0; i < outgoingPortals.Count; ++i)
            {
                var p = outgoingPortals[i];
                if (!p.Enabled || (isEdgeOpen != null && !isEdgeOpen(p))) continue;

                double dx = p.FromUnityX - playerUnityX;
                double dz = p.FromUnityZ - playerUnityZ;
                double dist = Math.Sqrt(dx * dx + dz * dz);
                double staticRadius = Math.Max(p.TriggerRadiusMeters, p.ApproachPrefetchRadiusMeters);

                if (hasHeading && dist <= lookaheadMeters && dist > 0.001d)
                {
                    double cos = (dx * hx + dz * hz) / dist;
                    if (cos >= PredictiveHeadingCosineMin)
                    {
                        // 朝向吻合度越高、距离越近得分越高
                        double score = cos * 100.0d - dist * 2.2d + 40.0d;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPortalId = p.PortalId;
                        }
                        continue;
                    }
                }

                // 静止或低速贴近出口时回退到常规近距预热
                if (dist <= staticRadius)
                {
                    double score = -dist * 2.0d;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPortalId = p.PortalId;
                    }
                }
            }

            return bestPortalId;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
