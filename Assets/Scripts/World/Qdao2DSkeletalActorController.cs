using System;
using MmorpgClient.Audio;
using UnityEngine;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>角色 4 段动作打击感阶段。</summary>
    public enum QdaoFeelStage
    {
        None = 0,
        Anticipation = 1,
        Burst = 2,
        HitStop = 3,
        FollowThrough = 4,
    }

    /// <summary>
    /// Unity 2D 骨骼动画角色运行时控制器（支持 30fps 平滑关键帧插值、双向镜像翻转、
    /// 4 段动作节奏手感 [前摇/挤压拉伸爆发/30-60ms 命中定帧/收招缓冲] 与 0.08s 克制受击闪白、
    /// 受击表情切换以及战斗倍率缩放；100% 兼容微信/抖音小游戏 WebGL2 与 iOS/Android IL2CPP）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Qdao2DSkeletalActorController : MonoBehaviour
    {
        public const float HitFlashDurationSeconds = 0.08f;
        public const float AttackHitStopSeconds = 0.038f;
        public const float HitImpactStopSeconds = 0.045f;
        public const float CritHitStopSeconds = 0.06f;

        private enum FeelActionKind
        {
            None = 0,
            Attack = 1,
            Cast = 2,
            Hit = 3,
        }

        private static readonly Color RestrainedFlashTint = new Color(1f, 0.97f, 0.91f, 1f);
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

        private QdaoFeelStage _feelStage;
        private FeelActionKind _feelAction;
        private float _feelElapsed;
        private float _requestedPlaybackSpeed = 1f;
        private float _hitStopRemaining;
        private float _hitFlashRemaining;
        private float _knockDirX;
        private bool _isCritHit;
        private Vector2 _appliedScaleMul = Vector2.one;
        private Vector3 _appliedPosOffset;
        private SpriteRenderer[] _bodyRenderers;
        private Color[] _baseRendererColors;

        public bool FacingEast => _facingEast;
        public Animator RigAnimator => _animator;
        public bool IsHitExpression => _useHitExpression;
        public bool IsMountedPose => _isMountedPose;
        public QdaoFeelStage CurrentFeelStage => _feelStage;
        public bool IsHitFlashActive => _hitFlashRemaining > 0f;
        public bool IsHitStopActive => _hitStopRemaining > 0f;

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
            _requestedPlaybackSpeed = Mathf.Clamp(tempoMultiplier, 0.1f, 8f);
            if (_animator != null && _hitStopRemaining <= 0f)
                _animator.speed = _requestedPlaybackSpeed;
        }

        public void PlayIdle()
        {
            _pendingAttackImpact = null;
            _pendingCastRelease = null;
            ResetFeelImmediate();
            SetExpressionNormal();
            SetMoveSpeed(0f);
        }

        public void PlayAttack(Action onImpact = null)
        {
            _pendingAttackImpact = onImpact;
            SetExpressionNormal();
            StartActionFeel(FeelActionKind.Attack, QdaoFeelStage.Anticipation);
            if (_animator != null) _animator.SetTrigger(HashTriggerAttack);
        }

        public void PlayCast(Action onRelease = null)
        {
            _pendingCastRelease = onRelease;
            SetExpressionNormal();
            StartActionFeel(FeelActionKind.Cast, QdaoFeelStage.Anticipation);
            if (_animator != null) _animator.SetTrigger(HashTriggerCast);
        }

        public void PlayHit() => PlayHit(isCrit: false, knockbackDirX: 0f);

        /// <summary>受击 4 段反馈：0.08s 克制闪白 + 方向击退 + 45-60ms 命中定帧 + 缓冲回弹。</summary>
        public void PlayHit(bool isCrit, float knockbackDirX)
        {
            _isCritHit = isCrit;
            _knockDirX = Mathf.Abs(knockbackDirX) > 0.01f
                ? Mathf.Sign(knockbackDirX)
                : (_facingEast ? -1f : 1f);
            _hitFlashRemaining = HitFlashDurationSeconds;
            _hitStopRemaining = isCrit ? CritHitStopSeconds : HitImpactStopSeconds;
            if (_animator != null) _animator.speed = 0f;
            StartActionFeel(FeelActionKind.Hit, QdaoFeelStage.HitStop);
            ApplyHitFlash(1f);
            SetExpressionHit();
            if (_animator != null) _animator.SetTrigger(HashTriggerHit);
            GameAudioService.NotifyWorldHit(isCrit);
        }

        /// <summary>由 30fps Attack AnimationClip 在命中关键帧触发的 AnimationEvent。</summary>
        public void OnAttackImpact()
        {
            TriggerAttackBurstFeel();
            var cb = _pendingAttackImpact;
            _pendingAttackImpact = null;
            cb?.Invoke();
        }

        /// <summary>由 30fps Cast AnimationClip 在释放关键帧触发的 AnimationEvent。</summary>
        public void OnCastRelease()
        {
            TriggerCastBurstFeel();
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

        private void OnDisable() => ResetFeelImmediate();

        private void Update()
        {
            if (Application.isPlaying) StepFeelForTests(Time.unscaledDeltaTime);
        }

        /// <summary>以指定非缩放时间步长推进 4 段打击感（供运行期 Update 与 EditMode 测试共用）。</summary>
        public void StepFeelForTests(float unscaledDelta)
        {
            if (unscaledDelta <= 0f) return;

            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - unscaledDelta);
                if (_hitFlashRemaining > 0f)
                    ApplyHitFlash(_hitFlashRemaining / HitFlashDurationSeconds);
                else
                    RestoreBaseRendererColors();
            }

            if (_hitStopRemaining > 0f)
            {
                _hitStopRemaining = Mathf.Max(0f, _hitStopRemaining - unscaledDelta);
                if (_hitStopRemaining <= 0f)
                {
                    if (_animator != null) _animator.speed = _requestedPlaybackSpeed;
                    if (_feelStage == QdaoFeelStage.HitStop)
                    {
                        _feelStage = QdaoFeelStage.FollowThrough;
                        _feelElapsed = 0f;
                    }
                }
            }

            if (_feelStage == QdaoFeelStage.None) return;
            _feelElapsed += unscaledDelta;

            Vector2 targetMul = Vector2.one;
            Vector3 targetOffset = Vector3.zero;
            float dir = _facingEast ? 1f : -1f;

            switch (_feelStage)
            {
                case QdaoFeelStage.Anticipation:
                {
                    float u = Mathf.Clamp01(_feelElapsed / 0.07f);
                    float ease = u * (2f - u);
                    if (_feelAction == FeelActionKind.Attack)
                    {
                        targetMul = new Vector2(Mathf.Lerp(1f, 1.07f, ease), Mathf.Lerp(1f, 0.92f, ease));
                        targetOffset = new Vector3(-dir * 0.06f * ease, 0f, 0f);
                    }
                    else if (_feelAction == FeelActionKind.Cast)
                    {
                        targetMul = new Vector2(Mathf.Lerp(1f, 1.05f, ease), Mathf.Lerp(1f, 0.94f, ease));
                        targetOffset = new Vector3(0f, -0.03f * ease, 0f);
                    }
                    if (_feelElapsed >= 0.28f)
                    {
                        if (_feelAction == FeelActionKind.Attack) TriggerAttackBurstFeel();
                        else if (_feelAction == FeelActionKind.Cast) TriggerCastBurstFeel();
                    }
                    break;
                }
                case QdaoFeelStage.Burst:
                {
                    float u = Mathf.Clamp01(_feelElapsed / 0.065f);
                    float peak = Mathf.Sin(u * Mathf.PI);
                    if (_feelAction == FeelActionKind.Attack)
                    {
                        targetMul = new Vector2(Mathf.Lerp(1f, 1.13f, peak), Mathf.Lerp(1f, 0.91f, peak));
                        targetOffset = new Vector3(dir * 0.09f * peak, 0f, 0f);
                    }
                    else if (_feelAction == FeelActionKind.Cast)
                    {
                        targetMul = new Vector2(Mathf.Lerp(1f, 0.91f, peak), Mathf.Lerp(1f, 1.13f, peak));
                        targetOffset = new Vector3(0f, 0.06f * peak, 0f);
                    }
                    if (_feelElapsed >= 0.065f)
                    {
                        _feelStage = QdaoFeelStage.FollowThrough;
                        _feelElapsed = 0f;
                    }
                    break;
                }
                case QdaoFeelStage.HitStop:
                {
                    float squash = _isCritHit ? 1.15f : 1.11f;
                    float stretch = _isCritHit ? 0.87f : 0.90f;
                    float knock = _isCritHit ? 0.16f : 0.10f;
                    targetMul = new Vector2(squash, stretch);
                    targetOffset = new Vector3(_knockDirX * knock, 0f, 0f);
                    break;
                }
                case QdaoFeelStage.FollowThrough:
                {
                    float dur = _feelAction == FeelActionKind.Hit ? 0.14f : 0.11f;
                    float u = Mathf.Clamp01(_feelElapsed / dur);
                    float decay = (1f - u) * (1f - u);
                    if (_feelAction == FeelActionKind.Hit)
                    {
                        float knock = _isCritHit ? 0.16f : 0.10f;
                        targetMul = Vector2.Lerp(Vector2.one, new Vector2(1.06f, 0.95f), decay);
                        targetOffset = new Vector3(_knockDirX * knock * decay, 0f, 0f);
                    }
                    else
                    {
                        targetMul = Vector2.Lerp(Vector2.one, new Vector2(0.98f, 1.02f), decay);
                        targetOffset = Vector3.zero;
                    }
                    if (u >= 1f)
                    {
                        _feelStage = QdaoFeelStage.None;
                        _feelAction = FeelActionKind.None;
                        targetMul = Vector2.one;
                        targetOffset = Vector3.zero;
                    }
                    break;
                }
            }

            ApplyTransformFeel(targetMul, targetOffset);
        }

        private void StartActionFeel(FeelActionKind kind, QdaoFeelStage stage)
        {
            ApplyTransformFeel(Vector2.one, Vector3.zero);
            _feelAction = kind;
            _feelStage = stage;
            _feelElapsed = 0f;
        }

        private void TriggerAttackBurstFeel()
        {
            _feelAction = FeelActionKind.Attack;
            _feelStage = QdaoFeelStage.Burst;
            _feelElapsed = 0f;
            if (Application.isPlaying)
            {
                _hitStopRemaining = AttackHitStopSeconds;
                if (_animator != null) _animator.speed = 0f;
            }
        }

        private void TriggerCastBurstFeel()
        {
            _feelAction = FeelActionKind.Cast;
            _feelStage = QdaoFeelStage.Burst;
            _feelElapsed = 0f;
        }

        private void ResetFeelImmediate()
        {
            _feelStage = QdaoFeelStage.None;
            _feelAction = FeelActionKind.None;
            _feelElapsed = 0f;
            _hitStopRemaining = 0f;
            _hitFlashRemaining = 0f;
            if (_animator != null) _animator.speed = _requestedPlaybackSpeed;
            RestoreBaseRendererColors();
            ApplyTransformFeel(Vector2.one, Vector3.zero);
        }

        private void ApplyTransformFeel(Vector2 targetMul, Vector3 targetOffset)
        {
            if (_rigFlipRoot == null)
            {
                _appliedScaleMul = targetMul;
                _appliedPosOffset = targetOffset;
                return;
            }
            float prevX = Mathf.Max(0.01f, _appliedScaleMul.x);
            float prevY = Mathf.Max(0.01f, _appliedScaleMul.y);
            var s = _rigFlipRoot.localScale;
            var baseScale = new Vector3(s.x / prevX, s.y / prevY, s.z);
            _rigFlipRoot.localScale = new Vector3(baseScale.x * targetMul.x, baseScale.y * targetMul.y, baseScale.z);
            _rigFlipRoot.localPosition = _rigFlipRoot.localPosition - _appliedPosOffset + targetOffset;
            _appliedScaleMul = targetMul;
            _appliedPosOffset = targetOffset;
        }

        private void EnsureRendererColorCache()
        {
            if (_bodyRenderers != null) return;
            var root = _rigFlipRoot != null ? _rigFlipRoot : transform;
            _bodyRenderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            _baseRendererColors = new Color[_bodyRenderers.Length];
            for (int i = 0; i < _bodyRenderers.Length; i++)
                _baseRendererColors[i] = _bodyRenderers[i] != null ? _bodyRenderers[i].color : Color.white;
        }

        private void ApplyHitFlash(float amount01)
        {
            EnsureRendererColorCache();
            float k = Mathf.Clamp01(amount01) * 0.72f;
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                var r = _bodyRenderers[i];
                if (r == null) continue;
                var orig = _baseRendererColors[i];
                var target = new Color(RestrainedFlashTint.r, RestrainedFlashTint.g, RestrainedFlashTint.b, orig.a);
                r.color = Color.Lerp(orig, target, k);
            }
        }

        private void RestoreBaseRendererColors()
        {
            if (_bodyRenderers == null || _baseRendererColors == null) return;
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null) _bodyRenderers[i].color = _baseRendererColors[i];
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
