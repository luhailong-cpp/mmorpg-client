using System;

namespace MmorpgClient.Game.WorldTravel
{
    public enum CrossMapNavState
    {
        Idle = 0,
        WalkingToPortal = 1,
        WaitingSceneTransition = 2,
        WalkingToFinalTarget = 3,
    }

    public enum CrossMapNavEndReason
    {
        None = 0,
        Arrived = 1,
        ManualOverride = 2,
        BattleStarted = 3,
        TeamFollowActive = 4,
        Disconnected = 5,
        Unreachable = 6,
        TransitionFailed = 7,
        MaxReplansExceeded = 8,
    }

    /// <summary>
    /// 跨图分层自动寻路状态机（纯 C#、无 UnityEngine 依赖、单线程确定性）：
    /// - 宏观调用 <see cref="CrossMapRoutePlanner.PlanShortestTime"/>（或 BFS）计算跨图序列；
    /// - 微观通知宿主把当前地图的 <c>TianyongPlayerController</c> 导向本跳出口或最终目标点；
    /// - 切图落地后校验 <c>(playerId, sessionGeneration)</c>，自动续跑下一跳；偏离预期地图时最多重规划 1 次；
    /// - 手动操作、战斗、组队跟随、断线或切图失败一律干净取消，绝不残留跨会话回调。
    /// </summary>
    public sealed class CrossMapAutoNavigator
    {
        public const int MaxReplansPerJourney = 1;
        public const float DefaultFinalArrivalToleranceMeters = 1.6f;

        private WorldPortalGraph _graph;
        private CrossMapRoutePlan _plan;
        private int _stepIndex;
        private int _replanCount;
        private ulong _boundPlayerId;
        private int _boundSessionGeneration;
        private uint _targetSceneId;
        private double? _targetUnityX;
        private double? _targetUnityZ;
        private bool _useShortestTime;
        private Func<WorldPortalEdge, bool> _edgeFilter;

        public CrossMapNavState State { get; private set; } = CrossMapNavState.Idle;
        public CrossMapRoutePlan CurrentPlan => _plan;
        public int CurrentStepIndex => _stepIndex;
        public uint TargetSceneId => _targetSceneId;
        public bool IsActive => State != CrossMapNavState.Idle;

        public CrossMapRouteStep? ActiveStep =>
            _plan != null && _stepIndex >= 0 && _stepIndex < _plan.Steps.Count
                ? _plan.Steps[_stepIndex]
                : (CrossMapRouteStep?)null;

        /// <summary>要求当前地图控制器走往指定 Unity (x, z) 坐标。</summary>
        public event Action<uint, double, double> WalkDestinationRequested;

        /// <summary>玩家到达当前跳出口触发点，要求发起无缝切图（传入 portalId 与目标图）。</summary>
        public event Action<WorldPortalEdge> PortalTransitionRequested;

        /// <summary>状态变更通知（供 UI/HUD 轻提示展示当前跨图寻路进度）。</summary>
        public event Action<CrossMapNavState, CrossMapRoutePlan, int> StateChanged;

        /// <summary>寻路结束（成功抵达或被取消/失败）。</summary>
        public event Action<CrossMapNavEndReason, uint> JourneyEnded;

        public bool StartJourney(
            WorldPortalGraph graph,
            ulong playerId,
            int sessionGeneration,
            uint currentSceneId,
            double currentUnityX,
            double currentUnityZ,
            uint targetSceneId,
            double? targetUnityX = null,
            double? targetUnityZ = null,
            bool useShortestTime = true,
            Func<WorldPortalEdge, bool> edgeFilter = null)
        {
            CancelInternal(CrossMapNavEndReason.None, notify: false);

            if (graph == null || currentSceneId == 0u || targetSceneId == 0u)
            {
                JourneyEnded?.Invoke(CrossMapNavEndReason.Unreachable, targetSceneId);
                return false;
            }

            _graph = graph;
            _boundPlayerId = playerId;
            _boundSessionGeneration = sessionGeneration;
            _targetSceneId = targetSceneId;
            _targetUnityX = targetUnityX;
            _targetUnityZ = targetUnityZ;
            _useShortestTime = useShortestTime;
            _edgeFilter = edgeFilter;
            _replanCount = 0;

            return PlanAndBeginFrom(currentSceneId, currentUnityX, currentUnityZ);
        }

        /// <summary>每帧检查当前图角色位置：到达当前跳出口时自动请求无缝切图，到达最终坐标时收口完成。</summary>
        public void Tick(
            ulong playerId,
            int sessionGeneration,
            uint currentSceneId,
            double playerUnityX,
            double playerUnityZ)
        {
            if (!IsActive) return;
            if (!MatchesSession(playerId, sessionGeneration))
            {
                CancelInternal(CrossMapNavEndReason.Disconnected, notify: true);
                return;
            }

            if (State == CrossMapNavState.WalkingToPortal)
            {
                var step = ActiveStep;
                if (!step.HasValue || step.Value.FromSceneId != currentSceneId) return;
                if (!_graph.TryGetPortal(step.Value.PortalId, out var edge))
                {
                    CancelInternal(CrossMapNavEndReason.Unreachable, notify: true);
                    return;
                }

                double dist = Euclidean(playerUnityX, playerUnityZ, edge.FromUnityX, edge.FromUnityZ);
                if (dist <= edge.TriggerRadiusMeters)
                {
                    SetState(CrossMapNavState.WaitingSceneTransition);
                    PortalTransitionRequested?.Invoke(edge);
                }
            }
            else if (State == CrossMapNavState.WalkingToFinalTarget)
            {
                if (currentSceneId != _targetSceneId) return;
                if (!_targetUnityX.HasValue || !_targetUnityZ.HasValue)
                {
                    Complete(CrossMapNavEndReason.Arrived);
                    return;
                }
                double dist = Euclidean(playerUnityX, playerUnityZ, _targetUnityX.Value, _targetUnityZ.Value);
                if (dist <= DefaultFinalArrivalToleranceMeters)
                {
                    Complete(CrossMapNavEndReason.Arrived);
                }
            }
        }

