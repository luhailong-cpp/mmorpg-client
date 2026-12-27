using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 名牌跟随器:挂在 <see cref="BattleUnitView"/> 的名牌根(独立名牌层)上,每帧 LateUpdate 把单位根的
    /// anchoredPosition / localScale / CanvasGroup.alpha 原样复制过来。名牌层与舞台层是同尺寸、同锚点的
    /// 全屏 Rect(BattleScreen.CreateLayer),坐标系一致,所以直接拷 anchoredPosition 即可。
    /// 之所以不把名牌放进单位根:名牌要画在所有立绘之上(相邻单位不能盖住名字/血条)、特效之上(群攻特效
    /// 不能把血条盖没),而单位根按脚底 y 排序、特效层又在舞台层之上,只能分层 + 跟随。
    /// 单位根被销毁时自毁。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattlePlateFollower : MonoBehaviour
    {
        private RectTransform _target;
        private CanvasGroup _targetGroup;
        private CanvasGroup _selfGroup;
        private RectTransform _self;
        private bool _allowInput;

        public void Bind(RectTransform target, CanvasGroup targetGroup, CanvasGroup selfGroup, bool allowInput = false)
        {
            _target = target;
            _targetGroup = targetGroup;
            _selfGroup = selfGroup;
            _allowInput = allowInput;
            _self = transform as RectTransform;
            Sync();
        }

        private void LateUpdate() => Sync();

        private void Sync()
        {
            if (_self == null) return;
            if (_target == null)
            {
                // 单位根已销毁(BattleUnitView.Destroy 会先销毁名牌;这里是兜底)
                Destroy(gameObject);
                return;
            }
            Vector2 targetPos = _target.anchoredPosition;
            UnityEngine.Vector3 targetScale = _target.localScale;
            if (_self.parent is RectTransform layerRect)
            {
                float layerW = layerRect.sizeDelta.x > 100f ? layerRect.sizeDelta.x : layerRect.rect.width;
                float layerH = layerRect.sizeDelta.y > 100f ? layerRect.sizeDelta.y : layerRect.rect.height;
                if (layerW > 100f && layerH > 100f)
                {
                    float scale = Mathf.Max(0.5f, Mathf.Abs(targetScale.x));
                    // 名牌宽 220px（±110px）+ 右侧徽标余量，钳制在屏幕左右安全内边距内防冲刺/受击震动出屏
                    float halfPlateW = 112f * scale;
                    float minX = halfPlateW + 12f;
                    float maxX = Mathf.Max(minX, layerW - halfPlateW - 12f);
                    float clampedX = Mathf.Clamp(targetPos.x, minX, maxX);

                    float footY = -targetPos.y;
                    float minFootY = 186f * scale + 12f;
                    float maxFootY = Mathf.Max(minFootY, layerH - 42f * scale - 12f);
                    float clampedFootY = Mathf.Clamp(footY, minFootY, maxFootY);
                    targetPos = new Vector2(clampedX, -clampedFootY);
                }
            }
            _self.anchoredPosition = targetPos;
            _self.localScale = targetScale;
            if (_selfGroup != null && _targetGroup != null)
            {
                _selfGroup.alpha = _targetGroup.alpha;
                bool canReceiveInput = _allowInput && _targetGroup.alpha > 0.01f && _targetGroup.blocksRaycasts;
                if (_selfGroup.blocksRaycasts != canReceiveInput) _selfGroup.blocksRaycasts = canReceiveInput;
                if (_selfGroup.interactable != canReceiveInput) _selfGroup.interactable = canReceiveInput;
            }
        }
    }
}
