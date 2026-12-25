using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>
    /// 单图无缝出口触发与接近预热纯 C# 状态模型（零 UnityEngine 依赖，完整单测覆盖）：
    /// - 玩家接近出口预热半径时返回 <see cref="PortalProximityEvaluation.PrefetchPortalId"/> 供底层提前加载邻图贴图；
    /// - 玩家进入触发半径时返回 <see cref="PortalProximityEvaluation.TriggerPortalId"/> 触发无缝换图；
    /// - 刚落地某张图后提供冷却时间 + 出圈滞回锁，彻底杜绝落地立刻被吸回原图的乒乓死循环。
    /// </summary>
    public sealed class SeamlessPortalTriggerModel
    {
        public const double DefaultArrivalCooldownSeconds = 1.2d;
        public const float DefaultHysteresisExitMarginMeters = 1.5f;

        private readonly List<WorldPortalEdge> _scenePortals = new();
        private readonly HashSet<uint> _hysteresisSuppressedPortals = new();
        private uint _sceneId;
        private double _arrivalCooldownUntilSeconds;
        private uint _lastPrefetchedPortalId;

        public uint ActiveSceneId => _sceneId;
        public uint LastPrefetchedPortalId => _lastPrefetchedPortalId;
        public int SuppressedPortalCount => _hysteresisSuppressedPortals.Count;

        public void Reset()
        {
            _scenePortals.Clear();
            _hysteresisSuppressedPortals.Clear();
            _sceneId = 0u;
            _arrivalCooldownUntilSeconds = 0d;
            _lastPrefetchedPortalId = 0u;
        }

        /// <summary>进入新地图（或刚从某传送门落地）时初始化当前图出口列表并武装滞回防乒乓锁。</summary>
        public void OnSceneEntered(
            uint sceneId,
            double arrivalUnityX,
            double arrivalUnityZ,
            double nowSeconds,
            IReadOnlyList<WorldPortalEdge> outgoingPortals,
            uint? arrivedFromPairPortalId = null,
            double arrivalCooldownSeconds = DefaultArrivalCooldownSeconds)
        {
            _sceneId = sceneId;
            _scenePortals.Clear();
            _hysteresisSuppressedPortals.Clear();
            _lastPrefetchedPortalId = 0u;
            _arrivalCooldownUntilSeconds = nowSeconds + Math.Max(0d, arrivalCooldownSeconds);

            if (outgoingPortals == null) return;
            for (int i = 0; i < outgoingPortals.Count; ++i)
            {
                var p = outgoingPortals[i];
                if (p.FromSceneId != sceneId || !p.Enabled) continue;
                _scenePortals.Add(p);

                double dist = Euclidean(arrivalUnityX, arrivalUnityZ, p.FromUnityX, p.FromUnityZ);
                bool closeToLanding = dist <= p.TriggerRadiusMeters + DefaultHysteresisExitMarginMeters + 0.5f;
                bool isReturnPortal = arrivedFromPairPortalId.HasValue && arrivedFromPairPortalId.Value != 0u &&
                    p.PortalId == arrivedFromPairPortalId.Value;
                if (closeToLanding || (isReturnPortal && dist <= p.TriggerRadiusMeters + DefaultHysteresisExitMarginMeters + 2.5f))
                {
                    _hysteresisSuppressedPortals.Add(p.PortalId);
                }
            }
        }

        /// <summary>
        /// 切图没成、人还站在触发圈里：这个出口要等玩家走出触发半径 + 缓冲距离、再走回来才重新触发，
        /// 否则服务端每拒绝一次，原地就会立刻再发一次。
        /// </summary>
        public void SuppressUntilExit(uint portalId)
        {
            if (portalId != 0u) _hysteresisSuppressedPortals.Add(portalId);
        }

        /// <summary>按当前帧玩家脚底坐标评估是否应静默预热邻图或触发无缝切换场景。</summary>
        public PortalProximityEvaluation Evaluate(
            double playerUnityX,
            double playerUnityZ,
            double nowSeconds,
            bool canTriggerTransition,
            Func<WorldPortalEdge, bool> isEdgeOpen = null)
        {
            if (_sceneId == 0u || _scenePortals.Count == 0)
                return new PortalProximityEvaluation(0u, 0u, float.PositiveInfinity, false);

            uint triggerPortalId = 0u;
            float triggerDist = float.PositiveInfinity;
            uint prefetchPortalId = 0u;
            float prefetchDist = float.PositiveInfinity;
            float nearestDist = float.PositiveInfinity;
            bool suppressedAny = false;

            for (int i = 0; i < _scenePortals.Count; ++i)
            {
                var p = _scenePortals[i];
                if (!p.Enabled || (isEdgeOpen != null && !isEdgeOpen(p))) continue;

                float dist = (float)Euclidean(playerUnityX, playerUnityZ, p.FromUnityX, p.FromUnityZ);
                if (dist < nearestDist) nearestDist = dist;

                // 滞回解锁：只有离开触发半径 + 缓冲距离后才重新武装该传送门
                if (_hysteresisSuppressedPortals.Contains(p.PortalId))
                {
                    if (dist >= p.TriggerRadiusMeters + DefaultHysteresisExitMarginMeters)
                    {
                        _hysteresisSuppressedPortals.Remove(p.PortalId);
                    }
                    else
                    {
                        if (dist <= p.TriggerRadiusMeters) suppressedAny = true;
                        continue;
                    }
                }

                float prefetchRadius = Math.Max(p.TriggerRadiusMeters, p.ApproachPrefetchRadiusMeters);
                if (dist <= prefetchRadius && dist < prefetchDist)
                {
                    prefetchDist = dist;
                    prefetchPortalId = p.PortalId;
                }

                if (canTriggerTransition && nowSeconds >= _arrivalCooldownUntilSeconds &&
                    dist <= p.TriggerRadiusMeters && dist < triggerDist)
                {
                    triggerDist = dist;
                    triggerPortalId = p.PortalId;
                }
            }

            if (prefetchPortalId != 0u)
                _lastPrefetchedPortalId = prefetchPortalId;

            return new PortalProximityEvaluation(triggerPortalId, prefetchPortalId, nearestDist, suppressedAny);
        }

        private static double Euclidean(double ax, double az, double bx, double bz)
        {
            double dx = ax - bx;
            double dz = az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