        /// <summary>切图完成且新地图导航就绪后调用，自动推进下一跳或最终目标点。</summary>
        public void OnSceneEntered(
            ulong playerId,
            int sessionGeneration,
            uint enteredSceneId,
            double landedUnityX,
            double landedUnityZ)
        {
            if (!IsActive) return;
            if (!MatchesSession(playerId, sessionGeneration))
            {
                CancelInternal(CrossMapNavEndReason.Disconnected, notify: true);
                return;
            }

            if (enteredSceneId == _targetSceneId)
            {
                if (_targetUnityX.HasValue && _targetUnityZ.HasValue)
                {
                    SetState(CrossMapNavState.WalkingToFinalTarget);
                    WalkDestinationRequested?.Invoke(_targetSceneId, _targetUnityX.Value, _targetUnityZ.Value);
                }
                else
                {
                    Complete(CrossMapNavEndReason.Arrived);
                }
                return;
            }

            // 正常沿规划路线进入下一跳
            var step = ActiveStep;
            if (step.HasValue && step.Value.ToSceneId == enteredSceneId)
            {
                _stepIndex++;
                if (_stepIndex < _plan.Steps.Count)
                {
                    var next = _plan.Steps[_stepIndex];
                    SetState(CrossMapNavState.WalkingToPortal);
                    WalkDestinationRequested?.Invoke(enteredSceneId, next.ExitUnityX, next.ExitUnityZ);
                    return;
                }
            }

            // 落地地图偏离预期（例如服务端回城/重定向）：最多重规划 1 次，防无限死循环
            if (_replanCount >= MaxReplansPerJourney)
            {
                CancelInternal(CrossMapNavEndReason.MaxReplansExceeded, notify: true);
                return;
            }
            _replanCount++;
            PlanAndBeginFrom(enteredSceneId, landedUnityX, landedUnityZ);
        }

        public void OnTransitionFailed()
        {
            if (State == CrossMapNavState.WaitingSceneTransition)
                CancelInternal(CrossMapNavEndReason.TransitionFailed, notify: true);
        }

        public void Cancel(CrossMapNavEndReason reason)
        {
            if (!IsActive) return;
            CancelInternal(reason, notify: true);
        }

        private bool PlanAndBeginFrom(uint sceneId, double x, double z)
        {
            var plan = _useShortestTime
                ? CrossMapRoutePlanner.PlanShortestTime(
                    _graph, sceneId, x, z, _targetSceneId, _targetUnityX, _targetUnityZ, _edgeFilter)
                : CrossMapRoutePlanner.PlanMinHops(_graph, sceneId, _targetSceneId, _edgeFilter);

            if (!plan.Reachable)
            {
                CancelInternal(CrossMapNavEndReason.Unreachable, notify: true);
                return false;
            }

            _plan = plan;
            _stepIndex = 0;

            if (plan.Steps.Count == 0)
            {
                if (_targetUnityX.HasValue && _targetUnityZ.HasValue)
                {
                    SetState(CrossMapNavState.WalkingToFinalTarget);
                    WalkDestinationRequested?.Invoke(_targetSceneId, _targetUnityX.Value, _targetUnityZ.Value);
                }
                else
                {
                    Complete(CrossMapNavEndReason.Arrived);
                }
                return true;
            }

            var first = plan.Steps[0];
            SetState(CrossMapNavState.WalkingToPortal);
            WalkDestinationRequested?.Invoke(sceneId, first.ExitUnityX, first.ExitUnityZ);
            return true;
        }

        private bool MatchesSession(ulong playerId, int sessionGeneration)
            => playerId == _boundPlayerId && sessionGeneration == _boundSessionGeneration;

        private void SetState(CrossMapNavState next)
        {
            State = next;
            StateChanged?.Invoke(State, _plan, _stepIndex);
        }

        private void Complete(CrossMapNavEndReason reason)
        {
            uint target = _targetSceneId;
            ClearRuntimeState();
            StateChanged?.Invoke(CrossMapNavState.Idle, null, 0);
            JourneyEnded?.Invoke(reason, target);
        }

        private void CancelInternal(CrossMapNavEndReason reason, bool notify)
        {
            uint target = _targetSceneId;
            ClearRuntimeState();
            if (notify)
            {
                StateChanged?.Invoke(CrossMapNavState.Idle, null, 0);
                JourneyEnded?.Invoke(reason, target);
            }
        }

        private void ClearRuntimeState()
        {
            State = CrossMapNavState.Idle;
            _plan = null;
            _stepIndex = 0;
            _replanCount = 0;
            _targetSceneId = 0u;
            _targetUnityX = null;
            _targetUnityZ = null;
            _edgeFilter = null;
        }

        private static double Euclidean(double ax, double az, double bx, double bz)
        {
            double dx = ax - bx;
            double dz = az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
