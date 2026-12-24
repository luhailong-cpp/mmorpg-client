using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 驱动由 img2threejs 程序化生成的 3D 赵云模型关节动画与朝向。
    /// 支持两种展示模式：
    /// 1) 自由 3D 展示（alignToTopDownCamera = false）：直立于世界 Y 轴，支持 360° 轨道查看；
    /// 2) 天墉城 2.5D 俯视实机（alignToTopDownCamera = true）：自动按 24° 黄金俯视倾角立于手绘大地图上，随移动平滑 360° 转向。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZhaoYun3DActorController : MonoBehaviour
    {
        public enum MotionMode
        {
            Idle,
            Run,
            Attack,
            Cast,
            Hit,
        }

        [SerializeField] private Transform visualTiltPivot;
        [SerializeField] private Transform visualYawPivot;
        [SerializeField] private bool alignToTopDownCamera;
        [SerializeField] private float topDownPitchDegrees = 24f;
        [SerializeField] private float yawTurnSpeedDegrees = 540f;

        private readonly Dictionary<string, Transform> _joints = new(32);
        private readonly Dictionary<string, Vector3> _restPos = new(32);
        private readonly Dictionary<string, Quaternion> _restRot = new(32);

        private MotionMode _mode = MotionMode.Idle;
        private float _animTime;
        private float _actionTimer;
        private float _actionDuration;
        private float _targetYawDeg;
        private float _currentYawDeg;
        private bool _jointsBound;

        public MotionMode CurrentMode => _mode;
        public float CurrentYawDegrees => _currentYawDeg;

        public void ConfigurePivots(Transform tiltPivot, Transform yawPivot, bool topDownMode)
        {
            visualTiltPivot = tiltPivot;
            visualYawPivot = yawPivot;
            alignToTopDownCamera = topDownMode;
            ApplyOrientation(instant: true);
        }

        public void SetAlignToTopDownCamera(bool enabled, float pitchDeg = 24f)
        {
            alignToTopDownCamera = enabled;
            topDownPitchDegrees = pitchDeg;
            ApplyOrientation(instant: true);
        }

        public void SetFacingYawDegrees(float yawDegrees, bool instant = false)
        {
            _targetYawDeg = Mathf.Repeat(yawDegrees, 360f);
            if (instant)
            {
                _currentYawDeg = _targetYawDeg;
                ApplyOrientation(instant: true);
            }
        }

        /// <summary>同步 8 方向索引（0=N, 1=NE, 2=E, 3=SE, 4=S, 5=SW, 6=W, 7=NW），与 2D 骨骼完全对齐。</summary>
        public void SetDirection8(int direction8, bool instant = false)
        {
            int idx = ((direction8 % 8) + 8) % 8;
            // 在 3D 模型中 +Z 为正面：N=背对镜头(180°), S=面对镜头(0°), E=朝右(+90°), W=朝左(270°)
            float yaw = idx switch
            {
                0 => 180f, // N
                1 => 135f, // NE
                2 => 90f,  // E
                3 => 45f,  // SE
                4 => 0f,   // S
                5 => 315f, // SW
                6 => 270f, // W
                7 => 225f, // NW
                _ => 0f,
            };
            SetFacingYawDegrees(yaw, instant);
        }

        public void SetMoveSpeed(float planarSpeed)
        {
            if (_actionTimer > 0f) return;
            _mode = planarSpeed >= 0.45f ? MotionMode.Run : MotionMode.Idle;
        }

        public void PlayIdle()
        {
            _actionTimer = 0f;
            _mode = MotionMode.Idle;
        }

        public void PlayRun()
        {
            _actionTimer = 0f;
            _mode = MotionMode.Run;
        }

        public void PlayAttack()
        {
            _mode = MotionMode.Attack;
            _actionDuration = 0.72f;
            _actionTimer = _actionDuration;
        }

        public void PlayCast()
        {
            _mode = MotionMode.Cast;
            _actionDuration = 0.85f;
            _actionTimer = _actionDuration;
        }

        public void PlayHit()
        {
            _mode = MotionMode.Hit;
            _actionDuration = 0.45f;
            _actionTimer = _actionDuration;
        }

        private void Awake()
        {
            EnsureJointsBound();
            ApplyOrientation(instant: true);
        }

        private void EnsureJointsBound()
        {
            if (_jointsBound) return;
            _joints.Clear();
            _restPos.Clear();
            _restRot.Clear();

            var searchRoot = visualYawPivot != null ? visualYawPivot : transform;
            var all = searchRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var tr = all[i];
                if (tr == null || tr == transform || tr == visualTiltPivot || tr == visualYawPivot) continue;
                if (_joints.ContainsKey(tr.name)) continue;
                _joints[tr.name] = tr;
                _restPos[tr.name] = tr.localPosition;
                _restRot[tr.name] = tr.localRotation;
            }
            _jointsBound = _joints.Count > 0;
        }

        private void Update()
        {
            EnsureJointsBound();
            float dt = Time.deltaTime;
            _animTime += dt;

            if (_actionTimer > 0f)
            {
                _actionTimer -= dt;
                if (_actionTimer <= 0f)
                {
                    _actionTimer = 0f;
                    _mode = MotionMode.Idle;
                }
            }

            _currentYawDeg = Mathf.MoveTowardsAngle(_currentYawDeg, _targetYawDeg, yawTurnSpeedDegrees * dt);
            EvaluatePose();
            ApplyOrientation(instant: false);
        }

        private void LateUpdate()
        {
            // 挂在玩家根节点下时，TianyongPlayerController 会旋转父节点朝向，在 LateUpdate 强制以世界空间锁住 24° 俯视倾角。
            if (alignToTopDownCamera)
                ApplyOrientation(instant: true);
        }

        private void ApplyOrientation(bool instant)
        {
            if (visualTiltPivot != null)
            {
                if (alignToTopDownCamera)
                {
                    // 天墉城手绘地图相机垂直向下看 Euler(90, 0, 0)，用世界空间旋转绕 X 抬起 (90 - 24)° = +66°，
                    // 彻底不受玩家父节点 Y 转向影响，使 3D 角色始终直立于屏幕并呈现标准 24° 黄金俯视立体视角。
                    visualTiltPivot.rotation = Quaternion.Euler(90f - topDownPitchDegrees, 0f, 0f);
                }
                else
                {
                    visualTiltPivot.localRotation = Quaternion.identity;
                }
            }

            if (visualYawPivot != null)
            {
                // 模型在 COLLADA 导入后 +Z 为脸部正面；180 - yaw 保证无论 3D 展示台还是天墉城俯视，
                // yaw=0(S) 均正对镜头、yaw=45(SE) 朝右前、yaw=90(E) 朝右、yaw=180(N) 背对镜头展示银龙披风。
                visualYawPivot.localRotation = Quaternion.Euler(0f, 180f - _currentYawDeg, 0f);
            }
        }

        private void ResetJoint(string name)
        {
            if (!_joints.TryGetValue(name, out var tr) || tr == null) return;
            tr.localPosition = _restPos[name];
            tr.localRotation = _restRot[name];
        }

        private void AddRot(string name, Vector3 eulerDeg)
        {
            if (!_joints.TryGetValue(name, out var tr) || tr == null) return;
            tr.localRotation = _restRot[name] * Quaternion.Euler(eulerDeg);
        }

        private void AddPos(string name, Vector3 delta)
        {
            if (!_joints.TryGetValue(name, out var tr) || tr == null) return;
            tr.localPosition = _restPos[name] + delta;
        }

        private void EvaluatePose()
        {
            foreach (var kv in _joints)
            {
                if (kv.Value == null) continue;
                kv.Value.localPosition = _restPos[kv.Key];
                kv.Value.localRotation = _restRot[kv.Key];
            }

            float t = _animTime;
            switch (_mode)
            {
                case MotionMode.Idle:
                {
                    float b = Mathf.Sin(t * 2.4f);
                    float b2 = Mathf.Sin(t * 2.4f - 0.8f);
                    AddPos("Hips", new Vector3(0f, b * 0.014f, 0f));
                    AddRot("Chest", new Vector3(b * 1.8f, 0f, 0f));
                    AddRot("Head", new Vector3(-b * 0.9f, Mathf.Sin(t * 1.1f) * 3.2f, 0f));
                    AddRot("PonytailRoot", new Vector3(Mathf.Sin(t * 3.0f) * 2.8f, 0f, b2 * 3.5f));
                    AddRot("HairRibbonRoot", new Vector3(0f, 0f, Mathf.Sin(t * 2.8f - 0.5f) * 5.0f));
                    AddRot("CapeRoot", new Vector3(b2 * 3.0f, 0f, Mathf.Sin(t * 1.9f) * 2.5f));
                    AddRot("SpearTasselRoot", new Vector3(0f, 0f, Mathf.Sin(t * 3.8f) * 6.5f));
                    break;
                }
                case MotionMode.Run:
                {
                    float p = t * 12.2f;
                    float s = Mathf.Sin(p);
                    float c = Mathf.Cos(p);
                    AddPos("Hips", new Vector3(0f, Mathf.Abs(s) * 0.062f, 0f));
                    AddRot("Spine", new Vector3(9.5f, s * 8.5f, 0f));
                    AddRot("Head", new Vector3(-6.5f, -s * 4.5f, 0f));
                    AddRot("HipL", new Vector3(s * 42f, 0f, 0f));
                    AddRot("KneeL", new Vector3(Mathf.Max(0f, -c) * 48f, 0f, 0f));
                    AddRot("HipR", new Vector3(-s * 42f, 0f, 0f));
                    AddRot("KneeR", new Vector3(Mathf.Max(0f, c) * 48f, 0f, 0f));
                    AddRot("FrontTabard", new Vector3(-14f - Mathf.Abs(s) * 8f, 0f, 0f));
                    AddRot("PonytailRoot", new Vector3(14f + Mathf.Sin(p - 0.7f) * 8f, 0f, s * 6f));
                    AddRot("CapeRoot", new Vector3(18f + Mathf.Sin(p - 0.9f) * 7f, 0f, -s * 5f));
                    AddRot("SpearTasselRoot", new Vector3(0f, 0f, Mathf.Sin(p * 1.15f) * 14f));
                    AddRot("WeaponSocket", new Vector3(s * 4f, 0f, 0f));
                    break;
                }
                case MotionMode.Attack:
                {
                    float norm = 1f - (_actionTimer / Mathf.Max(0.01f, _actionDuration));
                    float thrust = norm < 0.30f
                        ? -Mathf.Sin((norm / 0.30f) * Mathf.PI * 0.5f) * 0.48f
                        : norm < 0.56f
                            ? Mathf.Lerp(-0.48f, 1.0f, (norm - 0.30f) / 0.26f)
                            : Mathf.Lerp(1.0f, 0f, (norm - 0.56f) / 0.44f);
                    AddRot("Spine", new Vector3(thrust * 10f, thrust * 24f, 0f));
                    AddRot("Head", new Vector3(-thrust * 4f, -thrust * 14f, 0f));
                    AddPos("WeaponSocket", new Vector3(0f, 0f, thrust * 0.28f));
                    AddRot("WeaponSocket", new Vector3(thrust * 18f, 0f, thrust * 32f));
                    AddRot("CapeRoot", new Vector3(Mathf.Abs(thrust) * 16f, 0f, -thrust * 12f));
                    AddRot("SpearTasselRoot", new Vector3(0f, 0f, -thrust * 26f));
                    break;
                }
                case MotionMode.Cast:
                {
                    float norm = 1f - (_actionTimer / Mathf.Max(0.01f, _actionDuration));
                    float lift = Mathf.Sin(norm * Mathf.PI);
                    AddPos("Hips", new Vector3(0f, lift * 0.08f, 0f));
                    AddRot("Chest", new Vector3(-lift * 12f, 0f, 0f));
                    AddPos("WeaponSocket", new Vector3(0f, lift * 0.16f, 0f));
                    AddRot("WeaponSocket", new Vector3(0f, norm * 360f, 0f));
                    AddRot("CapeRoot", new Vector3(lift * 22f, 0f, Mathf.Sin(norm * Mathf.PI * 4f) * 8f));
                    AddRot("PonytailRoot", new Vector3(lift * 16f, 0f, Mathf.Sin(norm * Mathf.PI * 4f) * 10f));
                    AddRot("SpearTasselRoot", new Vector3(0f, 0f, lift * 30f));
                    break;
                }
                case MotionMode.Hit:
                {
                    float norm = 1f - (_actionTimer / Mathf.Max(0.01f, _actionDuration));
                    float recoil = Mathf.Sin(norm * Mathf.PI);
                    AddPos("Hips", new Vector3(0f, -recoil * 0.04f, -recoil * 0.12f));
                    AddRot("Spine", new Vector3(-recoil * 20f, 0f, recoil * 8f));
                    AddRot("Head", new Vector3(-recoil * 14f, 0f, -recoil * 10f));
                    AddRot("CapeRoot", new Vector3(-recoil * 12f, 0f, 0f));
                    break;
                }
            }
        }
    }
}
