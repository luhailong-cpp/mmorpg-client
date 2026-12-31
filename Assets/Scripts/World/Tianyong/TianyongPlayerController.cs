using System.Collections.Generic;
using MmorpgClient.Game;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.World.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Local-player movement for Tianyong. Public destinations and network
    /// messages use feet/world coordinates. The actor root is the feet point;
    /// the CharacterController centre is offset upward by half its height.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TianyongPlayerController : MonoBehaviour
    {
        private const float BaseMoveSpeed = 9f;
        private const float DefaultMoveSpeed = BaseMoveSpeed * TianyongMapConfig.PlayerMovementSpeedMultiplier;
        private const float DefaultHeight = 1.8f;
        private const float DefaultRadius = 0.38f;
        private const float DefaultStepOffset = 0.35f;
        private const float TurnSpeed = 14f;
        private const float Gravity = 20f;
        private const float FallLimit = -5f;

        private readonly List<Vector3> _path = new();
        private GameClient _client;
        private IMapNavigation _navigation;
        private TianyongMapConfig _mapConfig;
        private Vector3 _fallbackSpawn = TianyongMapDefinition.DefaultSpawn;
        private Camera _camera;
        private CharacterController _motor;
        private float _motorScale;
        private int _waypoint;
        private bool _moving;
        private float _nextSyncAt;
        // Heading and time of the last movement report, for the turn-triggered sync.
        private Vector3 _reportedDirection;
        private Vector3 _reportedFeet;
        private float _reportedAt = -100f;
        private const float SyncInterval = 0.25f;
        // A turn sharper than ~20 degrees is reported right away instead of waiting for the
        // next periodic sync: remote clients extrapolate along the last reported velocity, so
        // an unreported turn shows up there as up to SyncInterval * speed of
        // running straight on, then a pull back. The minimum spacing keeps a continuously
        // curving walk at ~8 reports/s, inside the gate's MoveSync quota (20 per ~2 s window).
        private const float TurnSyncCosine = 0.94f;
        private const float TurnSyncMinInterval = 0.12f;
        private float _moveSpeed = DefaultMoveSpeed;
        private float _arrivalDistance = 0.35f;
        private Vector3? _networkTarget;
        private const float RecoveryBurstWindow = 2f;
        private const int RecoveryBurstLimit = 3;

        private Vector3 _debugDirection;
        private bool _debugIgnoreMask;
        private bool _ignoreLocalInput;
        private bool _pendingReport;
        private float _lastRecoveryAt = -100f;
        private int _recoveryBurst;
        private float _lastReplanAt = -100f;
        private int _replanBurst;
        private const int MaxReplansOnBlock = 3;
        private Vector3? _destination;
        private int _replanOnBlock;
        private bool _alreadyAtApproachTarget;

        // ── 组队跟随:服务器驱动(服务端 docs/design/team-follow-server-trail.md §5)──────────
        private bool _serverDriven;
        private ProtagonistPresentationHfsm _presentation;
        private float _nextControlledHintAt = -100f;
        private const float ControlledHintIntervalSeconds = 1.5f;

        public CharacterController Motor => _motor;
        public bool IsMoving => _moving;

        /// <summary>
        /// 组队跟随中本地角色由服务器驱动。为 true 时:不按点击 / 键盘走、不上报 MoveStart / MoveSync / MoveStop
        /// (服务器整条丢弃),CharacterController 关掉 —— 位置由 <see cref="ActorWorld"/> 按发给自己的
        /// ActorMoveS2C 写,与远端角色同一套插值;TeleportS2C 照常吸附。玩家的点击 / 按键只触发
        /// <see cref="FollowInputRejected"/>(界面提示)。脚本化方向(<see cref="SetDebugDirection"/>)同样不生效。
        /// 只由 <see cref="ActorWorld.SetLocalServerDriven"/> 与 Initialize 设置。
        /// </summary>
        public bool ServerDriven => _serverDriven;

        /// <summary>服务器驱动期间,玩家点了地面或按了方向键(每次点击 / 每帧按住各触发一次,订阅方自己限频)。</summary>
        public event System.Action FollowInputRejected;

        /// <summary>点击目标不可到达时通知界面，不接受部分路径。</summary>
        public event System.Action<string> NavigationRejected;

        /// <summary>
        /// 进入 / 退出服务器驱动。两个方向都丢掉当前路径、不发停步:进入时服务器已经在驱动(上报会被丢弃),
        /// 退出时人是站着交回来的(停止驱动前服务器已补过停步广播),下一次输入从当前显示位置照常发 MoveStart。
        /// </summary>
        public void SetServerDriven(bool driven)
        {
            if (_serverDriven == driven) return;
            _serverDriven = driven;
            _destination = null;
            _pendingReport = false;
            CancelPath(false);
            // 被驱动期间 transform 由 ActorWorld 直接写;CharacterController 开着会在下一次 Move 时按它自己的位置把人拽回去。
            // 重新打开时它取 transform 当前的位置。
            if (_motor != null) _motor.enabled = !driven;
        }

        /// <summary>
        /// Acceptance-only switch: when true, <see cref="MoveInDirection"/>
        /// skips the client walk-mask check so a scripted drive can push into
        /// a wall and prove that the *server* still blocks and corrects it
        /// (MoveAck). Never enable for real input.
        /// </summary>
        public void SetDebugIgnoreMask(bool ignore) => _debugIgnoreMask = ignore;

        /// <summary>
        /// Acceptance-only switch: when true, real local input (mouse clicks
        /// AND the keyboard/joystick movement axes) no longer moves the actor,
        /// so a scripted drive (TianyongSandboxAutoDrive) owns movement
        /// exclusively. SetDebugDirection and ClickAt keep working, so the
        /// drive still exercises the real motor and click-to-move paths.
        /// <para>
        /// Both halves are needed. A stray click while the player window takes
        /// focus walks the actor off its observation point; and a stray key is
        /// worse, because <see cref="ReadKeyboardDirection"/> outranks path
        /// following (it clears _path every frame it is non-zero), so a single
        /// held arrow key silently converts a click-to-move test into a
        /// free-walk test. That is not hypothetical: the 2026-09-08 acceptance
        /// run was captured while the operator was typing, the player window
        /// had focus, and every click-to-move frame in it showed the actor
        /// walking along Z while the ring sat correctly on the clicked point
        /// several units away. Gating only the mouse let that through.
        /// </para>
        /// </summary>
        public void SetScriptedInputOwner(bool owned) => _ignoreLocalInput = owned;

        /// <summary>The client-side walk mask this controller validates against (null before Initialize).</summary>
        public TianyongNavigationGrid Navigation => _navigation as TianyongNavigationGrid;
        private bool UsesPreciseNetworkMovement => _client != null && Navigation?.PreciseNetworkMovement == true;

        /// <summary>当前地图使用的导航；旧地图的网格接口仍可通过 Navigation 获取。</summary>
        public IMapNavigation ActiveNavigation => _navigation;

        /// <summary>
        /// End point of the path currently being walked, i.e. the destination
        /// the actor actually adopted, or null when it is not path-following.
        /// This is the exact point <see cref="ClickAt"/> drops the click ring
        /// on, so an acceptance run can assert "the ring never lies" straight
        /// from the log instead of measuring pixels.
        /// </summary>
        public Vector3? PathDestination => _waypoint < _path.Count ? _path[^1] : (Vector3?)null;

        /// <summary>
        /// Scripted movement input in world XZ (unit-length or zero). Non-zero
        /// overrides the keyboard exactly like a held WASD key and is not
        /// subject to the UI keyboard gate, so automated acceptance runs
        /// (DevAutoPilot -moveTest) can drive the real motor/network path
        /// without synthesising key presses. Zero restores keyboard control.
        /// </summary>
        public void SetDebugDirection(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            _debugDirection = worldDirection.sqrMagnitude > 0.0001f
                ? worldDirection.normalized
                : Vector3.zero;
        }

        /// <summary>The actor's authoritative ground/feet position in world space.</summary>
        public Vector3 FeetPosition
        {
            get
            {
                if (_motor == null)
                    return transform.position;
                return transform.TransformPoint(
                    _motor.center + Vector3.down * (_motor.height * 0.5f));
            }
        }

        public void Initialize(
            GameClient client,
            IMapNavigation navigation,
            Camera worldCamera)
            => Initialize(client, navigation, worldCamera, TianyongMapConfig.LoadDefault());

        public void Initialize(
            GameClient client,
            IMapNavigation navigation,
            Camera worldCamera,
            TianyongMapConfig config,
            Vector3? fallbackSpawn = null,
            float? motorScale = null)
        {
            // Root position is the public/server feet coordinate. Do not infer
            // it from a prefab's pre-existing CharacterController settings;
            // Initialize is also responsible for normalising those settings.
            var initialFeet = transform.position;
            // A bad candidate must not stop or rebind the currently active player.
            var resolvedFallback = ResolveFallbackSpawn(navigation, initialFeet, fallbackSpawn);
            StopMoving();

            _client = client;
            _navigation = navigation;
            _mapConfig = config;
            _fallbackSpawn = resolvedFallback;
            _camera = worldCamera;

            foreach (var collider in GetComponents<Collider>())
            {
                if (collider is CharacterController) continue;
                collider.enabled = false;
                Destroy(collider);
            }

            _motor = GetComponent<CharacterController>();
            if (_motor == null)
            {
                // Unity validates CharacterController's default stepOffset against lossyScale inside AddComponent;
                // small map visual scales (e.g. map40140 = 0.211) violate it before ConfigureMotor runs.
                var lossy = transform.lossyScale;
                bool needsNeutralScale = Mathf.Abs(lossy.x) < 0.99f || Mathf.Abs(lossy.y) < 0.99f || Mathf.Abs(lossy.z) < 0.99f;
                var savedScale = transform.localScale;
                if (needsNeutralScale)
                {
                    var parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
                    transform.localScale = new Vector3(
                        Mathf.Abs(parentScale.x) > 1e-4f ? 1f / Mathf.Abs(parentScale.x) : 1f,
                        Mathf.Abs(parentScale.y) > 1e-4f ? 1f / Mathf.Abs(parentScale.y) : 1f,
                        Mathf.Abs(parentScale.z) > 1e-4f ? 1f / Mathf.Abs(parentScale.z) : 1f);
                }
                try
                {
                    _motor = gameObject.AddComponent<CharacterController>();
                    _motor.stepOffset = 0f;
                }
                finally
                {
                    if (needsNeutralScale) transform.localScale = savedScale;
                }
            }

            ConfigureMotor(navigation, motorScale);

            // 上一轮服务器驱动可能把 CharacterController 关着留下(控制器被禁用后重新挂上):先复位成自己驱动。
            if (_serverDriven)
            {
                _serverDriven = false;
                _motor.enabled = true;
            }

            if (_navigation != null && !_navigation.IsWalkable(initialFeet))
                initialFeet = _fallbackSpawn;
            WarpTo(initialFeet);
            // 再按 ActorWorld 的当前状态对齐:服务器驱动的通知可能早于控制器挂上(换图后服务端先把人接到队长身后)。
            SetServerDriven(client?.World != null && client.World.LocalServerDriven);
            BindPresentation(client?.Presentation);
        }

        private void BindPresentation(ProtagonistPresentationHfsm presentation)
        {
            if (ReferenceEquals(_presentation, presentation)) return;
            if (_presentation != null)
                _presentation.OnModeChanged -= HandlePresentationModeChanged;
            _presentation = presentation;
            if (_presentation != null)
            {
                _presentation.OnModeChanged += HandlePresentationModeChanged;
                if (!_serverDriven && _presentation.CurrentMode == ProtagonistPresentationMode.Controlled)
                    CancelPath(true);
            }
        }

        private void UnbindPresentation()
        {
            if (_presentation == null) return;
            _presentation.OnModeChanged -= HandlePresentationModeChanged;
            _presentation = null;
        }

        private void HandlePresentationModeChanged(ProtagonistPresentationMode _, ProtagonistPresentationMode next)
        {
            if (!_serverDriven && next == ProtagonistPresentationMode.Controlled)
                CancelPath(true);
        }

        private void NotifyControlledInputBlocked()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextControlledHintAt) return;
            _nextControlledHintAt = now + ControlledHintIntervalSeconds;
            string message = UiText.Get(UiTextIds.WORLD_TIANYONG_0025);
            NavigationRejected?.Invoke(message);
            UiDomainEvents.PublishToast(message, isError: true);
        }

        private void ConfigureMotor(IMapNavigation navigation, float? motorScale)
        {
            var scale = transform.lossyScale;
            float scaleY = Mathf.Max(0.05f, Mathf.Abs(scale.y));
            float scaleXZ = Mathf.Max(0.05f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
            _motorScale = Mathf.Clamp(motorScale ?? scaleY, 0.1f, 4f);
            _moveSpeed = (_mapConfig != null ? _mapConfig.MoveSpeed : DefaultMoveSpeed) * _motorScale;
            var height = navigation != null && navigation.IsAuthoredFlat ? 1.8f : _mapConfig != null ? _mapConfig.PlayerHeight : DefaultHeight;
            var radius = navigation != null && navigation.IsAuthoredFlat ? 0.4f : _mapConfig != null ? _mapConfig.PlayerRadius : DefaultRadius;
            var stepOffset = navigation != null && navigation.IsAuthoredFlat ? 0.3f : _mapConfig != null ? _mapConfig.PlayerStepOffset : DefaultStepOffset;
            height = Mathf.Max(0.5f, height);
            radius = Mathf.Clamp(radius, 0.1f, height * 0.49f);
            // 胶囊尺寸随根节点缩放，反算局部尺寸以保留原地图的碰撞范围与落脚点。
            _motor.stepOffset = 0f;
            _motor.height = height * _motorScale / scaleY;
            _motor.radius = radius * _motorScale / scaleXZ;
            _motor.center = Vector3.up * (_motor.height * 0.5f);
            _motor.stepOffset = Mathf.Clamp(stepOffset, 0f, height * 0.49f) * _motorScale;
            _motor.slopeLimit = 45f;
            _motor.skinWidth = Mathf.Clamp(radius * 0.15f, 0.02f, 0.1f);
            _motor.minMoveDistance = 0f;
            _arrivalDistance = Mathf.Max(0.25f, radius * 0.9f) * _motorScale;
        }

        private Vector3 ClampToMap(Vector3 world, float margin = 2f)
            => _navigation != null ? _navigation.ClampXZ(world, margin) : TianyongMapDefinition.ClampXZ(world, margin);

        // A same-runtime map replacement only changes navigation and feet. It
        // must not destroy/recreate actor colliders as first initialization does.
        internal void ApplyPreparedMapNavigation(IMapNavigation navigation, Vector3 fallback, Vector3 feet, float? motorScale = null)
        {
            _navigation = navigation;
            _fallbackSpawn = fallback;
            if (_motor != null) ConfigureMotor(navigation, motorScale);
            WarpTo(feet);
        }

        // The server may already have switched scenes; never report the old feet
        // position while the map owner replaces its navigation transactionally.
        internal void SuspendForMapChange()
        {
            _pendingReport = false;
            _destination = null;
            CancelPath(false);
            enabled = false;
        }

        internal System.Action CaptureMapBinding()
        {
            var navigation = _navigation;
            var fallback = _fallbackSpawn;
            var path = _path.ToArray();
            var waypoint = _waypoint;
            var moving = _moving;
            var networkTarget = _networkTarget;
            var serverDriven = _serverDriven;
            var destination = _destination;
            var pendingReport = _pendingReport;
            var position = transform.position;
            var motorScale = _motorScale;
            var motorEnabled = _motor != null && _motor.enabled;
            var wasEnabled = enabled;
            return () =>
            {
                // Restore the enable flag before the current server-driven state.
                enabled = wasEnabled;
                _navigation = navigation;
                _fallbackSpawn = fallback;
                if (_motor != null) ConfigureMotor(navigation, motorScale);
                _path.Clear();
                _path.AddRange(path);
                _waypoint = waypoint;
                _moving = moving;
                _networkTarget = networkTarget;
                _serverDriven = serverDriven;
                _destination = destination;
                _pendingReport = pendingReport;
                if (_motor != null) _motor.enabled = false;
                transform.position = position;
                if (_motor != null) _motor.enabled = motorEnabled;
            };
        }

        internal static Vector3 ResolveFallbackSpawn(IMapNavigation navigation, Vector3 initialFeet, Vector3? requested)
            => navigation != null ? navigation.ResolveFallbackSpawn(initialFeet, requested) :
                TianyongMapDefinition.ClampXZ(requested ?? TianyongMapDefinition.DefaultSpawn, 2f);

        /// <summary>Immediately places the capsule so its feet land at the supplied world point.</summary>
        public void WarpTo(Vector3 feetPosition)
        {
            CancelPath(false);
            feetPosition = ClampToMap(feetPosition, 2f);

            if (_motor == null)
            {
                transform.position = feetPosition;
                return;
            }

            var wasEnabled = _motor.enabled;
            if (wasEnabled) _motor.enabled = false;
            transform.position += feetPosition - FeetPosition;
            if (wasEnabled) _motor.enabled = true;
        }

        /// <summary>
        /// Authoritative snap from the server (MoveAck reconcile / TeleportS2C).
        /// The server validates against the same walk mask, so the point is
        /// normally legal. If it is not (stale server navdata, a scene without
        /// navdata, or the map-edge clamp in <see cref="WarpTo"/>), the actor
        /// would otherwise be stranded where neither WASD nor click pathing can
        /// move it. Recover to the nearest walkable cell and report that point
        /// back with a MoveStop so the server adopts it (its movement handler
        /// snaps a reported point when its own position is off-mesh) instead of
        /// leaving the two sides disagreeing. Returns true when recovery ran.
        /// </summary>
        public bool WarpFromServer(Vector3 feetPosition)
        {
            // 服务器驱动期间显示的就是服务器的位置:照放,不按本地掩码找落点、不回报、不重新寻路
            // (驱动中没有自己的路径;落点若与本地掩码不一致,下一条移动照样按服务器的走)。
            if (_serverDriven)
            {
                WarpTo(feetPosition);
                return false;
            }

            // A correction while click-pathing must not silently drop the
            // player's destination (WarpTo clears the path): re-plan from the
            // corrected point once the warp is done.
            var destination = _waypoint < _path.Count ? _path[^1] : (Vector3?)null;
            WarpTo(feetPosition);
            var recovered = WarpFromServerCore();
            if (destination.HasValue)
            {
                // Corrections arriving faster than a few per second while
                // pathing mean client mask and server navmesh disagree about
                // this route; re-planning would just walk back into the
                // disagreement (2026-09-08: 4 corrections/s along a wall).
                // Drop the destination instead and let the player re-click.
                var now = Time.unscaledTime;
                _replanBurst = now - _lastReplanAt < RecoveryBurstWindow ? _replanBurst + 1 : 1;
                _lastReplanAt = now;
                if (_replanBurst <= RecoveryBurstLimit)
                    SetDestination(destination.Value);
                else if (_replanBurst == RecoveryBurstLimit + 1)
                    Debug.LogWarning(
                        $"[TianyongPlayerController] server keeps correcting the click path to {destination.Value}; dropping it");
            }
            return recovered;
        }

        private bool WarpFromServerCore()
        {
            if (_navigation == null || _navigation.IsWalkable(FeetPosition)) return false;

            var stranded = FeetPosition;
            if (!_navigation.TryFindNearestWalkable(stranded, out var recovered))
            {
                if (_navigation.IsAuthoredFlat)
                {
                    Debug.LogError($"[TianyongPlayerController] server position {stranded} does not match the active authored NavMesh; movement remains blocked");
                    return false;
                }
                recovered = _fallbackSpawn;
            }
            if (!_navigation.IsAuthoredFlat) recovered.y = stranded.y;
            WarpTo(recovered);

            // Loop breaker: if the server keeps answering our recovery report
            // with the same off-mask point (client mask and server navmesh
            // disagree about this spot), stop re-reporting after a few rounds
            // and stay on the client-legal point; the next real movement
            // report re-converges from there.
            var now = Time.unscaledTime;
            _recoveryBurst = now - _lastRecoveryAt < RecoveryBurstWindow ? _recoveryBurst + 1 : 1;
            _lastRecoveryAt = now;
            if (_recoveryBurst > RecoveryBurstLimit)
            {
                if (_recoveryBurst == RecoveryBurstLimit + 1)
                    Debug.LogError(
                        $"[TianyongPlayerController] server keeps snapping to non-walkable {stranded}; " +
                        $"giving up recovery reports (client mask and server navmesh disagree here)");
                return true;
            }
            Debug.LogWarning(
                $"[TianyongPlayerController] server snap {stranded} is not walkable; recovered to {FeetPosition}");
            ReportPositionToServer();
            return true;
        }

        /// <summary>
        /// Tells the server where the client actually placed the local actor
        /// (a MoveStop at the current feet point). Used after a client-side
        /// relocation so the authoritative position follows instead of the
        /// next movement report being judged from a stale server point.
        /// The self ActorCreate can be dispatched in the same poll as
        /// NotifyEnterScene, before GameClient flips InGame, so a report that
        /// cannot go out yet is deferred to the first Update where it can.
        /// </summary>
        public void ReportPositionToServer()
        {
            // 服务器驱动期间位置以服务器为准,上报会被整条丢弃,不发。
            if (_client == null || _serverDriven) return;
            _moving = false;
            if (!_client.InGame)
            {
                _pendingReport = true;
                return;
            }
            _pendingReport = false;
            _client.SendMoveStop(FeetPosition, transform.eulerAngles);
        }

        /// <summary>
        /// Routes to a feet/world destination. Returns false when no legal path exists,
        /// and while the team follow is server-driven (<see cref="ServerDriven"/>): the
        /// destination is not adopted and <see cref="FollowInputRejected"/> fires instead.
        /// </summary>
        public bool SetDestination(Vector3 feetDestination)
        {
            _alreadyAtApproachTarget = false;
            if (_serverDriven)
            {
                FollowInputRejected?.Invoke();
                return false;
            }
            if (_presentation != null && _presentation.CurrentMode == ProtagonistPresentationMode.Controlled)
            {
                NotifyControlledInputBlocked();
                return false;
            }

            _replanOnBlock = 0;
            return PlanPath(feetDestination);
        }

        private bool PlanPath(Vector3 feetDestination)
        {
            _alreadyAtApproachTarget = false;
            if (_navigation == null) return false;

            feetDestination = ClampToMap(feetDestination, 2f);
            var feet = FeetPosition;
            feetDestination.y = feet.y;
            _destination = feetDestination;

            _path.Clear();
            _path.AddRange(_navigation.FindApproachPath(feet, feetDestination));
            _waypoint = _path.Count > 1 ? 1 : _path.Count;
            _networkTarget = _path.Count > 0 ? _path[^1] : (Vector3?)null;
            if (_waypoint < _path.Count) return true;

            _destination = null;
            StopMoving();
            if (_path.Count == 1)
            {
                _alreadyAtApproachTarget = true;
                return false;
            }
            if (_navigation.IsAuthoredFlat) NavigationRejected?.Invoke(UiText.Get(UiTextIds.WORLD_TIANYONG_0026));
            return false;
        }

        /// <summary>
        /// A path-following step was refused by the walk mask (the smoothed
        /// segment grazed a blocked cell and the capsule drifted into it).
        /// Re-plan from where the actor actually is instead of stalling in
        /// place; give up after a few attempts so a genuinely unreachable
        /// destination does not loop.
        /// </summary>
        private void HandleBlockedPathStep()
        {
            if (_destination.HasValue && _replanOnBlock < MaxReplansOnBlock)
            {
                _replanOnBlock++;
                if (PlanPath(_destination.Value)) return;
            }
            CancelPath(true);
        }

        private void Update()
        {
            if (_navigation == null || _motor == null) return;

            var keyboardBlocked = GameplayInputGate.IsKeyboardBlocked;
            var pointerBlocked = GameplayInputGate.IsPointerBlocked;
            if (_serverDriven)
            {
                // 组队跟随由服务器驱动:位置由 ActorWorld 按发给自己的移动写,这里不走、不上报、不做落地兜底;
                // 玩家的点击 / 按键只换一句提示。
                NoticeRejectedFollowInput(pointerBlocked, keyboardBlocked);
                return;
            }
            var scriptedControl = _debugDirection.sqrMagnitude > 0.01f;
            if (!scriptedControl && _presentation != null && _presentation.CurrentMode == ProtagonistPresentationMode.Controlled)
            {
                CancelPath(true);
                if (!_ignoreLocalInput)
                {
                    var clicked = !pointerBlocked && _camera != null && Input.GetMouseButtonDown(0);
                    var keyed = !keyboardBlocked && ReadKeyboardDirection().sqrMagnitude > 0.01f;
                    if (clicked || keyed) NotifyControlledInputBlocked();
                }
                return;
            }

            // Safety net: should the floor ever be missing under the motor,
            // put the actor back on the ground plane instead of falling away.
            if (FeetPosition.y < FallLimit)
            {
                var feet = FeetPosition;
                feet.y = 0f;
                WarpTo(feet);
            }

            if (_pendingReport && _client != null && _client.InGame)
                ReportPositionToServer();

            var scripted = _debugDirection.sqrMagnitude > 0.01f;
            if (keyboardBlocked && !scripted)
            {
                // Keep the authored path so movement may resume after an input
                // field/modal releases focus, but stop both motor and network
                // movement while UI owns the keyboard.
                StopMoving();
                return;
            }

            if (!pointerBlocked && !scripted && !_ignoreLocalInput) HandleClick();
            var keyboard = scripted ? _debugDirection
                : _ignoreLocalInput ? Vector3.zero
                : ReadKeyboardDirection();
            if (keyboard.sqrMagnitude > 0.01f)
            {
                _path.Clear();
                _waypoint = 0;
                _networkTarget = null;
                MoveInDirection(keyboard.normalized, Time.deltaTime);
                return;
            }

            if (_waypoint < _path.Count)
            {
                var current = FeetPosition;
                var target = _path[_waypoint];
                target.y = current.y;
                var delta = target - current;
                delta.y = 0f;
                // Near a corner, do not skip it if the shortcut to the next
                // point crosses an obstacle. The old grid keeps its tolerance.
                bool precise = UsesPreciseNetworkMovement;
                bool intermediateWaypoint = _waypoint + 1 < _path.Count;
                var arrival = intermediateWaypoint && (precise || (_navigation.IsAuthoredFlat &&
                    !_navigation.IsSegmentWalkable(current, _path[_waypoint + 1]))) ? .02f : _arrivalDistance;
                if (delta.sqrMagnitude < arrival * arrival)
                {
                    _waypoint++;
                    if (_waypoint >= _path.Count)
                    {
                        StopMoving();
                        return;
                    }

                    target = _path[_waypoint];
                    target.y = current.y;
                    delta = target - current;
                    delta.y = 0f;
                }

                var movementTime = (precise || _navigation.IsAuthoredFlat) && _moveSpeed > 0f
                    ? Mathf.Min(Time.deltaTime, delta.magnitude / _moveSpeed)
                    : Time.deltaTime;
                if (!MoveInDirection(delta.normalized, movementTime))
                    HandleBlockedPathStep();
                return;
            }

            StopMoving();
        }

        private void NoticeRejectedFollowInput(bool pointerBlocked, bool keyboardBlocked)
        {
            if (_ignoreLocalInput || FollowInputRejected == null) return;
            var clicked = !pointerBlocked && _camera != null && Input.GetMouseButtonDown(0);
            var keyed = !keyboardBlocked && ReadKeyboardDirection().sqrMagnitude > 0.01f;
            if (clicked || keyed) FollowInputRejected.Invoke();
        }

        private void HandleClick()
        {
            if (_camera == null || !Input.GetMouseButtonDown(0)) return;

            var feet = FeetPosition;
            var ray = _camera.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(Vector3.up, new Vector3(0f, feet.y, 0f));
            if (!plane.Raycast(ray, out var distance)) return;
            var point = ray.GetPoint(distance);
            ClickAt(point);
        }

        /// <summary>
        /// Click-to-move entry shared by the mouse and scripted drives
        /// (TianyongSandboxAutoDrive): routes to the ground point and drops
        /// the click marker on the destination actually adopted, i.e. the
        /// nearest legal cell when the click landed on a roof/canal, so the
        /// feedback never points somewhere the actor will not go.
        /// </summary>
        public bool ClickAt(Vector3 groundPoint)
        {
            float markerScale = Mathf.Clamp(Mathf.Abs(transform.lossyScale.y), 0.1f, 4f);
            if (!SetDestination(groundPoint))
            {
                if (_alreadyAtApproachTarget && _path.Count == 1)
                {
                    TianyongClickMarker.Spawn(_path[0], _camera, markerScale);
                    return true;
                }
                if (_navigation != null && _navigation.IsAuthoredFlat && !_serverDriven)
                {
                    string message = UiText.Get(UiTextIds.WORLD_TIANYONG_0026);
                    NavigationRejected?.Invoke(message);
                    UiDomainEvents.PublishToast(message, isError: true);
                }
                return false;
            }
            TianyongClickMarker.Spawn(_path[^1], _camera, markerScale);
            return true;
        }

        private Vector3 ReadKeyboardDirection()
        {
            if (_camera == null) return Vector3.zero;
            var horizontal = Input.GetAxisRaw("Horizontal");
            var vertical = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(horizontal) + Mathf.Abs(vertical) < 0.01f) return Vector3.zero;

            // "Screen up" on the ground: camera forward for the tilted camera,
            // camera up for the painted city's straight-down camera.
            var forward = _camera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = _camera.transform.up;
                forward.y = 0f;
            }
            var right = _camera.transform.right;
            right.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || right.sqrMagnitude < 0.0001f) return Vector3.zero;
            return forward.normalized * vertical + right.normalized * horizontal;
        }

        /// <summary>Returns false when the walk mask refused the step (the actor stopped).</summary>
        private bool MoveInDirection(Vector3 direction, float deltaTime)
        {
            if (direction.sqrMagnitude < 0.001f)
            {
                StopMoving();
                return false;
            }

            var dt = Mathf.Min(Mathf.Max(deltaTime, 0f), 0.05f);
            var heading = direction.normalized;
            var velocity = heading * _moveSpeed;
            var step = velocity * dt;
            var before = FeetPosition;
            var authored = _navigation.IsAuthoredFlat;
            var exactGrid = UsesPreciseNetworkMovement ? Navigation : null;
            var checkNavigation = authored || exactGrid != null || !_debugIgnoreMask;
            var candidateFeet = ClampToMap(before + step, 2f);
            if (checkNavigation && !CanWalkStep(before, candidateFeet, authored, exactGrid))
            {
                StopMoving();
                return false;
            }

            var reportNow = Time.unscaledTime;
            var online = _client != null && _client.InGame;
            // Even a shallow path bend can cross a blocked corner between reports.
            float turnCosine = exactGrid != null && PathDestination.HasValue ? 0.99999f : TurnSyncCosine;
            bool turned = Vector3.Dot(heading, _reportedDirection) < turnCosine;
            if (online && _moving && exactGrid != null &&
                (turned || !exactGrid.IsSegmentWalkable(_reportedFeet, candidateFeet)))
            {
                // This report ends the old leg at the pivot before moving on the next leg.
                // Wait at the pivot if the Gate's normal MoveSync budget is still occupied.
                if (reportNow < _reportedAt + TurnSyncMinInterval) return true;
                _client.SendMoveSync(before, transform.eulerAngles, velocity);
                RecordMovementReport(before, heading, reportNow);
            }

            var desiredRotation = Quaternion.LookRotation(heading, Vector3.up);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                desiredRotation,
                1f - Mathf.Exp(-TurnSpeed * dt));
            _motor.Move(step + (authored ? Vector3.zero : Vector3.down * (Gravity * dt)));
            // The CharacterController can slide a few centimetres off the
            // intended line (leftover collider edges, capsule skin). The mask
            // check above validated the intended step, not where the motor
            // actually ended up; if that is a cell the mask rejects, put the
            // feet back on the last legal point so a legal walk never reports
            // an illegal position (the server would correct it and the
            // correction would look like a random pull-back to the player).
            if (authored && Mathf.Abs(FeetPosition.y) > 0.00001f && Mathf.Abs(FeetPosition.y) <= 0.02f)
            {
                var flatFeet = FeetPosition;
                flatFeet.y = 0f;
                PlaceFeet(flatFeet);
            }
            if (checkNavigation && !CanWalkStep(before, FeetPosition, authored, exactGrid))
            {
                var back = before;
                if (!authored) back.y = FeetPosition.y;
                PlaceFeet(back);
                if (authored || exactGrid != null)
                {
                    StopMoving();
                    return false;
                }
            }

            if (!_moving)
            {
                _moving = true;
                if (online)
                    _client.SendMoveStart(FeetPosition, transform.eulerAngles, velocity, _networkTarget);
                RecordMovementReport(FeetPosition, heading, reportNow);
            }
            else if (online &&
                     (reportNow >= _nextSyncAt ||
                      (exactGrid == null && reportNow >= _reportedAt + TurnSyncMinInterval && turned)))
            {
                _client.SendMoveSync(FeetPosition, transform.eulerAngles, velocity);
                RecordMovementReport(FeetPosition, heading, reportNow);
            }
            return true;
        }

        private bool CanWalkStep(Vector3 from, Vector3 to, bool authored, TianyongNavigationGrid exactGrid)
            => exactGrid != null ? exactGrid.IsSegmentWalkable(from, to) :
                _navigation.IsWalkable(to) && (!authored || _navigation.IsSegmentWalkable(from, to));

        private void RecordMovementReport(Vector3 feet, Vector3 heading, float time)
        {
            _reportedFeet = feet;
            _reportedDirection = heading;
            _reportedAt = time;
            _nextSyncAt = time + SyncInterval;
        }

        /// <summary>Moves the feet without touching the current path or network state.</summary>
        private void PlaceFeet(Vector3 feetPosition)
        {
            if (_motor == null)
            {
                transform.position = feetPosition;
                return;
            }
            var wasEnabled = _motor.enabled;
            if (wasEnabled) _motor.enabled = false;
            transform.position += feetPosition - FeetPosition;
            if (wasEnabled) _motor.enabled = true;
        }

        private void CancelPath(bool notifyServer)
        {
            _path.Clear();
            _waypoint = 0;
            _networkTarget = null;
            if (notifyServer) StopMoving();
            else _moving = false;
        }

        private void StopMoving()
        {
            if (!_moving) return;
            _moving = false;
            if (_client != null && _client.InGame && !_serverDriven)
                _client.SendMoveStop(FeetPosition, transform.eulerAngles);
        }

        private void OnDisable()
        {
            StopMoving();
            // 服务器驱动的标记不在这里清:它归 ActorWorld 管,禁用期间照样会被切换(SetServerDriven 是普通方法),
            // 重新挂上时 Initialize 再对齐一次。
        }

        private void OnDestroy()
        {
            UnbindPresentation();
        }
    }
}
