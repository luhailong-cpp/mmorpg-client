using UnityEngine;

namespace MmorpgClient.World
{
    /// <summary>子视角 Animator 的 AnimationEvent 转发器（独立脚本文件确保 Unity Prefab 序列化零 Missing Script）。</summary>
    [DisallowMultipleComponent]
    public sealed class Qdao2DRigAnimationEventRelay : MonoBehaviour
    {
        [SerializeField] private Qdao2DSkeletalActorController _target;

        public void Bind(Qdao2DSkeletalActorController target) => _target = target;
        private Qdao2DSkeletalActorController Target => _target != null ? _target : (_target = GetComponentInParent<Qdao2DSkeletalActorController>());

        public void OnAttackImpact() => Target?.OnAttackImpact();
        public void OnCastRelease() => Target?.OnCastRelease();
        public void SetExpressionHit() => Target?.SetExpressionHit();
        public void SetExpressionNormal() => Target?.SetExpressionNormal();
    }
}
