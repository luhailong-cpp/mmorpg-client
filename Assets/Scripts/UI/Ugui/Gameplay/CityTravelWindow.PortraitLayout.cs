using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 世界地图与传送窗（CityTravelWindow）原生 1080×1920 竖屏重排扩展：
    /// - 横屏 100% 恢复 2560×1080 九州原图、9 城不规则热区与抽屉坐标；
    /// - 竖屏将 2560×1080 绘景总图与全部不规则城市轮廓热区等比缩入上半屏（保持热区与底图 100% 对齐），
    ///   同时将右上关闭钮、下半屏目的地传送抽屉与城市高清预览弹窗反缩放回 1.0x 原生清晰度并避让小游戏胶囊。
    /// </summary>
    public sealed partial class CityTravelWindow
    {
        private readonly PortraitLayoutSnapshot _portraitSnapshot = new PortraitLayoutSnapshot();
        private RectTransform _frameRect;
        private bool _isPortraitLayout;

        public bool IsPortraitMode => _isPortraitLayout;

        public void ApplyViewportLayout(ViewportSnapshot snapshot)
        {
            if (_root == null) return;
            if (_frameRect == null) _frameRect = _root.Find("CityTravelFrame") as RectTransform;
            if (_frameRect == null) return;

            bool wasPortrait = _isPortraitLayout;
            _isPortraitLayout = snapshot.IsPortrait;

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                if (wasPortrait)
                {
                    ReflowDestinationButtons();
                    RefreshCityPreviewPanel();
                }
                return;
            }

            float canvasW = _root.rect.width > 100f ? _root.rect.width : snapshot.DesignWidthPx;
            float canvasH = _root.rect.height > 100f ? _root.rect.height : snapshot.DesignHeightPx;
            var modalSafe = UiSafeFrame.ComputeCanvasModalSafeFrame(snapshot, canvasW, canvasH);
            Rect safeRect = modalSafe.SafeTopLeftRect;

            // 上半屏绘景地图区：等比缩放 2560×1080，使 9 座不规则城市轮廓按钮与原图零偏差对齐
            float mapTargetW = Mathf.Clamp(safeRect.width - 16f, 940f, 1024f);
            float mapScale = mapTargetW / 2560f;
            float mapTargetH = 1080f * mapScale; // ~432px
            float mapTop = Mathf.Max(88f, safeRect.yMin + 66f);
            float mapCenterFromCanvasCenterY = canvasH * 0.5f - (mapTop + mapTargetH * 0.5f);
            _portraitSnapshot.PlaceCentered(_frameRect, 2560f, 1080f, modalSafe.CenterOffset.x, mapCenterFromCanvasCenterY, mapScale);

            float inv = 1f / mapScale;
            // 右上关闭钮与顶部当前地图说明（位于地图框正上方、严格低于小游戏胶囊）
            var closeRt = _frameRect.Find("CloseCityTravel") as RectTransform;
            if (closeRt != null)
            {
                _portraitSnapshot.PlaceTopLeft(closeRt, 2560f - 104f * inv, -62f * inv, 96f, 100f);
                closeRt.localScale = new Vector3(inv, inv, 1f);
            }
            if (_current != null)
            {
                _portraitSnapshot.PlaceTopLeft(_current.rectTransform, 12f * inv, -50f * inv, 560f, 44f);
                _current.rectTransform.localScale = new Vector3(inv, inv, 1f);
            }

            // 下半屏 1.0x 原生清晰度目的地传送抽屉（竖屏打开地图时默认常驻展开，免去微小底栏盲点）
            if (_travelPanel != null)
            {
                float drawerW = mapTargetW;
                float drawerTopOnScreen = mapTop + mapTargetH + 16f;
                float drawerH = Mathf.Clamp(safeRect.yMax - drawerTopOnScreen - 4f, 760f, 1060f);
                float localDrawerY = (drawerTopOnScreen - mapTop) * inv;

                _portraitSnapshot.PlaceTopLeft(_travelPanel, 0f, localDrawerY, drawerW, drawerH);
                _travelPanel.localScale = new Vector3(inv, inv, 1f);

                var paper = _travelPanel.Find("TravelOptionsPaper") as RectTransform;
                if (paper != null) _portraitSnapshot.PlaceTopLeft(paper, 0f, 0f, drawerW, drawerH);

                if (_onlineTab != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_onlineTab.transform, 24f, 14f, 200f, 54f);
                if (_prevPageButton != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_prevPageButton.transform, 248f, 16f, 132f, 50f);
                if (_pageLabel != null)
                    _portraitSnapshot.PlaceTopLeft(_pageLabel.rectTransform, 386f, 16f, 160f, 50f);
                if (_nextPageButton != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_nextPageButton.transform, 552f, 16f, 132f, 50f);
                var dismiss = _travelPanel.Find("CloseCityTravelOptions") as RectTransform;
                if (dismiss != null)
                    _portraitSnapshot.PlaceTopLeft(dismiss, drawerW - 168f, 16f, 144f, 50f);

                // 目的地网格：4 列 × 5 行（保持每页 20 项契约不变）
                float gridX = 24f;
                float gridY = 80f;
                float gridW = drawerW - 48f;
                float gridH = Mathf.Clamp(drawerH - 508f, 256f, 344f);
                if (_destinationList != null)
                    _portraitSnapshot.PlaceTopLeft(_destinationList, gridX, gridY, gridW, gridH);
                if (_destinationContent != null)
                    _portraitSnapshot.PlaceTopLeft(_destinationContent, 0f, 0f, gridW, gridH);

                // 中下选中地图预览与说明
                float detailY = gridY + gridH + 14f;
                float previewW = 280f;
                float previewH = 216f;
                var previewPaper = _travelPanel.Find("MapPreviewPaper") as RectTransform;
                if (previewPaper != null)
                    _portraitSnapshot.PlaceTopLeft(previewPaper, 24f, detailY, previewW, previewH);
                var previewArea = _travelPanel.Find("MapPreviewArea") as RectTransform;
                if (previewArea != null)
                    _portraitSnapshot.PlaceTopLeft(previewArea, 32f, detailY + 8f, previewW - 16f, previewH - 16f);

                float infoX = 24f + previewW + 20f;
                float infoW = drawerW - infoX - 24f;
                if (_name != null) _portraitSnapshot.PlaceTopLeft(_name.rectTransform, infoX, detailY + 4f, infoW, 42f);
                if (_description != null) _portraitSnapshot.PlaceTopLeft(_description.rectTransform, infoX, detailY + 50f, infoW, 64f);
                if (_appearanceHint != null) _portraitSnapshot.PlaceTopLeft(_appearanceHint.rectTransform, infoX, detailY + 120f, infoW, 44f);
                if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, infoX, detailY + 168f, infoW, 38f);

                float chipY = detailY + previewH + 14f;
                for (int i = 0; i < _appearanceButtons.Count; i++)
                {
                    if (_appearanceButtons[i] != null)
                        _portraitSnapshot.PlaceTopLeft((RectTransform)_appearanceButtons[i].transform, 24f + i * 136f, chipY, 126f, 54f);
                }
                if (_zoneButton != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_zoneButton.transform, drawerW - 224f, chipY, 200f, 54f);

                float actY = drawerH - 94f;
                if (_autoWalk != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_autoWalk.transform, 24f, actY, 320f, 76f);
                if (_travel != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_travel.transform, 364f, actY, drawerW - 388f, 76f);

                if (IsVisible && !IsCityPreviewVisible)
                    _travelPanel.gameObject.SetActive(true);
            }

            // 城市高清预览大弹窗（点击任意不规则城市后弹出的上下结构竖版卡）
            LayoutCityPreviewPortrait(mapTop, mapScale, inv, mapTargetW, safeRect.yMax, 0f);
            ReflowDestinationButtonsForOrientation();
        }

        private void LayoutCityPreviewPortrait(float mapTop, float mapScale, float inv, float targetW, float designH, float safeBottom)
        {
            if (_cityPreviewBackdrop == null || _cityPreviewPanel == null) return;
            _portraitSnapshot.PlaceTopLeft(_cityPreviewBackdrop, -400f, -400f, 3360f, 5200f);

            float panelW = targetW;
            float panelTopScreen = mapTop + 8f;
            float panelH = Mathf.Clamp(designH - safeBottom - panelTopScreen - 16f, 1180f, 1520f);
            float localY = (panelTopScreen - mapTop) * inv;
            _portraitSnapshot.PlaceTopLeft(_cityPreviewPanel, 0f, localY, panelW, panelH);
            _cityPreviewPanel.localScale = new Vector3(inv, inv, 1f);

            var paper = _cityPreviewPanel.Find("CityPreviewPaper") as RectTransform;
            if (paper != null) _portraitSnapshot.PlaceTopLeft(paper, 0f, 0f, panelW, panelH);

            var openAll = _cityPreviewPanel.Find("CityPreviewOpenAll") as RectTransform;
            if (openAll != null) _portraitSnapshot.PlaceTopLeft(openAll, 24f, 18f, 220f, 56f);
            var closeBtn = _cityPreviewPanel.Find("CloseCityPreview") as RectTransform;
            if (closeBtn != null) _portraitSnapshot.PlaceTopLeft(closeBtn, panelW - 220f, 18f, 196f, 56f);

            float mapY = 86f;
            float mapW = panelW - 48f;
            float mapH = 440f;
            var frame = _cityPreviewPanel.Find("CityPreviewFrame") as RectTransform;
            if (frame != null) _portraitSnapshot.PlaceTopLeft(frame, 24f, mapY, mapW, mapH);
            var vp = _cityPreviewPanel.Find("CityPreviewViewport") as RectTransform;
            if (vp != null)
            {
                _portraitSnapshot.PlaceTopLeft(vp, 32f, mapY + 8f, mapW - 16f, mapH - 16f);
                var badgeRibbon = vp.Find("CityPreviewBadgeRibbon") as RectTransform;
                if (badgeRibbon != null)
                    _portraitSnapshot.PlaceTopLeft(badgeRibbon, mapW - 16f - 360f - 12f, 14f, 360f, 40f);
            }

            float infoY = mapY + mapH + 16f;
            var infoBox = _cityPreviewPanel.Find("CityPreviewInfoBox") as RectTransform;
            if (infoBox != null) _portraitSnapshot.PlaceTopLeft(infoBox, 24f, infoY, mapW, 188f);
            if (_cityPreviewDescription != null)
                _portraitSnapshot.PlaceTopLeft(_cityPreviewDescription.rectTransform, 44f, infoY + 14f, mapW - 40f, 112f);
            if (_cityPreviewHint != null)
                _portraitSnapshot.PlaceTopLeft(_cityPreviewHint.rectTransform, 44f, infoY + 132f, mapW - 40f, 44f);

            float nbY = infoY + 202f;
            var nbBox = _cityPreviewPanel.Find("CityPreviewNeighborsBox") as RectTransform;
            if (nbBox != null) _portraitSnapshot.PlaceTopLeft(nbBox, 24f, nbY, mapW, 194f);
            var nbHead = _cityPreviewPanel.Find("CityPreviewNeighborsHeading") as RectTransform;
            if (nbHead != null) _portraitSnapshot.PlaceTopLeft(nbHead, 44f, nbY + 10f, mapW - 40f, 32f);
            if (_cityPreviewNeighborsRoot != null)
                _portraitSnapshot.PlaceTopLeft(_cityPreviewNeighborsRoot, 42f, nbY + 46f, mapW - 36f, 138f);

            float appY = nbY + 210f;
            for (int i = 0; i < _cityPreviewAppearanceButtons.Count; i++)
            {
                if (_cityPreviewAppearanceButtons[i] != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)_cityPreviewAppearanceButtons[i].transform, 24f + i * 136f, appY, 126f, 52f);
            }
            if (_cityPreviewZoneBtn != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_cityPreviewZoneBtn.transform, panelW - 216f, appY, 192f, 52f);

            float travelY = panelH - 154f;
            if (_cityPreviewAutoWalkBtn != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_cityPreviewAutoWalkBtn.transform, 24f, travelY, 320f, 76f);
            if (_cityPreviewTravelBtn != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_cityPreviewTravelBtn.transform, 364f, travelY, panelW - 388f, 76f);
            if (_cityPreviewStatus != null)
                _portraitSnapshot.PlaceTopLeft(_cityPreviewStatus.rectTransform, 24f, panelH - 64f, mapW, 38f);
        }

        private void ReflowDestinationButtonsForOrientation()
        {
            if (!_isPortraitLayout || _destinationContent == null) return;
            float gridW = _destinationContent.sizeDelta.x > 100f ? _destinationContent.sizeDelta.x : 944f;
            const int cols = 4;
            float gapX = 12f;
            float btnW = Mathf.Floor((gridW - gapX * (cols - 1)) / cols);
            float btnH = 58f;
            float stepY = 66f;

            int start = _pageIndex * DestinationsPerPage;
            int end = Mathf.Min(_onlineDestinations.Count, start + DestinationsPerPage);
            foreach (var kv in _destinationButtons)
                kv.Value.gameObject.SetActive(false);

            for (int i = start; i < end; i++)
            {
                var dest = _onlineDestinations[i];
                if (dest == null || !_destinationButtons.TryGetValue(dest, out var btn) || btn == null) continue;
                int slot = i - start;
                int col = slot % cols;
                int row = slot / cols;
                btn.gameObject.SetActive(true);
                var rt = (RectTransform)btn.transform;
                rt.anchoredPosition = new Vector2(col * (btnW + gapX), -(row * stepY));
                rt.sizeDelta = new Vector2(btnW, btnH);
            }
        }
    }
}
