using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>纯 C# 不可变传送门有向边（零 UnityEngine 依赖，供图搜索、校验与运行时触发共享）。</summary>
    public readonly struct WorldPortalEdge
    {
        public uint PortalId { get; }
        public uint PairPortalId { get; }
        public uint FromSceneId { get; }
        public uint ToSceneId { get; }
        public double FromUnityX { get; }
        public double FromUnityZ { get; }
        public double ToLandingUnityX { get; }
        public double ToLandingUnityZ { get; }
        public double FromServerX { get; }
        public double FromServerY { get; }
        public double FromServerZ { get; }
        public double ToLandingServerX { get; }
        public double ToLandingServerY { get; }
        public double ToLandingServerZ { get; }
        public float TriggerRadiusMeters { get; }
        public float ApproachPrefetchRadiusMeters { get; }
        public string ExitDirection { get; }
        public string EntryDirection { get; }
        public int PortalKind { get; }
        public string DisplayName { get; }
        public bool Enabled { get; }

        public WorldPortalEdge(
            uint portalId,
            uint pairPortalId,
            uint fromSceneId,
            uint toSceneId,
            double fromUnityX,
            double fromUnityZ,
            double toLandingUnityX,
            double toLandingUnityZ,
            double fromServerX,
            double fromServerY,
            double fromServerZ,
            double toLandingServerX,
            double toLandingServerY,
            double toLandingServerZ,
            float triggerRadiusMeters,
            float approachPrefetchRadiusMeters,
            string exitDirection,
            string entryDirection,
            int portalKind,
            string displayName,
            bool enabled = true)
        {
            PortalId = portalId;
            PairPortalId = pairPortalId;
            FromSceneId = fromSceneId;
            ToSceneId = toSceneId;
            FromUnityX = fromUnityX;
            FromUnityZ = fromUnityZ;
            ToLandingUnityX = toLandingUnityX;
            ToLandingUnityZ = toLandingUnityZ;
            FromServerX = fromServerX;
            FromServerY = fromServerY;
            FromServerZ = fromServerZ;
            ToLandingServerX = toLandingServerX;
            ToLandingServerY = toLandingServerY;
            ToLandingServerZ = toLandingServerZ;
            TriggerRadiusMeters = triggerRadiusMeters;
            ApproachPrefetchRadiusMeters = approachPrefetchRadiusMeters;
            ExitDirection = exitDirection ?? "";
            EntryDirection = entryDirection ?? "";
            PortalKind = portalKind;
            DisplayName = displayName ?? "";
            Enabled = enabled;
        }
    }

    /// <summary>同图内预烘焙步行距离（入口落点 -> 出口中心，用于 Dijkstra 跨图总耗时估算且不加载他图 walkmask）。</summary>
    public readonly struct MapPortalInnerDistance
    {
        public uint SceneId { get; }
        /// <summary>0 表示默认出生点到该出口；非 0 表示从指定入图传送门落点到该出口。</summary>
        public uint FromPortalId { get; }
        public uint ToPortalId { get; }
        public float WalkDistanceMeters { get; }

        public MapPortalInnerDistance(uint sceneId, uint fromPortalId, uint toPortalId, float walkDistanceMeters)
        {
            SceneId = sceneId;
            FromPortalId = fromPortalId;
            ToPortalId = toPortalId;
            WalkDistanceMeters = walkDistanceMeters;
        }
    }

    /// <summary>世界大地图地理模块（聚合相邻小地图，供大地图点击展开区域子图）。</summary>
    public sealed class WorldRegionModule
    {
        public string Id { get; }
        public string Name { get; }
        public string Subtitle { get; }
        public float MapX { get; }
        public float MapY { get; }
        public string BadgeColorHex { get; }
        public IReadOnlyList<uint> SceneIds { get; }

        public WorldRegionModule(
            string id,
            string name,
            string subtitle,
            float mapX,
            float mapY,
            string badgeColorHex,
            uint[] sceneIds)
        {
            Id = id ?? "";
            Name = name ?? "";
            Subtitle = subtitle ?? "";
            MapX = mapX;
            MapY = mapY;
            BadgeColorHex = badgeColorHex ?? "#1F6F54";
            SceneIds = sceneIds != null ? Array.AsReadOnly((uint[])sceneIds.Clone()) : Array.Empty<uint>();
        }
    }

    /// <summary>单张大世界地图的拓扑摘要（所属区域、距主城 BFS 跳数、直连邻图）。</summary>
    public sealed class WorldSceneTopologyMeta
    {
        public uint SceneId { get; }
        public string Key { get; }
        public string DisplayName { get; }
        public string RegionId { get; }
        public int HopsFromMainCity { get; }
        public IReadOnlyList<uint> NeighborSceneIds { get; }

        public WorldSceneTopologyMeta(
            uint sceneId,
            string key,
            string displayName,
            string regionId,
            int hopsFromMainCity,
            uint[] neighborSceneIds)
        {
            SceneId = sceneId;
            Key = key ?? "";
            DisplayName = displayName ?? "";
            RegionId = regionId ?? "";
            HopsFromMainCity = hopsFromMainCity;
            NeighborSceneIds = neighborSceneIds != null
                ? Array.AsReadOnly((uint[])neighborSceneIds.Clone())
                : Array.Empty<uint>();
        }
    }

    /// <summary>跨图寻路单跳步骤。</summary>
    public readonly struct CrossMapRouteStep
    {
        public uint PortalId { get; }
        public uint FromSceneId { get; }
        public uint ToSceneId { get; }
        public double ExitUnityX { get; }
        public double ExitUnityZ { get; }
        public double LandingUnityX { get; }
        public double LandingUnityZ { get; }
        public float EstimatedSegmentCostSeconds { get; }

        public CrossMapRouteStep(
            uint portalId,
            uint fromSceneId,
            uint toSceneId,
            double exitUnityX,
            double exitUnityZ,
            double landingUnityX,
            double landingUnityZ,
            float estimatedSegmentCostSeconds)
        {
            PortalId = portalId;
            FromSceneId = fromSceneId;
            ToSceneId = toSceneId;
            ExitUnityX = exitUnityX;
            ExitUnityZ = exitUnityZ;
            LandingUnityX = landingUnityX;
            LandingUnityZ = landingUnityZ;
            EstimatedSegmentCostSeconds = estimatedSegmentCostSeconds;
        }
    }

    /// <summary>跨图寻路不可变规划结果。</summary>
    public sealed class CrossMapRoutePlan
    {
        public bool Reachable { get; }
        public uint StartSceneId { get; }
        public uint TargetSceneId { get; }
        public IReadOnlyList<CrossMapRouteStep> Steps { get; }
        public float TotalEstimatedSeconds { get; }
        public string FailureReason { get; }

        public int HopCount => Steps.Count;

        private CrossMapRoutePlan(
            bool reachable,
            uint startSceneId,
            uint targetSceneId,
            CrossMapRouteStep[] steps,
            float totalEstimatedSeconds,
            string failureReason)
        {
            Reachable = reachable;
            StartSceneId = startSceneId;
            TargetSceneId = targetSceneId;
            Steps = steps != null ? Array.AsReadOnly(steps) : Array.Empty<CrossMapRouteStep>();
            TotalEstimatedSeconds = totalEstimatedSeconds;
            FailureReason = failureReason ?? "";
        }

        public static CrossMapRoutePlan SameScene(uint sceneId, float walkSeconds = 0f)
            => new(true, sceneId, sceneId, Array.Empty<CrossMapRouteStep>(), walkSeconds, "");

        public static CrossMapRoutePlan Success(uint startSceneId, uint targetSceneId, CrossMapRouteStep[] steps, float totalSeconds)
            => new(true, startSceneId, targetSceneId, steps, totalSeconds, "");

        public static CrossMapRoutePlan Unreachable(uint startSceneId, uint targetSceneId, string reason)
            => new(false, startSceneId, targetSceneId, Array.Empty<CrossMapRouteStep>(), 0f, reason);
    }

    /// <summary>拓扑图校验缺陷记录（用于导表检查与 EditMode 单测断言）。</summary>
    public readonly struct TopologyValidationIssue
    {
        public string RuleCode { get; }
        public uint SceneId { get; }
        public uint PortalId { get; }
        public string Message { get; }

        public TopologyValidationIssue(string ruleCode, uint sceneId, uint portalId, string message)
        {
            RuleCode = ruleCode ?? "";
            SceneId = sceneId;
            PortalId = portalId;
            Message = message ?? "";
        }

        public override string ToString() => $"[{RuleCode}] scene={SceneId} portal={PortalId}: {Message}";
    }

    /// <summary>单图无缝出口判定纯 C# 状态结果（区分接近预热、踩圈触发、滞回冷却）。</summary>
    public readonly struct PortalProximityEvaluation
    {
        public uint TriggerPortalId { get; }
        public uint PrefetchPortalId { get; }
        public float NearestDistanceMeters { get; }
        public bool SuppressedByHysteresis { get; }

        public bool ShouldTrigger => TriggerPortalId != 0u;
        public bool ShouldPrefetch => PrefetchPortalId != 0u;

        public PortalProximityEvaluation(
            uint triggerPortalId,
            uint prefetchPortalId,
            float nearestDistanceMeters,
            bool suppressedByHysteresis)
        {
            TriggerPortalId = triggerPortalId;
            PrefetchPortalId = prefetchPortalId;
            NearestDistanceMeters = nearestDistanceMeters;
            SuppressedByHysteresis = suppressedByHysteresis;
        }
    }
}
