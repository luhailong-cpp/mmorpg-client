using System;
using System.Collections.Generic;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 世界地图 7 大地理模块交互与模块内小地图点击直入面板（覆盖全部已接入地图）。
    /// 点击大地图任意地理模块 → 展示该模块下全部小地图卡片（带缩略图、连通提示、一键进入与无缝寻路前往）。
    /// </summary>
    public sealed partial class CityTravelWindow
    {
        public event Action<uint> CrossMapAutoNavigateRequested;

        public string ActiveRegionId => _activeRegion?.Id ?? "";
        public bool IsRegionPanelVisible => _regionPanel != null && _regionPanel.gameObject.activeSelf;

        private sealed class RegionModulePin
        {
            public WorldRegionModule Region;
            public Button Button;
            public TMP_Text Title;
            public TMP_Text SubLabel;
            public Image TideDot;
        }

        private sealed class RegionSubMapCard
        {
            public uint SceneConfigId;
            public bool Online;
            public GameObject Root;
            public Button CardButton;
            public Button EnterButton;
            public Button AutoWalkButton;
            public RawImage Thumbnail;
            public TMP_Text NameLabel;
            public TMP_Text MetaLabel;
        }

        private readonly List<RegionModulePin> _regionPins = new();
        private readonly List<RegionSubMapCard> _regionSubMapCards = new();
        private RectTransform _regionPanel;
        private RectTransform _regionCardsRoot;
        private TMP_Text _regionPanelTitle;
        private TMP_Text _regionPanelSubtitle;
        private TMP_Text _regionAllDestinationsLabel;
        private WorldRegionModule _activeRegion;

        private void BuildWorldRegionModules(RectTransform frame)
        {
            _regionPins.Clear();
            var graph = WorldPortalCatalog.Graph;
            var regions = graph?.Regions;
            if (regions != null)
            {
                for (int i = 0; i < regions.Count; ++i)
                {
                    var region = regions[i];
                    if (region == null || string.IsNullOrEmpty(region.Id)) continue;
                    _regionPins.Add(CreateRegionModulePin(frame, region));
                }
            }

            // 区域小地图展开面板（居中浮于世界大地图上方，复用 world_map_paper_panel 国风底板）
            _regionPanel = QdaoUguiFactory.CreateRect("WorldMapRegionPanel", frame, 380f, 210f, 1800f, 700f);
            var bg = WorldMapImage("RegionPanelPaper", _regionPanel, 0f, 0f, 1800f, 700f, "world_map_paper_panel");
            bg.raycastTarget = true;

            _regionPanelTitle = Text(_regionPanel, "", 48f, 22f, 700f, 44f, 34f, Ink);
            _regionPanelTitle.name = "WorldMapRegionPanelTitle";
            _regionPanelSubtitle = Text(_regionPanel, "", 48f, 68f, 1280f, 30f, 22f, Muted);
            _regionPanelSubtitle.name = "WorldMapRegionPanelSubtitle";

            var allBtn = WorldMapButton("RegionOpenAllDestinations", "", _regionPanel, 1368f, 24f, 214f, 52f,
                "drawer_tab_active", Cream, 24f, () =>
                {
                    CloseRegionPanel();
                    OpenOptions();
                });
            allBtn.name = "RegionOpenAllDestinations";
            _regionAllDestinationsLabel = allBtn.GetComponentInChildren<TMP_Text>();

            var closeBtn = FidelityButton(_regionPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_1237), 1598f, 24f, 160f, 52f, CloseRegionPanel, 24f);
            closeBtn.name = "CloseRegionPanel";

            _regionCardsRoot = QdaoUguiFactory.CreateRect("WorldMapRegionCards", _regionPanel, 40f, 114f, 1720f, 554f);
            _regionPanel.gameObject.SetActive(false);
        }

        private RegionModulePin CreateRegionModulePin(RectTransform frame, WorldRegionModule region)
        {
            const float w = 228f;
            const float h = 72f;
            var button = QdaoUguiFactory.CreateArtButton(
                "WorldMapRegion_" + region.Id,
                frame,
                region.MapX - w * 0.5f,
                region.MapY - h * 0.5f,
                w,
                h,
                WorldMapSprite("map_pin_base_normal"),
                out var plate);
            plate.preserveAspect = true;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() =>
            {
                if (_busy) return;
                OpenRegionPanel(region);
            });

            var title = Text(button.transform, WorldPortalCatalog.ResolveRegionName(region), 26f, 12f, w - 52f, 44f, 25f, Ink,
                alignment: TextAlignmentOptions.Center);
            title.name = "RegionPinTitle";
            title.raycastTarget = false;
            ShrinkToFit(title);

            // 与 WorldMapV2 官方图钉一致：小胶囊挂在玉牌正下方，避免双行压到下金边
            var subPill = WorldMapImage("RegionPinSubPill", button.transform, (w - 156f) * 0.5f, 65f, 156f, 32f, "heat_pill_quiet");
            subPill.raycastTarget = false;
            var sub = Text(subPill.transform, UiText.Format(UiTextIds.UI_GAMEPLAY_1238, region.SceneIds.Count), 8f, 0f, 140f, 32f, 17f, QuietInk,
                alignment: TextAlignmentOptions.Center);
            sub.name = "RegionPinSub";
            sub.raycastTarget = false;

            var dot = WorldMapImage("RegionPinTideDot", button.transform, w - 34f, 4f, 28f, 28f, "seal_tide");
            dot.preserveAspect = true;
            dot.raycastTarget = false;
            dot.gameObject.SetActive(false);

            return new RegionModulePin
            {
                Region = region,
                Button = button,
                Title = title,
                SubLabel = sub,
                TideDot = dot,
            };
        }

        public void OpenRegionPanel(string regionId)
        {
            var graph = WorldPortalCatalog.Graph;
            if (graph?.Regions == null) return;
            for (int i = 0; i < graph.Regions.Count; ++i)
            {
                if (string.Equals(graph.Regions[i].Id, regionId, StringComparison.Ordinal))
                {
                    OpenRegionPanel(graph.Regions[i]);
                    return;
                }
            }
        }

        private void OpenRegionPanel(WorldRegionModule region)
        {
            if (_regionPanel == null || region == null) return;
            _activeRegion = region;
            _travelPanel.gameObject.SetActive(false);
            _regionPanel.gameObject.SetActive(true);
            _regionPanelTitle.text = UiText.Format(UiTextIds.UI_GAMEPLAY_1239,
                WorldPortalCatalog.ResolveRegionName(region), region.SceneIds.Count);
            _regionPanelSubtitle.text = UiText.Format(UiTextIds.UI_GAMEPLAY_1240,
                WorldPortalCatalog.ResolveRegionSubtitle(region));
            _regionAllDestinationsLabel.text = UiText.Format(UiTextIds.UI_GAMEPLAY_1236, _onlineDestinations.Count);
            RebuildRegionSubMapCards(region);
        }

        public void CloseRegionPanel()
        {
            _activeRegion = null;
            if (_regionPanel != null) _regionPanel.gameObject.SetActive(false);
        }

        private void RebuildRegionSubMapCards(WorldRegionModule region)
        {
            _regionSubMapCards.Clear();
            Clear(_regionCardsRoot);
            if (region == null) return;

            var graph = WorldPortalCatalog.Graph;
            const int cols = 4;
            const float cardW = 412f;
            const float cardH = 262f;
            const float stepX = 434f;
            const float stepY = 280f;

            for (int i = 0; i < region.SceneIds.Count; ++i)
            {
                uint sceneId = region.SceneIds[i];
                var dest = FindDestination(_onlineDestinations, sceneId) ?? FindDestination(_destinations, sceneId);
                bool online = dest != null && dest.Available && dest.OnlineAvailable;
                int col = i % cols;
                int row = i / cols;

                var cardRect = QdaoUguiFactory.CreateRect(
                    "WorldMapSubMapCard_" + sceneId,
                    _regionCardsRoot,
                    col * stepX,
                    row * stepY,
                    cardW,
                    cardH);
                var cardBg = WorldMapImage("CardBg", cardRect, 0f, 0f, cardW, cardH, "world_map_paper_panel");
                cardBg.raycastTarget = true;

                // 整卡点击：直接选中并进入该小地图（当前所在图则打开详情/切换景致）
                var cardButton = cardRect.gameObject.AddComponent<Button>();
                cardButton.name = "WorldMapSubMap_" + sceneId;
                cardButton.targetGraphic = cardBg;
                cardButton.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                cardButton.interactable = online && !_busy;
                cardButton.onClick.AddListener(() => HandleSubMapCardClicked(sceneId, directTravel: true));

                // 缩略图区域
                var thumbHolder = QdaoUguiFactory.CreateRect("ThumbHolder", cardRect, 14f, 14f, cardW - 28f, 132f);
                var thumbMask = thumbHolder.gameObject.AddComponent<Image>();
                thumbMask.color = new Color(0.16f, 0.25f, 0.22f, 0.25f);
                thumbMask.raycastTarget = false;
                var thumbGo = QdaoUguiFactory.CreateStretch("Thumbnail", thumbHolder, Vector4.zero);
                var rawImg = thumbGo.gameObject.AddComponent<RawImage>();
                rawImg.raycastTarget = false;
                string previewPath = dest?.TexturePath(dest.DefaultAppearance);
                if (!string.IsNullOrEmpty(previewPath))
                    rawImg.texture = Resources.Load<Texture2D>(previewPath);

                string friendlyName = ResolveWorldMapName(sceneId);
                bool isCurrent = sceneId == _currentScene;
                var nameLabel = Text(cardRect, isCurrent ? UiText.Format(UiTextIds.UI_GAMEPLAY_1241, friendlyName) : friendlyName,
                    16f, 152f, cardW - 32f, 30f, 24f, isCurrent ? Gold : Ink);
                nameLabel.name = "SubMapName";
                nameLabel.overflowMode = TextOverflowModes.Ellipsis;
                nameLabel.raycastTarget = false;
                ShrinkToFit(nameLabel);

                var meta = graph?.FindSceneMeta(sceneId);
                string neighborSummary = BuildNeighborSummary(graph, sceneId, meta);
                var metaLabel = Text(cardRect, neighborSummary, 16f, 182f, cardW - 32f, 24f, 17f, Muted);
                metaLabel.name = "SubMapMeta";
                metaLabel.overflowMode = TextOverflowModes.Ellipsis;
                metaLabel.raycastTarget = false;

                // 双操作钮：左侧「进入地图」（直传），右侧「寻路前往」（无缝出口自动跑图）
                var enterBtn = WorldMapButton(
                    "WorldMapSubMapEnter_" + sceneId,
                    UiText.Get(isCurrent ? UiTextIds.UI_GAMEPLAY_1242 : UiTextIds.UI_GAMEPLAY_1243),
                    cardRect,
                    16f,
                    210f,
                    184f,
                    40f,
                    "drawer_tab_active",
                    Cream,
                    20f,
                    () => HandleSubMapCardClicked(sceneId, directTravel: !isCurrent));
                enterBtn.interactable = online && !_busy;

                var walkBtn = FidelityButton(
                    cardRect,
                    UiText.Get(isCurrent ? UiTextIds.UI_GAMEPLAY_1244 : UiTextIds.UI_GAMEPLAY_1234),
                    210f,
                    210f,
                    186f,
                    40f,
                    () => HandleSubMapAutoNavigateClicked(sceneId),
                    20f);
                walkBtn.name = "WorldMapSubMapWalk_" + sceneId;
                walkBtn.interactable = online && !_busy && !isCurrent;

                _regionSubMapCards.Add(new RegionSubMapCard
                {
                    SceneConfigId = sceneId,
                    Online = online,
                    Root = cardRect.gameObject,
                    CardButton = cardButton,
                    EnterButton = enterBtn,
                    AutoWalkButton = walkBtn,
                    Thumbnail = rawImg,
                    NameLabel = nameLabel,
                    MetaLabel = metaLabel,
                });
            }
        }

        private void HandleSubMapCardClicked(uint sceneId, bool directTravel)
        {
            if (_busy) return;
            var dest = FindDestination(_onlineDestinations, sceneId);
            if (dest == null || !dest.Available || !dest.OnlineAvailable) return;
            Select(dest);

            if (!directTravel || sceneId == _currentScene)
            {
                CloseRegionPanel();
                OpenOptions();
                return;
            }

            string targetAppearance = !string.IsNullOrEmpty(dest.DefaultAppearance) ? dest.DefaultAppearance : "spring";
            if (AppearanceTravelRequested != null)
            {
                CloseRegionPanel();
                AppearanceTravelRequested(sceneId, targetAppearance);
            }
            else if (TravelRequested != null)
            {
                CloseRegionPanel();
                TravelRequested(sceneId, targetAppearance != "normal");
            }
            else
            {
                CloseRegionPanel();
                OpenOptions();
            }
        }

        private void HandleSubMapAutoNavigateClicked(uint sceneId)
        {
            if (_busy || sceneId == 0u || sceneId == _currentScene) return;
            var dest = FindDestination(_onlineDestinations, sceneId);
            if (dest == null || !dest.Available || !dest.OnlineAvailable) return;
            Select(dest);
            CloseRegionPanel();
            CrossMapAutoNavigateRequested?.Invoke(sceneId);
        }

        private void RefreshRegionModulePins()
        {
            if (_regionPins.Count == 0) return;
            uint tideSceneId = _overview?.Tide != null && _overview.Tide.Active ? _overview.Tide.SceneConfigId : 0u;
            for (int i = 0; i < _regionPins.Count; ++i)
            {
                var pin = _regionPins[i];
                int onlineCount = 0;
                bool containsCurrent = false;
                bool containsTide = false;
                for (int j = 0; j < pin.Region.SceneIds.Count; ++j)
                {
                    uint sid = pin.Region.SceneIds[j];
                    if (FindDestination(_onlineDestinations, sid) != null) onlineCount++;
                    if (sid == _currentScene) containsCurrent = true;
                    if (tideSceneId != 0u && sid == tideSceneId) containsTide = true;
                }

                bool visible = onlineCount > 0;
                pin.Button.gameObject.SetActive(visible);
                pin.Button.interactable = visible && !_busy;
                if (!visible) continue;

                bool selected = _activeRegion != null && string.Equals(_activeRegion.Id, pin.Region.Id, StringComparison.Ordinal);
                string spriteKey = containsTide
                    ? "map_pin_base_tide"
                    : (containsCurrent || selected ? "map_pin_base_selected" : "map_pin_base_normal");
                pin.Button.image.sprite = WorldMapSprite(spriteKey);
                pin.Title.color = containsTide || containsCurrent || selected ? Cream : Ink;
                pin.SubLabel.color = QuietInk;
                pin.SubLabel.text = containsCurrent
                    ? UiText.Format(UiTextIds.UI_GAMEPLAY_1245, onlineCount)
                    : UiText.Format(UiTextIds.UI_GAMEPLAY_1238, onlineCount);
                pin.TideDot.gameObject.SetActive(containsTide);
            }

            if (_regionPanel != null && _regionPanel.gameObject.activeSelf && _activeRegion != null)
            {
                for (int i = 0; i < _regionSubMapCards.Count; ++i)
                {
                    var card = _regionSubMapCards[i];
                    bool isCurrent = card.SceneConfigId == _currentScene;
                    card.CardButton.interactable = card.Online && !_busy;
                    card.EnterButton.interactable = card.Online && !_busy;
                    card.AutoWalkButton.interactable = card.Online && !_busy && !isCurrent;
                }
            }
        }

        private static string BuildNeighborSummary(WorldPortalGraph graph, uint sceneId, WorldSceneTopologyMeta meta)
        {
            if (graph == null) return UiText.Get(UiTextIds.UI_GAMEPLAY_1246);
            var outgoing = graph.GetOutgoingPortals(sceneId);
            if (outgoing.Count == 0) return UiText.Get(UiTextIds.UI_GAMEPLAY_1247);
            int shown = Math.Min(2, outgoing.Count);
            string names = "";
            for (int i = 0; i < shown; ++i)
            {
                if (i > 0) names += " / ";
                names += WorldPortalCatalog.ResolveFriendlyName(outgoing[i].ToSceneId, outgoing[i].ToSceneId.ToString());
            }
            if (outgoing.Count > shown) names = UiText.Format(UiTextIds.UI_GAMEPLAY_1248, names, outgoing.Count);
            return meta != null
                ? UiText.Format(UiTextIds.UI_GAMEPLAY_1249, meta.HopsFromMainCity, names)
                : UiText.Format(UiTextIds.UI_GAMEPLAY_1250, names);
        }
    }
}
