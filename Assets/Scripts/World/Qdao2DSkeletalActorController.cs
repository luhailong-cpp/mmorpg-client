using System;
using UnityEngine;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;

    /// <summary>
    /// Unity 2D 骨骼动画角色运行时控制器（支持 30fps 平滑关键帧插值、双向镜像翻转、
    /// 受击表情切换以及战斗倍率缩放；100% 兼容微信/抖音小游戏 WebGL2 与 iOS/Android IL2CPP）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Qdao2DSkeletalActorController : MonoBehaviour
    {
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashRunSpeedMultiplier = Animator.StringToHash("RunSpeedMultiplier");
        private static readonly int HashIsMoving = Animator.StringToHash("IsMoving");
        private static readonly int HashTriggerAttack = Animator.StringToHash("TriggerAttack");
        private static readonly int HashTriggerCast = Animator.StringToHash("TriggerCast");
        private static readonly int HashTriggerHit = Animator.StringToHash("TriggerHit");

        [SerializeField] private Animator _animator;
        [SerializeField] private Transform _rigFlipRoot;
        [SerializeField] private SpriteRenderer _headRenderer;
        [SerializeField] private Sprite _normalHeadSprite;
        [SerializeField] private Sprite _hitHeadSprite;
        [SerializeField] private float _moveThreshold = 0.05f;

        private Action _pendingAttackImpact;
        private Action _pendingCastRelease;
        private bool _facingEast = true;
        private bool _useHitExpression;
        private bool _isMountedPose;
        private float _mountedLegFrontAngle = 34f;
        private float _mountedLegBackAngle = 26f;
        private float _mountedKneeAngle = -56f;
        private Transform _boneLegFront;
        private Transform _boneLegBack;
        private Transform _boneLegFrontKnee;
        private Transform _boneLegBackKnee;
        private bool _legBonesResolved;
        private bool _runSpeedParamChecked;
        private bool _hasRunSpeedParam;

        public bool FacingEast => _facingEast;
        public Animator RigAnimator => _animator;
        public bool IsHitExpression => _useHitExpression;
        public bool IsMountedPose => _isMountedPose;

        public void ConfigureBindings(
            Animator animator,
            Transform rigFlipRoot,
            SpriteRenderer headRenderer,
            Sprite normalHeadSprite,
            Sprite hitHeadSprite)
        {
            _animator = animator;
            _rigFlipRoot = rigFlipRoot;
            _headRenderer = headRenderer;
            _normalHeadSprite = normalHeadSprite;
            _hitHeadSprite = hitHeadSprite;
            SetExpressionNormal();
        }

        public void SetFacingEast(bool facingEast)
        {
            _facingEast = facingEast;
            if (_rigFlipRoot == null) return;
            var scale = _rigFlipRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * (facingEast ? 1f : -1f);
            _rigFlipRoot.localScale = scale;
        }

        /// <summary>按大世界移速换算 Run 状态播放倍率（9 u/s ≈ 1.09x，天墉城 18 u/s ≈ 1.43x，避免高速移速滑步）。</summary>
        public static float ResolveRunSpeedMultiplier(float planarSpeed, float moveThreshold = 0.05f)
        {
            if (planarSpeed <= moveThreshold) return 1f;
            return Mathf.Clamp(0.75f + (planarSpeed / 12f) * 0.45f, 0.90f, 1.55f);
        }

        public void SetMoveSpeed(float planarSpeed)
        {
            if (_animator == null) return;
            float clamped = Mathf.Max(0f, planarSpeed);
            _animator.SetFloat(HashSpeed, clamped);
            _animator.SetBool(HashIsMoving, clamped > _moveThreshold);
            if (HasRunSpeedMultiplierParameter())
                _animator.SetFloat(HashRunSpeedMultiplier, ResolveRunSpeedMultiplier(clamped, _moveThreshold));
        }

        private bool HasRunSpeedMultiplierParameter()
        {
            if (_runSpeedParamChecked) return _hasRunSpeedParam;
            if (_animator == null || !_animator.isInitialized || _animator.runtimeAnimatorController == null) return false;
            _runSpeedParamChecked = true;
            var parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == HashRunSpeedMultiplier)
                {
                    _hasRunSpeedParam = true;
                    break;
                }
            }
            return _hasRunSpeedParam;
        }

        public void SetPlaybackSpeed(float tempoMultiplier)
        {
            if (_animator == null) return;
            _animator.speed = Mathf.Clamp(tempoMultiplier, 0.1f, 8f);
        }

        public void PlayIdle()
        {
            _pendingAttackImpact = null;
            _pendingCastRelease = null;
            SetExpressionNormal();
            SetMoveSpeed(0f);
        }

        public void PlayAttack(Action onImpact = null)
        {
            _pendingAttackImpact = onImpact;
            SetExpressionNormal();
            if (_animator != null) _animator.SetTrigger(HashTriggerAttack);
        }

        public void PlayCast(Action onRelease = null)
        {
            _pendingCastRelease = onRelease;
            SetExpressionNormal();
            if (_animator != null) _animator.SetTrigger(HashTriggerCast);
        }

        public void PlayHit()
        {
            if (_animator != null) _animator.SetTrigger(HashTriggerHit);
        }

        /// <summary>由 30fps Attack AnimationClip 在命中关键帧触发的 AnimationEvent。</summary>
        public void OnAttackImpact()
        {
            var cb = _pendingAttackImpact;
            _pendingAttackImpact = null;
            cb?.Invoke();
        }

        /// <summary>由 30fps Cast AnimationClip 在释放关键帧触发的 AnimationEvent。</summary>
        public void OnCastRelease()
        {
            var cb = _pendingCastRelease;
            _pendingCastRelease = null;
            cb?.Invoke();
        }

        /// <summary>由 30fps Hit AnimationClip 首尾事件触发，瞬间切换受击/常态表情。</summary>
        public void SetExpressionHit()
        {
            _useHitExpression = true;
            ApplyExpressionSprite();
        }

        public void SetExpressionNormal()
        {
            _useHitExpression = false;
            ApplyExpressionSprite();
        }

        /// <summary>切换骑乘收腿坐姿（挂到坐骑 Bone_Seat 后调用，使双腿自然屈膝贴合马镫而不凌空迈步）。</summary>
        public void SetMountedPose(bool mounted, float legFrontAngle = 34f, float legBackAngle = 26f, float kneeAngle = -56f)
        {
            _isMountedPose = mounted;
            _mountedLegFrontAngle = legFrontAngle;
            _mountedLegBackAngle = legBackAngle;
            _mountedKneeAngle = kneeAngle;
            if (mounted && !_legBonesResolved)
            {
                _legBonesResolved = true;
                var searchRoot = _rigFlipRoot != null ? _rigFlipRoot : transform;
                foreach (var tf in searchRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name == "Bone_LegFront") _boneLegFront = tf;
                    else if (tf.name == "Bone_LegBack") _boneLegBack = tf;
                    else if (tf.name == "Bone_LegFrontKnee") _boneLegFrontKnee = tf;
                    else if (tf.name == "Bone_LegBackKnee") _boneLegBackKnee = tf;
                }
            }
            else if (!mounted)
            {
                if (_boneLegFrontKnee != null) _boneLegFrontKnee.localRotation = Quaternion.identity;
                if (_boneLegBackKnee != null) _boneLegBackKnee.localRotation = Quaternion.identity;
            }
        }

        private void LateUpdate()
        {
            // 确保与同节点 SpriteResolver 共存时，受击换脸在 30fps/60fps 下均稳定生效不被覆盖
            ApplyExpressionSprite();
            if (_isMountedPose)
            {
                if (_boneLegFront != null) _boneLegFront.localRotation = Quaternion.Euler(0f, 0f, _mountedLegFrontAngle);
                if (_boneLegBack != null) _boneLegBack.localRotation = Quaternion.Euler(0f, 0f, _mountedLegBackAngle);
                if (_boneLegFrontKnee != null) _boneLegFrontKnee.localRotation = Quaternion.Euler(0f, 0f, _mountedKneeAngle);
                if (_boneLegBackKnee != null) _boneLegBackKnee.localRotation = Quaternion.Euler(0f, 0f, _mountedKneeAngle);
            }
        }

        private void ApplyExpressionSprite()
        {
            if (_headRenderer == null) return;
            var target = _useHitExpression ? _hitHeadSprite : _normalHeadSprite;
            if (target != null && _headRenderer.sprite != target)
                _headRenderer.sprite = target;
        }
    }
}
