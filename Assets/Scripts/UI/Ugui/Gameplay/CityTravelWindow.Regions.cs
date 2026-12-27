using System;
using System.Collections.Generic;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 点击世界总地图上任意小城市不规则按钮后弹出的高清「地图预览图」详情弹窗：
    /// 左侧大尺寸全景地图预览图 + 景致实时切换，右侧城市介绍、栖息地生态、直连邻城快捷预览跳转、一键前往与自动寻路。
    /// </summary>
    public sealed partial class CityTravelWindow
    {
        public event Action<uint> CrossMapAutoNavigateRequested;

        public string ActiveRegionId => _activeRegion?.Id ?? "";
        public bool IsRegionPanelVisible => IsCityPreviewVisible;
        public bool IsCityPreviewVisible => _cityPreviewBackdrop != null && _cityPreviewBackdrop.gameObject.activeSelf;
        public uint PreviewSceneConfigId => IsCityPreviewVisible ? (_selected?.SceneConfigId ?? 0u) : 0u;

        private RectTransform _cityPreviewBackdrop;
        private RectTransform _cityPreviewPanel;
        private RawImage _cityPreviewImage;
        private AspectRatioFitter _cityPreviewAspect;
        private TMP_Text _cityPreviewTitle;
        private TMP_Text _cityPreviewSubtitle;
        private TMP_Text _cityPreviewBadges;
        private TMP_Text _cityPreviewDescription;
        private TMP_Text _cityPreviewHint;
        private TMP_Text _cityPreviewStatus;
        private TMP_Text _cityPreviewTravelLabel;
        private TMP_Text _cityPreviewZoneLabel;
        private TMP_Text _cityPreviewFestivalLabel;
        private Button _cityPreviewTravelBtn;
        private Button _cityPreviewAutoWalkBtn;
        private Button _cityPreviewZoneBtn;
        private readonly List<Button> _cityPreviewAppearanceButtons = new();
        private RectTransform _cityPreviewNeighborsRoot;
        private uint _renderedNeighborsSceneId;
        private WorldRegionModule _activeRegion;

        private void BuildWorldRegionModules(RectTransform frame)
        {
            // 全屏轻压暗背板（点击地图预览弹窗外空白区自动返回世界总地图）
            _cityPreviewBackdrop = QdaoUguiFactory.CreateRect("WorldMapCityPreviewBackdrop", frame, 0f, 0f, 2560f, 1080f);
            var backdropImg = _cityPreviewBackdrop.gameObject.AddComponent<Image>();
            backdropImg.color = new Color(0.02f, 0.08f, 0.07f, 0.66f);
            backdropImg.raycastTarget = true;
            var backdropBtn = _cityPreviewBackdrop.gameObject.AddComponent<Button>();
            backdropBtn.targetGraphic = backdropImg;
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(CloseCityPreview);

            // 居中高清地图预览大弹窗（1960 x 840）
            const float panelW = 1960f;
            const float panelH = 840f;
            _cityPreviewPanel = QdaoUguiFactory.CreateRect("WorldMapCityPreviewPanel", _cityPreviewBackdrop,
                (2560f - panelW) * 0.5f, (1080f - panelH) * 0.5f, panelW, panelH);
            var paper = WorldMapImage("CityPreviewPaper", _cityPreviewPanel, 0f, 0f, panelW, panelH, "world_map_paper_panel");
            paper.raycastTarget = true;

            // 左侧：超大高清地图预览视窗（1276 x 764）
            const float mapX = 36f;
            const float mapY = 38f;
            const float mapW = 1276f;
            const float mapH = 764f;
            QdaoRefreshArt.Panel("CityPreviewFrame", _cityPreviewPanel, mapX, mapY, mapW, mapH);
            var viewport = QdaoUguiFactory.CreateRect("CityPreviewViewport", _cityPreviewPanel,
                mapX + 10f, mapY + 10f, mapW - 20f, mapH - 20f);
            var viewportBg = viewport.gameObject.AddComponent<Image>();
            viewportBg.color = new Color(0.07f, 0.13f, 0.12f, 0.94f);
            viewportBg.raycastTarget = false;

            var imgRect = QdaoUguiFactory.CreateStretch("CityPreviewImage", viewport, Vector4.zero);
            _cityPreviewImage = imgRect.gameObject.AddComponent<RawImage>();
            _cityPreviewImage.raycastTarget = false;
            _cityPreviewAspect = imgRect.gameObject.AddComponent<AspectRatioFitter>();
            _cityPreviewAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            // 预览图左上角：城市名 & 分区浮带
            var headerRibbon = QdaoUguiFactory.CreateRect("CityPreviewHeaderRibbon", viewport, 18f, 16f, 540f, 68f);
            var headerBg = headerRibbon.gameObject.AddComponent<Image>();
            headerBg.color = new Color(0.05f, 0.14f, 0.12f, 0.78f);
            headerBg.raycastTarget = false;
            _cityPreviewTitle = Text(headerRibbon, "", 20f, 4f, 500f, 36f, 30f, Cream);
            _cityPreviewTitle.name = "CityPreviewTitle";
            _cityPreviewTitle.overflowMode = TextOverflowModes.Ellipsis;
            _cityPreviewTitle.raycastTarget = false;
            _cityPreviewSubtitle = Text(headerRibbon, "", 20f, 38f, 500f, 26f, 19f, Gold);
            _cityPreviewSubtitle.name = "CityPreviewSubtitle";
            _cityPreviewSubtitle.overflowMode = TextOverflowModes.Ellipsis;
            _cityPreviewSubtitle.raycastTarget = false;

            // 预览图右上角：实时态势徽章浮带
            var badgeRibbon = QdaoUguiFactory.CreateRect("CityPreviewBadgeRibbon", viewport, mapW - 20f - 460f - 18f, 16f, 460f, 42f);
            var badgeBg = badgeRibbon.gameObject.AddComponent<Image>();
            badgeBg.color = new Color(0.06f, 0.16f, 0.13f, 0.76f);
            badgeBg.raycastTarget = false;
            _cityPreviewBadges = Text(badgeRibbon, "", 14f, 4f, 432f, 34f, 20f, Cream,
                alignment: TextAlignmentOptions.MidlineRight);
            _cityPreviewBadges.name = "CityPreviewBadges";
            _cityPreviewBadges.overflowMode = TextOverflowModes.Ellipsis;
            _cityPreviewBadges.raycastTarget = false;

            // 右侧：城市详情、连通邻城、景致切换与行动按钮（x = 1336, w = 588）
            const float sideX = 1336f;
            const float sideW = 588f;

            var allListBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0289),
                sideX, 38f, 206f, 52f, () =>
                {
                    CloseCityPreview();
                    OpenOptions();
                }, 23f);
            allListBtn.name = "CityPreviewOpenAll";

            var closeBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_1237),
                sideX + sideW - 196f, 38f, 196f, 52f, CloseCityPreview, 24f);
            closeBtn.name = "CloseCityPreview";

            // 简介与生态面板
            QdaoRefreshArt.Panel("CityPreviewInfoBox", _cityPreviewPanel, sideX, 108f, sideW, 206f);
            _cityPreviewDescription = Text(_cityPreviewPanel, "", sideX + 20f, 122f, sideW - 40f, 122f, 22f, Ink);
            _cityPreviewDescription.name = "CityPreviewDescription";
            _cityPreviewDescription.textWrappingMode = TextWrappingModes.Normal;
            _cityPreviewDescription.overflowMode = TextOverflowModes.Ellipsis;

            _cityPreviewHint = Text(_cityPreviewPanel, "", sideX + 20f, 250f, sideW - 40f, 52f, 19f, Muted);
            _cityPreviewHint.name = "CityPreviewHint";
            _cityPreviewHint.textWrappingMode = TextWrappingModes.Normal;
            _cityPreviewHint.overflowMode = TextOverflowModes.Ellipsis;

            // 直连邻城快捷预览跳转区
            QdaoRefreshArt.Panel("CityPreviewNeighborsBox", _cityPreviewPanel, sideX, 330f, sideW, 208f);
            var neighborsHeading = Text(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_1253), sideX + 20f, 342f, sideW - 40f, 32f, 21f, Ink);
            neighborsHeading.name = "CityPreviewNeighborsHeading";
            _cityPreviewNeighborsRoot = QdaoUguiFactory.CreateRect("CityPreviewNeighborsRoot", _cityPreviewPanel,
                sideX + 18f, 382f, sideW - 36f, 146f);

            // 景致与跨区切换栏
            const float appY = 558f;
            var dayBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0290), sideX, appY, 102f, 48f, () => SelectFestival(false), 23f);
            dayBtn.name = "CityPreviewDayAppearance";
            var springBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0291), sideX + 110f, appY, 102f, 48f, () => SelectFestival(true), 23f);
            springBtn.name = "CityPreviewFestivalAppearance";
            _cityPreviewFestivalLabel = springBtn.GetComponentInChildren<TMP_Text>();
            var lanternBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0292), sideX + 220f, appY, 102f, 48f, () => SelectAppearance("lantern"), 23f);
            lanternBtn.name = "CityPreviewLanternAppearance";
            var autumnBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0293), sideX + 330f, appY, 102f, 48f, () => SelectAppearance("mid-autumn"), 23f);
            autumnBtn.name = "CityPreviewMidAutumnAppearance";
            _cityPreviewAppearanceButtons.Clear();
            _cityPreviewAppearanceButtons.Add(dayBtn);
            _cityPreviewAppearanceButtons.Add(springBtn);
            _cityPreviewAppearanceButtons.Add(lanternBtn);
            _cityPreviewAppearanceButtons.Add(autumnBtn);

            _cityPreviewZoneBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_0294),
                sideX + 440f, appY, 148f, 48f, CycleZone, 22f);
            _cityPreviewZoneBtn.name = "CityPreviewZoneCycle";
            _cityPreviewZoneLabel = _cityPreviewZoneBtn.GetComponentInChildren<TMP_Text>();
            _cityPreviewZoneLabel.overflowMode = TextOverflowModes.Ellipsis;
            _cityPreviewZoneBtn.gameObject.SetActive(false);

            // 主操作双钮：前往 + 自动寻路前往
            _cityPreviewTravelBtn = WorldMapButton("CityPreviewTravelBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0295),
                _cityPreviewPanel, sideX, 626f, sideW, 66f, "drawer_tab_active", Cream, 28f, TriggerSelectedCityTravel);
            _cityPreviewTravelLabel = _cityPreviewTravelBtn.GetComponentInChildren<TMP_Text>();

            _cityPreviewAutoWalkBtn = FidelityButton(_cityPreviewPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_1234),
                sideX, 706f, sideW, 54f, () =>
                {
                    if (_selected == null || !_selected.Available || !_selected.OnlineAvailable || _busy) return;
                    if (_selected.SceneConfigId == _currentScene) return;
                    uint targetId = _selected.SceneConfigId;
                    CloseCityPreview();
                    CrossMapAutoNavigateRequested?.Invoke(targetId);
                }, 24f);
            _cityPreviewAutoWalkBtn.name = "CityPreviewAutoWalkBtn";

            _cityPreviewStatus = Text(_cityPreviewPanel, "", sideX, 768f, sideW, 34f, 20f, Ink,
                alignment: TextAlignmentOptions.Center);
            _cityPreviewStatus.name = "CityPreviewStatus";
            _cityPreviewStatus.overflowMode = TextOverflowModes.Ellipsis;

            _cityPreviewBackdrop.gameObject.SetActive(false);
        }

        public void OpenCityPreview(uint sceneConfigId)
        {
            var dest = FindDestination(_onlineDestinations, sceneConfigId) ?? FindDestination(_destinations, sceneConfigId);
            if (dest == null) return;
            Select(dest);
            OpenCityPreview(dest);
        }

        private void OpenCityPreview(CityTravelDestination destination)
        {
            if (_cityPreviewBackdrop == null || destination == null) return;
            _travelPanel.gameObject.SetActive(false);
            _activeRegion = ResolveRegionForScene(destination.SceneConfigId);
            _cityPreviewBackdrop.gameObject.SetActive(true);
            RefreshCityPreviewPanel();
        }

        public void CloseCityPreview()
        {
            _activeRegion = null;
            if (_cityPreviewBackdrop != null) _cityPreviewBackdrop.gameObject.SetActive(false);
        }

        /// <summary>兼容旧接口：按地理模块编号打开该模块下首张在线小城市的地图预览图。</summary>
        public void OpenRegionPanel(string regionId)
        {
            var graph = WorldPortalCatalog.Graph;
            if (graph?.Regions == null) return;
            for (int i = 0; i < graph.Regions.Count; ++i)
            {
                var region = graph.Regions[i];
                if (region == null || !string.Equals(region.Id, regionId, StringComparison.Ordinal)) continue;
                _activeRegion = region;
                for (int j = 0; j < region.SceneIds.Count; ++j)
                {
                    var dest = FindDestination(_onlineDestinations, region.SceneIds[j]);
                    if (dest == null) continue;
                    Select(dest);
                    OpenCityPreview(dest);
                    return;
                }
                return;
            }
        }

        public void CloseRegionPanel() => CloseCityPreview();

        private void RefreshRegionModulePins()
        {
            // 新版世界总地图改为 9 座小城市独立不规则按钮，不再叠加旧版大矩形区域块。
        }

        private void RefreshCityPreviewPanel()
        {
            if (_cityPreviewBackdrop == null || !_cityPreviewBackdrop.gameObject.activeSelf) return;
            if (_selected == null)
            {
                CloseCityPreview();
                return;
            }

            uint sceneId = _selected.SceneConfigId;
            string cityName = ResolveWorldMapName(sceneId);
            bool sameScene = sceneId == _currentScene;
            _cityPreviewTitle.text = sameScene ? UiText.Format(UiTextIds.UI_GAMEPLAY_1241, cityName) : cityName;

            var graph = WorldPortalCatalog.Graph;
            var meta = graph?.FindSceneMeta(sceneId);
            var region = ResolveRegionForScene(sceneId);
            string regionText = region != null ? WorldPortalCatalog.ResolveRegionName(region) : "";
            string hopText = meta != null && meta.HopsFromMainCity > 0
                ? UiText.Format(UiTextIds.UI_GAMEPLAY_1254, meta.HopsFromMainCity)
                : (sceneId == 1u ? UiText.Get(UiTextIds.UI_GAMEPLAY_1255) : "");
            _cityPreviewSubtitle.text = !string.IsNullOrEmpty(regionText) && !string.IsNullOrEmpty(hopText)
                ? regionText + " · " + hopText
                : (!string.IsNullOrEmpty(regionText) ? regionText : hopText);

            string badges = WorldMapOverviewModels.FormatDestinationBadges(_overview, sceneId);
            bool hasBadges = !string.IsNullOrEmpty(badges);
            _cityPreviewBadges.transform.parent.gameObject.SetActive(hasBadges);
            _cityPreviewBadges.text = badges;

            _cityPreviewImage.texture = ResolvePreviewTexture(_selected, _appearance);
            _cityPreviewImage.gameObject.SetActive(_cityPreviewImage.texture != null);
            if (_cityPreviewImage.texture != null)
                _cityPreviewAspect.aspectRatio = (float)_cityPreviewImage.texture.width / _cityPreviewImage.texture.height;

            string habitatSummary = _selected.OnlineAvailable
                ? WorldMapOverviewModels.FormatDrawerHabitatSummary(
                    _overview, sceneId, WorldMapOverviewModels.EstimateServerNowMs(_overview, _overviewAgeSeconds))
                : "";
            _cityPreviewDescription.text = string.IsNullOrEmpty(habitatSummary)
                ? _selected.Description
                : string.IsNullOrEmpty(_selected.Description)
                    ? habitatSummary
                    : _selected.Description + "\n" + habitatSummary;

            var zone = SelectedZone;
            bool crossZone = zone != null;
            string overviewHint = _selected.OnlineAvailable && !crossZone
                ? WorldMapOverviewModels.FormatDestinationHint(_overview, sceneId)
                : "";
            string baseHint = crossZone
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0300)
                : _selected.HasFestival
                    ? (sameScene ? UiText.Get(UiTextIds.UI_GAMEPLAY_0301) : UiText.Get(UiTextIds.UI_GAMEPLAY_0302))
                    : UiText.Get(UiTextIds.UI_GAMEPLAY_0303);
            _cityPreviewHint.text = string.IsNullOrEmpty(overviewHint) ? baseHint : overviewHint;
            _cityPreviewStatus.text = _status != null ? _status.text : "";

            // 景致按钮动态排布（只显示已交付的景致，紧凑左对齐）
            float appCursorX = _isPortraitLayout ? 24f : 1336f;
            float appPosY = _isPortraitLayout
                ? (_cityPreviewAppearanceButtons.Count > 0 && _cityPreviewAppearanceButtons[0] != null
                    ? -((RectTransform)_cityPreviewAppearanceButtons[0].transform).anchoredPosition.y
                    : 954f)
                : 558f;
            float appStepX = _isPortraitLayout ? 136f : 110f;
            for (int i = 0; i < AppearanceIds.Length && i < _cityPreviewAppearanceButtons.Count; ++i)
            {
                bool delivered = !string.IsNullOrEmpty(_selected.TexturePath(AppearanceIds[i]));
                var btn = _cityPreviewAppearanceButtons[i];
                btn.gameObject.SetActive(delivered);
                if (!delivered) continue;
                ((RectTransform)btn.transform).anchoredPosition = new Vector2(appCursorX, -appPosY);
                appCursorX += appStepX;
                btn.interactable = !_busy;
                SetTab(btn, _appearance == AppearanceIds[i]);
            }
            if (_cityPreviewFestivalLabel != null)
                _cityPreviewFestivalLabel.text = _selected.FestivalName ?? UiText.Get(UiTextIds.UI_GAMEPLAY_0299);

            _cityPreviewZoneLabel.text = crossZone ? zone.Name : UiText.Get(UiTextIds.UI_GAMEPLAY_0294);
            SetTab(_cityPreviewZoneBtn, crossZone);
            _cityPreviewZoneBtn.interactable = !_busy && _selected.OnlineAvailable;
            _cityPreviewZoneBtn.gameObject.SetActive(_selected.OnlineAvailable && _zones != null && _zones.Count > 0);

            _cityPreviewTravelLabel.text = _busy ? UiText.Get(UiTextIds.GAME_GAMECLIENT_0052)
                : crossZone ? UiText.Format(UiTextIds.UI_GAMEPLAY_1251, zone.Name + " · " + cityName)
                : sameScene ? (_selected.HasFestival ? UiText.Get(UiTextIds.UI_GAMEPLAY_0304) : UiText.Get(UiTextIds.UI_GAMEPLAY_0305))
                : UiText.Format(UiTextIds.UI_GAMEPLAY_1251, cityName);
            _cityPreviewTravelBtn.interactable = CanTravelToSelected();

            _cityPreviewAutoWalkBtn.gameObject.SetActive(!crossZone && _selected.OnlineAvailable);
            _cityPreviewAutoWalkBtn.interactable = !_busy && _selected.Available && _selected.OnlineAvailable && !sameScene;

            RebuildCityPreviewNeighbors(sceneId);
        }

        private void RebuildCityPreviewNeighbors(uint sceneId)
        {
            if (_cityPreviewNeighborsRoot == null) return;
            if (_renderedNeighborsSceneId != sceneId)
            {
                _renderedNeighborsSceneId = sceneId;
                Clear(_cityPreviewNeighborsRoot);
                var graph = WorldPortalCatalog.Graph;
                var outgoing = graph?.GetOutgoingPortals(sceneId);
                if (outgoing == null || outgoing.Count == 0) return;

                var added = new HashSet<uint>();
                const float btnW = 266f;
                const float btnH = 56f;
                const float stepX = 282f;
                const float stepY = 68f;
                int slot = 0;
                for (int i = 0; i < outgoing.Count; ++i)
                {
                    var edge = outgoing[i];
                    if (edge.ToSceneId == 0u || !added.Add(edge.ToSceneId)) continue;
                    var neighborDest = FindDestination(_onlineDestinations, edge.ToSceneId);
                    if (neighborDest == null) continue;

                    int col = slot % 2;
                    int row = slot / 2;
                    if (row >= 2) break;
                    string dir = ExitDirectionLabel(edge.ExitDirection);
                    string targetName = ResolveWorldMapName(edge.ToSceneId);
                    string label = string.IsNullOrEmpty(dir) ? targetName : (dir + " · " + targetName);
                    uint capturedId = edge.ToSceneId;
                    var btn = FidelityButton(_cityPreviewNeighborsRoot, label,
                        col * stepX, row * stepY, btnW, btnH,
                        () => OpenCityPreview(capturedId), 22f);
                    btn.name = "CityPreviewNeighbor_" + capturedId;
                    slot++;
                }
            }

            foreach (var btn in _cityPreviewNeighborsRoot.GetComponentsInChildren<Button>(true))
                btn.interactable = !_busy;
        }

        private static WorldRegionModule ResolveRegionForScene(uint sceneId)
        {
            var regions = WorldPortalCatalog.Graph?.Regions;
            if (regions == null || sceneId == 0u) return null;
            for (int i = 0; i < regions.Count; ++i)
            {
                var r = regions[i];
                if (r?.SceneIds == null) continue;
                for (int j = 0; j < r.SceneIds.Count; ++j)
                    if (r.SceneIds[j] == sceneId) return r;
            }
            return null;
        }

        private static string ExitDirectionLabel(string exitDirection)
        {
            if (string.IsNullOrEmpty(exitDirection)) return "";
            return exitDirection switch
            {
                "North" => UiText.Get(UiTextIds.UI_GAMEPLAY_1256),
                "South" => UiText.Get(UiTextIds.UI_GAMEPLAY_1257),
                "East" => UiText.Get(UiTextIds.UI_GAMEPLAY_1258),
                "West" => UiText.Get(UiTextIds.UI_GAMEPLAY_1259),
                _ => ""
            };
        }
    }
}
