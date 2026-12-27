using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Viewport;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Pet
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 灵宠属性窗（PetPanel）原生 1080×1920 竖屏重排分部类：
    /// - 横屏执行原有 ApplyFidelityLayout()（2278.4×912 三栏），像素零变动；
    /// - 竖屏重排为 996×1580 纵向三段（顶段双列滚动灵宠名册、中段当前灵宠头像 + 洗点/出战 + 2×3 六维属性、下段潜力分配滚动区 + 底部三大拇指按钮），
    ///   并自动把子浮层（详情改名、编队预设、图鉴、灵宠商店）安全等比落入框内。
    /// </summary>
    public sealed partial class PetPanel
    {
        private bool _isPortraitLayout;

        public bool IsPortraitMode => _isPortraitLayout;
        public RectTransform Root => _root;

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
                RestorePortraitSubLayers();
                ApplyFidelityLayout();
                return;
            }

            ApplyFidelityLayout();
        }

        private void RestorePortraitSubLayers()
        {
            var divider = AttributeFidelityLayout.Find(_root, "RosterDivider");
            if (divider != null) divider.gameObject.SetActive(true);
            foreach (string cardName in new[] { "ExactPetRosterCard", "ExactPetCenterCard", "ExactPetRightCard" })
            {
                var c = AttributeFidelityLayout.Find(_root, cardName);
                if (c != null) c.gameObject.SetActive(true);
            }
            var brand = AttributeFidelityLayout.Find(_root, "V10GameBrand");
            if (brand != null) brand.gameObject.SetActive(true);
            if (_detailsRoot != null) _detailsRoot.localScale = Vector3.one;
            if (_squadPresetsRoot != null) _squadPresetsRoot.localScale = Vector3.one;
            if (_archivePreview != null) ((RectTransform)_archivePreview.transform).localScale = Vector3.one;
            var shopRoot = _root.Find("PetShopPanel") as RectTransform ?? _root.Find("PetShopWindow") as RectTransform;
            if (shopRoot != null) shopRoot.localScale = Vector3.one;
        }

        private void ApplyPortraitLayoutIfNeeded()
        {
            if (!_isPortraitLayout || _root == null) return;

            const float fw = 996f;
            const float fh = 1580f;
            const float padX = 44f;
            const float innerW = fw - padX * 2f; // 908f

            _root.anchorMin = new Vector2(0.5f, 0.5f);
            _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.anchoredPosition = Vector2.zero;
            _root.sizeDelta = new Vector2(fw, fh);
            CharacterAttributeVisuals.DecorateTeamWindow(_root, fw, fh, 1f);
            foreach (string cardName in new[] { "ExactPetRosterCard", "ExactPetCenterCard", "ExactPetRightCard" })
            {
                var c = AttributeFidelityLayout.Find(_root, cardName);
                if (c != null) c.gameObject.SetActive(false);
            }
            var fit = QdaoMaster1to1.AttachSafeFit(_root, fw, fh);
            if (fit != null)
            {
                fit.SuppressAutoFit = false;
                fit.Configure(fw, fh);
            }

            // 1. 顶部牌匾与对象切换签
            AttributeFidelityLayout.Place(_root, "TitlePlate", (fw - 540f) * 0.5f, -60f, 540f, 102f);
            AttributeFidelityLayout.Place(_root, "TeamHeaderTitleText", (fw - 360f) * 0.5f, -24f, 360f, 48f);
            AttributeFidelityLayout.Place(_root, "Close", fw - 84f, -48f, 104f, 108f);
            AttributeFidelityLayout.Place(_root, "ClosePlate", fw - 84f, -48f, 104f, 108f);
            AttributeFidelityLayout.Place(_root, "CloseTassel", fw - 22f, 34f, 62f, 142f);

            var brand = AttributeFidelityLayout.Find(_root, "V10GameBrand");
            if (brand != null) brand.gameObject.SetActive(false);
            var divider = AttributeFidelityLayout.Find(_root, "RosterDivider");
            if (divider != null) divider.gameObject.SetActive(false);

            AttributeFidelityLayout.Place(_root, "ExactMoreEntry", padX, 38f, 136f, 54f);
            AttributeFidelityLayout.Place(_root, "ExactMoreMenu", padX, 100f, 420f, 560f);
            AttributeFidelityLayout.Place(_root, "ExactObjectTab_0", fw - 392f, 36f, 142f, 58f);
            AttributeFidelityLayout.Place(_root, "ExactObjectTab_1", fw - 240f, 36f, 142f, 58f);
            var sel1 = AttributeFidelityLayout.Find(_root, "ExactObjectTab_1Selected");
            if (sel1 != null) AttributeFidelityLayout.Place(sel1, 112f, 18f, 20f, 20f);

            // 2. 顶段：双列滚动灵宠名册
            AttributeFidelityLayout.Place(_root, "ExactRosterHeading", padX, 102f, 220f, 44f);
            if (_carryText != null)
                AttributeFidelityLayout.Place(_carryText.rectTransform, padX + 230f, 102f, 220f, 44f);
            AttributeFidelityLayout.Place(_root, "ExactRosterFoot", padX + 470f, 108f, 280f, 34f);
            AttributeFidelityLayout.Place(_root, "ExactRosterCount", padX + innerW - 140f, 108f, 140f, 34f);

            const float rosterH = 248f;
            AttributeFidelityLayout.Place(_root, "PetRosterViewport", padX, 150f, innerW, rosterH);
            const float petCardGapX = 16f;
            const float petCardGapY = 10f;
            float petCardW = (innerW - petCardGapX) * 0.5f; // 446f
            const float petCardH = 114f;
            for (int i = 0; i < _petItems.Count; i++)
            {
                var item = _petItems[i];
                int col = i % 2;
                int row = i / 2;
                AttributeFidelityLayout.Button(item, col * (petCardW + petCardGapX), row * (petCardH + petCardGapY), petCardW, petCardH, 30f);
                AttributeFidelityLayout.Place(item.Rect, "PortraitFrame", 12f, 13f, 88f, 88f);
                AttributeFidelityLayout.Place(_petPortraits[i].rectTransform, 17f, 18f, 78f, 78f);
                AttributeFidelityLayout.Place(_petLevels[i].rectTransform, 60f, 80f, 36f, 26f);
                AttributeFidelityLayout.Place(item.Label.rectTransform, 112f, 12f, petCardW - 176f, 52f);
                AttributeFidelityLayout.Place(_petDescriptions[i].rectTransform, 112f, 68f, petCardW - 176f, 32f);
                AttributeFidelityLayout.Place(_petStates[i].rectTransform, petCardW - 56f, 26f, 46f, 62f);
            }
            if (_rosterContent != null)
            {
                int rowsCount = (_petItems.Count + 1) / 2;
                _rosterContent.sizeDelta = new Vector2(innerW, Mathf.Max(rosterH, rowsCount * (petCardH + petCardGapY) - petCardGapY));
            }
            if (_emptyText != null)
                AttributeFidelityLayout.Place(_emptyText.rectTransform, padX + 40f, 210f, innerW - 80f, 120f);

            // 3. 中段：当前灵宠概要 + 洗点/出战 + 2 列 × 3 行六维属性
            AttributeFidelityLayout.Place(_root, "ExactPetOverview", padX, 412f, 240f, 38f);
            AttributeFidelityLayout.Place(_root, "ExactPetOverviewLevel", padX + 250f, 412f, 220f, 38f);
            AttributeFidelityLayout.Button(_resetButton, padX + innerW - 316f, 408f, 168f, 58f, 24f);
            AttributeFidelityLayout.Button(_summonButton, padX + innerW - 136f, 408f, 136f, 58f, 25f);

            AttributeFidelityLayout.Place(_root, "V10SelectedPetPortrait", padX, 460f, 88f, 88f);
            AttributeFidelityLayout.Place(_root, "V10SelectedPetName", padX + 104f, 458f, 380f, 44f);
            if (_levelValue != null)
                AttributeFidelityLayout.Place(_levelValue.rectTransform, padX + 104f, 504f, 260f, 26f);
            if (_growthValue != null)
                AttributeFidelityLayout.Place(_growthValue.rectTransform, padX + 374f, 504f, 280f, 26f);
            AttributeFidelityLayout.Place(_root, "ExactPetDirectionLabel", padX + innerW - 236f, 504f, 140f, 28f);
            AttributeFidelityLayout.Place(_root, "ExactPetDirectionValue", padX + innerW - 92f, 504f, 92f, 28f);
            AttributeFidelityLayout.Place(_root, "ExactPetDetailRule", padX, 554f, innerW, 1.6f);

            const float statGap = 20f;
            float statW = (innerW - statGap) * 0.5f; // 444f
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float sx = padX + col * (statW + statGap);
                float sy = 568f + row * 54f;
                AttributeFidelityLayout.Place(_root, $"Stat{i}Label", sx, sy, 92f, 46f);
                AttributeFidelityLayout.Place(_root, $"Stat{i}Plate", sx + 92f, sy, statW - 92f, 46f);
                if (_statValues[i] != null)
                    AttributeFidelityLayout.Place(_statValues[i].rectTransform, sx + 108f, sy, statW - 124f, 46f);
            }

            // 4. 下段：潜力分配滚动区 + 底部放弃/自动/确认三大拇指键
            AttributeFidelityLayout.Place(_root, "PointsHeading", padX, 742f, 224f, 62f);
            AttributeFidelityLayout.Place(_root, "PointsTitle", padX, 742f, 224f, 62f);
            AttributeFidelityLayout.Place(_root, "ExactPetSchemeLabel", padX + innerW - 290f, 744f, 80f, 58f);
            AttributeFidelityLayout.Place(_root, "ExactPetScheme", padX + innerW - 204f, 744f, 204f, 58f);

            AttributeFidelityLayout.Place(_root, "ExactPetNotice", padX, 820f, 42f, 42f);
            if (_remainText != null)
                AttributeFidelityLayout.Place(_remainText.rectTransform, padX + 54f, 812f, innerW - 210f, 58f);
            AttributeFidelityLayout.Place(_root, "ExactRemain", padX + 54f, 812f, innerW - 210f, 58f);
            AttributeFidelityLayout.Place(_root, "ExactPendingBadge", padX + innerW - 144f, 820f, 144f, 41.6f);

            const float pointsH = 446f;
            AttributeFidelityLayout.Place(_root, "V10PetPointsViewport", padX, 878f, innerW, pointsH);
            int active = 0;
            for (int i = 0; i < _rows.Length; i++)
            {
                AttributeFidelityLayout.Point(_rows[i], 0f, i * 86.4f, innerW, true);
                if (_rows[i].Rect.gameObject.activeSelf) active++;
            }
            if (_fidelityRows != null)
                _fidelityRows.sizeDelta = new Vector2(innerW, Mathf.Max(pointsH, active * 86.4f - 8f));

            if (_statusText != null)
                AttributeFidelityLayout.Place(_statusText.rectTransform, padX, 1336f, innerW, 36f);
            AttributeFidelityLayout.Button(_discardButton, padX, 1384f, 260f, 84f, 30f);
            AttributeFidelityLayout.Button(_autoButton, padX + 276f, 1384f, 280f, 84f, 30f);
            AttributeFidelityLayout.Button(_confirmButton, padX + 572f, 1384f, innerW - 572f, 84f, 30f);

            AttributeFidelityLayout.Place(_root, "ExactFooter", padX, 1484f, innerW - 140f, 44f);
            AttributeFidelityLayout.Place(_root, "ExactHelp", padX + innerW - 124f, 1484f, 124f, 44f);

            // 子浮层（详情改名、编队预设、图鉴、商店）统一居中限幅，杜绝超出 996×1580
            FitSubOverlayInPortrait(_detailsRoot, fw, fh);
            FitSubOverlayInPortrait(_squadPresetsRoot, fw, fh);
            if (_archivePreview != null)
                FitSubOverlayInPortrait(_archivePreview.transform as RectTransform, fw, fh);
            for (int i = 0; i < _root.childCount; i++)
            {
                var child = _root.GetChild(i) as RectTransform;
                if (child == null || child == _detailsRoot || child == _squadPresetsRoot) continue;
                if (child.name.IndexOf("Shop", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    FitSubOverlayInPortrait(child, fw, fh);
            }
        }

        private static void FitSubOverlayInPortrait(RectTransform overlay, float fw, float fh)
        {
            if (overlay == null) return;
            float w = overlay.sizeDelta.x;
            float h = overlay.sizeDelta.y;
            if (w <= 100f || h <= 100f) return;
            float s = Mathf.Min(1f, Mathf.Min((fw - 32f) / w, (fh - 80f) / h));
            overlay.anchorMin = overlay.anchorMax = overlay.pivot = new Vector2(0.5f, 0.5f);
            overlay.anchoredPosition = Vector2.zero;
            overlay.localScale = new Vector3(s, s, 1f);
        }
    }
}
