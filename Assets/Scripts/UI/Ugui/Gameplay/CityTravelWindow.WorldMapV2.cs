using System;
using System.Collections.Generic;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    public sealed partial class CityTravelWindow
    {
        private const string WorldMapResourceRoot = "UI/Ugui/WorldMapV2/";
        private static readonly Color QuietInk = QdaoUguiTheme.Html("#425B55");
        private static readonly Color RestingSealTint = new(0.77f, 0.86f, 0.79f);

        private Image _tideBanner, _tideBannerSeal;
        private TMP_Text _tideHeadline, _tideCountdown, _tideAction;
        private Button _tideQuickTravel;
        private float _overviewAgeSeconds;
        private MapPin[] _mapPins;

        private sealed class MapPin
        {
            public uint SceneConfigId;
            public Button Button;
            public TMP_Text Name, HeatLabel;
            public Image Heat, Tide, Hotspot, Merchant, Current;
        }

        private void BuildWorldMapOverlay(RectTransform frame)
        {
            // 原图坐标以左上角为原点。横幅从牌匾下边缘开始，底图其他地名保持纯装饰。
            _tideBanner = QdaoUguiFactory.CreateImage("WorldMapTideBanner", frame,
                820, 132, 920, 72, WorldMapSprite("tide_banner_active"));
            _tideBanner.type = Image.Type.Sliced;
            _tideBannerSeal = WorldMapImage("WorldMapTideSeal", _tideBanner.transform, 31, 12, 48, 48, "seal_tide");
            _tideHeadline = Text(_tideBanner.transform, "", 95, 10, 385, 52, 32, Cream);
            _tideHeadline.name = "WorldMapTideHeadline";
            _tideHeadline.overflowMode = TextOverflowModes.Ellipsis;
            _tideCountdown = Text(_tideBanner.transform, "", 514, 10, 140, 52, 25, Cream,
                alignment: TextAlignmentOptions.Center);
            _tideCountdown.name = "WorldMapTideCountdown";
            _tideQuickTravel = WorldMapButton("WorldMapTideQuickTravel", "", _tideBanner.transform,
                660, 8, 220, 56, "tide_quick_travel_btn", QdaoUguiTheme.DarkBrown, 28, () =>
                {
                    if (_tideQuickTravel.interactable) TideQuickTravelRequested?.Invoke();
                });
            _tideAction = _tideQuickTravel.GetComponentInChildren<TMP_Text>();
            _tideBanner.gameObject.SetActive(false);

            _mapPins = new[]
            {
                CreateMapPin(frame, 1, 1280, 485), // 归元城中心地标
                CreateMapPin(frame, 2, 2055, 195), // 东海八景仙岛
                CreateMapPin(frame, 4, 955, 435),  // 西北青岚古镇
                CreateMapPin(frame, 3, 1760, 355)  // 东海月汐湾港
            };
        }

        private MapPin CreateMapPin(RectTransform frame, uint sceneConfigId, float x, float y)
        {
            var button = QdaoUguiFactory.CreateArtButton("WorldMapPin_" + sceneConfigId,
                frame, x - 100, y - 36, 200, 72, WorldMapSprite("map_pin_base_normal"), out var plate);
            plate.preserveAspect = true;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() =>
            {
                if (!button.interactable || CurrentMapCatalog.FindForOnline(sceneConfigId)?.CanTravelOnline != true) return;
                var destination = FindDestination(_onlineDestinations, sceneConfigId);
                if (destination == null) return;
                Select(destination);
                OpenOptions();
            });

            var name = Text(button.transform, "", 32, 12, 136, 42, 26, Ink,
                alignment: TextAlignmentOptions.Center);
            name.name = "WorldMapPinName";
            var heat = WorldMapImage("WorldMapPinHeat", button.transform, 8, 67, 92, 34, "heat_pill_quiet");
            var heatLabel = Text(heat.transform, "", 9, 0, 74, 34, 20, QuietInk,
                alignment: TextAlignmentOptions.Center);
            var tide = WorldMapImage("WorldMapPinTide", button.transform, 8, 67, 34, 34, "seal_tide");
            var hotspot = WorldMapImage("WorldMapPinHotspot", button.transform, 8, 67, 34, 34, "seal_hotspot");
            var merchant = WorldMapImage("WorldMapPinMerchant", button.transform, 8, 67, 34, 34, "seal_merchant");
            var current = WorldMapImage("WorldMapPinCurrent", button.transform, 8, 67, 108, 34, "heat_pill_quiet");
            Text(current.transform, UiText.Get(UiTextIds.UI_GAMEPLAY_1182), 9, 0, 90, 34, 18, QuietInk,
                alignment: TextAlignmentOptions.Center);
            button.gameObject.SetActive(false);
            return new MapPin
            {
                SceneConfigId = sceneConfigId, Button = button, Name = name, Heat = heat, HeatLabel = heatLabel,
                Tide = tide, Hotspot = hotspot, Merchant = merchant, Current = current
            };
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
                pin.Button.image.sprite = WorldMapSprite(tide ? "map_pin_base_tide"
                    : selected ? "map_pin_base_selected" : "map_pin_base_normal");
                pin.Name.text = ResolveWorldMapName(id);
                pin.Name.color = tide || selected ? Cream : Ink;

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

                float badgeX = showHeat ? 104 : 8;
                badgeX = PositionPinBadge(pin.Tide, tide, badgeX);
                badgeX = PositionPinBadge(pin.Hotspot, showWorldStatus && view.IsDailyHotspot, badgeX);
                badgeX = PositionPinBadge(pin.Merchant, showWorldStatus && view.HasMysteryMerchant, badgeX);
                PositionPinBadge(pin.Current, view.IsCurrentScene, badgeX);
            }
        }

        private static float PositionPinBadge(Image image, bool visible, float x)
        {
            image.gameObject.SetActive(visible);
            if (!visible) return x;
            image.rectTransform.anchoredPosition = new Vector2(x, -67);
            return x + image.rectTransform.sizeDelta.x + 2;
        }

        private void ReflowDestinationButtons()
        {
            var online = _onlineDestinations;
            int totalPages = TotalPages;
            _pageIndex = Mathf.Clamp(_pageIndex, 0, totalPages - 1);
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
        {
            // 地图标牌用地标正式名，目录中的临时底图名与皮肤名仍随原有资料保存。
            return sceneConfigId switch
            {
                1 => UiText.Get(UiTextIds.GAME_CITYNPC_0222),
                2 => UiText.Get(UiTextIds.GAME_GUILD_0251),
                3 => UiText.Get(UiTextIds.GAME_GUILD_0252),
                4 => UiText.Get(UiTextIds.UI_GAMEPLAY_1183),
                6 => UiText.Get(UiTextIds.UI_GAMEPLAY_1184),
                7 => UiText.Get(UiTextIds.UI_GAMEPLAY_1185),
                10 => UiText.Get(UiTextIds.UI_GAMEPLAY_1188),
                11 => UiText.Get(UiTextIds.UI_GAMEPLAY_1189),
                12 => UiText.Get(UiTextIds.UI_GAMEPLAY_1190),
                13 => UiText.Get(UiTextIds.UI_GAMEPLAY_1191),
                14 => UiText.Get(UiTextIds.UI_GAMEPLAY_1192),
                15 => UiText.Get(UiTextIds.UI_GAMEPLAY_1193),
                16 => UiText.Get(UiTextIds.UI_GAMEPLAY_1194),
                22 => UiText.Get(UiTextIds.UI_GAMEPLAY_1195),
                23 => UiText.Get(UiTextIds.UI_GAMEPLAY_1196),
                24 => UiText.Get(UiTextIds.UI_GAMEPLAY_1197),
                25 => UiText.Get(UiTextIds.UI_GAMEPLAY_1198),
                27 => UiText.Get(UiTextIds.UI_GAMEPLAY_1200),
                28 => UiText.Get(UiTextIds.UI_GAMEPLAY_1201),
                29 => UiText.Get(UiTextIds.UI_GAMEPLAY_1202),
                30 => UiText.Get(UiTextIds.UI_GAMEPLAY_1203),
                1000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1204),
                1007 => UiText.Get(UiTextIds.UI_GAMEPLAY_1205),
                2000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1206),
                3000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1207),
                4000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1208),
                6000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1209),
                7001 => UiText.Get(UiTextIds.UI_GAMEPLAY_1210),
                8000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1211),
                8100 => UiText.Get(UiTextIds.UI_GAMEPLAY_1213),
                8200 => UiText.Get(UiTextIds.UI_GAMEPLAY_1214),
                9000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1215),
                10100 => UiText.Get(UiTextIds.UI_GAMEPLAY_1216),
                11000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1217),
                15000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1219),
                18000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1220),
                19000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1221),
                19002 => UiText.Get(UiTextIds.UI_GAMEPLAY_1222),
                20000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1223),
                23000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1224),
                23007 => UiText.Get(UiTextIds.UI_GAMEPLAY_1225),
                24000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1226),
                33009 => UiText.Get(UiTextIds.UI_GAMEPLAY_1227),
                40140 => UiText.Get(UiTextIds.UI_GAMEPLAY_1228),
                41081 => UiText.Get(UiTextIds.UI_GAMEPLAY_1229),
                50001 => UiText.Get(UiTextIds.UI_GAMEPLAY_1230),
                60000 => UiText.Get(UiTextIds.UI_GAMEPLAY_1231),
                _ => FindDestination(_destinations, sceneConfigId)?.Name ?? ""
            };
        }

        private static CityTravelDestination FindDestination(IReadOnlyList<CityTravelDestination> destinations, uint sceneConfigId)
        {
            if (destinations == null) return null;
            foreach (var destination in destinations)
                if (destination?.SceneConfigId == sceneConfigId) return destination;
            return null;
        }

        private static Sprite WorldMapSprite(string name) => QdaoUguiTheme.RequireSprite(WorldMapResourceRoot + name);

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
            Text(button.transform, value, 30, 0, width - 60, height, fontSize, ink,
                alignment: TextAlignmentOptions.Center);
            return button;
        }
    }
}
