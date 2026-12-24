using System;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>纯 C# 2D 轴对齐矩形（零 UnityEngine 依赖，供边界数学计算与单测复用）。</summary>
    public readonly struct WorldRect2D
    {
        public double XMin { get; }
        public double ZMin { get; }
        public double Width { get; }
        public double Height { get; }

        public double XMax => XMin + Width;
        public double ZMax => ZMin + Height;

        public WorldRect2D(double xMin, double zMin, double width, double height)
        {
            XMin = xMin;
            ZMin = zMin;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// 相邻地图在当前活动地图世界坐标系中的精确边沿拼接位姿（不可变值类型）：
    /// - 将邻图本地坐标 (x, z) 平移 (DeltaX, DeltaZ) 即可把邻图实景直接摆在当前图出口边界外侧；
    /// - 当玩家迈过交界线、主图与邻图互换角色时，严格满足 Delta(B->A) == -Delta(A->B)、
    ///   SeamNormal(B->A) == -SeamNormal(A->B)、ContourSign(B->A) == -ContourSign(A->B)，
    ///   保证交界带每个世界坐标像素在过界前后混合结果完全一致（0 像素跳变）。
    /// </summary>
    public readonly struct AdjacentMapStitchPlacement
    {
        public uint PortalId { get; }
        public uint PairPortalId { get; }
        public uint ActiveSceneId { get; }
        public uint NeighborSceneId { get; }
        public double DeltaX { get; }
        public double DeltaZ { get; }
        public double SeamCenterX { get; }
        public double SeamCenterZ { get; }
        public double SeamNormalX { get; }
        public double SeamNormalZ { get; }
        public float ContourSign { get; }
        public float SeamHalfWidthMeters { get; }
        public float ContourAmplitudeMeters { get; }

        public AdjacentMapStitchPlacement(
            uint portalId,
            uint pairPortalId,
            uint activeSceneId,
            uint neighborSceneId,
            double deltaX,
            double deltaZ,
            double seamCenterX,
            double seamCenterZ,
            double seamNormalX,
            double seamNormalZ,
            float contourSign,
            float seamHalfWidthMeters,
            float contourAmplitudeMeters)
        {
            PortalId = portalId;
            PairPortalId = pairPortalId;
            ActiveSceneId = activeSceneId;
            NeighborSceneId = neighborSceneId;
            DeltaX = deltaX;
            DeltaZ = deltaZ;
            SeamCenterX = seamCenterX;
            SeamCenterZ = seamCenterZ;
            SeamNormalX = seamNormalX;
            SeamNormalZ = seamNormalZ;
            ContourSign = contourSign;
            SeamHalfWidthMeters = seamHalfWidthMeters;
            ContourAmplitudeMeters = contourAmplitudeMeters;
        }
    }

    /// <summary>切图触发瞬间双边融合过渡包络（p ∈ [0, 1]）。</summary>
    public readonly struct CrossingSeamEnvelope
    {
        public float CameraPanAlpha { get; }
        public float SeamReveal { get; }
        public float TrailingOpacity { get; }

        public CrossingSeamEnvelope(float cameraPanAlpha, float seamReveal, float trailingOpacity)
        {
            CameraPanAlpha = cameraPanAlpha;
            SeamReveal = seamReveal;
            TrailingOpacity = trailingOpacity;
        }
    }

    /// <summary>
    /// 世界空间双图边沿无缝拼接数学模型（纯 C#、零 UnityEngine 依赖）：
    /// - 仅在真正触发切图时计算旧图与新图的严格反对称边沿拼接位姿（未切图时不提前显示邻图）；
    /// - 与 <c>World/AdjacentMapEdgeStitch.shader</c> 完全同构的边沿羽化权重函数与过界包络曲线；
    /// - 计算过界瞬间的浮点原点重基准坐标与自适应滑镜时长。
    /// </summary>
    public static class AdjacentMapEdgeStitchModel
    {
        public const float DefaultSeamAheadOffsetMeters = 1.5f;
        public const float DefaultSeamHalfWidthMeters = 6.5f;
        public const float DefaultContourAmplitudeMeters = 1.0f;
        public const float DefaultSeamSafetyPadMeters = 0.5f;
        public const float MinCrossingPanDurationSeconds = 0.62f;
        public const float MaxCrossingPanDurationSeconds = 0.88f;
        public const float DefaultCameraRelaxStartMeters = 52.0f;
        public const float DefaultCameraRelaxFullMeters = 18.0f;

        /// <summary>
        /// 计算将邻图 B 精确拼在主图 A 出口边界外侧的世界位姿：
        /// 当提供两图真实 <see cref="WorldRect2D"/> 时，自动确保两张底图在交界中线两侧都严格覆盖完整羽化半宽
        /// （<c>halfWidth + contourAmp + safetyPad</c>），彻底消除硬矩形边界线与背景露黑缝，同时保持严格反对称。
        /// </summary>
        public static AdjacentMapStitchPlacement ComputePlacement(
            WorldPortalEdge activeToNeighbor,
            WorldPortalEdge? reversePortal = null,
            WorldRect2D? activeWorldRect = null,
            WorldRect2D? neighborWorldRect = null,
            float seamAheadOffsetMeters = DefaultSeamAheadOffsetMeters,
            float seamHalfWidthMeters = DefaultSeamHalfWidthMeters,
            float contourAmplitudeMeters = DefaultContourAmplitudeMeters)
        {
            double exitAx = activeToNeighbor.FromUnityX;
            double exitAz = activeToNeighbor.FromUnityZ;
            double exitBx = reversePortal.HasValue ? reversePortal.Value.FromUnityX : activeToNeighbor.ToLandingUnityX;
            double exitBz = reversePortal.HasValue ? reversePortal.Value.FromUnityZ : activeToNeighbor.ToLandingUnityZ;

            // 以较小 PortalId 的一侧作为规范基准法线，保证主/邻互换时法线严格互为相反向量
            bool isCanonical = activeToNeighbor.PairPortalId == 0u || activeToNeighbor.PortalId < activeToNeighbor.PairPortalId;
            (double nx, double nz) = isCanonical
                ? DirectionToWorldNormalXZ(activeToNeighbor.ExitDirection)
                : Negate(DirectionToWorldNormalXZ(reversePortal.HasValue
                    ? reversePortal.Value.ExitDirection
                    : OppositeDirection(activeToNeighbor.ExitDirection)));

            float clampedHalfWidth = Math.Max(1f, seamHalfWidthMeters);
            float clampedContour = Math.Max(0f, contourAmplitudeMeters);
            double supportRadius = clampedHalfWidth + clampedContour + DefaultSeamSafetyPadMeters;
            double ahead = Math.Max(0d, seamAheadOffsetMeters);

            // 若门紧贴地图外边（如距边仅 2.2m），自动把交界中线向图内退至距边 >= supportRadius，
            // 使 A 图边沿被 B 图 100% 覆盖、B 图边沿在 A 图内 0% 透明淡出，同时 A<->B 互换时严格反对称。
            double sA = activeWorldRect.HasValue
                ? Math.Min(ahead, ComputeRayMarginToRect(exitAx, exitAz, nx, nz, activeWorldRect.Value) - supportRadius)
                : ahead;
            double sB = neighborWorldRect.HasValue
                ? Math.Min(ahead, ComputeRayMarginToRect(exitBx, exitBz, -nx, -nz, neighborWorldRect.Value) - supportRadius)
                : ahead;

            double seamAx = exitAx + nx * sA;
            double seamAz = exitAz + nz * sA;
            double seamBx = exitBx - nx * sB;
            double seamBz = exitBz - nz * sB;

            double deltaX = seamAx - seamBx;
            double deltaZ = seamAz - seamBz;
            float contourSign = isCanonical ? 1f : -1f;

            return new AdjacentMapStitchPlacement(
                activeToNeighbor.PortalId,
                activeToNeighbor.PairPortalId,
                activeToNeighbor.FromSceneId,
                activeToNeighbor.ToSceneId,
                deltaX,
                deltaZ,
                seamAx,
                seamAz,
                nx,
                nz,
                contourSign,
                clampedHalfWidth,
                clampedContour);
        }

        /// <summary>计算从点 (px, pz) 沿方向 (dx, dz) 到轴对齐矩形外边缘的最近射线距离（米）。</summary>
        public static double ComputeRayMarginToRect(double px, double pz, double dx, double dz, WorldRect2D rect)
        {
            double best = double.PositiveInfinity;
            if (dx > 1e-6d) best = Math.Min(best, (rect.XMax - px) / dx);
            else if (dx < -1e-6d) best = Math.Min(best, (rect.XMin - px) / dx);
            if (dz > 1e-6d) best = Math.Min(best, (rect.ZMax - pz) / dz);
            else if (dz < -1e-6d) best = Math.Min(best, (rect.ZMin - pz) / dz);
            return double.IsInfinity(best) ? 0d : best;
        }

        /// <summary>
        /// 与 <c>AdjacentMapEdgeStitch.shader</c> 逐项同构的边沿羽化 Alpha 函数：
        /// 保证 <c>EvaluateSeamAlpha(A->B, wA) + EvaluateSeamAlpha(B->A, wA - delta) == 1.0</c>。
        /// </summary>
        public static double EvaluateSeamAlpha(AdjacentMapStitchPlacement placement, double worldX, double worldZ)
        {
            double relX = worldX - placement.SeamCenterX;
            double relZ = worldZ - placement.SeamCenterZ;
            double signedDist = relX * placement.SeamNormalX + relZ * placement.SeamNormalZ;

            double sign = placement.ContourSign >= 0f ? 1.0d : -1.0d;
            double tanX = -placement.SeamNormalZ * sign;
            double tanZ = placement.SeamNormalX * sign;
            double along = relX * tanX + relZ * tanZ;

            double wave = (Math.Sin(along * 0.13d) * 0.65d + Math.Sin(along * 0.27d + 1.2d) * 0.35d)
                          * placement.ContourAmplitudeMeters * sign;
            double hw = Math.Max(0.5d, placement.SeamHalfWidthMeters);
            return SmoothStep(-hw, hw, signedDist + wave);
        }

        /// <summary>按过界镜头跨越距离自适应计算平滑滑镜时长（0.62s–0.88s）。</summary>
        public static float ComputeCrossingDurationSeconds(double glideDistanceMeters)
        {
            double clampedDist = Math.Max(0d, glideDistanceMeters);
            double sec = 0.58d + clampedDist * 0.0045d;
            if (sec < MinCrossingPanDurationSeconds) return MinCrossingPanDurationSeconds;
            if (sec > MaxCrossingPanDurationSeconds) return MaxCrossingPanDurationSeconds;
            return (float)sec;
        }

        /// <summary>
        /// 计算真正切图瞬间的双边过渡包络（p ∈ [0, 1]）：
        /// - p=0：SeamReveal=0、TrailingOpacity=1（首帧 100% 保持旧图最后画面，零闪切）；
        /// - p=0→0.24：平滑展开 13m 双图边沿羽化带，镜头匀速滚过两图拼接边界；
        /// - p=0.72→1.0：随镜头完全落入新图正常范围，淡出残留重叠边缘至 0，销毁旧图零跳变。
        /// </summary>
        public static CrossingSeamEnvelope EvaluateCrossingSeam(float normalizedProgress)
        {
            double p = Math.Max(0d, Math.Min(1d, normalizedProgress));
            double pan = SmoothStep(0d, 1d, p);
            double reveal = SmoothStep(0d, 0.24d, p);
            double opacity = 1.0d - SmoothStep(0.72d, 1.0d, p);
            return new CrossingSeamEnvelope((float)pan, (float)reveal, (float)opacity);
        }

        /// <summary>浮点原点重基准：把活动图 A 中的世界点精确映射到新活动图 B 的世界坐标。</summary>
        public static (double x, double z) RebaseWorldPosition(
            double worldXInA,
            double worldZInA,
            double deltaAtoBX,
            double deltaAtoBZ)
            => (worldXInA - deltaAtoBX, worldZInA - deltaAtoBZ);

        /// <summary>计算玩家接近出口时应给予镜头的柔和边界松弛权重 [0, 1]。</summary>
        public static float ComputeCameraRelaxWeight(
            double distanceToSeamMeters,
            float startMeters = DefaultCameraRelaxStartMeters,
            float fullMeters = DefaultCameraRelaxFullMeters)
        {
            if (distanceToSeamMeters >= startMeters) return 0f;
            if (distanceToSeamMeters <= fullMeters) return 1f;
            double t = (startMeters - distanceToSeamMeters) / Math.Max(0.01d, startMeters - fullMeters);
            return (float)(t * t * (3.0d - 2.0d * t));
        }

        /// <summary>
        /// 计算玩家走近已拼接邻图出口时的镜头联合安全范围：
        /// 仅向出口指向侧把镜头边界放开到已拼接邻图的有效底图内，让玩家走近出口时直接看到邻图实景滚动入画，
        /// 同时限制不露出两张底图之外的空边。
        /// </summary>
        public static WorldRect2D ComputeExpandedCameraBounds(
            WorldRect2D activeBounds,
            WorldRect2D neighborBoundsLocal,
            AdjacentMapStitchPlacement placement,
            float relaxWeight)
        {
            double w = Math.Max(0d, Math.Min(1d, relaxWeight));
            if (w <= 1e-4d) return activeBounds;

            double nXMin = neighborBoundsLocal.XMin + placement.DeltaX;
            double nXMax = neighborBoundsLocal.XMax + placement.DeltaX;
            double nZMin = neighborBoundsLocal.ZMin + placement.DeltaZ;
            double nZMax = neighborBoundsLocal.ZMax + placement.DeltaZ;

            double outXMin = activeBounds.XMin;
            double outXMax = activeBounds.XMax;
            double outZMin = activeBounds.ZMin;
            double outZMax = activeBounds.ZMax;

            // 仅沿出口法线方向向已拼接邻图侧扩展边界，避免在远离出口侧暴露空白
            if (placement.SeamNormalX > 0.25d && nXMax > activeBounds.XMax)
                outXMax = activeBounds.XMax + (nXMax - activeBounds.XMax) * w;
            if (placement.SeamNormalX < -0.25d && nXMin < activeBounds.XMin)
                outXMin = activeBounds.XMin + (nXMin - activeBounds.XMin) * w;
            if (placement.SeamNormalZ > 0.25d && nZMax > activeBounds.ZMax)
                outZMax = activeBounds.ZMax + (nZMax - activeBounds.ZMax) * w;
            if (placement.SeamNormalZ < -0.25d && nZMin < activeBounds.ZMin)
                outZMin = activeBounds.ZMin + (nZMin - activeBounds.ZMin) * w;

            return new WorldRect2D(outXMin, outZMin, Math.Max(1d, outXMax - outXMin), Math.Max(1d, outZMax - outZMin));
        }

        public static (double x, double z) DirectionToWorldNormalXZ(string direction)
        {
            const double invSqrt2 = 0.7071067811865475d;
            return direction switch
            {
                "North" => (0d, 1d),
                "South" => (0d, -1d),
                "East" => (1d, 0d),
                "West" => (-1d, 0d),
                "Northeast" => (invSqrt2, invSqrt2),
                "Northwest" => (-invSqrt2, invSqrt2),
                "Southeast" => (invSqrt2, -invSqrt2),
                "Southwest" => (-invSqrt2, -invSqrt2),
                _ => (0d, 1d),
            };
        }

        public static string OppositeDirection(string direction) => direction switch
        {
            "North" => "South",
            "South" => "North",
            "East" => "West",
            "West" => "East",
            "Northeast" => "Southwest",
            "Southwest" => "Northeast",
            "Northwest" => "Southeast",
            "Southeast" => "Northwest",
            _ => "South",
        };

        private static (double x, double z) Negate((double x, double z) v) => (-v.x, -v.z);

        private static double SmoothStep(double edge0, double edge1, double x)
        {
            double t = (x - edge0) / (edge1 - edge0);
            if (t <= 0d) return 0d;
            if (t >= 1d) return 1d;
            return t * t * (3.0d - 2.0d * t);
        }
    }
}
