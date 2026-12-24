using UnityEngine;
using MmorpgClient.World.Tianyong;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 3D（img2threejs 程序化模型）vs 2D（Style 7 仙灵 8 向骨骼）赵云同屏实时对比控制器。
    /// 模式 A：独立展示场景（Qdao3DExperimental_ZhaoYunCompare）— 左 2D / 右 3D 同屏切动作、8 方向同步、鼠标拖拽 360° 旋转 3D。
    /// 模式 B：天墉城实机沙盒（TianyongSandbox_3DZhaoYunTest）— 玩家可操控 3D 赵云 360° 跑图与 J/K/L 出招，身旁跟随 2D 骨骼赵云即时对比。
    /// </summary>
    public sealed class ZhaoYun3DCompareDriver : MonoBehaviour
    {
        public const string ZhaoYun3DPrefabResourcePath = "World/Characters/3DExperimental/xl_02_zhao_yun_3D";
        public const float Tianyong3DScale = 4.45f;
        private const float TianyongCompanionSpacing = 8.4f;
        private const float Tianyong3DWorldLiftY = 6.0f;

        [SerializeField] private bool tianyongSandboxMode;
        [SerializeField] private Qdao2DSkeletalActorController actor2D;
        [SerializeField] private ZhaoYun3DActorController actor3D;
        [SerializeField] private Camera previewCamera;

        private static readonly string[] DirLabels = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private int _dir8 = 4; // S (front)
        private bool _autoRotate3D;
        private float _yaw3D;
        private float _camDistance = 12.5f;
        private float _camPitchDeg = 22f;
        private float _camYawDeg = 0f;
        private bool _dragging;
        private Vector3 _lastMouse;
        private string _status = "Idle";

        // Tianyong sandbox companion state
        private TianyongSandboxBootstrap _sandbox;
        private bool _tianyongBound;
        private bool _control3DOnPlayer = true;
        private GameObject _player3DHolder;
        private GameObject _companion2DHolder;
        private Vector3 _lastPlayerPos;
        private float _smoothedPlayerYaw;

        public void ConfigureShowcase(Qdao2DSkeletalActorController rig2D, ZhaoYun3DActorController rig3D, Camera cam)
        {
            tianyongSandboxMode = false;
            actor2D = rig2D;
            actor3D = rig3D;
            previewCamera = cam;
        }

        public void ConfigureTianyongSandbox()
        {
            tianyongSandboxMode = true;
        }

        private void Start()
        {
            if (tianyongSandboxMode)
            {
                _sandbox = FindAnyObjectByType<TianyongSandboxBootstrap>();
                TryAttachToTianyongSandbox();
            }
            else
            {
                if (previewCamera == null) previewCamera = Camera.main;
                ApplyDirection8(_dir8, instant: true);
                TriggerIdle();
            }
        }

        private void Update()
        {
            if (tianyongSandboxMode)
            {
                if (!_tianyongBound) TryAttachToTianyongSandbox();
                UpdateTianyongBridge();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Alpha1)) TriggerIdle();
            else if (Input.GetKeyDown(KeyCode.Alpha2)) TriggerRun();
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.J)) TriggerAttack();
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.K)) TriggerCast();
            else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.L)) TriggerHit();
            else if (Input.GetKeyDown(KeyCode.Q)) { _autoRotate3D = false; ApplyDirection8(_dir8 - 1); }
            else if (Input.GetKeyDown(KeyCode.E)) { _autoRotate3D = false; ApplyDirection8(_dir8 + 1); }
            else if (Input.GetKeyDown(KeyCode.R)) { _autoRotate3D = !_autoRotate3D; }

            if (_autoRotate3D && actor3D != null)
            {
                _yaw3D = Mathf.Repeat(_yaw3D + 60f * Time.deltaTime, 360f);
                actor3D.SetFacingYawDegrees(_yaw3D, instant: true);
                int syncedDir8 = Mathf.RoundToInt(Mathf.Repeat(180f - _yaw3D, 360f) / 45f) % 8;
                // Map yaw (0=S, 45=SE, 90=E, 180=N) -> Dir8 (0=N..4=S)
                int dirFromYaw = ((4 - Mathf.RoundToInt(_yaw3D / 45f)) % 8 + 8) % 8;
                if (actor2D != null && dirFromYaw != _dir8)
                {
                    _dir8 = dirFromYaw;
                    actor2D.SetDirection8(_dir8);
                }
            }

            HandleShowcaseOrbit();
        }

        private void HandleShowcaseOrbit()
        {
            if (previewCamera == null) return;
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
                _camDistance = Mathf.Clamp(_camDistance - scroll * 0.9f, 5.5f, 22f);

            if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(0))
            {
                if (Input.mousePosition.y < Screen.height - 230f || Input.mousePosition.x > 490f)
                {
                    _dragging = true;
                    _lastMouse = Input.mousePosition;
                }
            }
            if (Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(0)) _dragging = false;

            if (_dragging)
            {
                Vector3 delta = Input.mousePosition - _lastMouse;
                _lastMouse = Input.mousePosition;
                if (Input.GetMouseButton(0) && actor3D != null)
                {
                    _autoRotate3D = false;
                    _yaw3D = Mathf.Repeat(_yaw3D + delta.x * 0.6f, 360f);
                    actor3D.SetFacingYawDegrees(_yaw3D, instant: true);
                }
                else
                {
                    _camYawDeg += delta.x * 0.35f;
                    _camPitchDeg = Mathf.Clamp(_camPitchDeg - delta.y * 0.30f, 5f, 48f);
                }
            }

            Vector3 target = new Vector3(0f, 3.6f, 0f);
            Quaternion rot = Quaternion.Euler(_camPitchDeg, _camYawDeg, 0f);
            previewCamera.transform.position = target + rot * new Vector3(0f, 0f, -_camDistance);
            previewCamera.transform.LookAt(target);
        }

        private void TryAttachToTianyongSandbox()
        {
            if (_sandbox == null || _sandbox.Player == null) return;
            var prefab3D = Resources.Load<GameObject>(ZhaoYun3DPrefabResourcePath);
            if (prefab3D == null)
            {
                Debug.LogError("[ZhaoYun3D] Missing prefab at Resources/" + ZhaoYun3DPrefabResourcePath);
                _tianyongBound = true;
                return;
            }

            var player = _sandbox.Player;
            _lastPlayerPos = player.transform.position;
            float actorScale = Mathf.Max(0.05f, player.transform.localScale.x);

            // 1. Mount 3D Zhao Yun under sandbox root (decoupled from player Y-rotation and HidePlaceholderMeshes),
            //    lifted to world Y=6 under orthographic top-down camera so tilted 3D feet/cape/spear never clip below Y=0.
            _player3DHolder = Instantiate(prefab3D, _sandbox.transform);
            _player3DHolder.name = "ZhaoYun3D_PlayerVisual";
            _player3DHolder.transform.position = new Vector3(_lastPlayerPos.x, Tianyong3DWorldLiftY, _lastPlayerPos.z);
            _player3DHolder.transform.rotation = Quaternion.identity;
            _player3DHolder.transform.localScale = Vector3.one * (Tianyong3DScale * actorScale);
            actor3D = _player3DHolder.GetComponent<ZhaoYun3DActorController>();
            if (actor3D != null)
            {
                actor3D.SetAlignToTopDownCamera(true, 24f);
                actor3D.SetFacingYawDegrees(35f, instant: true); // SE 3/4 hero pose
            }

            // 2. Spawn 2D Skeletal Zhao Yun side-by-side companion on the left of the player with generous nameplate clearance
            _companion2DHolder = new GameObject("ZhaoYun2D_CompareCompanion");
            _companion2DHolder.transform.SetParent(_sandbox.transform, true);
            _companion2DHolder.transform.position = player.transform.position + new Vector3(-TianyongCompanionSpacing * actorScale, 0f, 0f);
            _companion2DHolder.transform.localScale = Vector3.one * actorScale;
            QdaoBoySpriteAnimator.TryAttachSkeletalRig(_companion2DHolder, "xl_02_zhao_yun");
            var label2D = WorldNameplate.Create(_companion2DHolder.transform, "原版 2D", new Color(0.68f, 0.90f, 1f));
            WorldLabelBillboard.Attach(label2D.gameObject);
            actor2D = _companion2DHolder.GetComponentInChildren<Qdao2DSkeletalActorController>(true);
            actor2D?.SetDirection8(3); // SE 3/4 matching 3D initial facing

            // Keep soft balanced daylight matching the 2D painted plaza + Anime Toon shader
            if (_sandbox.DirectionalLight != null)
            {
                _sandbox.DirectionalLight.intensity = 0.92f;
                _sandbox.DirectionalLight.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            }

            // Hide default 2D rig on player while 3D is active so player is pure 3D, companion is pure 2D
            ApplyPlayer3DVisibility(true);
            _tianyongBound = true;
        }

        private void ApplyPlayer3DVisibility(bool show3DOnPlayer)
        {
            _control3DOnPlayer = show3DOnPlayer;
            if (_player3DHolder != null) _player3DHolder.SetActive(show3DOnPlayer);
            if (_sandbox == null || _sandbox.Player == null) return;
            var spriteAnim = _sandbox.Player.GetComponent<QdaoBoySpriteAnimator>();
            if (spriteAnim != null)
            {
                foreach (var sr in spriteAnim.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr.gameObject.name == QdaoBoySpriteAnimator.ShadowObjectName) continue;
                    sr.enabled = !show3DOnPlayer;
                }
            }
            var playerLabel = _sandbox.Player.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (playerLabel != null)
                playerLabel.text = show3DOnPlayer ? "3D 赵云" : "原版 2D";
        }

        private void UpdateTianyongBridge()
        {
            if (_sandbox == null || _sandbox.Player == null) return;

            if (Input.GetKeyDown(KeyCode.Tab)) ApplyPlayer3DVisibility(!_control3DOnPlayer);
            if (Input.GetKeyDown(KeyCode.J)) { actor3D?.PlayAttack(); actor2D?.PlayAttack(); }
            else if (Input.GetKeyDown(KeyCode.K)) { actor3D?.PlayCast(); actor2D?.PlayCast(); }
            else if (Input.GetKeyDown(KeyCode.L)) { actor3D?.PlayHit(); actor2D?.PlayHit(); }

            Vector3 pos = _sandbox.Player.transform.position;
            Vector3 delta = pos - _lastPlayerPos;
            _lastPlayerPos = pos;
            Vector2 planar = new Vector2(delta.x, delta.z);
            float actorScale = Mathf.Max(0.05f, _sandbox.Player.transform.localScale.x);
            float speed = planar.magnitude / (actorScale * Mathf.Max(0.0001f, Time.deltaTime));

            if (_player3DHolder != null)
            {
                _player3DHolder.transform.position = new Vector3(pos.x, Tianyong3DWorldLiftY, pos.z);
                _player3DHolder.transform.localScale = Vector3.one * (Tianyong3DScale * actorScale);
            }

            if (actor3D != null)
            {
                if (speed >= 0.45f)
                {
                    // Map world XZ travel to camera-facing yaw: +Z is North(180°), -Z is South(0°), +X is East(90°), -X is West(270°)
                    float yaw = Mathf.Atan2(planar.x, -planar.y) * Mathf.Rad2Deg;
                    _smoothedPlayerYaw = yaw;
                    actor3D.SetFacingYawDegrees(yaw);
                }
                actor3D.SetMoveSpeed(speed);
            }

            // Keep 2D companion walking right beside the player to compare run gait & scale side-by-side!
            if (_companion2DHolder != null)
            {
                Vector3 desired = pos + new Vector3(-TianyongCompanionSpacing * actorScale, 0f, 0f);
                _companion2DHolder.transform.position = Vector3.Lerp(_companion2DHolder.transform.position, desired, Mathf.Clamp01(Time.deltaTime * 10f));
                if (actor2D != null)
                {
                    actor2D.SetMoveSpeed(speed);
                    if (speed >= 0.45f)
                    {
                        float relYaw = Mathf.Atan2(planar.x, planar.y) * Mathf.Rad2Deg;
                        int d8 = QdaoBoySpriteAnimator.SelectDirectionRaw(relYaw);
                        actor2D.SetDirection8(d8);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!tianyongSandboxMode || _player3DHolder == null || _sandbox == null || _sandbox.Player == null) return;
            Vector3 pos = _sandbox.Player.transform.position;
            float actorScale = Mathf.Max(0.05f, _sandbox.Player.transform.localScale.x);
            _player3DHolder.transform.position = new Vector3(pos.x, Tianyong3DWorldLiftY, pos.z);
            _player3DHolder.transform.localScale = Vector3.one * (Tianyong3DScale * actorScale);
        }

        private void ApplyDirection8(int dir, bool instant = false)
        {
            _dir8 = ((dir % 8) + 8) % 8;
            actor2D?.SetDirection8(_dir8);
            actor3D?.SetDirection8(_dir8, instant);
            _yaw3D = actor3D != null ? actor3D.CurrentYawDegrees : 0f;
        }

        private void TriggerIdle() { _status = "Idle"; actor2D?.PlayIdle(); actor2D?.SetMoveSpeed(0f); actor3D?.PlayIdle(); }
        private void TriggerRun() { _status = "Run"; actor2D?.SetMoveSpeed(9f); actor3D?.PlayRun(); }
        private void TriggerAttack() { _status = "Attack"; actor2D?.PlayAttack(); actor3D?.PlayAttack(); }
        private void TriggerCast() { _status = "Cast"; actor2D?.PlayCast(); actor3D?.PlayCast(); }
        private void TriggerHit() { _status = "Hit"; actor2D?.PlayHit(); actor3D?.PlayHit(); }

        private void OnGUI()
        {
            if (tianyongSandboxMode)
            {
                GUI.Box(new Rect(16f, 250f, 460f, 108f),
                    "img2threejs 3D 赵云 · 天墉城实机对比\n" +
                    "左：原版 2D 骨骼 (xl_02_zhao_yun) ｜ 右：img2threejs 纯代码 3D\n" +
                    "WASD/鼠标：360° 移动 ｜ J/K/L：出招 ｜ Tab：切换操控 3D/2D");
                if (GUI.Button(new Rect(28f, 320f, 200f, 30f), _control3DOnPlayer ? "当前玩家：3D 赵云 (切 2D)" : "当前玩家：2D 赵云 (切 3D)"))
                    ApplyPlayer3DVisibility(!_control3DOnPlayer);
                if (GUI.Button(new Rect(238f, 320f, 224f, 30f), "双角同步普攻 (J)"))
                {
                    actor3D?.PlayAttack();
                    actor2D?.PlayAttack();
                }
                return;
            }

            GUI.Box(new Rect(16f, 16f, 470f, 206f),
                $"img2threejs 3D vs 2D 骨骼 · 赵云同屏对比  [{_status} · 朝向 {DirLabels[_dir8]}]\n" +
                "左：原版 Style 7 2D 纸片骨骼   ｜   右：img2threejs 纯代码 3D 模型\n" +
                "按键：1待机 2跑 3攻 4施法 5受击 ｜ Q/E 同步转向 ｜ R 自动旋转\n" +
                "鼠标左键拖拽：360° 旋转 3D 模型 ｜ 右键拖拽/滚轮：镜头环绕缩放");

            if (GUI.Button(new Rect(28f, 118f, 84f, 32f), "1 待机")) TriggerIdle();
            if (GUI.Button(new Rect(118f, 118f, 84f, 32f), "2 跑步")) TriggerRun();
            if (GUI.Button(new Rect(208f, 118f, 84f, 32f), "3 普攻")) TriggerAttack();
            if (GUI.Button(new Rect(298f, 118f, 84f, 32f), "4 施法")) TriggerCast();
            if (GUI.Button(new Rect(388f, 118f, 84f, 32f), "5 受击")) TriggerHit();

            if (GUI.Button(new Rect(28f, 160f, 136f, 32f), "Q 逆时针转向")) { _autoRotate3D = false; ApplyDirection8(_dir8 - 1); }
            if (GUI.Button(new Rect(172f, 160f, 136f, 32f), "E 顺时针转向")) { _autoRotate3D = false; ApplyDirection8(_dir8 + 1); }
            if (GUI.Button(new Rect(316f, 160f, 156f, 32f), _autoRotate3D ? "R 停止旋转" : "R 360° 自动旋转")) _autoRotate3D = !_autoRotate3D;
        }
    }
}
