using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>
    /// 世界传送门拓扑离线/单测防配错校验器（纯 C#，零 UnityEngine 依赖）：
    /// - V1 基础引用与 ID 合法性
    /// - V2 BFS 主城全图可达性（防孤岛）
    /// - V3 Tarjan 强连通分量 SCC（防黑洞图/死胡同）
    /// - V4 双向对称性校验（pairPortalId 闭环）
    /// - V5 可行走与主连通域一致（可选外部回调接入真实 walkmask）
    /// - V6 防乒乓死循环间距校验（落点必须远离目标图所有出口触发半径 + 缓冲）
    /// </summary>
    public static class WorldTopologyValidator
    {
        public const float DefaultPingPongBufferMeters = 1.5f;

        public static List<TopologyValidationIssue> Validate(
            WorldPortalGraph graph,
            IEnumerable<uint> requiredSceneIds = null,
            Func<uint, double, double, bool> isWalkableInMainComponent = null,
            float pingPongBufferMeters = DefaultPingPongBufferMeters,
            bool enabledOnly = true)
        {
            var issues = new List<TopologyValidationIssue>();
            if (graph == null)
            {
                issues.Add(new TopologyValidationIssue("V1_NULL_GRAPH", 0u, 0u, "Portal graph is null."));
                return issues;
            }

            var requiredSet = new HashSet<uint>();
            if (requiredSceneIds != null)
            {
                foreach (uint sid in requiredSceneIds)
                    if (sid != 0u) requiredSet.Add(sid);
            }
            else
            {
                foreach (uint sid in graph.AllSceneIds)
                    requiredSet.Add(sid);
            }

            // V1: ID 唯一、引用合法、非自环、触发半径正数
            var seenPortalIds = new HashSet<uint>();
            var activePortals = new List<WorldPortalEdge>();
            for (int i = 0; i < graph.AllPortals.Count; ++i)
            {
                var p = graph.AllPortals[i];
                if (p.PortalId == 0u)
                {
                    issues.Add(new TopologyValidationIssue("V1_ZERO_PORTAL_ID", p.FromSceneId, 0u, "A portal has portalId 0."));
                    continue;
                }
                if (!seenPortalIds.Add(p.PortalId))
                    issues.Add(new TopologyValidationIssue("V1_DUPLICATE_PORTAL_ID", p.FromSceneId, p.PortalId, "Duplicate portalId."));
                if (p.FromSceneId == 0u || p.ToSceneId == 0u)
                    issues.Add(new TopologyValidationIssue("V1_INVALID_SCENE_REF", p.FromSceneId, p.PortalId, "Portal source or target sceneId is invalid."));
                if (p.FromSceneId == p.ToSceneId && p.FromSceneId != 0u)
                    issues.Add(new TopologyValidationIssue("V1_SELF_LOOP", p.FromSceneId, p.PortalId, "Portal source and target scenes are the same."));
                if (p.TriggerRadiusMeters <= 0f || float.IsNaN(p.TriggerRadiusMeters) || float.IsInfinity(p.TriggerRadiusMeters))
                    issues.Add(new TopologyValidationIssue("V1_INVALID_RADIUS", p.FromSceneId, p.PortalId, "Trigger radius must be a positive finite number."));
                if (requiredSet.Count > 0)
                {
                    if (!requiredSet.Contains(p.FromSceneId))
                        issues.Add(new TopologyValidationIssue("V1_UNKNOWN_FROM_SCENE", p.FromSceneId, p.PortalId, "Source scene is not in the catalog."));
                    if (!requiredSet.Contains(p.ToSceneId))
                        issues.Add(new TopologyValidationIssue("V1_UNKNOWN_TO_SCENE", p.ToSceneId, p.PortalId, "Target scene is not in the catalog."));
                }

                if (!enabledOnly || p.Enabled)
                    activePortals.Add(p);
            }

            // V2: BFS 主城可达性
            var hops = CrossMapRoutePlanner.ComputeHopsFromRoot(
                graph, graph.MainCitySceneId, enabledOnly ? e => e.Enabled : null);
            foreach (uint sid in requiredSet)
            {
                if (!hops.ContainsKey(sid))
                    issues.Add(new TopologyValidationIssue("V2_UNREACHABLE_ISLAND", sid, 0u, $"Scene {sid} is unreachable through portals from main city {graph.MainCitySceneId}."));
            }

            // V3: Tarjan 强连通分量 (防黑洞图：进得去走不回主城)
            var sccs = ComputeTarjanSccs(requiredSet, graph, enabledOnly);
            HashSet<uint> mainScc = null;
            for (int i = 0; i < sccs.Count; ++i)
            {
                if (sccs[i].Contains(graph.MainCitySceneId))
                {
                    mainScc = sccs[i];
                    break;
                }
            }
            if (mainScc == null || mainScc.Count != requiredSet.Count)
            {
                foreach (uint sid in requiredSet)
                {
                    if (mainScc == null || !mainScc.Contains(sid))
                        issues.Add(new TopologyValidationIssue("V3_NOT_STRONGLY_CONNECTED", sid, 0u, $"Scene {sid} is outside the main city's strongly connected component (black hole or one-way return path)."));
                }
            }

            // V4 + V5 + V6: 双向对称、可行走性、防乒乓
            for (int i = 0; i < activePortals.Count; ++i)
            {
                var p = activePortals[i];
                if (p.PairPortalId != 0u)
                {
                    if (!graph.TryGetPortal(p.PairPortalId, out var pair))
                    {
                        issues.Add(new TopologyValidationIssue("V4_MISSING_PAIR", p.FromSceneId, p.PortalId, $"Return portal {p.PairPortalId} does not exist."));
                    }
                    else if (pair.FromSceneId != p.ToSceneId || pair.ToSceneId != p.FromSceneId || pair.PairPortalId != p.PortalId)
                    {
                        issues.Add(new TopologyValidationIssue("V4_ASYMMETRIC_PAIR", p.FromSceneId, p.PortalId, $"Return portal {p.PairPortalId} does not point back to portal {p.PortalId}."));
                    }
                }

                if (isWalkableInMainComponent != null)
                {
                    if (!isWalkableInMainComponent(p.FromSceneId, p.FromUnityX, p.FromUnityZ))
                        issues.Add(new TopologyValidationIssue("V5_EXIT_NOT_WALKABLE", p.FromSceneId, p.PortalId, $"Exit ({p.FromUnityX:F2},{p.FromUnityZ:F2}) is outside the main walkable component."));
                    if (!isWalkableInMainComponent(p.ToSceneId, p.ToLandingUnityX, p.ToLandingUnityZ))
                        issues.Add(new TopologyValidationIssue("V5_LANDING_NOT_WALKABLE", p.ToSceneId, p.PortalId, $"Landing ({p.ToLandingUnityX:F2},{p.ToLandingUnityZ:F2}) is outside the main walkable component of the target scene."));
                }

                var targetExits = graph.GetOutgoingPortals(p.ToSceneId);
                for (int j = 0; j < targetExits.Count; ++j)
                {
                    var other = targetExits[j];
                    if (enabledOnly && !other.Enabled) continue;
                    double dx = p.ToLandingUnityX - other.FromUnityX;
                    double dz = p.ToLandingUnityZ - other.FromUnityZ;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    double minRequired = other.TriggerRadiusMeters + Math.Max(0f, pingPongBufferMeters);
                    if (dist < minRequired)
                    {
                        issues.Add(new TopologyValidationIssue(
                            "V6_PINGPONG_LANDING",
                            p.ToSceneId,
                            p.PortalId,
                            $"Landing is only {dist:F2}m from target scene exit {other.PortalId}, below the anti-ping-pong threshold {minRequired:F2}m."));
                    }
                }
            }

            return issues;
        }

        /// <summary>迭代式 Tarjan 强连通分量算法（零递归栈溢出风险，WebGL2 安全）。</summary>
        public static List<HashSet<uint>> ComputeTarjanSccs(
            IEnumerable<uint> nodes,
            WorldPortalGraph graph,
            bool enabledOnly = true)
        {
            var nodeSet = new HashSet<uint>(nodes);
            var indexByNode = new Dictionary<uint, int>();
            var lowByNode = new Dictionary<uint, int>();
            var onTarjanStack = new HashSet<uint>();
            var tarjanStack = new Stack<uint>();
            var callStack = new Stack<(uint node, int edgeIdx)>();
            var result = new List<HashSet<uint>>();
            int nextIndex = 0;

            foreach (uint start in nodeSet)
            {
                if (indexByNode.ContainsKey(start)) continue;

                indexByNode[start] = lowByNode[start] = nextIndex++;
                tarjanStack.Push(start);
                onTarjanStack.Add(start);
                callStack.Push((start, 0));

                while (callStack.Count > 0)
                {
                    var (v, edgeIdx) = callStack.Pop();
                    var edges = graph.GetOutgoingPortals(v);

                    bool descended = false;
                    for (int i = edgeIdx; i < edges.Count; ++i)
                    {
                        var e = edges[i];
                        if (enabledOnly && !e.Enabled) continue;
                        uint w = e.ToSceneId;
                        if (!nodeSet.Contains(w)) continue;

                        if (!indexByNode.ContainsKey(w))
                        {
                            callStack.Push((v, i + 1));
                            indexByNode[w] = lowByNode[w] = nextIndex++;
                            tarjanStack.Push(w);
                            onTarjanStack.Add(w);
                            callStack.Push((w, 0));
                            descended = true;
                            break;
                        }
                        if (onTarjanStack.Contains(w) && indexByNode[w] < lowByNode[v])
                        {
                            lowByNode[v] = indexByNode[w];
                        }
                    }

                    if (descended) continue;

                    if (callStack.Count > 0)
                    {
                        uint parent = callStack.Peek().node;
                        if (lowByNode[v] < lowByNode[parent])
                            lowByNode[parent] = lowByNode[v];
                    }

                    if (lowByNode[v] == indexByNode[v])
                    {
                        var comp = new HashSet<uint>();
                        while (true)
                        {
                            uint w = tarjanStack.Pop();
                            onTarjanStack.Remove(w);
                            comp.Add(w);
                            if (w == v) break;
                        }
                        result.Add(comp);
                    }
                }
            }

            return result;
        }
    }
}
