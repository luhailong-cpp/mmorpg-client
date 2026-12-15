using System;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.World.Tianyong
{
    /// <summary>
    /// 抖音式类无缝切场景 GPU 算法过渡层（URP HLSL + WebGL2 / IL2CPP 兼容，零黑屏、零白雾硬切）：
    /// 1. 过门或切图前截取旧场景真实相机画面到复用 RenderTexture；
    /// 2. 联网等待期间自动进入前向微推进呼吸（零僵死卡顿）；
    /// 3. 目标新图就绪后，驱动 <c>World/SeamlessDouyinTransition</c> 着色器按出口方向（陆路/渡口）
    ///    或中心穿越（地宫/云坛/世界地图）完成 0.62s–0.72s 变速推镜 + 7 采样动态模糊 + 有机噪声羽化融合，
    ///    与新图实景镜头惯性滑入严格同步；
    /// 4. 顶部轻量浮现「踏入 · 地图名」与跨图寻路条，全程不阻断移动操作。
    /// </summary>
    public sealed class SeamlessSceneTransitionOverlay : MonoBehaviour
    {
        public const string TransitionShaderResourcePath = "World/Shaders/SeamlessDouyinTransition";
        private const float MaxWaitingHoldSeconds = 6.0f;
        private const float ArrivalHoldSeconds = 1.6f;
        private const float ArrivalFadeSeconds = 0.45f;

        private static readonly int PropProgress = Shader.PropertyToID("_Progress");
        private static readonly int PropSlideAmount = Shader.PropertyToID("_SlideAmount");
        private static readonly int PropBlurStrength = Shader.PropertyToID("_BlurStrength");
        private static readonly int PropZoomScale = Shader.PropertyToID("_ZoomScale");
        private static readonly int PropMoveDir = Shader.PropertyToID("_MoveDir");
        private static readonly int PropTransitionMode = Shader.PropertyToID("_TransitionMode");
        private static readonly int PropFeatherWidth = Shader.PropertyToID("_FeatherWidth");

        private enum TransitionPhase { Idle, WaitingForNextScene, MorphingToIncoming }

        private Canvas _canvas;
        private RawImage _transitionRawImage;
        private Material _transitionMaterial;
        private RenderTexture _snapshotRt;
        private bool _hasLiveSnapshot;

        private CanvasGroup _arrivalGroup;
        private TMP_Text _arrivalTitle;
        private TMP_Text _arrivalSubtitle;
        private RectTransform _navBannerRoot;
        private TMP_Text _navBannerText;
        private Button _navCancelButton;

        private TransitionPhase _phase = TransitionPhase.Idle;
        private DouyinTransitionStyle _style = DouyinTransitionStyle.DirectionalFlow;
        private Vector2 _moveDir = Vector2.up;
        private float _phaseElapsed;
        private float _morphDuration = DouyinTransitionCurveModel.DefaultDirectionalDurationSeconds;
        private float _handoffSlide;
        private float _handoffZoom = 1f;
        private float _arrivalRemaining;
        private Action _onCancelNavigation;

        public bool IsVeilActive => _phase != TransitionPhase.Idle;
        public bool IsMorphing => _phase == TransitionPhase.MorphingToIncoming;
        public bool HasLiveSnapshot => _hasLiveSnapshot;

        public void Initialize(Action onCancelNavigation)
        {
            _onCancelNavigation = onCancelNavigation;
            if (_canvas != null) return;

            var canvasGo = new GameObject("SeamlessTransitionCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 172;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            // 全屏 GPU 算法流转层（默认隐藏，过门瞬间承接旧场景实时截帧并流转消融至实时新图）
            var rawGo = new GameObject("DouyinMorphSurface", typeof(RectTransform), typeof(RawImage));
            rawGo.transform.SetParent(canvasGo.transform, false);
            var rawRect = (RectTransform)rawGo.transform;
            rawRect.anchorMin = Vector2.zero;
            rawRect.anchorMax = Vector2.one;
            rawRect.offsetMin = Vector2.zero;
            rawRect.offsetMax = Vector2.zero;
            _transitionRawImage = rawGo.GetComponent<RawImage>();
            _transitionRawImage.raycastTarget = false;
            _transitionRawImage.color = Color.white;
            _transitionRawImage.enabled = false;

            EnsureTransitionMaterial();

            var design = QdaoUguiFactory.CreateCenteredRect("SeamlessDesignRoot", canvasGo.transform, 2560f, 1080f);

            // 顶部诗意地名提示条（非阻断）
            var arrivalRect = QdaoUguiFactory.CreateRect("SeamlessArrivalToast", design, 930f, 92f, 700f, 84f);
            var arrivalBg = arrivalRect.gameObject.AddComponent<Image>();
            arrivalBg.color = new Color(0.11f, 0.25f, 0.20f, 0.78f);
            arrivalBg.raycastTarget = false;
            _arrivalGroup = arrivalRect.gameObject.AddComponent<CanvasGroup>();
            _arrivalGroup.alpha = 0f;
            _arrivalGroup.blocksRaycasts = false;
            _arrivalGroup.interactable = false;

            _arrivalTitle = QdaoUguiFactory.CreateText("ArrivalTitle", arrivalRect, 20f, 8f, 660f, 40f, "", 30f,
                QdaoUguiTheme.Html("#FFF3D6"), TextAlignmentOptions.Center);
            _arrivalTitle.raycastTarget = false;
            _arrivalSubtitle = QdaoUguiFactory.CreateText("ArrivalSubtitle", arrivalRect, 20f, 48f, 660f, 28f, "", 20f,
                QdaoUguiTheme.Html("#CFE7DC"), TextAlignmentOptions.Center);
            _arrivalSubtitle.raycastTarget = false;
            arrivalRect.gameObject.SetActive(false);

            // 跨图自动寻路轻量条（带一键取消按钮）
            _navBannerRoot = QdaoUguiFactory.CreateRect("CrossMapNavBanner", design, 900f, 186f, 760f, 54f);
            var navBg = _navBannerRoot.gameObject.AddComponent<Image>();
            navBg.color = new Color(0.13f, 0.29f, 0.23f, 0.86f);
            navBg.raycastTarget = true;

            _navBannerText = QdaoUguiFactory.CreateText("CrossMapNavLabel", _navBannerRoot, 22f, 7f, 570f, 40f, "", 22f,
                QdaoUguiTheme.Html("#FFF3D6"), TextAlignmentOptions.MidlineLeft);
            _navBannerText.raycastTarget = false;
            _navBannerText.overflowMode = TextOverflowModes.Ellipsis;
            _navBannerText.fontSizeMax = 22f;
            _navBannerText.fontSizeMin = 14f;
            _navBannerText.enableAutoSizing = true;

            var cancelRect = QdaoUguiFactory.CreateRect("CancelCrossMapNavBtn", _navBannerRoot, 616f, 9f, 124f, 36f);
            var cancelImg = cancelRect.gameObject.AddComponent<Image>();
            cancelImg.color = new Color(0.76f, 0.30f, 0.22f, 0.94f);
            _navCancelButton = cancelRect.gameObject.AddComponent<Button>();
            _navCancelButton.targetGraphic = cancelImg;
            _navCancelButton.onClick.AddListener(() => _onCancelNavigation?.Invoke());
            var cancelLabel = QdaoUguiFactory.CreateText("CancelLabel", cancelRect, 0f, 0f, 124f, 36f, UiText.Get(UiTextIds.WORLD_TIANYONG_0049), 20f,
                QdaoUguiTheme.Html("#FFF8E8"), TextAlignmentOptions.Center);
            cancelLabel.raycastTarget = false;

            _navBannerRoot.gameObject.SetActive(false);
        }

        /// <summary>截取当前实时场景相机画面并立即启动抖音式算法前向流转。</summary>
        public void BeginAlgorithmicTransition(
            Camera sourceCamera,
            string exitDirection,
            DouyinTransitionStyle style = DouyinTransitionStyle.DirectionalFlow)
        {
            if (_transitionRawImage == null) return;

            _style = style;
            var (dx, dy) = DouyinTransitionCurveModel.DirectionToScreenVector(exitDirection);
            _moveDir = new Vector2(dx, dy);
            _morphDuration = DouyinTransitionCurveModel.DefaultDurationSeconds(style);
            _phaseElapsed = 0f;
            _handoffSlide = 0f;
            _handoffZoom = 1f;

            _hasLiveSnapshot = TryCaptureCameraSnapshot(sourceCamera);
            EnsureTransitionMaterial();

            if (_hasLiveSnapshot && _transitionMaterial != null)
            {
                _transitionRawImage.texture = _snapshotRt;
                _transitionRawImage.material = _transitionMaterial;
                _transitionRawImage.color = Color.white;
                _transitionMaterial.SetVector(PropMoveDir, new Vector4(_moveDir.x, _moveDir.y, 0f, 0f));
                _transitionMaterial.SetFloat(PropTransitionMode, style == DouyinTransitionStyle.RadialZoomThrough ? 1f : 0f);
                _transitionMaterial.SetFloat(PropFeatherWidth, style == DouyinTransitionStyle.RadialZoomThrough ? 0.30f : 0.36f);
                ApplyShaderFrame(DouyinTransitionCurveModel.EvaluateWaitingDrift(0f, style));
            }
            else
            {
                // 无相机或无头测试环境安全回退
                _transitionRawImage.texture = Texture2D.whiteTexture;
                _transitionRawImage.material = null;
                _transitionRawImage.color = new Color(0.93f, 0.97f, 0.95f, 0.35f);
            }

            _transitionRawImage.enabled = true;
            _phase = TransitionPhase.WaitingForNextScene;
        }

        /// <summary>目标地图已安装就绪，从等待期推进状态无缝承接进入主推镜流转并散开露出实时新图。</summary>
        public void CompleteAlgorithmicTransition(string arrivedSceneName, string subtitle = null)
        {
            if (_transitionRawImage != null && _phase == TransitionPhase.WaitingForNextScene)
            {
                var current = DouyinTransitionCurveModel.EvaluateWaitingDrift(_phaseElapsed, _style);
                _handoffSlide = current.SlideAmount;
                _handoffZoom = current.OutgoingZoomScale;
                _phase = TransitionPhase.MorphingToIncoming;
                _phaseElapsed = 0f;
            }
            if (!string.IsNullOrWhiteSpace(arrivedSceneName))
                ShowArrivalBanner(arrivedSceneName, subtitle);
        }

        public void BeginVeil()
            => BeginAlgorithmicTransition(null, "North", DouyinTransitionStyle.DirectionalFlow);

        public void CompleteVeil(string arrivedSceneName, string subtitle = null)
            => CompleteAlgorithmicTransition(arrivedSceneName, subtitle);

        public void CancelVeilImmediate()
        {
            _phase = TransitionPhase.Idle;
            _phaseElapsed = 0f;
            _hasLiveSnapshot = false;
            if (_transitionRawImage != null)
            {
                _transitionRawImage.enabled = false;
            }
        }

        public void ShowArrivalBanner(string sceneName, string subtitle = null)
        {
            if (_arrivalGroup == null || _arrivalTitle == null) return;
            _arrivalTitle.text = UiText.Format(UiTextIds.WORLD_TIANYONG_0050, sceneName);
            _arrivalSubtitle.text = string.IsNullOrWhiteSpace(subtitle) ? UiText.Get(UiTextIds.WORLD_TIANYONG_0051) : subtitle;
            _arrivalGroup.gameObject.SetActive(true);
            _arrivalGroup.alpha = 1f;
            _arrivalRemaining = ArrivalHoldSeconds + ArrivalFadeSeconds;
        }

        public void SetCrossMapNavigationBanner(bool visible, string text = null)
        {
            if (_navBannerRoot == null) return;
            _navBannerRoot.gameObject.SetActive(visible);
            if (visible && _navBannerText != null)
                _navBannerText.text = text ?? "";
        }

        private void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            UpdateTransition(dt);
            UpdateArrivalBanner(dt);
        }

        private void UpdateTransition(float dt)
        {
            if (_transitionRawImage == null || _phase == TransitionPhase.Idle) return;

            _phaseElapsed += dt;

            if (_phase == TransitionPhase.WaitingForNextScene)
            {
                var waitFrame = DouyinTransitionCurveModel.EvaluateWaitingDrift(_phaseElapsed, _style);
                if (_hasLiveSnapshot && _transitionMaterial != null)
                {
                    ApplyShaderFrame(waitFrame);
                }
                if (_phaseElapsed >= MaxWaitingHoldSeconds)
                {
                    // 超时兜底自动流转淡出，永不卡死屏幕
                    _handoffSlide = waitFrame.SlideAmount;
                    _handoffZoom = waitFrame.OutgoingZoomScale;
                    _phase = TransitionPhase.MorphingToIncoming;
                    _phaseElapsed = 0f;
                }
                return;
            }

            if (_phase == TransitionPhase.MorphingToIncoming)
            {
                float p = Mathf.Clamp01(_phaseElapsed / Mathf.Max(0.1f, _morphDuration));
                var frame = DouyinTransitionCurveModel.EvaluateMorph(p, _style, _handoffSlide, _handoffZoom);

                if (_hasLiveSnapshot && _transitionMaterial != null)
                {
                    ApplyShaderFrame(frame);
                }
                else
                {
                    var c = _transitionRawImage.color;
                    c.a = (1f - p) * 0.35f;
                    _transitionRawImage.color = c;
                }

                if (p >= 1f)
                {
                    _phase = TransitionPhase.Idle;
                    _transitionRawImage.enabled = false;
                }
            }
        }

        private void ApplyShaderFrame(DouyinTransitionFrame frame)
        {
            if (_transitionMaterial == null) return;
            _transitionMaterial.SetFloat(PropProgress, frame.Progress);
            _transitionMaterial.SetFloat(PropSlideAmount, frame.SlideAmount);
            _transitionMaterial.SetFloat(PropBlurStrength, frame.MotionBlurStrength);
            _transitionMaterial.SetFloat(PropZoomScale, frame.OutgoingZoomScale);
        }

        private void EnsureTransitionMaterial()
        {
            if (_transitionMaterial != null) return;
            var shader = Resources.Load<Shader>(TransitionShaderResourcePath)
                ?? Shader.Find("World/SeamlessDouyinTransition");
            if (shader != null)
            {
                _transitionMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
        }

        private bool TryCaptureCameraSnapshot(Camera sourceCamera)
        {
            if (sourceCamera == null || !sourceCamera.isActiveAndEnabled) return false;

            int maxWidth = Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer ? 1280 : 1920;
            int maxHeight = Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer ? 720 : 1080;
            int w = Mathf.Clamp(Screen.width > 0 ? Screen.width : 1280, 320, maxWidth);
            int h = Mathf.Clamp(Screen.height > 0 ? Screen.height : 720, 180, maxHeight);

            if (_snapshotRt == null || _snapshotRt.width != w || _snapshotRt.height != h)
            {
                ReleaseSnapshotRt();
                _snapshotRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "SeamlessDouyinSnapshotRT",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                _snapshotRt.Create();
            }

            var prevTarget = sourceCamera.targetTexture;
            try
            {
                sourceCamera.targetTexture = _snapshotRt;
                sourceCamera.Render();
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[SeamlessDouyinTransition] Camera frame capture fell back: " + error.Message);
                return false;
            }
            finally
            {
                sourceCamera.targetTexture = prevTarget;
            }
        }

        private void ReleaseSnapshotRt()
        {
            if (_snapshotRt == null) return;
            if (_transitionRawImage != null && _transitionRawImage.texture == _snapshotRt)
                _transitionRawImage.texture = null;
            _snapshotRt.Release();
            if (Application.isPlaying) Destroy(_snapshotRt);
            else DestroyImmediate(_snapshotRt);
            _snapshotRt = null;
        }

        private void UpdateArrivalBanner(float dt)
        {
            if (_arrivalGroup == null || !_arrivalGroup.gameObject.activeSelf) return;
            _arrivalRemaining -= dt;
            if (_arrivalRemaining <= 0f)
            {
                _arrivalGroup.alpha = 0f;
                _arrivalGroup.gameObject.SetActive(false);
                return;
            }
            if (_arrivalRemaining < ArrivalFadeSeconds)
                _arrivalGroup.alpha = Mathf.Clamp01(_arrivalRemaining / ArrivalFadeSeconds);
        }

        private void OnDestroy()
        {
            ReleaseSnapshotRt();
            if (_transitionMaterial != null)
            {
                if (Application.isPlaying) Destroy(_transitionMaterial);
                else DestroyImmediate(_transitionMaterial);
                _transitionMaterial = null;
            }
        }
    }
}
