using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Attribute
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 角色属性窗（AttributePanel）原生 1080×1920 竖屏重排分部类：
    /// - 横屏执行原有 ApplyFidelityLayout()（2278.4×912 双栏），像素零变动；
    /// - 竖屏重排为 992×1520 纵向三段（顶段角色身份 + 2×3 六维属性速览、中段方案与 904px 全宽加点滚动条/总览/战斗页、底段三大拇指按钮），
    ///   并自动接入 QdaoMaster1to1Fit 避让小游戏胶囊与底部 Home 条。
    /// </summary>
    public sealed partial class AttributePanel
    {
        private bool _isPortraitLayout;

        public bool IsPortraitMode => _isPortraitLayout;

        public void ApplyViewportLayout(ViewportSnapshot snapshot)
        {
            if (_root == null) return;
            bool nextPortrait = snapshot.IsPortrait;
            if (_isPortraitLayout == nextPortrait && !nextPortrait) return;
            _isPortraitLayout = nextPortrait;

            var fit = _root.GetComponent<QdaoMaster1to1Fit>();
            if (!nextPortrait)
            {
                if (fit != null)
                {
                    fit.SuppressAutoFit = true;
                    _root.localScale = Vector3.one;
                }
                RestoreSubPageScales();
                ApplyFidelityLayout();
                return;
            }

            ApplyFidelityLayout();
        }

        private void RestoreSubPageScales()
        {
            var divider = AttributeFidelityLayout.Find(_root, "ColumnDivider");
            if (divider != null) divider.gameObject.SetActive(true);
            var leftCard = AttributeFidelityLayout.Find(_root, "ExactLeftOverviewCard");
            if (leftCard != null) leftCard.gameObject.SetActive(true);
            var rightCard = AttributeFidelityLayout.Find(_root, "ExactRightAllocCard");
            if (rightCard != null) rightCard.gameObject.SetActive(true);
            var brand = AttributeFidelityLayout.Find(_root, "V10GameBrand");
            if (brand != null) brand.gameObject.SetActive(true);
            if (_overviewRoot != null) _overviewRoot.localScale = Vector3.one;
            if (_combatRoot != null) _combatRoot.localScale = Vector3.one;
            if (_renamePopup != null) _renamePopup.localScale = Vector3.one;
        }

        private void ApplyPortraitLayoutIfNeeded()
        {
            if (!_isPortraitLayout || _root == null) return;

            const float fw = 992f;
            const float fh = 1520f;
            const float padX = 44f;
            const float innerW = fw - padX * 2f; // 904f

            _root.anchorMin = new Vector2(0.5f, 0.5f);
            _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = new Vector2(fw, fh);
            CharacterAttributeVisuals.DecorateTeamWindow(_root, fw, fh, 1f);
            var leftCard = AttributeFidelityLayout.Find(_root, "ExactLeftOverviewCard");
            if (leftCard != null) leftCard.gameObject.SetActive(false);
            var rightCard = AttributeFidelityLayout.Find(_root, "ExactRightAllocCard");
            if (rightCard != null) rightCard.gameObject.SetActive(false);
            var fit = QdaoMaster1to1.AttachSafeFit(_root, fw, fh);
            if (fit != null)
            {
                fit.SuppressAutoFit = false;
                fit.Configure(fw, fh);
            }

            // 1. 顶部牌匾、更多菜单、人物/灵宠切换签与关闭扣
            AttributeFidelityLayout.Place(_root, "TitlePlate", (fw - 540f) * 0.5f, -60f, 540f, 102f);
            AttributeFidelityLayout.Place(_root, "TeamHeaderTitleText", (fw - 360f) * 0.5f, -24f, 360f, 48f);
            AttributeFidelityLayout.Place(_root, "Close", fw - 84f, -48f, 104f, 108f);
            AttributeFidelityLayout.Place(_root, "ClosePlate", fw - 84f, -48f, 104f, 108f);
            AttributeFidelityLayout.Place(_root, "CloseTassel", fw - 22f, 34f, 62f, 142f);

            var brand = AttributeFidelityLayout.Find(_root, "V10GameBrand");
            if (brand != null) brand.gameObject.SetActive(false);

            AttributeFidelityLayout.Place(_root, "ExactMoreEntry", padX, 40f, 136f, 54f);
            AttributeFidelityLayout.Place(_root, "ExactMoreMenu", padX, 102f, 420f, 496f);
            AttributeFidelityLayout.Place(_root, "ExactObjectTab_0", fw - 392f, 38f, 142f, 58f);
            AttributeFidelityLayout.Place(_root, "ExactObjectTab_1", fw - 240f, 38f, 142f, 58f);
            var sel0 = AttributeFidelityLayout.Find(_root, "ExactObjectTab_0Selected");
            if (sel0 != null) AttributeFidelityLayout.Place(sel0, 112f, 18f, 20f, 20f);

            var divider = AttributeFidelityLayout.Find(_root, "ColumnDivider");
            if (divider != null) divider.gameObject.SetActive(false);

            // 2. 顶段：角色身份与 2 列 × 3 行六维基础属性速览
            if (_identityName != null)
                AttributeFidelityLayout.Place(_identityName.rectTransform, padX, 108f, 430f, 52f);
            if (_identityLevel != null)
                AttributeFidelityLayout.Place(_identityLevel.rectTransform, padX + 440f, 112f, innerW - 440f, 46f);
            AttributeFidelityLayout.Place(_root, "ExactIdentityRule", padX, 166f, innerW, 1.6f);
            AttributeFidelityLayout.Place(_root, "V10OverviewHeading", padX, 178f, 260f, 38f);
            if (_overviewExpLabel != null)
                AttributeFidelityLayout.Place(_overviewExpLabel.rectTransform, padX + 272f, 178f, innerW - 272f, 38f);

            const float statColGap = 20f;
            float statColW = (innerW - statColGap) * 0.5f; // 442f
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float sx = padX + col * (statColW + statColGap);
                float sy = 224f + row * 56f;
                AttributeFidelityLayout.Place(_root, $"Stat{i}Label", sx, sy, 96f, 48f);
                AttributeFidelityLayout.Place(_root, $"Stat{i}ValuePlate", sx + 96f, sy, statColW - 96f, 48f);
                if (_statValues[i] != null)
                    AttributeFidelityLayout.Place(_statValues[i].rectTransform, sx + 112f, sy, statColW - 128f, 48f);
            }

            AttributeFidelityLayout.Place(_root, "ExactElementLabel", padX, 398f, 200f, 32f);
            AttributeFidelityLayout.Place(_root, "ExactElementValue", padX + 208f, 398f, 234f, 32f);
            AttributeFidelityLayout.Place(_root, "ExactDirectionLabel", padX + statColW + statColGap, 398f, 200f, 32f);
            AttributeFidelityLayout.Place(_root, "ExactDirectionValue", padX + statColW + statColGap + 208f, 398f, 234f, 32f);

            // 3. 中段：方案选择与属性加点滚动区 / 总览 / 战斗子页
            AttributeFidelityLayout.Place(_allocationRoot, 0f, 0f, fw, fh);
            if (_tabs.Count > 0)
                AttributeFidelityLayout.Button(_tabs[0], padX, 444f, 280f, 66f, 32f);
            AttributeFidelityLayout.Place(_root, "ExactSchemeLabel", fw - padX - 388f, 446f, 116f, 62f);
            AttributeFidelityLayout.Button(_schemeButton, fw - padX - 264f, 444f, 264f, 66f, 28f);
            AttributeFidelityLayout.Place(_root, "SchemeArrow", 226f, 24f, 24f, 18f);
            AttributeFidelityLayout.Place(_schemeDropdown, fw - padX - 264f, 514f, 264f, _schemeOptions.Count * 72f);
            for (int i = 0; i < _schemeOptions.Count; i++)
                AttributeFidelityLayout.Button(_schemeOptions[i], 0f, i * 72f, 264f, 68f, 26f);

            AttributeFidelityLayout.Place(_root, "RemainNotice", padX, 530f, 42f, 42f);
            AttributeFidelityLayout.Place(_remainText.rectTransform, padX + 54f, 520f, innerW - 210f, 60f);
            AttributeFidelityLayout.Place(_root, "ExactRemain", padX + 54f, 520f, innerW - 210f, 60f);
            AttributeFidelityLayout.Place(_root, "ExactPendingBadge", padX + innerW - 144f, 530f, 144f, 41.6f);

            const float pointsH = 684f;
            AttributeFidelityLayout.Place(_root, "PointsViewport", padX, 590f, innerW, pointsH);
            int active = 0;
            for (int i = 0; i < _rows.Length; i++)
            {
                AttributeFidelityLayout.Point(_rows[i], 0f, i * 86.4f, innerW);
                if (_rows[i].Rect.gameObject.activeSelf) active++;
            }
            if (_rowsRoot != null)
                _rowsRoot.sizeDelta = new Vector2(innerW, Mathf.Max(pointsH, active * 86.4f - 8f));

            // 总览页与战斗属性页按 904 / 1412.8 等比落入同一中段视区，保持内部多列零溢出
            float subScale = innerW / 1412.8f;
            if (_overviewRoot != null)
            {
                AttributeFidelityLayout.Place(_overviewRoot, padX, 524f, 1412.8f, 1140f);
                _overviewRoot.localScale = new Vector3(subScale, subScale, 1f);
            }
            if (_combatRoot != null)
            {
                AttributeFidelityLayout.Place(_combatRoot, padX, 524f, 1412.8f, 1140f);
                _combatRoot.localScale = new Vector3(subScale, subScale, 1f);
            }

            // 4. 底段：状态提示、重置/自动/确认三大拇指按钮与页脚
            if (_statusText != null)
                AttributeFidelityLayout.Place(_statusText.rectTransform, padX, 1290f, innerW, 38f);
            AttributeFidelityLayout.Button(_resetButton, padX, 1340f, 252f, 84f, 32f);
            AttributeFidelityLayout.Button(_autoButton, padX + 268f, 1340f, 276f, 84f, 32f);
            AttributeFidelityLayout.Button(_confirmButton, padX + 560f, 1340f, innerW - 560f, 84f, 32f);

            AttributeFidelityLayout.Place(_root, "ExactFooter", padX, 1442f, innerW - 140f, 44f);
            AttributeFidelityLayout.Place(_root, "ExactHelp", padX + innerW - 124f, 1442f, 124f, 44f);

            if (_renamePopup != null)
            {
                float popupScale = Mathf.Min(1f, (fw - 48f) / Mathf.Max(640f, _renamePopup.sizeDelta.x));
                _renamePopup.anchorMin = _renamePopup.anchorMax = _renamePopup.pivot = new Vector2(0.5f, 0.5f);
                _renamePopup.anchoredPosition = Vector2.zero;
                _renamePopup.localScale = new Vector3(popupScale, popupScale, 1f);
                if (_renamePopup.gameObject.activeSelf) _renamePopup.SetAsLastSibling();
            }
        }
    }
}
