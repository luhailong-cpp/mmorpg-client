using System;
using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Unity 2D 骨骼动画实时验收控制台（挂载在 Qdao2DRigShowcase 场景中，按 Play 即可在 Game 视图一键切动作、
    /// 验证 30fps 锁帧顺畅度、0.5x 慢放关节无缝检查、左右镜像翻转以及命中/释放事件回调）。
    /// </summary>
    public sealed class Qdao2DRigShowcaseDriver : MonoBehaviour
    {
        [SerializeField] private List<Qdao2DSkeletalActorController> _actors = new List<Qdao2DSkeletalActorController>();
        [SerializeField] private bool _autoDemo = false;

        private string _currentMode = "Idle";
        private string _lastEventNote = "等待触发 OnAttackImpact / OnCastRelease";
        private float _playbackSpeed = 1.0f;
        private int _fpsCap = 30;
        private float _fpsSmooth = 30f;
        private float _autoTimer;
        private int _autoStep;
        private Texture2D _shadowTex;
        private readonly List<GameObject> _shadows = new List<GameObject>();

        public void SetActors(List<Qdao2DSkeletalActorController> actors)
        {
            _actors = actors ?? new List<Qdao2DSkeletalActorController>();
        }

        private void Start()
        {
            if (_actors.Count == 0)
            {
                var found = FindObjectsByType<Qdao2DSkeletalActorController>();
                Array.Sort(found, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
                _actors.AddRange(found);
            }

            ApplyFpsCap(30);
            SpawnContactShadows();
            TriggerIdle();
        }

        private void OnDestroy()
        {
            if (_shadowTex != null) Destroy(_shadowTex);
            for (int i = 0; i < _shadows.Count; i++)
            {
                if (_shadows[i] != null) Destroy(_shadows[i]);
            }
            _shadows.Clear();
        }

        private void Update()
        {
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            _fpsSmooth = Mathf.Lerp(_fpsSmooth, 1f / dt, 0.1f);

            if (Input.GetKeyDown(KeyCode.Alpha1)) { _autoDemo = false; TriggerIdle(); }
            else if (Input.GetKeyDown(KeyCode.Alpha2)) { _autoDemo = false; TriggerRun(); }
            else if (Input.GetKeyDown(KeyCode.Alpha3)) { _autoDemo = false; TriggerAttack(); }
            else if (Input.GetKeyDown(KeyCode.Alpha4)) { _autoDemo = false; TriggerCast(); }
            else if (Input.GetKeyDown(KeyCode.Alpha5)) { _autoDemo = false; TriggerHit(); }
            else if (Input.GetKeyDown(KeyCode.F)) { FlipAll(); }

            if (_autoDemo)
            {
                _autoTimer += Time.deltaTime;
                if (_autoTimer >= 1.6f)
                {
                    _autoTimer = 0f;
                    _autoStep = (_autoStep + 1) % 5;
                    switch (_autoStep)
                    {
                        case 0: TriggerIdle(); break;
                        case 1: TriggerRun(); break;
                        case 2: TriggerAttack(); break;
                        case 3: TriggerCast(); break;
                        case 4: TriggerHit(); break;
                    }
                }
            }
        }

        private void SpawnContactShadows()
        {
            _shadowTex = CreateWarmShadowTexture(128, 48);
            var shadowSprite = Sprite.Create(_shadowTex, new Rect(0, 0, _shadowTex.width, _shadowTex.height), new Vector2(0.5f, 0.5f), 40f);
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                var go = new GameObject($"ContactShadow_{actor.name}");
                go.transform.position = new Vector3(actor.transform.position.x, actor.transform.position.y - 0.04f, 0.1f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = shadowSprite;
                sr.sortingOrder = -10;
                _shadows.Add(go);
            }
        }

        private static Texture2D CreateWarmShadowTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color[w * h];
            float rx = w * 0.48f;
            float ry = h * 0.46f;
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - cx) / rx;
                    float dy = (y - cy) / ry;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * 0.60f;
                    pixels[y * w + x] = new Color(0.16f, 0.12f, 0.08f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private void ApplyFpsCap(int fps)
        {
            _fpsCap = fps;
            QualitySettings.vSyncCount = fps <= 0 ? 1 : 0;
            Application.targetFrameRate = fps <= 0 ? -1 : fps;
        }

        private void ApplyPlaybackSpeed(float speed)
        {
            _playbackSpeed = speed;
            for (int i = 0; i < _actors.Count; i++)
            {
                if (_actors[i] != null) _actors[i].SetPlaybackSpeed(speed);
            }
        }

        private void TriggerIdle()
        {
            _currentMode = "Idle（待机呼吸）";
            for (int i = 0; i < _actors.Count; i++)
                if (_actors[i] != null) _actors[i].PlayIdle();
        }

        private void TriggerRun()
        {
            _currentMode = "Run（奔跑循环）";
            for (int i = 0; i < _actors.Count; i++)
                if (_actors[i] != null) _actors[i].SetMoveSpeed(4.5f);
        }

        private void TriggerAttack()
        {
            _currentMode = "Attack（攻击挥砍）";
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                int idx = i;
                actor.PlayAttack(() =>
                {
                    if (idx == 0) _lastEventNote = $"[{Time.time:F2}s] OnAttackImpact 命中事件触发！";
                });
            }
        }

        private void TriggerCast()
        {
            _currentMode = "Cast（施法释放）";
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                int idx = i;
                actor.PlayCast(() =>
                {
                    if (idx == 0) _lastEventNote = $"[{Time.time:F2}s] OnCastRelease 施法事件触发！";
                });
            }
        }

        private void TriggerHit()
        {
            _currentMode = "Hit（受击换脸）";
            _lastEventNote = $"[{Time.time:F2}s] SetExpressionHit 受击表情切换";
            for (int i = 0; i < _actors.Count; i++)
                if (_actors[i] != null) _actors[i].PlayHit();
        }

        private void FlipAll()
        {
            for (int i = 0; i < _actors.Count; i++)
            {
                if (_actors[i] != null) _actors[i].SetFacingEast(!_actors[i].FacingEast);
            }
        }

        private void OnGUI()
        {
            var boxStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.UpperLeft };
            var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            var labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };

            GUILayout.BeginArea(new Rect(16, 16, 620, 210), "Unity 2D 骨骼动画（30fps）实时验收面板", boxStyle);
            GUILayout.Space(22);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1. 待机 Idle", btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerIdle(); }
            if (GUILayout.Button("2. 奔跑 Run", btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerRun(); }
            if (GUILayout.Button("3. 攻击 Attack", btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerAttack(); }
            if (GUILayout.Button("4. 施法 Cast", btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerCast(); }
            if (GUILayout.Button("5. 受击 Hit", btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerHit(); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("F. 左右镜像翻转", btnStyle, GUILayout.Height(30))) FlipAll();
            if (GUILayout.Button(_autoDemo ? "■ 停止自动轮播" : "▶ 自动轮播5动作", btnStyle, GUILayout.Height(30)))
            {
                _autoDemo = !_autoDemo;
                _autoTimer = 1.6f;
            }
            if (GUILayout.Button("0.5x 慢放查缝", btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(0.5f);
            if (GUILayout.Button("1.0x 正常", btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(1.0f);
            if (GUILayout.Button("2.0x 战斗倍速", btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(2.0f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_fpsCap == 30 ? "[●] 锁 30fps 验顺畅" : "锁 30fps 验顺畅", btnStyle, GUILayout.Height(28))) ApplyFpsCap(30);
            if (GUILayout.Button(_fpsCap == 60 ? "[●] 锁 60fps" : "锁 60fps", btnStyle, GUILayout.Height(28))) ApplyFpsCap(60);
            if (GUILayout.Button(_fpsCap <= 0 ? "[●] VSync 不限" : "VSync 不限", btnStyle, GUILayout.Height(28))) ApplyFpsCap(0);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label($"当前动作：{_currentMode}   |   倍速：{_playbackSpeed:F1}x   |   实测 FPS：{_fpsSmooth:F1}   |   角色数：{_actors.Count}", labelStyle);
            GUILayout.Label($"动画事件回执：{_lastEventNote}", labelStyle);
            GUILayout.EndArea();
        }
    }
}
