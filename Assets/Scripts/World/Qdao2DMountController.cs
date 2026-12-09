using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World
{
    using Transform = UnityEngine.Transform;
    using Vector2 = UnityEngine.Vector2;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 通用 2D 骨骼坐骑骑乘挂点控制器（挂在坐骑 2DRig Prefab 根节点）。
    /// 通过嵌套 SortingGroup（坐骑底层 10..65 → 骑手 70 → 坐骑近侧马镫/翅膀/鱼鳍 85）
    /// 与 Bone_Seat 脊柱联动，让现有任意 2D 骨骼主角无需重画骑乘图即可动态上马并随 30fps 步态起伏。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Qdao2DMountController : MonoBehaviour
    {
        [SerializeField] private Qdao2DSkeletalActorController _mountRig;
        [SerializeField] private Transform _seatAnchor;
        [SerializeField] private float _riderScale = 0.84f;
        [SerializeField] private int _riderSortingOrder = 70;
        [SerializeField] private Vector2 _riderOffset = new Vector2(0f, -0.06f);
        [SerializeField] private float _riderLegFrontAngle = 34f;
        [SerializeField] private float _riderLegBackAngle = 26f;

        private Qdao2DSkeletalActorController _mountedRider;
        private int _savedRiderSortingOrder;
        private bool _hadSavedSortingOrder;

        public Qdao2DSkeletalActorController MountRig => _mountRig != null ? _mountRig : (_mountRig = GetComponent<Qdao2DSkeletalActorController>());
        public Transform SeatAnchor => _seatAnchor;
        public Qdao2DSkeletalActorController MountedRider => _mountedRider;
        public bool HasRider => _mountedRider != null;
        public float RiderScale => _riderScale;
        public int RiderSortingOrder => _riderSortingOrder;
        public Vector2 RiderOffset => _riderOffset;

        public void ConfigureSeat(
            Qdao2DSkeletalActorController mountRig,
            Transform seatAnchor,
            float riderScale,
            int riderSortingOrder,
            Vector2 riderOffset,
            float riderLegFrontAngle,
            float riderLegBackAngle)
        {
            _mountRig = mountRig;
            _seatAnchor = seatAnchor;
            _riderScale = riderScale > 0.1f ? riderScale : 0.84f;
            _riderSortingOrder = riderSortingOrder > 0 ? riderSortingOrder : 70;
            _riderOffset = riderOffset;
            _riderLegFrontAngle = riderLegFrontAngle;
            _riderLegBackAngle = riderLegBackAngle;
        }

        public bool MountRider(Qdao2DSkeletalActorController rider)
        {
            if (rider == null || _seatAnchor == null) return false;
            if (_mountedRider == rider) return true;
            if (_mountedRider != null) DismountRider(transform.parent);

            var riderTf = rider.transform;
            riderTf.SetParent(_seatAnchor, false);
            riderTf.localPosition = new Vector3(_riderOffset.x, _riderOffset.y, 0f);
            riderTf.localRotation = Quaternion.identity;
            riderTf.localScale = Vector3.one * _riderScale;

            // 坐骑 RigFlipRoot 统一负责左右镜像，骑手自身锁定正向避免二次翻转
            rider.SetFacingEast(true);
            rider.SetMountedPose(true, _riderLegFrontAngle, _riderLegBackAngle);
            rider.PlayIdle();

            var sg = rider.GetComponent<SortingGroup>();
            if (sg != null)
            {
                _savedRiderSortingOrder = sg.sortingOrder;
                _hadSavedSortingOrder = true;
                sg.sortingOrder = _riderSortingOrder;
            }

            _mountedRider = rider;
            return true;
        }

        public Qdao2DSkeletalActorController DismountRider(Transform restoreParent)
        {
            var rider = _mountedRider;
            if (rider == null) return null;
            _mountedRider = null;

            rider.SetMountedPose(false);
            var riderTf = rider.transform;
            riderTf.SetParent(restoreParent, false);
            riderTf.localPosition = Vector3.zero;
            riderTf.localRotation = Quaternion.identity;
            riderTf.localScale = Vector3.one;

            var sg = rider.GetComponent<SortingGroup>();
            if (sg != null && _hadSavedSortingOrder)
            {
                sg.sortingOrder = _savedRiderSortingOrder;
            }
            _hadSavedSortingOrder = false;

            if (MountRig != null)
            {
                rider.SetFacingEast(MountRig.FacingEast);
            }
            return rider;
        }
    }
}
