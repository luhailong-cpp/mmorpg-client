using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World.Tianyong
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Follow camera for the playable town. 3D themes use the classic
    /// elevated isometric angle; the painted main city is viewed straight
    /// down (the perspective is already baked into the artwork) and the view
    /// is clamped to the painting so its edges never scroll into sight.
    /// </summary>
    public sealed class TianyongCameraController
    {
        private static readonly Quaternion IsometricRotation = Quaternion.Euler(55f, 45f, 0f);
        private static readonly Quaternion TopDownRotation = Quaternion.Euler(90f, 0f, 0f);
        private const float CameraDistance = 110f;

        private readonly Camera _camera;
        private readonly float _zoomMin;
        private readonly float _zoomMax;
        private float? _mapZoomMin;
        private float? _mapZoomMax;
        private float? _scrollZoomStep;
        private Transform _target;
        private Transform _cachedTargetRoot;
        private SpriteRenderer _cachedTargetSprite;
        private readonly List<WorldLabelBillboard> _cachedLabels = new(4);
        private Vector3 _focus = TianyongMapDefinition.DefaultSpawn;
        private float _orthographicSize;
        private bool _topDown;
        private Rect _bounds = new(0f, 0f, TianyongMapDefinition.Width, TianyongMapDefinition.Depth);
        // 仅在类无缝切图入场（~0.6s）期间生效的瞬态方向惯性滑入偏移；结束后严格回归 1:1 线性跟镜。
        private Vector3 _entryGlideInitialOffset;
        private float _entryGlideZoomBoost;
        private float _entryGlideElapsed;
        private float _entryGlideDuration;
        // 真正触发边沿跨图切换时的 3D 双图跨界平滑滑镜（平时绝不放开当前地图边界）。
        private bool _edgeCrossingActive;
        private Vector3 _edgeCrossingStartFocus;
        private float _edgeCrossingStartZoom;
        private float _edgeCrossingElapsed;
        private float _edgeCrossingDuration;

        public TianyongCameraController(Camera camera)
            : this(camera, 24f, 55f, 24f)
        {
        }

        public TianyongCameraController(Camera camera, float zoomMin, float zoomMax, float zoomDefault)
        {
            _camera = camera;
            _zoomMin = Mathf.Max(1f, zoomMin);
            _zoomMax = Mathf.Max(_zoomMin, zoomMax);
            _orthographicSize = Mathf.Clamp(zoomDefault, _zoomMin, _zoomMax);
            ConfigureCamera();
        }

        public Transform Target => _target;
        public bool IsTopDown => _topDown;
        public Camera RenderCamera => _camera;
        public Rect WorldBounds => _bounds;
        public float MinimumZoom => _mapZoomMin ?? _zoomMin;
        public float MaximumZoom => _mapZoomMax ?? _zoomMax;

        /// <summary>当前视口宽高比与地图有效边界下的实际可拉远上限（消除触顶后继续滚轮/捏合产生的回拉空转死区）。</summary>
        public float EffectiveMaximumZoom
        {
            get
            {
                if (!_topDown || _camera == null) return MaximumZoom;
                float largestRendered = Mathf.Min(_bounds.height * 0.5f,
                    _bounds.width * 0.5f / Mathf.Max(0.1f, _camera.aspect));
                float boundsMaxRequested = largestRendered / ResolvePortraitCompensationFactor(_camera.aspect);
                return Mathf.Clamp(boundsMaxRequested, MinimumZoom, MaximumZoom);
            }
        }
        public void SetWorldBounds(Rect bounds)
        {
            ValidateWorldBounds(bounds);
            _bounds = bounds;
            Snap();
        }

        public bool IsEdgeCrossingPanActive => _edgeCrossingActive;
        public float EdgeCrossingPanProgress => !_edgeCrossingActive
            ? 1f
            : Mathf.Clamp01(_edgeCrossingElapsed / Mathf.Max(0.05f, _edgeCrossingDuration));

        /// <summary>
        /// 仅在真正切图落地瞬间启动：首帧锁定在旧图重基准视角（0 像素跳变），
        /// 随后在 <paramref name="durationSeconds"/> 内平滑跨越双图拼接边沿落入新图正常边界。
        /// </summary>
        public void BeginEdgeCrossingPan(Vector3 startFocusXZ, float startZoom, float durationSeconds)
        {
            ClearEntryGlide();
            if (_camera == null || durationSeconds <= 0.05f)
            {
                ClearEdgeCrossingPan();
                Snap();
                return;
            }

            _orthographicSize = Mathf.Clamp(startZoom, MinimumZoom, MaximumZoom);
            _edgeCrossingActive = true;
            _edgeCrossingStartFocus = new Vector3(startFocusXZ.x, 0f, startFocusXZ.z);
            _edgeCrossingStartZoom = Mathf.Max(1f, startZoom);
            _edgeCrossingElapsed = 0f;
            _edgeCrossingDuration = durationSeconds;

            // 首帧严格停在旧图重基准位置与原缩放，避免 OnMapReady 与首帧 Tick 之间的单帧闪切
            _camera.orthographicSize = _edgeCrossingStartZoom;
            _focus = _edgeCrossingStartFocus;
            PositionCamera();
        }

        public void ClearEdgeCrossingPan()
        {
            _edgeCrossingActive = false;
            _edgeCrossingElapsed = 0f;
            _edgeCrossingDuration = 0f;
        }

        internal static void ValidateWorldBounds(Rect bounds)
        {
            if (float.IsNaN(bounds.x) || float.IsNaN(bounds.y) || float.IsNaN(bounds.width) || float.IsNaN(bounds.height) ||
                float.IsInfinity(bounds.x) || float.IsInfinity(bounds.y) || float.IsInfinity(bounds.width) || float.IsInfinity(bounds.height) ||
                bounds.width <= 0 || bounds.height <= 0) throw new System.ArgumentException("Invalid camera world bounds.");
        }

        internal System.Action CaptureMapBinding()
        {
            var target = _target;
            var focus = _focus;
            var zoom = _orthographicSize;
            var mapZoomMin = _mapZoomMin;
            var mapZoomMax = _mapZoomMax;
            var scrollZoomStep = _scrollZoomStep;
            var topDown = _topDown;
            var bounds = _bounds;
            var position = _camera != null ? _camera.transform.position : Vector3.zero;
            var rotation = _camera != null ? _camera.transform.rotation : Quaternion.identity;
            var size = _camera != null ? _camera.orthographicSize : 0f;
            var background = _camera != null ? _camera.backgroundColor : default;
            var sortMode = _camera != null ? _camera.transparencySortMode : default;
            var sortAxis = _camera != null ? _camera.transparencySortAxis : Vector3.zero;
            return () =>
            {
                _target = target; _focus = focus;
                _orthographicSize = zoom; _mapZoomMin = mapZoomMin; _mapZoomMax = mapZoomMax; _scrollZoomStep = scrollZoomStep;
                _topDown = topDown; _bounds = bounds;
                if (_camera == null) return;
                _camera.transform.SetPositionAndRotation(position, rotation);
                _camera.orthographicSize = size;
                _camera.backgroundColor = background;
                _camera.transparencySortMode = sortMode;
                _camera.transparencySortAxis = sortAxis;
            };
        }
        public Vector3 Focus => _focus;
        public float RequestedZoom => _orthographicSize;

        public void SetTarget(Transform target)
        {
            _target = target;
            _cachedTargetRoot = target;
            _cachedTargetSprite = null;
            _cachedLabels.Clear();
            if (target != null)
            {
                _focus = target.position;
                Snap();
            }
        }

        public static readonly Color Map08100DeepRockClearColor = new Color32(14, 12, 16, 255);
        public static readonly Color FloatingCloudMistClearColor = new Color(0.84f, 0.90f, 0.89f, 1f);

        public static Color? ResolveSceneBackgroundColorOverride(uint sceneConfigId) => sceneConfigId switch
        {
            8100u => Map08100DeepRockClearColor,
            15u => FloatingCloudMistClearColor,
            50001u => FloatingCloudMistClearColor,
            _ => (Color?)null,
        };

        /// <summary>按超高清地图实际像素密度放宽最近缩放（1080p 半高 540px 对应 1:1 源纹素清晰度，钳制至 [8, 24]）。</summary>
        public static float? ResolveMapMinimumZoom(uint sceneConfigId, float pixelsPerWorldUnit)
        {
            float? legacy = (sceneConfigId == 20000u || sceneConfigId == 19002u || sceneConfigId == 18000u) ? 15f : (float?)null;
            if (float.IsNaN(pixelsPerWorldUnit) || float.IsInfinity(pixelsPerWorldUnit) || pixelsPerWorldUnit <= 22.5f)
                return legacy;
            float hdMin = Mathf.Clamp(Mathf.Ceil(540f / pixelsPerWorldUnit), 8f, 24f);
            return legacy.HasValue ? Mathf.Min(legacy.Value, hdMin) : hdMin;
        }

        public void SetSceneBackgroundColorOverride(Color? backgroundColorOverride)
        {
            if (_camera == null || !backgroundColorOverride.HasValue) return;
            _camera.backgroundColor = backgroundColorOverride.Value;
        }

        public void SetTheme(TianyongTheme theme)
            => SetTheme(theme, TianyongPaintedCity.IsEnabledFor(theme, TianyongMapConfig.LoadDefault()));

        public void SetTheme(TianyongTheme theme, bool paintedCity)
        {
            if (_camera == null) return;
            _camera.backgroundColor = theme == TianyongTheme.Lantern
                ? new Color(0.025f, 0.055f, 0.11f)
                : theme == TianyongTheme.Snow
                    ? new Color(0.60f, 0.76f, 0.88f)
                    : paintedCity
                        ? new Color(0.08f, 0.12f, 0.12f, 1f)
                        : new Color(0.35f, 0.72f, 0.92f);

            _topDown = paintedCity;
            _bounds = paintedCity
                ? TianyongPaintedCity.PaintingWorldRect
                : new Rect(0f, 0f, TianyongMapDefinition.Width, TianyongMapDefinition.Depth);

            // Flat sprites all sit at the same height under the top-down
            // camera, so sort them by Z instead of view depth: larger Z
            // (north) draws first, the actor further south draws in front.
            _camera.transparencySortMode = paintedCity
                ? TransparencySortMode.CustomAxis
                : TransparencySortMode.Default;
            _camera.transparencySortAxis = Vector3.forward;

            ClearEdgeCrossingPan();
            Snap();
        }

        public bool IsEntryGlideActive => _entryGlideDuration > 0f && _entryGlideElapsed < _entryGlideDuration;

        /// <summary>
        /// 启动切图入场瞬态方向滑入（匹配抖音式转场推镜惯性）：
        /// 镜头从入口后方偏移点三次方平滑收归主角焦点，并叠加轻微视野落定呼吸；结束后恢复 1:1 线性跟镜。
        /// </summary>
        public void BeginEntryGlide(Vector3 initialOffsetXZ, float zoomBoostRatio = 0.05f, float durationSeconds = 0.62f)
        {
            if (durationSeconds <= 0.01f)
            {
                ClearEntryGlide();
                return;
            }
            _entryGlideInitialOffset = new Vector3(initialOffsetXZ.x, 0f, initialOffsetXZ.z);
            _entryGlideZoomBoost = Mathf.Clamp(zoomBoostRatio, 0f, 0.2f);
            _entryGlideElapsed = 0f;
            _entryGlideDuration = durationSeconds;

            // 首帧立即落到滑入起点，消除 MapReady 与首帧 LateUpdate 之间的单帧闪烁
            if (_camera != null)
            {
                _camera.orthographicSize = FitZoomToPainting(_orthographicSize * (1f + _entryGlideZoomBoost));
                if (_target != null) _focus = TargetFocus(_camera.orthographicSize);
                _focus += _entryGlideInitialOffset;
                _focus = ClampFocus(_focus, _camera.orthographicSize);
                _focus = KeepCloseUpFrameVisible(_focus, _camera.orthographicSize);
                PositionCamera();
            }
        }

        public void ClearEntryGlide()
        {
            _entryGlideInitialOffset = Vector3.zero;
            _entryGlideZoomBoost = 0f;
            _entryGlideElapsed = 0f;
            _entryGlideDuration = 0f;
        }

        public void Tick(float deltaTime, bool allowScrollZoom = true)
        {
            if (_camera == null) return;
            if (allowScrollZoom)
            {
                var wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f)
                    ApplyScrollZoomDelta(wheel);

                // 手游双指捏合缩放：按双指间距比例平滑缩放并严格钳制在 [MinimumZoom, EffectiveMaximumZoom]。
                if (Input.touchCount == 2)
                {
                    var t0 = Input.GetTouch(0);
                    var t1 = Input.GetTouch(1);
                    float prevDist = ((t0.position - t0.deltaPosition) - (t1.position - t1.deltaPosition)).magnitude;
                    float currDist = (t0.position - t1.position).magnitude;
                    if (prevDist > 1f && currDist > 1f && Mathf.Abs(currDist - prevDist) > 0.5f)
                        ApplyPinchZoomRatio(prevDist / currDist);
                }
            }

            if (_edgeCrossingActive)
            {
                _edgeCrossingElapsed += Mathf.Max(0f, deltaTime);
                float p = Mathf.Clamp01(_edgeCrossingElapsed / Mathf.Max(0.05f, _edgeCrossingDuration));
                float s = p * p * (3f - 2f * p);

                float endZoom = FitZoomToPainting(_orthographicSize);
                float liveZoom = Mathf.Lerp(_edgeCrossingStartZoom, endZoom, s);
                _camera.orthographicSize = liveZoom;

                Vector3 endFocus = _target != null ? TargetFocus(endZoom) : _focus;
                endFocus = ClampFocus(endFocus, endZoom);
                endFocus = KeepCloseUpFrameVisible(endFocus, endZoom);

                _focus = Vector3.Lerp(_edgeCrossingStartFocus, endFocus, s);
                PositionCamera();

                if (p >= 1f)
                {
                    ClearEdgeCrossingPan();
                    _camera.orthographicSize = endZoom;
                    _focus = endFocus;
                    PositionCamera();
                }
                return;
            }

            float glideRemaining = 0f;
            if (_entryGlideDuration > 0f)
            {
                _entryGlideElapsed += Mathf.Max(0f, deltaTime);
                if (_entryGlideElapsed >= _entryGlideDuration)
                {
                    ClearEntryGlide();
                }
                else
                {
                    float inv = 1f - Mathf.Clamp01(_entryGlideElapsed / _entryGlideDuration);
                    glideRemaining = inv * inv * inv;
                }
            }

            float baseZoom = FitZoomToPainting(_orthographicSize);
            float targetZoom = glideRemaining > 0f
                ? FitZoomToPainting(_orthographicSize * (1f + _entryGlideZoomBoost * glideRemaining))
                : baseZoom;

            _camera.orthographicSize = glideRemaining > 0f
                ? targetZoom
                : FitZoomToPainting(Mathf.Lerp(_camera.orthographicSize,
                    baseZoom,
                    1f - Mathf.Exp(-10f * Mathf.Max(0.0001f, deltaTime))));
            // 1:1 线性锁定目标焦点，消除 SmoothDamp 弹簧起停滞后与非线性地图位移（仅入场转场期叠加瞬态滑入衰减）。
            if (_target != null)
                _focus = TargetFocus(_camera.orthographicSize);
            if (glideRemaining > 0f)
                _focus += _entryGlideInitialOffset * glideRemaining;

            _focus = ClampFocus(_focus, _camera.orthographicSize);
            _focus = KeepCloseUpFrameVisible(_focus, _camera.orthographicSize);
            PositionCamera();
        }

        public void Snap()
        {
            if (_camera == null) return;
            _camera.orthographicSize = FitZoomToPainting(_orthographicSize);
            if (_target != null) _focus = TargetFocus(_camera.orthographicSize);
            _focus = ClampFocus(_focus, _camera.orthographicSize);
            _focus = KeepCloseUpFrameVisible(_focus, _camera.orthographicSize);
            PositionCamera();
        }

        /// <summary>
        /// Zoom the camera eases towards (the mouse wheel goes through here),
        /// clamped to the configured window.
        /// </summary>
        public void SetZoom(float orthographicSize)
            => _orthographicSize = Mathf.Clamp(orthographicSize, MinimumZoom, MaximumZoom);

        /// <summary>按滚轮格数（正=拉近，负=拉远）推进缩放，严格钳制在地图有效边界上限内，杜绝拉远触顶后的回拉空转死区。</summary>
        public void ApplyScrollZoomDelta(float wheelNotches)
        {
            if (Mathf.Abs(wheelNotches) <= 0.01f) return;
            float maxInteractive = EffectiveMaximumZoom;
            float baseRequested = Mathf.Min(_orthographicSize, maxInteractive);
            _orthographicSize = Mathf.Clamp(baseRequested - wheelNotches * (_scrollZoomStep ?? 4f), MinimumZoom, maxInteractive);
        }

        /// <summary>按双指间距比值（prevDist / currDist，&lt;1 拉近、&gt;1 拉远）推进捏合缩放，杜绝触顶空转死区。</summary>
        public void ApplyPinchZoomRatio(float distanceRatio)
        {
            if (float.IsNaN(distanceRatio) || float.IsInfinity(distanceRatio) || distanceRatio <= 0.01f) return;
            float maxInteractive = EffectiveMaximumZoom;
            float baseRequested = Mathf.Min(_orthographicSize, maxInteractive);
            _orthographicSize = Mathf.Clamp(baseRequested * distanceRatio, MinimumZoom, maxInteractive);
        }

        /// <summary>锁定当前地图的固定放大/缩小窗口（问道端游/手游参数），并可选重置默认焦距与滚轮步进。</summary>
        public void SetZoomRange(float minZoom, float maxZoom, float? resetZoom = null, float? scrollStep = null)
        {
            float resolvedMin = Mathf.Max(1f, minZoom);
            float resolvedMax = Mathf.Max(resolvedMin, maxZoom);
            _mapZoomMin = resolvedMin;
            _mapZoomMax = resolvedMax;
            _scrollZoomStep = scrollStep.HasValue && scrollStep.Value > 0.01f ? scrollStep.Value : (float?)null;
            SetZoom(resetZoom ?? _orthographicSize);
            Snap();
        }

        internal void SetMapMinimumZoom(float? zoom)
        {
            _mapZoomMin = zoom.HasValue ? Mathf.Clamp(zoom.Value, 1f, MaximumZoom) : null;
            SetZoom(_orthographicSize);
        }

        /// <summary>Only close views lift from the feet towards the authored frame centre.</summary>
        public static float CloseUpFramingWeight(float orthographicSize, float frameHeight)
            => 1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(frameHeight * .51f, frameHeight * 1.2f, orthographicSize));

        private bool TryTargetFrame(out Bounds frame)
        {
            frame = default;
            if (_target == null) return false;
            if (!ReferenceEquals(_cachedTargetRoot, _target) || _cachedTargetSprite == null)
            {
                _cachedTargetRoot = _target;
                _cachedTargetSprite = _target.Find("sprite")?.GetComponent<SpriteRenderer>();
            }
            var renderer = _cachedTargetSprite;
            if (renderer?.sprite == null) return false;
            frame = renderer.sprite.bounds;
            var scale = renderer.transform.lossyScale;
            frame.center = Vector3.Scale(frame.center, scale);
            frame.size = Vector3.Scale(frame.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            // Billboard sprites sit slightly above the feet. In the isometric view that
            // lift also has a screen-up component; horizontal follow lag is not an offset.
            var rotation = _topDown ? TopDownRotation : IsometricRotation;
            frame.center += Vector3.up * Vector3.Dot(
                Vector3.up * (renderer.transform.position.y - _target.position.y), rotation * Vector3.up);
            return true;
        }

        private Vector3 TargetFocus(float zoom)
        {
            var focus = _target.position;
            if (TryTargetFrame(out var frame))
            {
                var up = (_topDown ? TopDownRotation : IsometricRotation) * Vector3.up;
                focus += GroundShift(up, frame.center.y * CloseUpFramingWeight(zoom, frame.size.y));
            }
            return focus;
        }

        private static Vector3 GroundShift(Vector3 screenAxis, float projectedDistance)
        {
            var groundAxis = new Vector3(screenAxis.x, 0f, screenAxis.z);
            return groundAxis * (projectedDistance / Mathf.Max(.001f, groundAxis.sqrMagnitude));
        }

        private Vector3 KeepCloseUpFrameVisible(Vector3 focus, float zoom)
        {
            if (!TryTargetFrame(out var frame) || CloseUpFramingWeight(zoom, frame.size.y) <= 0f) return focus;
            // At zoom 5 the 9.846 u frame almost fills the 10 u viewport. Ordinary follow lag
            // or a fast wheel gesture must not let the head leave the image before easing catches up.
            const float edge = .02f;
            var feet = _target.position;
            var rotation = _topDown ? TopDownRotation : IsometricRotation;
            var up = rotation * Vector3.up;
            var right = rotation * Vector3.right;
            float feetUp = Vector3.Dot(feet - focus, up);
            float feetRight = Vector3.Dot(feet - focus, right);
            float minUp = feetUp + frame.max.y - zoom + edge;
            float maxUp = feetUp + frame.min.y + zoom - edge;
            float halfWidth = zoom * _camera.aspect;
            float minRight = feetRight + frame.max.x - halfWidth + edge;
            float maxRight = feetRight + frame.min.x + halfWidth - edge;
            var constrained = focus;
            if (minUp <= maxUp) constrained += GroundShift(up, Mathf.Clamp(0f, minUp, maxUp));
            if (minRight <= maxRight) constrained += GroundShift(right, Mathf.Clamp(0f, minRight, maxRight));
            constrained = ClampFocus(constrained, zoom); // Painting containment remains authoritative at its boundary.
            return constrained;
        }

        /// <summary>
        /// Keeps the view inside the map. Top-down, the visible half-extents
        /// are subtracted so the painting's edge never enters the frame; the
        /// isometric view only keeps a small margin as before.
        /// In portrait aspect (&lt; 1.0), applies gentle orthographic zoom-out compensation
        /// so horizontal world visibility retains ~62% of 16:9 width without ever exposing map edges.
        /// </summary>
        private float FitZoomToPainting(float size)
        {
            if (_camera == null) return size;
            float adjusted = ApplyPortraitAspectCompensation(size, _camera.aspect);
            if (!_topDown) return adjusted;
            var largestSize = Mathf.Min(_bounds.height * 0.5f,
                _bounds.width * 0.5f / Mathf.Max(0.1f, _camera.aspect));
            return Mathf.Min(adjusted, largestSize);
        }

        /// <summary>
        /// 竖屏正交视野补偿纯函数（横屏 aspect >= 1.0 时原样返回，零影响既有横屏画面）：
        /// 竖屏窄宽高比下按 16:9 基准保留 ~62% 水平视野，受 _zoomMax 与 FitZoomToPainting 边界双重钳制。
        /// </summary>
        public static float ResolvePortraitCompensationFactor(float aspect)
        {
            if (aspect >= 1f || aspect <= 0.01f) return 1f;
            const float landscapeBaselineAspect = 16f / 9f;
            const float portraitHorizontalRetention = 0.62f;
            float clampedAspect = Mathf.Max(0.42f, aspect);
            return Mathf.Clamp((landscapeBaselineAspect * portraitHorizontalRetention) / clampedAspect, 1f, 2.2f);
        }

        public float ApplyPortraitAspectCompensation(float requestedSize, float aspect)
        {
            if (aspect >= 1f || aspect <= 0.01f) return requestedSize;
            return Mathf.Max(MinimumZoom, requestedSize * ResolvePortraitCompensationFactor(aspect));
        }

        private Vector3 ClampFocus(Vector3 world, float orthographicSize)
        {
            float marginX = 8f, marginZ = 8f;
            if (_topDown && _camera != null)
            {
                marginZ = orthographicSize;
                marginX = orthographicSize * Mathf.Max(0.1f, _camera.aspect);
                // FitZoomToPainting limits the actual view to these extents.
                marginX = Mathf.Min(marginX, _bounds.width * 0.5f);
                marginZ = Mathf.Min(marginZ, _bounds.height * 0.5f);
            }

            world.x = Mathf.Clamp(world.x, _bounds.xMin + marginX, _bounds.xMax - marginX);
            world.z = Mathf.Clamp(world.z, _bounds.yMin + marginZ, _bounds.yMax - marginZ);
            world.y = 0f; // always frame the ground plane
            return world;
        }

        private void ConfigureCamera()
        {
            if (_camera == null) return;
            _camera.orthographic = true;
            _camera.orthographicSize = _orthographicSize;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 500f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.allowHDR = true;
            _camera.transform.rotation = IsometricRotation;
            SetTheme(TianyongTheme.City);
            Snap();
        }

        private void PositionCamera()
        {
            var rotation = _topDown ? TopDownRotation : IsometricRotation;
            _camera.transform.rotation = rotation;
            _camera.transform.position = _focus + rotation * (Vector3.back * CameraDistance);
            // Snap and normal gameplay Tick share exactly the same label layout. Captures do not
            // move or resize the character and need no screenshot-specific nameplate adjustment.
            if (_target != null)
            {
                _target.GetComponentsInChildren(false, _cachedLabels);
                for (int i = 0; i < _cachedLabels.Count; i++)
                    _cachedLabels[i].RefreshForCamera(_camera);
            }
        }
    }
}
