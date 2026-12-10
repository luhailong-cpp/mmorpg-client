using System;
using MmorpgClient.UI.Ugui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.World.Tianyong
{
    /// <summary>
    /// 类无缝切场景轻量氛围过渡层（零黑屏硬切、零阻断操作弹窗、WebGL2 单线程安全）：
    /// - 过门瞬间 0.16s 极淡云雾薄纱轻拂 → 目标地图原子替换完成 → 0.28s 柔和散开；
    /// - 顶部柔和浮现「踏入 · 地图名」1.8s 自动淡出，全程 raycastTarget=false 不挡移动；
    /// - 跨图自动寻路期间在顶部中上显示轻量进度条与「取消寻路」按钮。
    /// </summary>
    public sealed class SeamlessSceneTransitionOverlay : MonoBehaviour
    {
        private const float VeilFadeInSeconds = 0.16f;
        private const float VeilMaxAlpha = 0.42f;
        private const float VeilFadeOutSeconds = 0.28f;
        private const float VeilMaxHoldSeconds = 4.5f;
        private const float ArrivalHoldSeconds = 1.6f;
        private const float ArrivalFadeSeconds = 0.45f;

        private enum VeilPhase { Idle, FadingIn, Holding, FadingOut }

        private Canvas _canvas;
        private Image _veilImage;
        private CanvasGroup _arrivalGroup;
        private TMP_Text _arrivalTitle;
        private TMP_Text _arrivalSubtitle;
        private RectTransform _navBannerRoot;
        private TMP_Text _navBannerText;
        private Button _navCancelButton;

        private VeilPhase _veilPhase = VeilPhase.Idle;
        private float _veilAlpha;
        private float _veilHoldElapsed;
        private float _arrivalRemaining;
        private Action _onCancelNavigation;

        public bool IsVeilActive => _veilPhase != VeilPhase.Idle;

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

            // 柔光青白雾纱（绝不用生硬纯黑）
            var veilGo = new GameObject("AtmosphericMistVeil", typeof(RectTransform), typeof(Image));
            veilGo.transform.SetParent(canvasGo.transform, false);
            var veilRect = (RectTransform)veilGo.transform;
            veilRect.anchorMin = Vector2.zero;
            veilRect.anchorMax = Vector2.one;
            veilRect.offsetMin = Vector2.zero;
            veilRect.offsetMax = Vector2.zero;
            _veilImage = veilGo.GetComponent<Image>();
            _veilImage.color = new Color(0.93f, 0.97f, 0.95f, 0f);
            _veilImage.raycastTarget = false;
            _veilImage.enabled = false;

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

            var cancelRect = QdaoUguiFactory.CreateRect("CancelCrossMapNavBtn", _navBannerRoot, 616f, 9f, 124f, 36f);
            var cancelImg = cancelRect.gameObject.AddComponent<Image>();
            cancelImg.color = new Color(0.76f, 0.30f, 0.22f, 0.94f);
            _navCancelButton = cancelRect.gameObject.AddComponent<Button>();
            _navCancelButton.targetGraphic = cancelImg;
            _navCancelButton.onClick.AddListener(() => _onCancelNavigation?.Invoke());
            var cancelLabel = QdaoUguiFactory.CreateText("CancelLabel", cancelRect, 0f, 0f, 124f, 36f, "停止寻路", 20f,
                QdaoUguiTheme.Html("#FFF8E8"), TextAlignmentOptions.Center);
            cancelLabel.raycastTarget = false;

            _navBannerRoot.gameObject.SetActive(false);
        }

        public void BeginVeil()
        {
            if (_veilImage == null) return;
            _veilPhase = VeilPhase.FadingIn;
            _veilHoldElapsed = 0f;
            _veilImage.enabled = true;
        }

        public void CompleteVeil(string arrivedSceneName, string subtitle = null)
        {
            if (_veilImage != null && _veilPhase != VeilPhase.Idle)
            {
                _veilPhase = VeilPhase.FadingOut;
            }
            if (!string.IsNullOrWhiteSpace(arrivedSceneName))
                ShowArrivalBanner(arrivedSceneName, subtitle);
        }

        public void CancelVeilImmediate()
        {
            _veilPhase = VeilPhase.Idle;
            _veilAlpha = 0f;
            if (_veilImage != null)
            {
                var c = _veilImage.color;
                c.a = 0f;
                _veilImage.color = c;
                _veilImage.enabled = false;
            }
        }

        public void ShowArrivalBanner(string sceneName, string subtitle = null)
        {
            if (_arrivalGroup == null || _arrivalTitle == null) return;
            _arrivalTitle.text = "踏入 · " + sceneName;
            _arrivalSubtitle.text = string.IsNullOrWhiteSpace(subtitle) ? "山海通衢 · 无缝前行" : subtitle;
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
            float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            UpdateVeil(dt);
            UpdateArrivalBanner(dt);
        }

        private void UpdateVeil(float dt)
        {
            if (_veilImage == null || _veilPhase == VeilPhase.Idle) return;

            if (_veilPhase == VeilPhase.FadingIn)
            {
                _veilAlpha = Mathf.MoveTowards(_veilAlpha, VeilMaxAlpha, dt * (VeilMaxAlpha / VeilFadeInSeconds));
                if (_veilAlpha >= VeilMaxAlpha - 0.001f)
                {
                    _veilPhase = VeilPhase.Holding;
                    _veilHoldElapsed = 0f;
                }
            }
            else if (_veilPhase == VeilPhase.Holding)
            {
                _veilHoldElapsed += dt;
                if (_veilHoldElapsed >= VeilMaxHoldSeconds)
                    _veilPhase = VeilPhase.FadingOut;
            }
            else if (_veilPhase == VeilPhase.FadingOut)
            {
                _veilAlpha = Mathf.MoveTowards(_veilAlpha, 0f, dt * (VeilMaxAlpha / VeilFadeOutSeconds));
                if (_veilAlpha <= 0.001f)
                {
                    _veilAlpha = 0f;
                    _veilPhase = VeilPhase.Idle;
                    _veilImage.enabled = false;
                }
            }

            var c = _veilImage.color;
            c.a = _veilAlpha;
            _veilImage.color = c;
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
    }
}
