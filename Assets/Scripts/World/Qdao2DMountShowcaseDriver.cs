using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 2D 骨骼坐骑骑乘实时验收控制台（挂载在 Qdao2DRigShowcase_Style5_Mounts 场景，
    /// 按 Play 支持一键切换 30fps 待机/奔跑、转向、全体上下马及轮换全套 Style 5 主角骑手）。
    /// </summary>
    public sealed class Qdao2DMountShowcaseDriver : MonoBehaviour
    {
        [SerializeField] private List<Qdao2DMountController> _mounts = new List<Qdao2DMountController>();
        [SerializeField] private string[] _initialRiderIds =
        {
            "pb_33_qingyi_huashi",
            "pb_09_lv_bu",
            "sp_17_liu_bei",
            "pb_02_zhao_yun",
            "pb_11_zhuge_liang",
            "sp_25_zhou_yu",
        };

        private readonly List<Qdao2DSkeletalActorController> _riders = new List<Qdao2DSkeletalActorController>();
        private readonly List<Transform> _dismountAnchors = new List<Transform>();
        private bool _isMounted = true;
        private bool _isRunning;
        private float _playbackSpeed = 1.0f;
        private int _riderCycleOffset;
        private string _statusLabel = "Idle (已上马)";

        public void SetMounts(List<Qdao2DMountController> mounts)
        {
            _mounts = mounts ?? new List<Qdao2DMountController>();
        }

        private void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            if (_mounts.Count == 0)
            {
                _mounts.AddRange(FindObjectsByType<Qdao2DMountController>());
                _mounts.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            }
            SpawnAndMountRiders();
            TriggerIdle();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) TriggerIdle();
            else if (Input.GetKeyDown(KeyCode.Alpha2)) TriggerRun();
            else if (Input.GetKeyDown(KeyCode.F)) FlipAll();
            else if (Input.GetKeyDown(KeyCode.M)) ToggleMountAll();
            else if (Input.GetKeyDown(KeyCode.C)) CycleRiders();
        }

        private void SpawnAndMountRiders()
        {
            ClearRiders();
            var pool = Qdao2DSkeletalRigCatalog.Style5SoftPastelCharacterIds;
            for (int i = 0; i < _mounts.Count; i++)
            {
                var mount = _mounts[i];
                if (mount == null) continue;

                var dismountGo = new GameObject($"DismountSpot_{i}");
                dismountGo.transform.SetParent(transform, false);
                dismountGo.transform.position = mount.transform.position + new Vector3(2.4f, 0f, 0f);
                _dismountAnchors.Add(dismountGo.transform);

                string riderId = (_riderCycleOffset == 0 && i < _initialRiderIds.Length)
                    ? _initialRiderIds[i]
                    : pool[(i + _riderCycleOffset) % pool.Length];
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(riderId);
                if (prefab == null) continue;

                var inst = Instantiate(prefab, dismountGo.transform);
                inst.name = $"{riderId}_Rider";
                var ctrl = inst.GetComponent<Qdao2DSkeletalActorController>();
                if (ctrl == null) continue;
                _riders.Add(ctrl);
                if (_isMounted) mount.MountRider(ctrl);
                ctrl.SetPlaybackSpeed(_playbackSpeed);
            }
        }

        private void ClearRiders()
        {
            for (int i = 0; i < _mounts.Count; i++)
                _mounts[i]?.DismountRider(null);
            for (int i = 0; i < _riders.Count; i++)
                if (_riders[i] != null) Destroy(_riders[i].gameObject);
            for (int i = 0; i < _dismountAnchors.Count; i++)
                if (_dismountAnchors[i] != null) Destroy(_dismountAnchors[i].gameObject);
            _riders.Clear();
            _dismountAnchors.Clear();
        }

        private void TriggerIdle()
        {
            _isRunning = false;
            _statusLabel = _isMounted ? "30fps 待机 (骑乘中)" : "30fps 待机 (已下马)";
            for (int i = 0; i < _mounts.Count; i++)
                _mounts[i]?.MountRig?.PlayIdle();
            if (!_isMounted)
                for (int i = 0; i < _riders.Count; i++) _riders[i]?.PlayIdle();
        }

        private void TriggerRun()
        {
            _isRunning = true;
            _statusLabel = _isMounted ? "30fps 奔跑 (骑乘中)" : "30fps 奔跑 (已下马)";
            for (int i = 0; i < _mounts.Count; i++)
                _mounts[i]?.MountRig?.SetMoveSpeed(5.2f);
            for (int i = 0; i < _riders.Count; i++)
            {
                if (_riders[i] == null) continue;
                if (_isMounted) _riders[i].PlayIdle();
                else _riders[i].SetMoveSpeed(4.5f);
            }
        }

        private void FlipAll()
        {
            for (int i = 0; i < _mounts.Count; i++)
            {
                var rig = _mounts[i]?.MountRig;
                if (rig != null) rig.SetFacingEast(!rig.FacingEast);
            }
            if (!_isMounted)
                for (int i = 0; i < _riders.Count; i++)
                    if (_riders[i] != null) _riders[i].SetFacingEast(!_riders[i].FacingEast);
        }

        private void ToggleMountAll()
        {
            _isMounted = !_isMounted;
            for (int i = 0; i < _mounts.Count && i < _riders.Count; i++)
            {
                if (_isMounted) _mounts[i].MountRider(_riders[i]);
                else _mounts[i].DismountRider(_dismountAnchors[i]);
            }
            if (_isRunning) TriggerRun();
            else TriggerIdle();
        }

        private void CycleRiders()
        {
            _riderCycleOffset += 6;
            SpawnAndMountRiders();
            if (_isRunning) TriggerRun();
            else TriggerIdle();
        }

        private void ApplySpeed(float speed)
        {
            _playbackSpeed = speed;
            for (int i = 0; i < _mounts.Count; i++) _mounts[i]?.MountRig?.SetPlaybackSpeed(speed);
            for (int i = 0; i < _riders.Count; i++) _riders[i]?.SetPlaybackSpeed(speed);
        }

        private void OnGUI()
        {
            var boxStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.UpperLeft };
            var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            var labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };

            GUILayout.BeginArea(new Rect(16, 16, 650, 175), "Style 5 古彩坐骑骑乘 30fps 验收台 (6 坐骑 × 动态换骑手)", boxStyle);
            GUILayout.Space(22);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("[1] 30fps 待机", btnStyle, GUILayout.Height(34))) TriggerIdle();
            if (GUILayout.Button("[2] 30fps 奔跑", btnStyle, GUILayout.Height(34))) TriggerRun();
            if (GUILayout.Button("[F] 左右转向", btnStyle, GUILayout.Height(34))) FlipAll();
            if (GUILayout.Button(_isMounted ? "[M] 全体下马" : "[M] 全体上马", btnStyle, GUILayout.Height(34))) ToggleMountAll();
            if (GUILayout.Button("[C] 轮换骑手", btnStyle, GUILayout.Height(34))) CycleRiders();
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("0.5x 慢放检查关节", btnStyle, GUILayout.Height(28))) ApplySpeed(0.5f);
            if (GUILayout.Button("1.0x 原速", btnStyle, GUILayout.Height(28))) ApplySpeed(1.0f);
            if (GUILayout.Button("1.5x 疾驰", btnStyle, GUILayout.Height(28))) ApplySpeed(1.5f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label($"状态：{_statusLabel} | 播放倍率：{_playbackSpeed:F1}x | 坐骑数：{_mounts.Count}", labelStyle);
            GUILayout.EndArea();
        }
    }
}
