using System;
using System.Collections.Generic;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class CityTravelWindow
    {
        private const string WorldMapResourceRoot = "UI/Ugui/WorldMapV2/";
        private const string WorldMapV3ResourceRoot = "UI/Ugui/WorldMapV3/";
        private const string WorldMapV3LayoutPath = WorldMapV3ResourceRoot + "world_map_v3_layout";

        private static readonly Color QuietInk = QdaoUguiTheme.Html("#425B55");
        private static readonly Color RestingSealTint = new(0.77f, 0.86f, 0.79f);
        private static readonly Color OutlineIdleTint = new(1f, 0.94f, 0.72f, 0.30f);
        private static readonly Color OutlineSelectedTint = new(1f, 0.96f, 0.78f, 0.86f);
        private static readonly Color OutlineTideTint = new(0.56f, 1f, 0.86f, 0.95f);
        private static readonly Color OutlineHoverTint = new(1f, 0.97f, 0.82f, 1f);

        private Image _tideBanner, _tideBannerSeal;
        private TMP_Text _tideHeadline, _tideCountdown, _tideAction;
        private Button _tideQuickTravel;
        private float _overviewAgeSeconds;
        private MapPin[] _mapPins = Array.Empty<MapPin>();

        private sealed class MapPin
        {
            public uint SceneConfigId;
            public Button Button;
            public IrregularPolygonImage Silhouette;
            public Image Outline;
            public Image LabelPlate;
            public IrregularCityHoverFeedback Feedback;
            public TMP_Text Name, HeatLabel;
            public Image Heat, Tide, Hotspot, Merchant, Current;
            public RectTransform BadgeBar;
        }

        /// <summary>不规则小城市按钮的轻量悬停/按下反馈：亮起专属不规则金玉轮廓并轻微上浮，无每帧轮询。</summary>
        private sealed class IrregularCityHoverFeedback : MonoBehaviour,
            IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            private RectTransform _rect;
            private Image _silhouette;
            private Image _outline;
            private Vector2 _restPos;
            private Color _baseOutlineColor = OutlineIdleTint;
            private bool _hovered;
            private bool _pressed;

            public void Bind(RectTransform rect, Image silhouette, Image outline, Vector2 restPos)
            {
                _rect = rect;
                _silhouette = silhouette;
                _outline = outline;
                _restPos = restPos;
                ApplyVisual();
            }

            public void SetBaseOutlineColor(Color color)
            {
                _baseOutlineColor = color;
                ApplyVisual();
            }

            private void OnDisable()
            {
                _hovered = false;
                _pressed = false;
                ApplyVisual();
            }

            public void OnPointerEnter(PointerEventData eventData) { _hovered = true; ApplyVisual(); }
            public void OnPointerExit(PointerEventData eventData) { _hovered = false; _pressed = false; ApplyVisual(); }
            public void OnPointerDown(PointerEventData eventData) { _pressed = true; ApplyVisual(); }
            public void OnPointerUp(PointerEventData eventData) { _pressed = false; ApplyVisual(); }

            private void ApplyVisual()
            {
                if (_rect != null)
                {
                    float liftY = _pressed ? 1f : _hovered ? 4f : 0f;
                    _rect.anchoredPosition = new Vector2(_restPos.x, _restPos.y + liftY);
                }
                if (_silhouette != null)
                {
                    _silhouette.color = _pressed
                        ? new Color(0.95f, 0.93f, 0.88f, 1f)
                        : _hovered ? new Color(1.06f, 1.04f, 0.98f, 1f) : Color.white;
                }
                if (_outline != null)
                {
                    _outline.color = (_hovered || _pressed) ? OutlineHoverTint : _baseOutlineColor;
                }
            }
        }

        private void BuildWorldMapOverlay(RectTransform frame)
        {
            // 9 座小城市同源不规则轮廓按钮优先放在底图上方、灵潮横幅下方，点击直入高清地图预览图。
            var layout = LoadWorldMapV3Layout();
            var pins = new List<MapPin>();
            if (layout?.cities != null && layout.cities.Length > 0)
            {
                for (int i = 0; i < layout.cities.Length; ++i)
                {
                    var spec = layout.cities[i];
                    if (spec == null || spec.sceneConfigId == 0u) continue;
                    pins.Add(CreateIrregularCityPin(frame, spec));
                }
            }
            else
            {
                // 兜底：若布局清单缺失仍按 7 城基础坐标挂载，确保永不空窗。
                pins.Add(CreateFallbackMapPin(frame, 1, 1468, 545));
                pins.Add(CreateFallbackMapPin(frame, 40140, 900, 545));
                pins.Add(CreateFallbackMapPin(frame, 15, 375, 550));
                pins.Add(CreateFallbackMapPin(frame, 18000, 1285, 250));
                pins.Add(CreateFallbackMapPin(frame, 9000, 2035, 275));
                pins.Add(CreateFallbackMapPin(frame, 30, 565, 840));
                pins.Add(CreateFallbackMapPin(frame, 34, 1355, 845));
            }
            _mapPins = pins.ToArray();

            // 灵潮横幅安放在底部中央纯云雾带（避开正北山顶雪区与左右底角按钮，0 遮挡 9 座小城）。
            _tideBanner = QdaoUguiFactory.CreateImage("WorldMapTideBanner", frame,
                740, 992, 920, 70, WorldMapSprite("tide_banner_active"));
            _tideBanner.type = Image.Type.Sliced;
            _tideBannerSeal = WorldMapImage("WorldMapTideSeal", _tideBanner.transform, 31, 11, 48, 48, "seal_tide");
            _tideHeadline = Text(_tideBanner.transform, "", 95, 9, 385, 52, 31, Cream);
            _tideHeadline.name = "WorldMapTideHeadline";
            _tideHeadline.overflowMode = TextOverflowModes.Ellipsis;
            _tideCountdown = Text(_tideBanner.transform, "", 514, 9, 140, 52, 24, Cream,
                alignment: TextAlignmentOptions.Center);
            _tideCountdown.name = "WorldMapTideCountdown";
            _tideQuickTravel = WorldMapButton("WorldMapTideQuickTravel", "", _tideBanner.transform,
                660, 7, 220, 56, "tide_quick_travel_btn", QdaoUguiTheme.DarkBrown, 28, () =>
                {
                    if (_tideQuickTravel.interactable) TideQuickTravelRequested?.Invoke();
                });
            _tideAction = _tideQuickTravel.GetComponentInChildren<TMP_Text>();
            _tideBanner.gameObject.SetActive(false);
        }

        private static WorldMapV3LayoutDoc LoadWorldMapV3Layout()
        {
            var asset = Resources.Load<TextAsset>(WorldMapV3LayoutPath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text)) return null;
            try { return JsonUtility.FromJson<WorldMapV3LayoutDoc>(asset.text); }
            catch (Exception error)
            {
                Debug.LogWarning("[WorldMapV3] Failed to parse world_map_v3_layout.json: " + error.Message);
                return null;
            }
        }

        private MapPin CreateIrregularCityPin(RectTransform frame, WorldMapCityButtonSpec spec)
        {
            uint sceneConfigId = spec.sceneConfigId;
            var rect = QdaoUguiFactory.CreateRect("WorldMapPin_" + sceneConfigId, frame,
                spec.x, spec.y, spec.width, spec.height);

            // 底层：专属不规则金玉描边光环（不拦截射线）
            Image outline = null;
            var outlineSprite = Resources.Load<Sprite>(WorldMapV3ResourceRoot + spec.outlineSpriteKey);
            if (outlineSprite != null)
            {
                outline = QdaoUguiFactory.CreateImage("WorldMapPinOutline", rect, 0f, 0f,
                    spec.width, spec.height, outlineSprite, raycastTarget: false);
                outline.type = Image.Type.Simple;
                outline.color = OutlineIdleTint;
            }

            // 本体：同源不规则建筑/地貌轮廓透明切片 + 纯数学多边形精确命中
            var silhouette = rect.gameObject.AddComponent<IrregularPolygonImage>();
            var citySprite = Resources.Load<Sprite>(WorldMapV3ResourceRoot + spec.spriteKey);
            silhouette.sprite = citySprite;
            silhouette.type = Image.Type.Simple;
            silhouette.preserveAspect = false;
            silhouette.color = citySprite != null ? Color.white : new Color(1f, 1f, 1f, 0.01f);
            silhouette.raycastTarget = true;
            silhouette.SetNormalizedPolygon(spec.polygon);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = silhouette;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() => HandleCityPinClicked(sceneConfigId));

            var feedback = rect.gameObject.AddComponent<IrregularCityHoverFeedback>();
            feedback.Bind(rect, silhouette, outline, rect.anchoredPosition);

            // 精致小城市浮名牌（居中锚定在 spec.labelOffsetX/Y，不遮主殿）
            const float plateW = 164f;
            const float plateH = 48f;
            float plateX = Mathf.Clamp(spec.labelOffsetX - plateW * 0.5f, 4f, Mathf.Max(4f, spec.width - plateW - 4f));
            float plateY = Mathf.Clamp(spec.labelOffsetY - plateH * 0.5f, 4f, Mathf.Max(4f, spec.height - plateH - 4f));
            var labelPlate = QdaoUguiFactory.CreateImage("WorldMapPinLabelPlate", rect,
                plateX, plateY, plateW, plateH, WorldMapSprite("map_pin_base_normal"), raycastTarget: true);
            labelPlate.preserveAspect = false;

            var name = Text(labelPlate.transform, "", 18f, 6f, plateW - 36f, plateH - 12f, 22f, Ink,
                alignment: TextAlignmentOptions.Center);
            name.name = "WorldMapPinName";
            name.raycastTarget = false;
            ShrinkToFit(name);

            // 状态角标条紧贴浮名牌正下方
            var badgeBar = QdaoUguiFactory.CreateRect("WorldMapPinBadges", rect, plateX - 18f, plateY + plateH + 2f, plateW + 36f, 34f);
            var heat = WorldMapImage("WorldMapPinHeat", badgeBar, 0, 0, 84, 30, "heat_pill_quiet");
            heat.raycastTarget = false;
            var heatLabel = Text(heat.transform, "", 8, 0, 68, 30, 18, QuietInk, alignment: TextAlignmentOptions.Center);
            heatLabel.raycastTarget = false;
            var tide = WorldMapImage("WorldMapPinTide", badgeBar, 0, 0, 30, 30, "seal_tide");
            tide.raycastTarget = false;
            var hotspot = WorldMapImage("WorldMapPinHotspot", badgeBar, 0, 0, 30, 30, "seal_hotspot");
            hotspot.raycastTarget = false;
            var merchant = WorldMapImage("WorldMapPinMerchant", badgeBar, 0, 0, 30, 30, "seal_merchant");
            merchant.raycastTarget = false;
            var current = WorldMapImage("WorldMapPinCurrent", badgeBar, 0, 0, 96, 30, "heat_pill_quiet");
            current.raycastTarget = false;
            var currentText = Text(current.transform, UiText.Get(UiTextIds.UI_GAMEPLAY_1182), 6, 0, 84, 30, 17, QuietInk,
                alignment: TextAlignmentOptions.Center);
            currentText.raycastTarget = false;

            rect.gameObject.SetActive(false);
            return new MapPin
            {
                SceneConfigId = sceneConfigId,
                Button = button,
                Silhouette = silhouette,
                Outline = outline,
                LabelPlate = labelPlate,
                Feedback = feedback,
                Name = name,
                Heat = heat,
                HeatLabel = heatLabel,
                Tide = tide,
                Hotspot = hotspot,
                Merchant = merchant,
                Current = current,
                BadgeBar = badgeBar,
            };
        }

        private MapPin CreateFallbackMapPin(RectTransform frame, uint sceneConfigId, float x, float y)
        {
            var button = QdaoUguiFactory.CreateArtButton("WorldMapPin_" + sceneConfigId,
                frame, x - 90, y - 32, 180, 64, WorldMapSprite("map_pin_base_normal"), out var plate);
            plate.preserveAspect = true;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() => HandleCityPinClicked(sceneConfigId));

            var name = Text(button.transform, "", 24, 10, 132, 42, 24, Ink, alignment: TextAlignmentOptions.Center);
            name.name = "WorldMapPinName";
            ShrinkToFit(name);
            var badgeBar = QdaoUguiFactory.CreateRect("WorldMapPinBadges", button.transform, -10, 66, 200, 34);
            var heat = WorldMapImage("WorldMapPinHeat", badgeBar, 0, 0, 84, 30, "heat_pill_quiet");
            var heatLabel = Text(heat.transform, "", 8, 0, 68, 30, 18, QuietInk, alignment: TextAlignmentOptions.Center);
            var tide = WorldMapImage("WorldMapPinTide", badgeBar, 0, 0, 30, 30, "seal_tide");
            var hotspot = WorldMapImage("WorldMapPinHotspot", badgeBar, 0, 0, 30, 30, "seal_hotspot");
            var merchant = WorldMapImage("WorldMapPinMerchant", badgeBar, 0, 0, 30, 30, "seal_merchant");
            var current = WorldMapImage("WorldMapPinCurrent", badgeBar, 0, 0, 96, 30, "heat_pill_quiet");
            Text(current.transform, UiText.Get(UiTextIds.UI_GAMEPLAY_1182), 6, 0, 84, 30, 17, QuietInk,
                alignment: TextAlignmentOptions.Center);
            button.gameObject.SetActive(false);
            return new MapPin
            {
                SceneConfigId = sceneConfigId,
                Button = button,
                LabelPlate = plate,
                Name = name,
                Heat = heat,
                HeatLabel = heatLabel,
                Tide = tide,
                Hotspot = hotspot,
                Merchant = merchant,
                Current = current,
                BadgeBar = badgeBar,
            };
        }

        private void HandleCityPinClicked(uint sceneConfigId)
        {
            if (_busy || CurrentMapCatalog.FindForOnline(sceneConfigId)?.CanTravelOnline != true) return;
            var destination = FindDestination(_onlineDestinations, sceneConfigId);
            if (destination == null) return;
            Select(destination);
            OpenCityPreview(destination);
        }

        public void RefreshTideBanner(float overviewAgeSeconds)
        {
            _overviewAgeSeconds = overviewAgeSeconds;
            var tide = _overview?.Tide;
            bool canTravel = tide != null && CurrentMapCatalog.FindForOnline(tide.SceneConfigId)?.CanTravelOnline == true;
            var view = WorldMapOverviewModels.BuildTideBanner(_overview, _currentScene, ResolveWorldMapName,
                WorldMapOverviewModels.EstimateServerNowMs(_overview, overviewAgeSeconds), canTravel, _busy);
            _tideBanner.gameObject.SetActive(view.Visible);
            _tideQuickTravel.gameObject.SetActive(view.Visible && !string.IsNullOrEmpty(view.ActionLabel));
            _tideQuickTravel.interactable = view.CanQuickTravel;
            if (!view.Visible) return;

            _tideBanner.sprite = WorldMapSprite(view.Active ? "tide_banner_active" : "tide_banner_resting");
            _tideBannerSeal.color = view.Active ? Color.white : RestingSealTint;
            _tideHeadline.color = view.Active ? Cream : Ink;
            _tideCountdown.color = view.Active ? Cream : Ink;
            _tideHeadline.text = view.Headline;
            _tideCountdown.text = view.CountdownText;
            _tideHeadline.rectTransform.anchoredPosition = new Vector2(95, view.Active ? -7 : -10);
            _tideCountdown.rectTransform.anchoredPosition = new Vector2(view.Active ? 514 : 462, view.Active ? -7 : -10);
            _tideCountdown.rectTransform.sizeDelta = new Vector2(view.Active ? 140 : 332, 52);
            _tideAction.text = view.ActionLabel;
        }

        private void RefreshWorldMapPins()
        {
            bool showWorldStatus = _overview?.Tide != null;
            foreach (var pin in _mapPins)
            {
                uint id = pin.SceneConfigId;
                bool online = FindDestination(_onlineDestinations, id) != null &&
                    CurrentMapCatalog.FindForOnline(id)?.CanTravelOnline == true;
                pin.Button.gameObject.SetActive(online);
                pin.Button.interactable = online && !_busy;
                if (!online) continue;

                var view = WorldMapOverviewModels.BuildPinView(_overview, id, _currentScene, online);
                bool tide = showWorldStatus && view.IsTideMap;
                bool selected = _selected?.SceneConfigId == id;
                bool highlightPlate = tide || selected || view.IsCurrentScene;
                var plateSprite = WorldMapSprite(tide ? "map_pin_base_tide"
                    : (selected || view.IsCurrentScene) ? "map_pin_base_selected" : "map_pin_base_normal");
                if (pin.LabelPlate != null) pin.LabelPlate.sprite = plateSprite;
                else if (pin.Button.image != null) pin.Button.image.sprite = plateSprite;

                pin.Name.text = ResolveWorldMapName(id);
                pin.Name.color = highlightPlate ? Cream : Ink;

                if (pin.Feedback != null)
                {
                    pin.Feedback.SetBaseOutlineColor(tide ? OutlineTideTint
                        : (selected || view.IsCurrentScene) ? OutlineSelectedTint : OutlineIdleTint);
                }

                bool showHeat = showWorldStatus && view.HasOverviewEntry && !string.IsNullOrEmpty(view.HeatLabel);
                pin.Heat.gameObject.SetActive(showHeat);
                if (showHeat)
                {
                    string heatSprite = view.HeatLevel switch
                    {
                        global::WorldMapHeatLevel.Crowded => "heat_pill_crowded",
                        global::WorldMapHeatLevel.Active => "heat_pill_active",
                        _ => "heat_pill_quiet"
                    };
                    pin.Heat.sprite = WorldMapSprite(heatSprite);
                    pin.HeatLabel.text = view.HeatLabel;
                    pin.HeatLabel.color = view.HeatLevel == global::WorldMapHeatLevel.Quiet ? QuietInk : Cream;
                }

                // 居中排布动态角标
                float totalW = 0f;
                int visibleCount = 0;
                MeasureBadge(pin.Heat, showHeat, ref totalW, ref visibleCount);
                MeasureBadge(pin.Tide, tide, ref totalW, ref visibleCount);
                MeasureBadge(pin.Hotspot, showWorldStatus && view.IsDailyHotspot, ref totalW, ref visibleCount);
                MeasureBadge(pin.Merchant, showWorldStatus && view.HasMysteryMerchant, ref totalW, ref visibleCount);
                MeasureBadge(pin.Current, view.IsCurrentScene, ref totalW, ref visibleCount);

                float barW = pin.BadgeBar != null ? pin.BadgeBar.sizeDelta.x : 200f;
                float cursorX = Mathf.Max(0f, (barW - totalW) * 0.5f);
                cursorX = PositionPinBadge(pin.Heat, showHeat, cursorX);
                cursorX = PositionPinBadge(pin.Tide, tide, cursorX);
                cursorX = PositionPinBadge(pin.Hotspot, showWorldStatus && view.IsDailyHotspot, cursorX);
                cursorX = PositionPinBadge(pin.Merchant, showWorldStatus && view.HasMysteryMerchant, cursorX);
                PositionPinBadge(pin.Current, view.IsCurrentScene, cursorX);
            }
        }

        private static void MeasureBadge(Image image, bool visible, ref float totalW, ref int count)
        {
            if (!visible || image == null) return;
            if (count > 0) totalW += 3f;
            totalW += image.rectTransform.sizeDelta.x;
            count++;
        }

        private static float PositionPinBadge(Image image, bool visible, float x)
        {
            image.gameObject.SetActive(visible);
            if (!visible) return x;
            image.rectTransform.anchoredPosition = new Vector2(x, 0f);
            return x + image.rectTransform.sizeDelta.x + 3f;
        }

        private void ReflowDestinationButtons()
        {
            var online = _onlineDestinations;
            int totalPages = TotalPages;
            _pageIndex = Mathf.Clamp(_pageIndex, 0, totalPages - 1);
            if (_isPortraitLayout)
            {
                ReflowDestinationButtonsForOrientation();
                RefreshDestinationPagination();
                return;
            }
            foreach (var button in _destinationButtons.Values) button.gameObject.SetActive(false);
            int start = _pageIndex * DestinationsPerPage;
            int end = Math.Min(online.Count, start + DestinationsPerPage);
            for (int i = start; i < end; ++i)
            {
                int slot = i - start;
                int col = slot % DestinationColumns;
                int row = slot / DestinationColumns;
                var button = _destinationButtons[online[i]];
                ((RectTransform)button.transform).anchoredPosition = new Vector2(
                    col * DestinationColumnStep, -(row * DestinationRowStep));
                button.gameObject.SetActive(true);
            }
            _destinationContent.sizeDelta = new Vector2(DestinationGridWidth, DestinationGridHeight);
            _destinationContent.anchoredPosition = Vector2.zero;
            RefreshDestinationPagination();
        }

        private void EnsureDestinationPageVisible(CityTravelDestination destination)
        {
            if (destination == null) return;
            for (int i = 0; i < _onlineDestinations.Count; ++i)
            {
                if (_onlineDestinations[i] != destination) continue;
                int targetPage = i / DestinationsPerPage;
                if (targetPage != _pageIndex)
                {
                    _pageIndex = targetPage;
                    ReflowDestinationButtons();
                }
                return;
            }
        }

        private void RefreshDestinationPagination()
        {
            int totalPages = TotalPages;
            bool multiPage = totalPages > 1;
            _prevPageButton.gameObject.SetActive(multiPage);
            _nextPageButton.gameObject.SetActive(multiPage);
            _pageLabel.gameObject.SetActive(multiPage);
            if (!multiPage) return;
            _pageLabel.text = UiText.Format(UiTextIds.UI_RANKED_0075, _pageIndex + 1, totalPages);
            _prevPageButton.interactable = !_busy && _pageIndex > 0;
            _nextPageButton.interactable = !_busy && _pageIndex + 1 < totalPages;
        }

        private string ResolveWorldMapName(uint sceneConfigId)
            => WorldPortalCatalog.ResolveFriendlyName(sceneConfigId, FindDestination(_destinations, sceneConfigId)?.Name);

        private static CityTravelDestination FindDestination(IReadOnlyList<CityTravelDestination> destinations, uint sceneConfigId)
        {
            if (destinations == null) return null;
            foreach (var destination in destinations)
                if (destination?.SceneConfigId == sceneConfigId) return destination;
            return null;
        }

        private static Sprite WorldMapSprite(string name)
        {
            string teamKey = name switch
            {
                "world_map_paper_panel" or "drawer_panel" or "card_normal" => "win_card_9slice",
                "drawer_tab_active" or "tide_banner_active" or "btn_travel_primary" => "win_btn_primary",
                "drawer_tab_idle" or "tide_banner_resting" or "btn_travel_secondary" => "win_btn_secondary",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/" + teamKey);
                if (ts != null) return ts;
            }
            return QdaoUguiTheme.RequireSprite(WorldMapResourceRoot + name);
        }

        private static Image WorldMapImage(string name, UnityEngine.Transform parent, float x, float y,
            float width, float height, string asset)
        {
            var image = QdaoUguiFactory.CreateImage(name, parent, x, y, width, height, WorldMapSprite(asset));
            image.type = image.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
            return image;
        }

        private static Button WorldMapButton(string name, string value, UnityEngine.Transform parent, float x, float y,
            float width, float height, string asset, Color ink, float fontSize, Action click)
        {
            var button = QdaoUguiFactory.CreateArtButton(name, parent, x, y, width, height,
                WorldMapSprite(asset), out var image);
            image.type = Image.Type.Sliced;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() => click());
            ShrinkToFit(Text(button.transform, value, 30, 0, width - 60, height, fontSize, ink,
                alignment: TextAlignmentOptions.Center));
            return button;
        }
    }
}
