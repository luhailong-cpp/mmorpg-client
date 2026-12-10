using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Tweening
{
    /// <summary>
    /// 通用 UI 交互微动效：
    /// 1) 按钮按压微缩回弹（0.96x -> 1.00x BackOut）；
    /// 2) 弹窗/面板打开微缓动（0.96x + 淡入，仅 PlayMode 运行，EditMode 截图与布局单测零干扰）。
    /// </summary>
    public static class UiInteractiveFeedback
    {
        public static void AttachButtonPress(Button button, float pressScale = 0.96f)
        {
            if (button == null) return;
            var feedback = button.GetComponent<UiButtonPressFeedback>();
            if (feedback == null)
                feedback = button.gameObject.AddComponent<UiButtonPressFeedback>();
            feedback.Configure(pressScale);
        }

        public static void AttachPopupReveal(RectTransform target, float startScale = 0.96f, float durationSeconds = 0.14f, CanvasGroup optionalGroup = null)
        {
            if (target == null) return;
            var reveal = target.GetComponent<UiPopupRevealFeedback>();
            if (reveal == null)
                reveal = target.gameObject.AddComponent<UiPopupRevealFeedback>();
            reveal.Configure(startScale, durationSeconds, optionalGroup);
        }

        public static void PlayPopupOpen(RectTransform target, CanvasGroup group = null, float startScale = 0.96f, float durationSeconds = 0.14f)
        {
            if (target == null) return;
            if (!Application.isPlaying)
            {
                if (group != null) group.alpha = 1f;
                return;
            }

            var feedback = target.GetComponent<UiPopupRevealFeedback>();
            if (feedback == null)
                feedback = target.gameObject.AddComponent<UiPopupRevealFeedback>();
            feedback.Configure(startScale, durationSeconds, group);
            feedback.PlayNow();
        }
    }

    public sealed class UiButtonPressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Button _button;
        private float _pressScale = 0.96f;
        private UnityEngine.Vector3 _restScale = UnityEngine.Vector3.one;
        private bool _hasPressedScale;

        public void Configure(float pressScale)
        {
            _pressScale = Mathf.Clamp(pressScale, 0.85f, 0.99f);
            if (_button == null) _button = GetComponent<Button>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            if (_button == null) _button = GetComponent<Button>();
            if (_button != null && !_button.IsInteractable()) return;

            if (!_hasPressedScale)
            {
                _restScale = transform.localScale;
                _hasPressedScale = true;
            }
            RealtimeTween.Kill(this);
            UnityEngine.Vector3 from = transform.localScale;
            UnityEngine.Vector3 to = _restScale * _pressScale;
            RealtimeTween.To(0f, 1f, 0.06f)
                .SetEase(RealtimeEase.QuadOut)
                .SetIgnoreEngineTimeScale(true)
                .SetTarget(this)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (this != null && transform != null)
                        transform.localScale = UnityEngine.Vector3.LerpUnclamped(from, to, t.Value.x);
                }));
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) => Release();

        private void Release()
        {
            if (!_hasPressedScale) return;
            _hasPressedScale = false;
            if (!Application.isPlaying)
            {
                transform.localScale = _restScale;
                return;
            }
            RealtimeTween.Kill(this);
            UnityEngine.Vector3 from = transform.localScale;
            UnityEngine.Vector3 to = _restScale;
            RealtimeTween.To(0f, 1f, 0.10f)
                .SetEase(RealtimeEase.BackOut)
                .SetIgnoreEngineTimeScale(true)
                .SetTarget(this)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (this != null && transform != null)
                        transform.localScale = UnityEngine.Vector3.LerpUnclamped(from, to, t.Value.x);
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (this != null && transform != null)
                        transform.localScale = to;
                }));
        }

        private void OnDisable()
        {
            RealtimeTween.Kill(this);
            if (_hasPressedScale)
            {
                _hasPressedScale = false;
                if (transform != null) transform.localScale = _restScale;
            }
        }

        private void OnDestroy() => RealtimeTween.Kill(this);
    }

    public sealed class UiPopupRevealFeedback : MonoBehaviour
    {
        private float _startScale = 0.96f;
        private float _durationSeconds = 0.14f;
        private CanvasGroup _group;
        private UnityEngine.Vector3 _restScale = UnityEngine.Vector3.one;
        private bool _hasCapturedScale;

        public void Configure(float startScale, float durationSeconds, CanvasGroup optionalGroup = null)
        {
            _startScale = Mathf.Clamp(startScale, 0.8f, 1f);
            _durationSeconds = Mathf.Clamp(durationSeconds, 0.05f, 0.4f);
            if (optionalGroup != null) _group = optionalGroup;
            if (!_hasCapturedScale && transform != null)
            {
                _restScale = transform.localScale;
                _hasCapturedScale = true;
            }
        }

        private void Awake()
        {
            if (!_hasCapturedScale && transform != null)
            {
                _restScale = transform.localScale;
                _hasCapturedScale = true;
            }
            if (_group == null) _group = GetComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            PlayNow();
        }

        public void PlayNow()
        {
            if (transform == null) return;
            if (!_hasCapturedScale)
            {
                _restScale = transform.localScale;
                _hasCapturedScale = true;
            }
            if (!Application.isPlaying || !gameObject.activeInHierarchy)
            {
                transform.localScale = _restScale;
                if (_group != null) _group.alpha = 1f;
                return;
            }
            if (_group == null) _group = GetComponent<CanvasGroup>();
            RealtimeTween.Kill(this);
            UnityEngine.Vector3 from = _restScale * _startScale;
            UnityEngine.Vector3 to = _restScale;
            transform.localScale = from;
            if (_group != null) _group.alpha = 0.15f;
            RealtimeTween.To(0f, 1f, _durationSeconds)
                .SetEase(RealtimeEase.CubicOut)
                .SetIgnoreEngineTimeScale(true)
                .SetTarget(this)
                .OnUpdate((RealtimeTweenCallback1)(t =>
                {
                    if (this == null || transform == null) return;
                    float p = t.Value.x;
                    transform.localScale = UnityEngine.Vector3.LerpUnclamped(from, to, p);
                    if (_group != null) _group.alpha = Mathf.Lerp(0.15f, 1f, p);
                }))
                .OnComplete((RealtimeTweenCallback)(() =>
                {
                    if (this == null || transform == null) return;
                    transform.localScale = to;
                    if (_group != null) _group.alpha = 1f;
                }));
        }

        private void OnDisable()
        {
            RealtimeTween.Kill(this);
            if (_hasCapturedScale && transform != null)
                transform.localScale = _restScale;
            if (_group != null)
                _group.alpha = 1f;
        }

        private void OnDestroy() => RealtimeTween.Kill(this);
    }
}
