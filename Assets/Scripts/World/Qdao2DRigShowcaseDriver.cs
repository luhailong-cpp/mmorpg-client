using System;
using System.Collections.Generic;
using UnityEngine;
using MmorpgClient.Localization;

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

        private static readonly string[] CompassLabels = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private static readonly Rect HudAreaRect = new Rect(16f, 16f, 660f, 290f);
        private int _currentDir8 = 3; // SE
        private bool _autoSpinDir;
        private float _spinTimer;

        private string _currentMode = "Idle";
        private string _lastEventNote = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0001);
        private float _playbackSpeed = 1.0f;
        private int _fpsCap = 0;
        private float _fpsSmooth = 60f;
        private float _autoTimer;
        private int _autoStep;
        private Texture2D _shadowTex;
        private readonly List<GameObject> _shadows = new List<GameObject>();

        private Camera _mainCamera;
        private Vector3 _initialCamPos;
        private float _initialOrthoSize = 24f;
        private int _focusIndex;
        private bool _isDraggingCamera;
        private Vector3 _lastDragMousePos;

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

            _mainCamera = Camera.main;
            if (_mainCamera != null)
            {
                _mainCamera.clearFlags = CameraClearFlags.SolidColor;
                _mainCamera.backgroundColor = new Color(0.42f, 0.43f, 0.45f, 1f);
                if (_mainCamera.orthographic)
                {
                    _initialCamPos = _mainCamera.transform.position;
                    _initialOrthoSize = _mainCamera.orthographicSize;
                }
            }

            ApplyFpsCap(0);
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
            else if (Input.GetKeyDown(KeyCode.Q)) { _autoSpinDir = false; SetDirectionAll(_currentDir8 - 1); }
            else if (Input.GetKeyDown(KeyCode.E)) { _autoSpinDir = false; SetDirectionAll(_currentDir8 + 1); }
            else if (Input.GetKeyDown(KeyCode.R)) { _autoSpinDir = !_autoSpinDir; _spinTimer = 0f; }
            else if (Input.GetKeyDown(KeyCode.Z)) { FocusActor(_focusIndex, 5.0f); }
            else if (Input.GetKeyDown(KeyCode.LeftBracket)) { StepFocusActor(-1); }
            else if (Input.GetKeyDown(KeyCode.RightBracket)) { StepFocusActor(1); }
            else if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Home)) { ResetCameraView(); }

            HandleCameraInspectionInput();

            if (_autoSpinDir)
            {
                _spinTimer += Time.deltaTime;
                if (_spinTimer >= 0.75f)
                {
                    _spinTimer = 0f;
                    SetDirectionAll(_currentDir8 + 1);
                }
            }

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
            _currentMode = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0002);
            for (int i = 0; i < _actors.Count; i++)
                if (_actors[i] != null) _actors[i].PlayIdle();
        }

        private void TriggerRun()
        {
            _currentMode = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0003);
            for (int i = 0; i < _actors.Count; i++)
            {
                if (_actors[i] == null) continue;
                _actors[i].SetExpressionNormal();
                _actors[i].SetMoveSpeed(7.5f);
            }
        }

        private void TriggerAttack()
        {
            _currentMode = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0004);
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                int idx = i;
                actor.PlayAttack(() =>
                {
                    if (idx == 0) _lastEventNote = UiText.Format(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0005,Time.time);
                });
            }
        }

        private void TriggerCast()
        {
            _currentMode = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0006);
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                int idx = i;
                actor.PlayCast(() =>
                {
                    if (idx == 0) _lastEventNote = UiText.Format(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0007,Time.time);
                });
            }
        }

        private void TriggerHit()
        {
            _currentMode = UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0008);
            _lastEventNote = UiText.Format(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0009,Time.time);
            for (int i = 0; i < _actors.Count; i++)
                if (_actors[i] != null) _actors[i].PlayHit();
        }

        private void SetDirectionAll(int dir8)
        {
            _currentDir8 = ((dir8 % 8) + 8) % 8;
            for (int i = 0; i < _actors.Count; i++)
            {
                if (_actors[i] != null) _actors[i].SetDirection8(_currentDir8);
            }
        }

        private void FlipAll()
        {
            for (int i = 0; i < _actors.Count; i++)
            {
                var actor = _actors[i];
                if (actor == null) continue;
                if (actor.SupportsEightDirections)
                {
                    bool nextEnemySe = actor.CurrentDirection8 != 3;
                    actor.SetBattleFacingEast(nextEnemySe);
                    _currentDir8 = actor.CurrentDirection8;
                }
                else
                {
                    actor.SetFacingEast(!actor.FacingEast);
                }
            }
        }

        private void OnGUI()
        {
            var boxStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.UpperLeft };
            var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            var labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 14 };

            GUILayout.BeginArea(HudAreaRect, UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0010), boxStyle);
            GUILayout.Space(22);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0011), btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerIdle(); }
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0012), btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerRun(); }
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0013), btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerAttack(); }
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0014), btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerCast(); }
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0015), btnStyle, GUILayout.Height(34))) { _autoDemo = false; TriggerHit(); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0016), btnStyle, GUILayout.Height(30))) FlipAll();
            if (GUILayout.Button(_autoDemo ? UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0017) : UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0018), btnStyle, GUILayout.Height(30)))
            {
                _autoDemo = !_autoDemo;
                _autoTimer = 1.6f;
            }
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0019), btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(0.5f);
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0020), btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(1.0f);
            if (GUILayout.Button(UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0021), btnStyle, GUILayout.Height(30))) ApplyPlaybackSpeed(2.0f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_fpsCap == 30 ? UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0022) : UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0023), btnStyle, GUILayout.Height(28))) ApplyFpsCap(30);
            if (GUILayout.Button(_fpsCap == 60 ? UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0024) : UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0025), btnStyle, GUILayout.Height(28))) ApplyFpsCap(60);
            if (GUILayout.Button(_fpsCap <= 0 ? UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0026) : UiText.Get(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0027), btnStyle, GUILayout.Height(28))) ApplyFpsCap(0);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            for (int d = 0; d < CompassLabels.Length; d++)
            {
                string lbl = d == _currentDir8 ? $"[{CompassLabels[d]}]" : CompassLabels[d];
                if (GUILayout.Button(lbl, btnStyle, GUILayout.Height(26))) { _autoSpinDir = false; SetDirectionAll(d); }
            }
            if (GUILayout.Button(_autoSpinDir ? "Spin:ON" : "Spin(R)", btnStyle, GUILayout.Height(26), GUILayout.Width(74)))
            {
                _autoSpinDir = !_autoSpinDir;
                _spinTimer = 0f;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Close-Up (Z)", btnStyle, GUILayout.Height(26))) FocusActor(_focusIndex, 5.0f);
            if (GUILayout.Button("< Prev", btnStyle, GUILayout.Height(26))) StepFocusActor(-1);
            if (GUILayout.Button("Next >", btnStyle, GUILayout.Height(26))) StepFocusActor(1);
            if (GUILayout.Button("Overview (0)", btnStyle, GUILayout.Height(26))) ResetCameraView();
            string zoomText = _mainCamera != null
                ? $"Zoom:{_mainCamera.orthographicSize:F1} [{_focusIndex + 1}/{Mathf.Max(1, _actors.Count)}]"
                : "Zoom:--";
            GUILayout.Label(zoomText, labelStyle, GUILayout.Width(175));
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label(UiText.Format(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0028,_currentMode,_playbackSpeed,_fpsSmooth,_actors.Count), labelStyle);
            GUILayout.Label(UiText.Format(UiTextIds.WORLD_QDAO2DRIGSHOWCASEDRIVER_0029,_lastEventNote), labelStyle);
            GUILayout.EndArea();
        }

        private void HandleCameraInspectionInput()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera != null && _mainCamera.orthographic)
                {
                    _initialCamPos = _mainCamera.transform.position;
                    _initialOrthoSize = _mainCamera.orthographicSize;
                }
            }
            if (_mainCamera == null || !_mainCamera.orthographic) return;

            var guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool pointerOverHud = HudAreaRect.Contains(guiMouse);

            if (!pointerOverHud)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f)
                    ZoomCameraAtPointer(wheel);

                if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                {
                    _isDraggingCamera = true;
                    _lastDragMousePos = Input.mousePosition;
                }
            }

            if (!Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                _isDraggingCamera = false;

            if (_isDraggingCamera)
            {
                Vector3 curr = Input.mousePosition;
                Vector3 deltaScreen = curr - _lastDragMousePos;
                _lastDragMousePos = curr;
                if (deltaScreen.sqrMagnitude > 0.0001f)
                {
                    float unitsPerPx = (2f * _mainCamera.orthographicSize) / Mathf.Max(1, _mainCamera.pixelHeight);
                    Vector3 pos = _mainCamera.transform.position;
                    pos.x -= deltaScreen.x * unitsPerPx;
                    pos.y -= deltaScreen.y * unitsPerPx;
                    pos.z = _initialCamPos.z;
                    _mainCamera.transform.position = pos;
                }
            }

            float panX = (Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            float panY = (Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            if (panX != 0f || panY != 0f)
            {
                float panSpeed = Mathf.Max(4f, _mainCamera.orthographicSize * 1.4f);
                Vector3 pos = _mainCamera.transform.position;
                pos.x += panX * panSpeed * Time.unscaledDeltaTime;
                pos.y += panY * panSpeed * Time.unscaledDeltaTime;
                pos.z = _initialCamPos.z;
                _mainCamera.transform.position = pos;
            }
        }

        private void ZoomCameraAtPointer(float wheelDelta)
        {
            float minSize = 2.2f;
            float maxSize = Mathf.Max(28f, _initialOrthoSize * 1.35f);
            float oldSize = _mainCamera.orthographicSize;
            float factor = Mathf.Pow(0.86f, wheelDelta);
            float nextSize = Mathf.Clamp(oldSize * factor, minSize, maxSize);
            if (Mathf.Abs(nextSize - oldSize) < 1e-4f) return;

            Vector3 before = _mainCamera.ScreenToWorldPoint(Input.mousePosition);
            _mainCamera.orthographicSize = nextSize;
            Vector3 after = _mainCamera.ScreenToWorldPoint(Input.mousePosition);
            Vector3 pos = _mainCamera.transform.position + (before - after);
            pos.z = _initialCamPos.z;
            _mainCamera.transform.position = pos;
        }

        private void FocusActor(int index, float? targetOrthoSize)
        {
            if (_mainCamera == null || !_mainCamera.orthographic || _actors.Count == 0) return;
            int count = _actors.Count;
            _focusIndex = ((index % count) + count) % count;
            Qdao2DSkeletalActorController target = null;
            for (int step = 0; step < count; step++)
            {
                int candidateIndex = (_focusIndex + step) % count;
                if (_actors[candidateIndex] != null)
                {
                    _focusIndex = candidateIndex;
                    target = _actors[candidateIndex];
                    break;
                }
            }
            if (target == null) return;

            if (targetOrthoSize.HasValue)
                _mainCamera.orthographicSize = targetOrthoSize.Value;
            else if (_mainCamera.orthographicSize > 7f)
                _mainCamera.orthographicSize = 5.0f;

            Vector3 actorPos = target.transform.position;
            _mainCamera.transform.position = new Vector3(actorPos.x, actorPos.y + 4.1f, _initialCamPos.z);
        }

        private void StepFocusActor(int delta)
        {
            if (_actors.Count == 0) return;
            FocusActor(_focusIndex + delta, null);
        }

        private void ResetCameraView()
        {
            if (_mainCamera == null || !_mainCamera.orthographic) return;
            _mainCamera.orthographicSize = _initialOrthoSize > 0.01f ? _initialOrthoSize : _mainCamera.orthographicSize;
            _mainCamera.transform.position = _initialCamPos;
        }
    }
}
