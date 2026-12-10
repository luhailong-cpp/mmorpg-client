using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>
    /// 跨图分层自动寻路规划器（纯 C#、主线程亚毫秒级同步完成、WebGL2 / IL2CPP 全兼容）：
    /// - <see cref="PlanMinHops"/>：BFS 最少过图次数；
    /// - <see cref="PlanShortestTime"/>：锚点级 Dijkstra（含过图惩罚 + 离线预烘焙图内步行距离）；
    /// - <see cref="ComputeHopsFromRoot"/>：全图 BFS 跳数（用于难度梯度参考与大地图层级）。
    /// </summary>
    public static class CrossMapRoutePlanner
    {
        public const float DefaultMoveSpeedMetersPerSec = 9f;
        public const float DefaultPortalTransitionPenaltySeconds = 3.0f;
        public const int DefaultMaxHops = 24;

        /// <summary>BFS 规划最少过图次数的跨图路径。</summary>
        public static CrossMapRoutePlan PlanMinHops(
            WorldPortalGraph graph,
            uint startSceneId,
            uint targetSceneId,
            Func<WorldPortalEdge, bool> edgeFilter = null,
            int maxHops = DefaultMaxHops)
        {
            if (graph == null || startSceneId == 0u || targetSceneId == 0u)
                return CrossMapRoutePlan.Unreachable(startSceneId, targetSceneId, "invalid_input");
            if (startSceneId == targetSceneId)
                return CrossMapRoutePlan.SameScene(startSceneId);

            var visited = new HashSet<uint> { startSceneId };
            var parentEdge = new Dictionary<uint, WorldPortalEdge>();
            var depth = new Dictionary<uint, int> { [startSceneId] = 0 };
            var queue = new Queue<uint>();
            queue.Enqueue(startSceneId);

            bool found = false;
            while (queue.Count > 0)
            {
                uint current = queue.Dequeue();
                int currentDepth = depth[current];
                if (currentDepth >= maxHops) continue;

                var outgoing = graph.GetOutgoingPortals(current);
                for (int i = 0; i < outgoing.Count; ++i)
                {
                    var edge = outgoing[i];
                    if (!IsEdgeTraversable(edge, edgeFilter)) continue;
                    if (visited.Contains(edge.ToSceneId)) continue;

                    visited.Add(edge.ToSceneId);
                    parentEdge[edge.ToSceneId] = edge;
                    depth[edge.ToSceneId] = currentDepth + 1;

                    if (edge.ToSceneId == targetSceneId)
                    {
                        found = true;
                        queue.Clear();
                        break;
                    }
                    queue.Enqueue(edge.ToSceneId);
                }
            }

            if (!found)
                return CrossMapRoutePlan.Unreachable(startSceneId, targetSceneId, "no_path");

            var steps = new List<CrossMapRouteStep>();
            uint cursor = targetSceneId;
            while (cursor != startSceneId)
            {
                var edge = parentEdge[cursor];
                steps.Add(new CrossMapRouteStep(
                    edge.PortalId,
                    edge.FromSceneId,
                    edge.ToSceneId,
                    edge.FromUnityX,
                    edge.FromUnityZ,
                    edge.ToLandingUnityX,
                    edge.ToLandingUnityZ,
                    DefaultPortalTransitionPenaltySeconds));
                cursor = edge.FromSceneId;
            }
            steps.Reverse();
            return CrossMapRoutePlan.Success(
                startSceneId,
                targetSceneId,
                steps.ToArray(),
                steps.Count * DefaultPortalTransitionPenaltySeconds);
        }

        /// <summary>
        /// 锚点级 Dijkstra：综合“起点走到首门距离 + 每图内入口落点走到下一跳出口的预烘焙距离 + 过图固定惩罚 + 末跳落点到终点距离”
        /// 算出总耗时最短路径，避免为省几米步行而多过一次图。
        /// </summary>
        public static CrossMapRoutePlan PlanShortestTime(
            WorldPortalGraph graph,
            uint startSceneId,
            double startUnityX,
            double startUnityZ,
            uint targetSceneId,
            double? targetUnityX = null,
            double? targetUnityZ = null,
            Func<WorldPortalEdge, bool> edgeFilter = null,
            float moveSpeedMetersPerSec = DefaultMoveSpeedMetersPerSec,
            float portalTransitionPenaltySeconds = DefaultPortalTransitionPenaltySeconds,
            int maxHops = DefaultMaxHops)
        {
            if (graph == null || startSceneId == 0u || targetSceneId == 0u)
                return CrossMapRoutePlan.Unreachable(startSceneId, targetSceneId, "invalid_input");

            float speed = moveSpeedMetersPerSec > 0.1f ? moveSpeedMetersPerSec : DefaultMoveSpeedMetersPerSec;
            float penalty = portalTransitionPenaltySeconds >= 0f ? portalTransitionPenaltySeconds : DefaultPortalTransitionPenaltySeconds;

            if (startSceneId == targetSceneId)
            {
                float walkSec = targetUnityX.HasValue && targetUnityZ.HasValue
                    ? (float)(Euclidean(startUnityX, startUnityZ, targetUnityX.Value, targetUnityZ.Value) / speed)
                    : 0f;
                return CrossMapRoutePlan.SameScene(startSceneId, walkSec);
            }

            // 状态节点：uint arrivedViaPortalId (0 = 起点位置；非 0 = 经由该 portal 刚落地到 portal.ToSceneId 的落点)
            var bestCost = new Dictionary<uint, float>();
            var bestHops = new Dictionary<uint, int>();
            var prevState = new Dictionary<uint, uint>();
            var stepCost = new Dictionary<uint, float>();
            var settled = new HashSet<uint>();
            var heap = new List<(float cost, uint arrivedViaPortalId)>();

            // 从起点出发，放松当前图所有可走出口
            var startExits = graph.GetOutgoingPortals(startSceneId);
            for (int i = 0; i < startExits.Count; ++i)
            {
                var edge = startExits[i];
                if (!IsEdgeTraversable(edge, edgeFilter)) continue;
                float walkMeters = (float)Euclidean(startUnityX, startUnityZ, edge.FromUnityX, edge.FromUnityZ);
                float segSec = walkMeters / speed + penalty;
                if (!bestCost.TryGetValue(edge.PortalId, out float existing) || segSec < existing)
                {
                    bestCost[edge.PortalId] = segSec;
                    bestHops[edge.PortalId] = 1;
                    prevState[edge.PortalId] = 0u;
                    stepCost[edge.PortalId] = segSec;
                    HeapPush(heap, (segSec, edge.PortalId));
                }
            }

            uint bestGoalPortalId = 0u;
            float bestGoalTotal = float.PositiveInfinity;

            while (heap.Count > 0)
            {
                var (cost, arrivedPortalId) = HeapPop(heap);
                if (settled.Contains(arrivedPortalId)) continue;
                settled.Add(arrivedPortalId);

                if (cost >= bestGoalTotal) break;
                if (!graph.TryGetPortal(arrivedPortalId, out var arrivedEdge)) continue;

                uint currentScene = arrivedEdge.ToSceneId;
                int hops = bestHops[arrivedPortalId];

                if (currentScene == targetSceneId)
                {
                    float tailWalkSec = targetUnityX.HasValue && targetUnityZ.HasValue
                        ? (float)(Euclidean(arrivedEdge.ToLandingUnityX, arrivedEdge.ToLandingUnityZ, targetUnityX.Value, targetUnityZ.Value) / speed)
                        : 0f;
                    float total = cost + tailWalkSec;
                    if (total < bestGoalTotal)
                    {
                        bestGoalTotal = total;
                        bestGoalPortalId = arrivedPortalId;
                    }
                    continue;
                }

                if (hops >= maxHops) continue;

                var outgoing = graph.GetOutgoingPortals(currentScene);
                for (int i = 0; i < outgoing.Count; ++i)
                {
                    var nextEdge = outgoing[i];
                    if (!IsEdgeTraversable(nextEdge, edgeFilter)) continue;
                    // 跳过立刻走回刚来的那个门
                    if (nextEdge.PortalId == arrivedEdge.PairPortalId) continue;

                    float innerWalkMeters;
                    if (!graph.TryGetInnerWalkDistance(currentScene, arrivedPortalId, nextEdge.PortalId, out innerWalkMeters))
                    {
                        innerWalkMeters = (float)Euclidean(
                            arrivedEdge.ToLandingUnityX, arrivedEdge.ToLandingUnityZ,
                            nextEdge.FromUnityX, nextEdge.FromUnityZ);
                    }

                    float segSec = innerWalkMeters / speed + penalty;
                    float candidateCost = cost + segSec;
                    if (!bestCost.TryGetValue(nextEdge.PortalId, out float existing) || candidateCost < existing)
                    {
                        bestCost[nextEdge.PortalId] = candidateCost;
                        bestHops[nextEdge.PortalId] = hops + 1;
                        prevState[nextEdge.PortalId] = arrivedPortalId;
                        stepCost[nextEdge.PortalId] = segSec;
                        HeapPush(heap, (candidateCost, nextEdge.PortalId));
                    }
                }
            }

            if (bestGoalPortalId == 0u)
                return CrossMapRoutePlan.Unreachable(startSceneId, targetSceneId, "no_path");

            var steps = new List<CrossMapRouteStep>();
            uint cursor = bestGoalPortalId;
            while (cursor != 0u)
            {
                var edge = graph.TryGetPortal(cursor, out var e) ? e : default;
                steps.Add(new CrossMapRouteStep(
                    edge.PortalId,
                    edge.FromSceneId,
                    edge.ToSceneId,
                    edge.FromUnityX,
                    edge.FromUnityZ,
                    edge.ToLandingUnityX,
                    edge.ToLandingUnityZ,
                    stepCost[cursor]));
                cursor = prevState[cursor];
            }
            steps.Reverse();
            return CrossMapRoutePlan.Success(startSceneId, targetSceneId, steps.ToArray(), bestGoalTotal);
        }

        /// <summary>计算从指定根节点（默认主城）出发到全图各节点的 BFS 最短路跳数。</summary>
        public static Dictionary<uint, int> ComputeHopsFromRoot(
            WorldPortalGraph graph,
            uint rootSceneId,
            Func<WorldPortalEdge, bool> edgeFilter = null)
        {
            var hops = new Dictionary<uint, int>();
            if (graph == null || rootSceneId == 0u) return hops;

            hops[rootSceneId] = 0;
            var queue = new Queue<uint>();
            queue.Enqueue(rootSceneId);
            while (queue.Count > 0)
            {
                uint u = queue.Dequeue();
                int nextHop = hops[u] + 1;
                var outgoing = graph.GetOutgoingPortals(u);
                for (int i = 0; i < outgoing.Count; ++i)
                {
                    var edge = outgoing[i];
                    if (!IsEdgeTraversable(edge, edgeFilter)) continue;
                    if (hops.ContainsKey(edge.ToSceneId)) continue;
                    hops[edge.ToSceneId] = nextHop;
                    queue.Enqueue(edge.ToSceneId);
                }
            }
            return hops;
        }

        private static bool IsEdgeTraversable(WorldPortalEdge edge, Func<WorldPortalEdge, bool> filter)
            => edge.Enabled && edge.FromSceneId != 0u && edge.ToSceneId != 0u && (filter == null || filter(edge));

        private static double Euclidean(double ax, double az, double bx, double bz)
        {
            double dx = ax - bx;
            double dz = az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        private static void HeapPush(List<(float cost, uint id)> heap, (float cost, uint id) item)
        {
            heap.Add(item);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (heap[parent].cost <= heap[i].cost) break;
                (heap[parent], heap[i]) = (heap[i], heap[parent]);
                i = parent;
            }
        }

        private static (float cost, uint id) HeapPop(List<(float cost, uint id)> heap)
        {
            var root = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int left = (i << 1) + 1;
                int right = left + 1;
                int smallest = i;
                if (left < heap.Count && heap[left].cost < heap[smallest].cost) smallest = left;
                if (right < heap.Count && heap[right].cost < heap[smallest].cost) smallest = right;
                if (smallest == i) break;
                (heap[i], heap[smallest]) = (heap[smallest], heap[i]);
                i = smallest;
            }
            return root;
        }
    }
}
