using System.Collections.Generic;
using MmorpgClient.World.Tianyong;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.World
{
    /// <summary>
    /// Per-actor visual state. Cheap GameObjects (cubes for players,
    /// cylinders for NPCs) parented under the world container. The local
    /// player is highlighted in green.
    /// </summary>
    public sealed class ActorView
    {
        public ulong Entity;
        public ActorKind Kind;
        public ulong ConfigId;
        /// <summary>Stable server actor guid (player_id for players), distinct from the scene Entity handle.</summary>
        public ulong PlayerId;
        /// <summary>Resolved catalog id, or null while no role appearance metadata is available.</summary>
        public string CharacterId;
        public GameObject Go;
        /// <summary>World-space nameplate (3D TextMeshPro) built by <see cref="WorldNameplate"/>.</summary>
        public TMPro.TMP_Text Label;

        // Interpolation state. We snap on first sample, then linearly
        // interpolate from current transform toward _target* over
        // InterpDuration seconds. Server send rate is sparse (start / stop /
        // direction-change), so we extrapolate using _velocity in between.
        public UnityEngine.Vector3 TargetPos;
        public UnityEngine.Vector3 TargetEuler;
        public UnityEngine.Vector3 Velocity;     // m/s in Unity space
        public float   InterpStart;  // realtimeSinceStartup
        public float   InterpDuration;
        public UnityEngine.Vector3 InterpFromPos;
        public UnityEngine.Vector3 InterpFromEuler;
        public bool    HasTarget;
        internal float LastTickClock;
    }

    public enum ActorKind { Unknown = 0, Player = 1, Npc = 2 }

    /// <summary>
    /// Holds the live actor cache and renders one primitive per entity.
    /// Drives the visual layer reactively: <see cref="OnActorCreate"/>,
    /// <see cref="OnActorDestroy"/>, etc. are called from the dispatcher.
    /// </summary>
    public sealed class ActorWorld
    {
        private readonly Dictionary<ulong, ActorView> _actors = new();
        private readonly string _rootName;
        private UnityEngine.Transform _root;
        private ulong _localEntity;
        private bool _hasLocal;
        // SetLocalPlayer was called for an entity that has not spawned yet;
        // SpawnActor promotes it to _hasLocal when that entity arrives.
        private bool _pendingLocal;
        private readonly MaterialPropertyBlock _colorProperties = new();
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");
        private static readonly int BaseColorProperty = Shader.PropertyToID("_BaseColor");

        public ActorWorld(string rootName = "[ActorWorld]", UnityEngine.Transform rootParent = null)
        {
            _rootName = rootName;
            var go = GameObject.Find(rootName) ?? new GameObject(rootName);
            _root = go.transform;
            // A pre-existing root may already live under the persistent
            // AppRoot. A null argument means "leave ownership unchanged",
            // not "detach it back into the active scene".
            if (rootParent != null)
                SetRootParent(rootParent);
        }

        public IReadOnlyDictionary<ulong, ActorView> Actors => _actors;
        public ulong LocalEntity => _localEntity;
        public UnityEngine.Transform Root => _root;

        public event System.Action<ActorView> OnActorSpawned;
        public event System.Action<ulong> OnActorDespawned;
        public event System.Action<ActorView> OnLocalPlayerChanged;

        /// <summary>
        /// Resolves the readable name shown on an actor's nameplate. Returning
        /// null/empty falls back to a kind label ("玩家" / "NPC" / "?"). Queried
        /// on spawn, on every recolor and again when the local player binding
        /// changes (the local entity is usually bound after its spawn).
        /// </summary>
        public System.Func<ActorView, string> DisplayNameProvider;

        /// <summary>Resolves server-known role appearance; null retains the legacy fallback for unknown actors.</summary>
        public System.Func<ActorView, string> AppearanceProvider;

        /// <summary>
        /// Monotonic seconds used to time remote interpolation. Tests replace it to drive
        /// <see cref="ApplyMove"/> / <see cref="Tick(float)"/> deterministically.
        /// </summary>
        public System.Func<float> Clock = () => Time.realtimeSinceStartup;

        /// <summary>
        /// How long a remote actor keeps coasting on its last reported velocity when no
        /// further sample arrives. A walking actor reports at least every 0.25 s, so a full
        /// second of silence means the "stopped" message was lost or never sent (the mover
        /// disconnected, or the server froze it for a battle); without this cap the actor
        /// would run on in a straight line forever.
        /// </summary>
        public const float MaxExtrapolationSeconds = 1f;

        /// <summary>
        /// Places the actor container under the persistent application root.
        /// Network positions remain actor-local coordinates, so the default
        /// path normalizes the root transform after reparenting.
        /// </summary>
        public void SetRootParent(UnityEngine.Transform parent, bool worldPositionStays = false)
        {
            if (_root == null)
                _root = new GameObject(_rootName).transform;

            _root.SetParent(parent, worldPositionStays);
            if (worldPositionStays) return;
            _root.localPosition = UnityEngine.Vector3.zero;
            _root.localRotation = Quaternion.identity;
            _root.localScale = UnityEngine.Vector3.one;
        }

        /// <summary>
        /// True while a spawned actor is bound as the local player. Entity ids
        /// are raw entt handles from the server and 0 is a perfectly valid one
        /// (the first actor created on a fresh scene process), so "no local
        /// player" is tracked explicitly instead of as LocalEntity == 0.
        /// </summary>
        public bool HasLocalPlayer => _hasLocal;

        private float _actorVisualScale = 1f;

        /// <summary>当前地图锁定的人物/NPC 视觉缩放倍数（仅缩放角色表现根节点，不改变服务端世界坐标）。</summary>
        public float ActorVisualScale => _actorVisualScale;

        public void SetActorVisualScale(float scale)
        {
            float clamped = Mathf.Clamp(scale, 0.1f, 4f);
            _actorVisualScale = clamped;
            var vec = UnityEngine.Vector3.one * clamped;
            foreach (var v in _actors.Values)
            {
                if (v?.Go == null) continue;
                // CharacterController.stepOffset is in world units; clamp before shrinking localScale to avoid PhysX errors.
                if (v.Go.TryGetComponent<CharacterController>(out var motor))
                {
                    float maxStep = Mathf.Max(0f, Mathf.Max(motor.height, motor.radius * 2f) * clamped * 0.49f);
                    if (motor.stepOffset > maxStep) motor.stepOffset = maxStep;
                }
                v.Go.transform.localScale = vec;
            }
        }

        /// <summary>
        /// 组队跟随中本地角色由服务器驱动(服务端 docs/design/team-follow-server-trail.md §5):
        /// 为 true 时本地角色和远端角色一样,按发给自己的 <c>ActorMoveS2C</c> 插值 / 外推显示,
        /// 本地控制器不按输入走、不上报移动。只由 GameClient 按 <c>TeamFollowStateS2C</c> 设置;
        /// <see cref="Clear"/>(换场景 / 断线)时复位,服务端重新接上后会再推一次。
        /// </summary>
        public bool LocalServerDriven { get; private set; }

        /// <summary>
        /// 进入 / 退出服务器驱动。进入时从当前显示位置等第一条移动;退出时先落到最后一条移动给的位置
        /// (服务端停止驱动前补发过停步,插值可能还没走完),再交回本地控制器,不再外推。
        /// 本地角色已有控制器时同步切换它的模式;控制器晚于本调用挂上时,它在 Initialize 里自己按
        /// <see cref="LocalServerDriven"/> 对齐。
        /// </summary>
        public void SetLocalServerDriven(bool driven)
        {
            if (LocalServerDriven == driven) return;
            LocalServerDriven = driven;
            if (!_hasLocal || !_actors.TryGetValue(_localEntity, out var local) || local.Go == null) return;
            if (!driven && local.HasTarget)
            {
                local.Go.transform.localPosition = local.TargetPos;
                local.Go.transform.localEulerAngles = local.TargetEuler;
            }
            local.HasTarget = false;
            local.Velocity = UnityEngine.Vector3.zero;
            var movement = local.Go.GetComponent<TianyongPlayerController>();
            if (movement != null) movement.SetServerDriven(driven);
        }

        private bool IsLocal(ulong entity) => _hasLocal && entity == _localEntity;

        // 本地角色此刻是不是由客户端自己的控制器驱动(不是就走远端角色的插值路径)。
        private bool IsLocallyControlled(ulong entity) => IsLocal(entity) && !LocalServerDriven;

        /// <summary>
        /// Binds <paramref name="entity"/> as the local player. GameClient
        /// spawns the actor first and binds afterwards; binding before the
        /// spawn is also allowed: the binding stays pending (HasLocalPlayer
        /// false, LocalEntity set) and SpawnActor promotes it, colouring the
        /// actor as local and raising <see cref="OnLocalPlayerChanged"/> then.
        /// </summary>
        public void SetLocalPlayer(ulong entity)
        {
            var hadLocal = _hasLocal;
            var previousLocal = _localEntity;
            _localEntity = entity;
            _hasLocal = _actors.ContainsKey(entity);
            _pendingLocal = !_hasLocal;

            if (hadLocal && previousLocal != entity &&
                _actors.TryGetValue(previousLocal, out var previous))
            {
                Recolor(previous);
                RefreshAppearance(previous);
            }

            if (_actors.TryGetValue(entity, out var v))
            {
                v.HasTarget = false;
                v.Velocity = UnityEngine.Vector3.zero;
                Recolor(v);
                RefreshAppearance(v);
                OnLocalPlayerChanged?.Invoke(v);
            }
            else if (hadLocal)
            {
                OnLocalPlayerChanged?.Invoke(null);
            }
        }

        public void SpawnActor(ulong entity, ActorKind kind, ulong configId,
                       UnityEngine.Vector3 position, UnityEngine.Vector3 eulerDeg, ulong playerId = 0)
        {
            if (_actors.ContainsKey(entity)) return; // dedupe

            // A SetLocalPlayer that ran before this spawn lands now, so the
            // nameplate/primitive below are built with the local colours.
            var promotedToLocal = _pendingLocal && entity == _localEntity;
            if (promotedToLocal)
            {
                _pendingLocal = false;
                _hasLocal = true;
            }

            var prim = kind == ActorKind.Player
                ? GameObject.CreatePrimitive(PrimitiveType.Cube)
                : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            prim.name = $"{kind}#{entity}";
            // Actors are not physical obstacles. Walkability is decided by the walk mask on
            // the client and the navmesh on the server, neither of which knows about other
            // actors; leaving the collider that comes with the primitive enabled would let a
            // remote player stop the local CharacterController (two team followers assigned
            // the same spot would shove each other forever, and a member the server drops
            // onto the leader would start inside the leader). Disabled rather than destroyed:
            // the local controller removes it when it takes over the actor.
            var primitiveCollider = prim.GetComponent<Collider>();
            if (primitiveCollider != null) primitiveCollider.enabled = false;
            prim.transform.SetParent(_root, false);
            prim.transform.localPosition = position;
            prim.transform.localEulerAngles = eulerDeg;
            prim.transform.localScale = UnityEngine.Vector3.one * _actorVisualScale;

            var view = new ActorView
            {
                Entity = entity,
                Kind = kind,
                ConfigId = configId,
                PlayerId = kind == ActorKind.Player ? playerId : 0,
                Go = prim,
            };

            // Nameplate: readable name (never the dev "Player#123" text), parked
            // under the feet/contact shadow and always facing the world camera.
            view.Label = WorldNameplate.Create(prim.transform, ResolveDisplayName(view), NameplateColor(view));
            WorldLabelBillboard.Attach(view.Label.gameObject);

            // Resolve before exposing the actor to listeners. Edit-mode keeps
            // the primitive while still exercising the identity/data binding.
            RefreshAppearance(view);

            _actors[entity] = view;
            Recolor(view);
            OnActorSpawned?.Invoke(view);
            if (promotedToLocal)
                OnLocalPlayerChanged?.Invoke(view);
        }

        /// <summary>
        /// Re-queries <see cref="DisplayNameProvider"/> for every actor, e.g.
        /// after the session's player list arrives later than the spawns.
        /// </summary>
        public void RefreshDisplayNames()
        {
            foreach (var v in _actors.Values)
                RefreshNameplate(v);
        }

        /// <summary>Refreshes live actors when authoritative login/create metadata arrives or changes.</summary>
        public void RefreshAppearances()
        {
            foreach (var view in _actors.Values)
                RefreshAppearance(view);
        }

        private void RefreshAppearance(ActorView view)
        {
            if (view == null || view.Kind != ActorKind.Player || view.Go == null) return;
            string characterId = null;
            try
            {
                characterId = QdaoCharacterCatalog.ResolveVisualId(AppearanceProvider?.Invoke(view));
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }
            view.CharacterId = characterId;
            if (Application.isPlaying && !QdaoBoySpriteAnimator.TryAttach(view.Go, characterId) &&
                !string.IsNullOrEmpty(characterId))
            {
                var animator = view.Go.GetComponent<QdaoBoySpriteAnimator>();
                if (animator != null && animator.CharacterId != characterId)
                {
                    animator.ClearUnavailableIdentity(characterId);
                    foreach (var placeholder in view.Go.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (placeholder.GetComponent<TextMesh>() != null || placeholder.GetComponent<TMPro.TMP_Text>() != null) continue;
                        placeholder.enabled = true;
                    }
                }
            }
        }

        private string ResolveDisplayName(ActorView v)
        {
            string name = null;
            try
            {
                name = DisplayNameProvider?.Invoke(v);
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }
            if (!string.IsNullOrEmpty(name)) return name;
            return v.Kind switch
            {
                ActorKind.Player => UiText.Get(UiTextIds.WORLD_ACTORWORLD_0001),
                ActorKind.Npc => "NPC",
                _ => "?",
            };
        }

        private Color NameplateColor(ActorView v)
        {
            if (IsLocal(v.Entity)) return WorldNameplate.LocalPlayerColor;
            return v.Kind == ActorKind.Player ? WorldNameplate.RemotePlayerColor : WorldNameplate.NpcColor;
        }

        private void RefreshNameplate(ActorView v)
        {
            if (v == null || v.Label == null) return;
            v.Label.text = ResolveDisplayName(v);
            v.Label.color = NameplateColor(v);
        }

        public void DespawnActor(ulong entity)
        {
            if (!_actors.TryGetValue(entity, out var view)) return;
            DisableLocalMovement(view);
            DestroyActorObject(view.Go);
            _actors.Remove(entity);
            OnActorDespawned?.Invoke(entity);
            if (IsLocal(entity))
            {
                _hasLocal = false;
                _localEntity = 0;
                OnLocalPlayerChanged?.Invoke(null);
            }
        }

        public void Clear()
        {
            if (_hasLocal && _actors.TryGetValue(_localEntity, out var local))
                DisableLocalMovement(local);

            foreach (var v in _actors.Values)
                DestroyActorObject(v.Go);
            _actors.Clear();
            _hasLocal = false;
            _pendingLocal = false;
            _localEntity = 0;
            // 换场景 / 断线:服务器驱动随之作废,服务端在新场景重新接上后会再推 driven=true。
            LocalServerDriven = false;
            OnLocalPlayerChanged?.Invoke(null);
        }

        public bool TryGetActor(ulong entity, out ActorView view)
            => _actors.TryGetValue(entity, out view);

        /// <summary>
        /// Apply a server <c>ActorMoveS2C</c>: snap target, start a short
        /// interpolation from the current transform so movement looks smooth
        /// even if the server's broadcast rate is sparse.
        /// </summary>
        private static bool IsFinite(UnityEngine.Vector3 value)
            => !(float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsNaN(value.z)
                || float.IsInfinity(value.x) || float.IsInfinity(value.y) || float.IsInfinity(value.z));

        public void ApplyMove(ulong entity, UnityEngine.Vector3 targetPos, UnityEngine.Vector3 targetEuler,
                      UnityEngine.Vector3 velocity, float interpDuration = 0.15f)
        {
            if (!_actors.TryGetValue(entity, out var v) || v.Go == null) return;
            // shortcut: 丢弃非有限坐标/速度/时长，防止异常网络样本把本地显示坐标写为 NaN；服务端应同步以 std::isfinite 前置丢包。
            if (!IsFinite(targetPos) || !IsFinite(targetEuler) || !IsFinite(velocity)
                || float.IsNaN(interpDuration) || float.IsInfinity(interpDuration))
                return;
            // The local actor is driven by CharacterController prediction.
            // Authoritative corrections arrive through Teleport/MoveAck; using
            // the remote interpolation path here would race the local motor.
            // 组队跟随由服务器驱动时例外(LocalServerDriven):本地控制器停着,发给自己的移动就是它该在的位置;
            // 驱动之外收到的(停止驱动前补发的停步可能晚到)照旧忽略。
            if (IsLocallyControlled(entity)) return;
            v.InterpFromPos   = v.Go.transform.localPosition;
            v.InterpFromEuler = v.Go.transform.localEulerAngles;
            v.TargetPos       = targetPos;
            v.TargetEuler     = targetEuler;
            v.Velocity        = velocity;
            v.InterpStart     = Clock();
            v.LastTickClock   = v.InterpStart;
            v.InterpDuration  = Mathf.Max(0.001f, interpDuration);
            v.HasTarget       = true;
        }

        /// <summary>
        /// Server forced snap (teleport / anti-cheat correction). Skips
        /// interpolation entirely.
        /// </summary>
        public void Teleport(ulong entity, UnityEngine.Vector3 pos, UnityEngine.Vector3 euler)
        {
            if (!_actors.TryGetValue(entity, out var v) || v.Go == null) return;
            var localMovement = IsLocal(entity)
                ? v.Go.GetComponent<TianyongPlayerController>()
                : null;
            if (localMovement != null)
            {
                // Protocol positions are feet coordinates; the Tianyong actor
                // transform is the capsule centre. WarpFromServer preserves that
                // pivot distinction, safely toggles its CharacterController and
                // recovers to the nearest walkable cell (reporting it back) if
                // the authoritative point is off the client walk mask, so a
                // correction can never strand the local actor.
                var worldFeet = _root != null ? _root.TransformPoint(pos) : pos;
                localMovement.WarpFromServer(worldFeet);
                v.Go.transform.localEulerAngles = euler;
            }
            else
            {
                var motor = v.Go.GetComponent<CharacterController>();
                var restoreMotor = motor != null && motor.enabled;
                if (restoreMotor) motor.enabled = false;
                try
                {
                    v.Go.transform.localPosition = pos;
                    v.Go.transform.localEulerAngles = euler;
                }
                finally
                {
                    if (restoreMotor && motor != null) motor.enabled = true;
                }
            }
            v.TargetPos = pos;
            v.TargetEuler = euler;
            v.Velocity = UnityEngine.Vector3.zero;
            v.HasTarget = false;
        }

        /// <summary>
        /// Drive interpolation + extrapolation. Call from a MonoBehaviour
        /// Update once per frame. Frame-rate independent.
        /// </summary>
        public void Tick() => Tick(Time.deltaTime);

        /// <summary>
        /// <see cref="Tick()"/> with an explicit frame time; timing comes from <see cref="Clock"/>.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f) || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return;
            float now = Clock();
            if (float.IsNaN(now) || float.IsInfinity(now)) return;
            foreach (var v in _actors.Values)
            {
                if (IsLocallyControlled(v.Entity)) continue;
                if (!v.HasTarget || v.Go == null) continue;
                // The authoritative sample keeps moving at its reported velocity from the
                // moment it arrives. Both ends of the blend advance with it, so what is being
                // blended away is only the *error* the actor had when the sample arrived, and
                // an actor that was already on track simply keeps walking at constant speed.
                // Blending toward the stale reported point and only extrapolating afterwards
                // (the previous behaviour) left a walking actor permanently
                // velocity * InterpDuration behind where it really is: 1.35 units at walking
                // speed, a whole slot in a team-follow line. Advancing only the target would
                // remove that lag but make the actor stall and lunge once per sample.
                float elapsed = Mathf.Max(0f, now - v.InterpStart);
                float remainingCap = Mathf.Max(0f, MaxExtrapolationSeconds - Mathf.Max(0f, v.LastTickClock - v.InterpStart));
                float stepDelta = Mathf.Min(deltaTime, remainingCap);
                if (elapsed > MaxExtrapolationSeconds && remainingCap <= 0f)
                    v.Velocity = UnityEngine.Vector3.zero;
                var advance = v.Velocity * stepDelta;
                v.InterpFromPos += advance;
                v.TargetPos += advance;
                v.LastTickClock = now;
                if (elapsed >= MaxExtrapolationSeconds)
                    v.Velocity = UnityEngine.Vector3.zero;
                float t = (now - v.InterpStart) / v.InterpDuration;
                if (t < 1f)
                {
                    v.Go.transform.localPosition = UnityEngine.Vector3.Lerp(v.InterpFromPos, v.TargetPos, t);
                    v.Go.transform.localEulerAngles = LerpEuler(v.InterpFromEuler, v.TargetEuler, t);
                }
                else
                {
                    v.Go.transform.localPosition    = v.TargetPos;
                    v.Go.transform.localEulerAngles = v.TargetEuler;
                }
            }
        }

        private static UnityEngine.Vector3 LerpEuler(UnityEngine.Vector3 a, UnityEngine.Vector3 b, float t)
            => new(Mathf.LerpAngle(a.x, b.x, t),
                   Mathf.LerpAngle(a.y, b.y, t),
                   Mathf.LerpAngle(a.z, b.z, t));

        private void Recolor(ActorView v)
        {
            if (v.Go == null) return;
            // Nameplate text + colour follow the local/remote/NPC role too; the
            // local binding usually lands after SpawnActor, so this re-queries
            // DisplayNameProvider as well.
            RefreshNameplate(v);
            var rend = v.Go.GetComponent<Renderer>();
            if (rend == null) return;
            Color c;
            if (IsLocal(v.Entity))                   c = new Color(0.2f, 0.9f, 0.3f);
            else if (v.Kind == ActorKind.Player)     c = new Color(0.3f, 0.5f, 0.95f);
            else                                     c = new Color(0.85f, 0.55f, 0.2f);

            // Per-renderer overrides preserve the shared primitive material and
            // avoid allocating a new Material on every recolor/respawn.
            rend.GetPropertyBlock(_colorProperties);
            _colorProperties.SetColor(ColorProperty, c);
            _colorProperties.SetColor(BaseColorProperty, c);
            rend.SetPropertyBlock(_colorProperties);
            _colorProperties.Clear();
        }

        private void DisableLocalMovement(ActorView view)
        {
            if (view == null || !IsLocal(view.Entity) || view.Go == null) return;
            var movement = view.Go.GetComponent<TianyongPlayerController>();
            if (movement != null && movement.enabled)
                movement.SuspendForMapChange();
        }

        private static void DestroyActorObject(GameObject actor)
        {
            if (actor == null) return;
            if (Application.isPlaying) Object.Destroy(actor);
            else Object.DestroyImmediate(actor);
        }
    }
}
