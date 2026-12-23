using System;
using MmorpgClient.Audio;
using MmorpgClient.World.Occlusion;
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
        // 可选 5 视角子根节点（对应 8 方向中的 5 个基础朝向：0=N, 1=NE, 2=E, 3=SE, 4=S；SW/W/NW 由 SE/E/NE 水平镜像驱动）
        [SerializeField] private Transform[] _directionalViewRoots;
        [SerializeField] private Animator[] _directionalAnimators;
        [SerializeField] private SpriteRenderer[] _directionalHeadRenderers;
        [SerializeField] private Sprite[] _directionalNormalHeadSprites;
        [SerializeField] private Sprite[] _directionalHitHeadSprites;

        private Action _pendingAttackImpact;
        private Action _pendingCastRelease;
        private bool _facingEast = true;
        private int _currentDirection8 = 3; // 3 = SE
        private float _lastPlanarSpeed;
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
        private bool _eightDirInitialized;
        private int _activeCanonicalSlot = -1;
        private int _runSpeedCheckedMask;
        private int _hasRunSpeedMask;

        private QdaoFeelStage _feelStage;
        private FeelActionKind _feelAction;
        private float _feelElapsed;
        private float _requestedPlaybackSpeed = 1f;
        private float _hitStopRemaining;
        private float _hitFlashRemaining;
        private float _hitExpressionRemaining;
        private float _combatOneShotRemaining;
        private float _knockDirX;
        private bool _isCritHit;
        private Vector2 _appliedScaleMul = Vector2.one;
        private Vector3 _appliedPosOffset;
        private SpriteRenderer[] _bodyRenderers;
        private Color[] _baseRendererColors;

        public bool FacingEast => _facingEast;
        public int CurrentDirection8 => _currentDirection8;
        public bool SupportsEightDirections =>
            _directionalViewRoots != null
            && _directionalViewRoots.Length == 5
            && _directionalViewRoots[0] != null
            && _directionalViewRoots[3] != null;
        public Animator RigAnimator => _animator;
        public bool IsHitExpression => _useHitExpression;
        public bool IsMountedPose => _isMountedPose;
        public QdaoFeelStage CurrentFeelStage => _feelStage;
        public bool IsHitFlashActive => _hitFlashRemaining > 0f;
        public bool IsHitStopActive => _hitStopRemaining > 0f;
        public bool IsPlayingCombatOneShot => _combatOneShotRemaining > 0f;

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
            _eightDirInitialized = false;
            _activeCanonicalSlot = -1;
            _runSpeedCheckedMask = 0;
            _hasRunSpeedMask = 0;
            SetExpressionNormal();
        }

        public void ConfigureEightDirectionViews(
            Transform[] viewRoots5,
            Animator[] animators5 = null,
            SpriteRenderer[] headRenderers5 = null,
            Sprite[] normalHeadSprites5 = null,
            Sprite[] hitHeadSprites5 = null)
        {
            _directionalViewRoots = viewRoots5;
            _directionalAnimators = animators5;
            _directionalHeadRenderers = headRenderers5;
            _directionalNormalHeadSprites = normalHeadSprites5;
            _directionalHitHeadSprites = hitHeadSprites5;
            _bodyRenderers = null;
            _baseRendererColors = null;
            _eightDirInitialized = false;
            _activeCanonicalSlot = -1;
            _runSpeedCheckedMask = 0;
            _hasRunSpeedMask = 0;
            SetDirection8(_currentDirection8);
        }

        /// <summary>将 8 方向索引（0=N,1=NE,2=E,3=SE,4=S,5=SW,6=W,7=NW）映射为 5 基础视角索引与水平镜像标记。</summary>
        public static void ResolveCanonicalDirectionView(int direction8, out int canonicalSlot, out bool flipX)
        {
            int d = ((direction8 % 8) + 8) % 8;
            switch (d)
            {
                case 0: canonicalSlot = 0; flipX = false; break; // N
                case 1: canonicalSlot = 1; flipX = false; break; // NE
                case 2: canonicalSlot = 2; flipX = false; break; // E
                case 3: canonicalSlot = 3; flipX = false; break; // SE
                case 4: canonicalSlot = 4; flipX = false; break; // S
                case 5: canonicalSlot = 3; flipX = true;  break; // SW -> mirror SE
                case 6: canonicalSlot = 2; flipX = true;  break; // W  -> mirror E
                default: canonicalSlot = 1; flipX = true; break; // NW -> mirror NE
            }
        }

        /// <summary>战斗专属双朝向：敌方（左上朝右下）使用 SE(3) 正面 3/4 骨骼，我方（右下朝左上）使用 NW(7=NE镜像) 背面 3/4 骨骼；旧双视角骨骼自动回落至东西翻转。</summary>
        public void SetBattleFacingEast(bool facingEast)
        {
            if (SupportsEightDirections)
                SetDirection8(facingEast ? 3 : 7); // 3=SE (敌方朝右下), 7=NW (我方朝左上)
            else
                SetFacingEast(facingEast);
        }

        /// <summary>切换 8 方向（0=N..7=NW）；单视角旧骨骼自动回落至东西翻转，零破坏兼容。</summary>
        public void SetDirection8(int direction8)
        {
            int d = ((direction8 % 8) + 8) % 8;
            if (!SupportsEightDirections)
            {
                _currentDirection8 = d;
                if (d == 1 || d == 2 || d == 3) SetFacingEast(true);
                else if (d == 5 || d == 6 || d == 7) SetFacingEast(false);
                return;
            }

            ResolveCanonicalDirectionView(d, out int slot, out bool flipX);
            bool targetFacingEast = !flipX;
            if (_eightDirInitialized
                && d == _currentDirection8
                && _activeCanonicalSlot == slot
                && _facingEast == targetFacingEast
                && slot < _directionalViewRoots.Length
                && _directionalViewRoots[slot] != null
                && _directionalViewRoots[slot].gameObject.activeSelf
                && (_directionalAnimators == null || slot >= _directionalAnimators.Length || _directionalAnimators[slot] == _animator))
            {
                return;
            }

            _currentDirection8 = d;
            _eightDirInitialized = true;
            _activeCanonicalSlot = slot;

            // Capture current Run/Idle cycle phase before swapping sub-rig so turning across 8 directions never stalls or snaps!
            bool wasMoving = _lastPlanarSpeed > _moveThreshold;
            float preservedNormTime = 0f;
            bool preservePhase = false;
            bool switchedSlot = _directionalAnimators != null
                                && slot < _directionalAnimators.Length
                                && _directionalAnimators[slot] != _animator;
            if (Application.isPlaying && switchedSlot && _animator != null && _animator.isActiveAndEnabled && _animator.isInitialized)
            {
                if (_animator.IsInTransition(0))
                {
                    var nextSt = _animator.GetNextAnimatorStateInfo(0);
                    if (wasMoving ? nextSt.IsName("Run") : nextSt.IsName("Idle"))
                    {
                        preservedNormTime = Mathf.Repeat(nextSt.normalizedTime, 1f);
                        preservePhase = true;
                    }
                }
                else
                {
                    var st = _animator.GetCurrentAnimatorStateInfo(0);
                    if (wasMoving ? st.IsName("Run") : st.IsName("Idle"))
                    {
                        preservedNormTime = Mathf.Repeat(st.normalizedTime, 1f);
                        preservePhase = true;
                    }
                }
            }

            for (int i = 0; i < _directionalViewRoots.Length; i++)
            {
                if (_directionalViewRoots[i] != null)
                    _directionalViewRoots[i].gameObject.SetActive(i == slot);
            }

            if (_directionalAnimators != null && slot < _directionalAnimators.Length && _directionalAnimators[slot] != null)
            {
                _animator = _directionalAnimators[slot];
                if (_hitStopRemaining <= 0f) _animator.speed = _requestedPlaybackSpeed;
                if (Application.isPlaying && !_animator.isInitialized && _animator.isActiveAndEnabled)
                    _animator.Update(0f);
                SetMoveSpeed(_lastPlanarSpeed);
                if (Application.isPlaying && switchedSlot && _animator.isActiveAndEnabled)
                {
                    _animator.Play(wasMoving ? "Run" : "Idle", 0, preservePhase ? preservedNormTime : 0f);
                    _animator.Update(0f);
                }
            }
            if (_directionalHeadRenderers != null && slot < _directionalHeadRenderers.Length)
            {
                _headRenderer = _directionalHeadRenderers[slot];
                _normalHeadSprite = _directionalNormalHeadSprites != null && slot < _directionalNormalHeadSprites.Length
                    ? _directionalNormalHeadSprites[slot] : null;
                _hitHeadSprite = _directionalHitHeadSprites != null && slot < _directionalHitHeadSprites.Length
                    ? _directionalHitHeadSprites[slot] : null;
                ApplyExpressionSprite();
            }

            SetFacingEast(targetFacingEast);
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
            float clamped = Mathf.Max(0f, planarSpeed);
            _lastPlanarSpeed = clamped;
            if (_animator == null) return;
            _animator.SetFloat(HashSpeed, clamped);
            _animator.SetBool(HashIsMoving, clamped > _moveThreshold);
            if (HasRunSpeedMultiplierParameter())
                _animator.SetFloat(HashRunSpeedMultiplier, ResolveRunSpeedMultiplier(clamped, _moveThreshold));
        }

        private bool HasRunSpeedMultiplierParameter()
        {
            int bit = 1 << Mathf.Clamp(_activeCanonicalSlot + 1, 0, 15);
            if ((_runSpeedCheckedMask & bit) != 0) return (_hasRunSpeedMask & bit) != 0;
            if (_animator == null || !_animator.isInitialized || _animator.runtimeAnimatorController == null) return false;
            _runSpeedCheckedMask |= bit;
            var parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == HashRunSpeedMultiplier)
                {
                    _hasRunSpeedMask |= bit;
                    break;
                }
            }
            return (_hasRunSpeedMask & bit) != 0;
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
            _combatOneShotRemaining = 0f;
            _hitExpressionRemaining = 0f;
            ResetFeelImmediate();
            SetExpressionNormal();
            SetMoveSpeed(0f);
        }

        private void EnsureCombatDirectionIfEightDir()
        {
            // 战斗动作（攻/施法/受击）仅使用 SE(3 敌方朝右下) 与 NW(7 我方朝左上) 两个战斗视角
            if (!SupportsEightDirections) return;
            if (_currentDirection8 == 3 || _currentDirection8 == 7) return;
            bool useEnemySe = _currentDirection8 == 2 || _currentDirection8 == 3 || _currentDirection8 == 4;
            SetDirection8(useEnemySe ? 3 : 7);
        }

        public void PlayAttack(Action onImpact = null)
        {
            EnsureCombatDirectionIfEightDir();
            _pendingAttackImpact = onImpact;
            _combatOneShotRemaining = 0.46f;
            _hitExpressionRemaining = 0f;
            SetExpressionNormal();
            StartActionFeel(FeelActionKind.Attack, QdaoFeelStage.Anticipation);
            if (_animator != null) _animator.SetTrigger(HashTriggerAttack);
        }

        public void PlayCast(Action onRelease = null)
        {
            EnsureCombatDirectionIfEightDir();
            _pendingCastRelease = onRelease;
            _combatOneShotRemaining = 0.68f;
            _hitExpressionRemaining = 0f;
            SetExpressionNormal();
            StartActionFeel(FeelActionKind.Cast, QdaoFeelStage.Anticipation);
            if (_animator != null) _animator.SetTrigger(HashTriggerCast);
        }

        public void PlayHit() => PlayHit(isCrit: false, knockbackDirX: 0f);

        /// <summary>受击 4 段反馈：0.08s 克制闪白 + 方向击退 + 45-60ms 命中定帧 + 缓冲回弹。</summary>
        public void PlayHit(bool isCrit, float knockbackDirX)
        {
            EnsureCombatDirectionIfEightDir();
            _isCritHit = isCrit;
            _knockDirX = Mathf.Abs(knockbackDirX) > 0.01f
                ? Mathf.Sign(knockbackDirX)
                : (_facingEast ? -1f : 1f);
            _combatOneShotRemaining = 0.30f;
            _hitExpressionRemaining = 0.30f;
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
            _hitExpressionRemaining = 0f;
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

        private void Awake()
        {
            if (Application.isPlaying) EnsureCrispSpriteMaterials();
        }

        private void OnEnable()
        {
            if (Application.isPlaying) EnsureCrispSpriteMaterials();
        }

        private void OnDisable() => ResetFeelImmediate();

        /// <summary>将骨骼下所有使用内置默认 1-tap 材质的部件升级为带 ddx/ddy 抗锯齿的精灵材质。</summary>
        public void EnsureCrispSpriteMaterials()
        {
            var crispMat = MapOcclusionRenderer.ResolveNeutralCrispActorMaterial();
            if (crispMat == null) return;
            var searchRoot = _rigFlipRoot != null ? _rigFlipRoot : transform;
            var renderers = searchRoot.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var sr = renderers[i];
                if (sr == null || string.Equals(sr.name, "shadow", StringComparison.OrdinalIgnoreCase)) continue;
                if (MapOcclusionRenderer.IsBuiltInDefaultSpriteMaterial(sr.sharedMaterial))
                    sr.sharedMaterial = crispMat;
            }
        }

        private void Update()
        {
            if (Application.isPlaying) StepFeelForTests(Time.unscaledDeltaTime);
        }

        /// <summary>以指定非缩放时间步长推进 4 段打击感（供运行期 Update 与 EditMode 测试共用）。</summary>
        public void StepFeelForTests(float unscaledDelta)
        {
            if (unscaledDelta <= 0f) return;

            if (_combatOneShotRemaining > 0f)
                _combatOneShotRemaining = Mathf.Max(0f, _combatOneShotRemaining - unscaledDelta);

            if (_hitExpressionRemaining > 0f)
            {
                _hitExpressionRemaining = Mathf.Max(0f, _hitExpressionRemaining - unscaledDelta);
                if (_hitExpressionRemaining <= 0f && _useHitExpression)
                    SetExpressionNormal();
            }

            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - unscaledDelta);
                if (_combatOneShotRemaining > 0f)
                _combatOneShotRemaining = Mathf.Max(0f, _combatOneShotRemaining - unscaledDelta);

            if (_hitExpressionRemaining > 0f)
            {
                _hitExpressionRemaining = Mathf.Max(0f, _hitExpressionRemaining - unscaledDelta);
                if (_hitExpressionRemaining <= 0f && _useHitExpression)
                    SetExpressionNormal();
            }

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
            _hitExpressionRemaining = 0f;
            _combatOneShotRemaining = 0f;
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
