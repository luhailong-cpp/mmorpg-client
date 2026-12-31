using System;
using System.Collections.Generic;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.World.Tianyong;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>地图窗口使用的展示数据；传送目标仍由场景配置编号决定。</summary>
    public sealed class CityTravelDestination
    {
        public uint SceneConfigId;
        public string Name;
        public string Description;
        public string DayResourcePath;
        public string FestivalResourcePath;
        public string FestivalName;
        public bool Available = true;
        public bool OnlineAvailable = true;
        public string DefaultAppearance = "normal";
        public CurrentMapDefinition Map;
        public bool HasFestival => !string.IsNullOrEmpty(FestivalResourcePath);
        public string TexturePath(string appearance) => Map != null
            ? Map.ForAppearance(appearance)?.TexturePath
            : appearance == "normal" ? DayResourcePath : appearance == "spring" ? FestivalResourcePath : null;
    }

    /// <summary>可前往的其他区服；只是展示数据，能不能去由服务端在传送请求里裁决。</summary>
    public sealed class CityTravelZone
    {
        public uint ZoneId;
        public string Name;
    }

    /// <summary>沿用游戏现有纸面窗口，展示整张地图并发出传送或换景意图。</summary>
    public sealed partial class CityTravelWindow
    {
        public event Action<uint, bool> TravelRequested;
        public event Action<uint, string> AppearanceTravelRequested;
        public event Action<uint, uint, string> AppearanceZoneTravelRequested;
        /// <summary>
        /// 选了其他区服时，“前往”发出的是这个事件（区服编号、场景配置编号、节庆景色），不再发
        /// <see cref="TravelRequested"/>：跨区要换连接并重新登录，走的是另一条请求，两者不能混用。
        /// </summary>
        public event Action<uint, uint, bool> ZoneTravelRequested;
        public event Action TideQuickTravelRequested;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public uint SelectedSceneConfigId => _selected?.SceneConfigId ?? 0;
        public bool SelectedFestival => _festival;
        public string SelectedAppearance => _appearance;
        public bool TravelEnabled => _travel.interactable;
        public int CurrentPageIndex => _pageIndex;
        public int TotalPages => Math.Max(1, (_onlineDestinations.Count + DestinationsPerPage - 1) / DestinationsPerPage);
        /// <summary>零表示留在本区（默认）。</summary>
        public uint SelectedZoneId => SelectedZone?.ZoneId ?? 0;

        public const int DestinationColumns = 5;
        public const int DestinationRows = 4;
        public const int DestinationsPerPage = DestinationColumns * DestinationRows;

        private readonly RectTransform _root, _destinationList, _destinationContent, _travelPanel;
        private readonly RawImage _preview;
        private readonly AspectRatioFitter _previewAspect;
        private readonly TMP_Text _name, _description, _current, _status, _appearanceHint, _travelLabel, _pageLabel;
        private readonly Button _day, _festivalButton, _travel, _autoWalk, _zoneButton, _prevPageButton, _nextPageButton;
        private readonly Button _onlineTab;
        private readonly TMP_Text _festivalLabel, _zoneLabel;
        private readonly List<Button> _appearanceButtons = new();
        private static readonly string[] AppearanceIds = { "normal", "spring", "lantern", "mid-autumn" };
        private string _appearance = "normal", _currentAppearance = "normal";
        private IReadOnlyList<CityTravelZone> _zones;
        private int _zoneIndex = -1; // 负一表示本区；其余是 _zones 的下标
        private const float DestinationGridWidth = 922f;
        private const float DestinationGridHeight = 262f;
        private const float DestinationButtonWidth = 176f;
        private const float DestinationButtonHeight = 58f;
        private const float DestinationColumnStep = 186f;
        private const float DestinationRowStep = 68f;
        private readonly Dictionary<CityTravelDestination, Button> _destinationButtons = new();
        private IReadOnlyList<CityTravelDestination> _destinations;
        private IReadOnlyList<CityTravelDestination> _onlineDestinations = Array.Empty<CityTravelDestination>();
        private CityTravelDestination _selected;
        private WorldMapOverviewSnapshot _overview;
        private uint _currentScene;
        private int _pageIndex;
        private bool _festival, _busy;

        public CityTravelWindow(UnityEngine.Transform parent)
        {
            _root=QdaoUguiFactory.CreateStretch("CityTravelWindow",parent,Vector4.zero);_root.gameObject.SetActive(false);
            var shade=_root.gameObject.AddComponent<Image>();shade.color=new Color(.025f,.10f,.08f,.68f);shade.raycastTarget=true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame=QdaoUguiFactory.CreateCenteredRect("CityTravelFrame",_root,2560,1080);
            Tweening.UiInteractiveFeedback.AttachPopupReveal(frame);
            var worldMapSprite = Resources.Load<Sprite>(WorldMapV3ResourceRoot + "world_map_9cities_v3")
                ?? Resources.Load<Sprite>(WorldMapResourceRoot + "world_map_52_regions")
                ?? QdaoUguiTheme.RequireSprite(FidelityResourceRoot + "world_skin");
            QdaoUguiFactory.CreateImage("ApprovedWorldMap",frame,0,0,2560,1080,worldMapSprite);
            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                var close = QdaoUguiFactory.CreateArtButton("CloseCityTravel", frame, 2430, 12, 104, 108, closeSp, out var cImg);
                cImg.preserveAspect = true;
                close.onClick.AddListener(Hide);
            }
            else
            {
                var close=QdaoUguiFactory.CreateHitButton("CloseCityTravel",frame,2435,12,93,93);close.onClick.AddListener(Hide);
            }
            _current=Text(frame,"",116,984,344,40,26,Ink);_current.name="CityTravelCurrent";
            var travelEntry=QdaoUguiFactory.CreateHitButton("OpenCityTravelOptions",frame,60,970,420,76);
            travelEntry.onClick.AddListener(()=>OpenOptions());
            var trials=QdaoUguiFactory.CreateHitButton("WorldMapTrials",frame,1895,960,305,80);
            var realms=QdaoUguiFactory.CreateHitButton("WorldMapSecretRealms",frame,2218,960,304,80);
            trials.onClick.AddListener(()=>OpenOptions(UiText.Get(UiTextIds.UI_GAMEPLAY_0287)));
            realms.onClick.AddListener(()=>OpenOptions(UiText.Get(UiTextIds.UI_GAMEPLAY_0288)));
            BuildWorldMapOverlay(frame);
            BuildWorldRegionModules(frame);

            _travelPanel = QdaoUguiFactory.CreateRect("WorldTravelOptions", frame, 478, 480, 1400, 560);
            WorldMapImage("TravelOptionsPaper", _travelPanel, 0, 0, 1400, 560,
                "world_map_paper_panel").raycastTarget = true;
            _onlineTab = WorldMapButton("WorldMapTravelTab", UiText.Get(UiTextIds.UI_GAMEPLAY_0289), _travelPanel, 32, 12, 190, 54,
                "drawer_tab_active", Cream, 29, () => { });
            _prevPageButton = FidelityButton(_travelPanel, UiText.Get(UiTextIds.UI_CORELOOP_0296), 446, 14, 136, 50,
                () => SetPage(_pageIndex - 1), 24);
            _prevPageButton.name = "TravelDestinationsPrevPage";
            _pageLabel = Text(_travelPanel, "", 590, 14, 188, 50, 24, Ink, alignment: TextAlignmentOptions.Center);
            _pageLabel.name = "TravelDestinationsPageLabel";
            _nextPageButton = FidelityButton(_travelPanel, UiText.Get(UiTextIds.UI_CORELOOP_0297), 786, 14, 136, 50,
                () => SetPage(_pageIndex + 1), 24);
            _nextPageButton.name = "TravelDestinationsNextPage";
            var dismiss = FidelityButton(_travelPanel, UiText.Get(UiTextIds.UI_BATTLE_0139), 1215, 14, 154, 50,
                () => _travelPanel.gameObject.SetActive(false), 24);
            dismiss.name = "CloseCityTravelOptions";
            _destinationList = QdaoUguiFactory.CreateRect("Destinations", _travelPanel, 446, 76, DestinationGridWidth, DestinationGridHeight);
            _destinationContent = QdaoUguiFactory.CreateRect("DestinationItems", _destinationList, 0, 0, DestinationGridWidth, DestinationGridHeight);

            QdaoRefreshArt.Panel("MapPreviewPaper", _travelPanel, 32, 76, 390, 432);
            var previewArea = QdaoUguiFactory.CreateRect("MapPreviewArea", _travelPanel, 40, 84, 374, 416);
            var previewRect = QdaoUguiFactory.CreateStretch("SelectedMapPreview", previewArea, Vector4.zero);
            _preview = previewRect.gameObject.AddComponent<RawImage>();
            _preview.raycastTarget = false;
            _previewAspect = previewRect.gameObject.AddComponent<AspectRatioFitter>();
            _previewAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _name=Text(_travelPanel,"",446,348,922,38,28,Ink);_name.name="SelectedDestinationName";
            _description=Text(_travelPanel,"",446,388,922,30,23,Ink);_description.name="SelectedDestinationDescription";_description.overflowMode=TextOverflowModes.Ellipsis;
            _appearanceHint=Text(_travelPanel,"",446,422,922,28,21,Muted);_appearanceHint.name="DestinationAppearanceHint";
            _status=Text(_travelPanel,"",446,516,922,26,21,Ink);_status.name="CityTravelStatus";
            _day=FidelityButton(_travelPanel,UiText.Get(UiTextIds.UI_GAMEPLAY_0290),446,458,94,46,()=>SelectFestival(false),25);_day.name="DayAppearance";
            _festivalButton=FidelityButton(_travelPanel,UiText.Get(UiTextIds.UI_GAMEPLAY_0291),548,458,94,46,()=>SelectFestival(true),25);_festivalButton.name="FestivalAppearance";
            _festivalLabel=_festivalButton.GetComponentInChildren<TMP_Text>();
            _appearanceButtons.Add(_day);_appearanceButtons.Add(_festivalButton);
            _appearanceButtons.Add(FidelityButton(_travelPanel,UiText.Get(UiTextIds.UI_GAMEPLAY_0292),650,458,94,46,()=>SelectAppearance("lantern"),25));
            _appearanceButtons.Add(FidelityButton(_travelPanel,UiText.Get(UiTextIds.UI_GAMEPLAY_0293),752,458,94,46,()=>SelectAppearance("mid-autumn"),25));
            _zoneButton=FidelityButton(_travelPanel,UiText.Get(UiTextIds.UI_GAMEPLAY_0294),854,458,150,46,CycleZone,25);_zoneButton.name="TravelZoneCycle";
            _zoneLabel=_zoneButton.GetComponentInChildren<TMP_Text>();_zoneLabel.overflowMode=TextOverflowModes.Ellipsis;_zoneButton.gameObject.SetActive(false);
            _autoWalk = FidelityButton(_travelPanel, UiText.Get(UiTextIds.UI_GAMEPLAY_1234), 978, 456, 134, 50, () =>
            {
                if (_selected == null || !_selected.Available || !_selected.OnlineAvailable || _busy) return;
                if (_selected.SceneConfigId == _currentScene) return;
                CrossMapAutoNavigateRequested?.Invoke(_selected.SceneConfigId);
            }, 22);
            _autoWalk.name = "AutoNavigateToSelectedCity";
            _travel=WorldMapButton("TravelToSelectedCity", UiText.Get(UiTextIds.UI_GAMEPLAY_0295), _travelPanel, 1120, 454, 248, 54,
                "drawer_tab_active", Cream, 25, TriggerSelectedCityTravel);
            _travelLabel=_travel.GetComponentInChildren<TMP_Text>();
            _travelPanel.gameObject.SetActive(false);
        }

        private void TriggerSelectedCityTravel()
        {
            if (_selected == null || !_selected.Available || !CanTravelToSelected()) return;
            var zone = SelectedZone;
            if (zone != null)
            {
                if (AppearanceZoneTravelRequested != null) AppearanceZoneTravelRequested(zone.ZoneId, _selected.SceneConfigId, _appearance);
                else if (_appearance == "normal" || _appearance == "spring") ZoneTravelRequested?.Invoke(zone.ZoneId, _selected.SceneConfigId, _festival);
            }
            else if (AppearanceTravelRequested != null) AppearanceTravelRequested(_selected.SceneConfigId, _appearance);
            else if (_appearance == "normal" || _appearance == "spring") TravelRequested?.Invoke(_selected.SceneConfigId, _festival);
        }

        private bool CanTravelToSelected()
        {
            if (_busy || _selected == null || !_selected.Available || !_selected.OnlineAvailable) return false;
            bool sameScene = _selected.SceneConfigId == _currentScene;
            bool crossZone = SelectedZone != null;
            return crossZone || !sameScene ||
                (!string.IsNullOrEmpty(_selected.TexturePath(_currentAppearance)) && _appearance != _currentAppearance);
        }

        private static Texture2D ResolvePreviewTexture(CityTravelDestination destination, string appearance)
        {
            if (destination == null) return null;
            string app = string.IsNullOrEmpty(appearance) ? "spring" : appearance;
            if (!string.IsNullOrEmpty(destination.Map?.Plan2SceneSha256))
            {
                if (!CurrentMapPlan2Scene.TryResolveTier(destination.Map.Key, out _, out var prefix, out _, destination.Map))
                    return null;
                return Resources.Load<Texture2D>(prefix + "plates/overview_4k");
            }
            var v3 = Resources.Load<Texture2D>(WorldMapV3ResourceRoot + "previews/preview_" + destination.SceneConfigId + "_" + app);
            if (v3 != null) return v3;
            if (!string.Equals(app, "spring", StringComparison.Ordinal))
            {
                var v3Spring = Resources.Load<Texture2D>(WorldMapV3ResourceRoot + "previews/preview_" + destination.SceneConfigId + "_spring");
                if (v3Spring != null) return v3Spring;
            }
            string path = destination.TexturePath(app);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<Texture2D>(path);
        }

        private void OpenOptions(string message=null)
        {
            CloseRegionPanel();
            _travelPanel.gameObject.SetActive(true);
            if(!string.IsNullOrEmpty(message))_status.text=message;
        }

        public void SetDestinations(IReadOnlyList<CityTravelDestination> destinations)
        {
            _destinations = destinations;
            _onlineDestinations = CityTravelUiRoot.FilterOnlineDestinations(destinations);
            _destinationButtons.Clear();
            Clear(_destinationContent);
            if (destinations != null)
            {
                foreach (var destination in destinations)
                {
                    if (destination == null) continue;
                    var button = FidelityButton(_destinationContent, ResolveWorldMapName(destination.SceneConfigId),
                        0, 0, DestinationButtonWidth, DestinationButtonHeight, () => Select(destination), 24);
                    button.name = "CityDestination_" + destination.SceneConfigId;
                    var label = button.GetComponentInChildren<TMP_Text>();
                    if (label != null) label.overflowMode = TextOverflowModes.Ellipsis;
                    _destinationButtons.Add(destination, button);
                }
            }

            _selected = null;
            _pageIndex = 0;
            ReflowDestinationButtons();
            if (_onlineDestinations.Count > 0) Select(_onlineDestinations[0]);
            else Refresh();
        }

        public void SetPage(int pageIndex)
        {
            if (_busy) return;
            int clamped = Mathf.Clamp(pageIndex, 0, TotalPages - 1);
            if (clamped == _pageIndex) return;
            _pageIndex = clamped;
            ReflowDestinationButtons();
            Refresh();
        }

        public void SetOverview(WorldMapOverviewSnapshot overview, float overviewAgeSeconds = 0f)
        {
            _overview = overview;
            _overviewAgeSeconds = overviewAgeSeconds;
            Refresh();
        }

        /// <summary>
        /// 设置可前往的其他区服（不含当前所在区）。每次设置都回到“本区”：
        /// 跨区要重新连接，不能让上一次的选择留到下一次打开，一次随手的“前往”就把人送去别的区。
        /// 传送途中忽略调用，避免按钮文案在“正在传送”时变来变去。
        /// </summary>
        public void SetZones(IReadOnlyList<CityTravelZone> zones)
        {
            if (_busy) return;
            _zones = zones;
            _zoneIndex = -1;
            _zoneButton.gameObject.SetActive(zones != null && zones.Count > 0);
            Refresh();
        }

        private CityTravelZone SelectedZone
            => _zones != null && _zoneIndex >= 0 && _zoneIndex < _zones.Count ? _zones[_zoneIndex] : null;

        private void CycleZone()
        {
            if (_busy || _zones == null || _zones.Count == 0) return;
            // 本区 → 各区服依次 → 回到本区
            _zoneIndex = _zoneIndex + 1 >= _zones.Count ? -1 : _zoneIndex + 1;
            Refresh();
        }

        public void Show(uint currentScene, bool currentFestival)
            => Show(currentScene,currentFestival ? "spring" : "normal");

        public void Show(uint currentScene, string currentAppearance)
        {
            SetState(currentScene, currentAppearance, _busy, "");
            if (!_busy)
            {
                ReflowDestinationButtons();
                var destination = FindDestination(_onlineDestinations, currentScene);
                if (destination != null) Select(destination);
                else if (_onlineDestinations.Count > 0) Select(_onlineDestinations[0]);
                else
                {
                    _selected = null;
                    Refresh();
                }
            }
            CloseRegionPanel();
            _travelPanel.gameObject.SetActive(_isPortraitLayout);
            _root.gameObject.SetActive(true);
            if (_isPortraitLayout) ReflowDestinationButtonsForOrientation();
        }

        public void Hide()
        {
            CloseRegionPanel();
            if (_root != null) _root.gameObject.SetActive(false);
        }

        public void SetState(uint currentScene, bool currentFestival, bool busy, string status)
            => SetState(currentScene,currentFestival ? "spring" : "normal",busy,status);

        public void SetState(uint currentScene, string currentAppearance, bool busy, string status)
        {
            _currentScene = currentScene;
            _currentAppearance = currentAppearance;
            _busy = busy;
            _status.text = status ?? "";
            var current = FindDestination(_destinations, currentScene);
            string currentName = current != null
                ? ResolveWorldMapName(currentScene)
                : UiText.Get(UiTextIds.UI_GAMEPLAY_0296);
            _current.text = UiText.Format(UiTextIds.UI_GAMEPLAY_1235, currentName);
            if ((busy || !string.IsNullOrEmpty(status)) && !IsCityPreviewVisible)
                _travelPanel.gameObject.SetActive(true);
            Refresh();
        }

        private void Select(CityTravelDestination destination)
        {
            if (_busy || destination == null || !destination.Available || !destination.OnlineAvailable) return;
            _selected = destination;
            EnsureDestinationPageVisible(destination);
            _appearance = destination.SceneConfigId == _currentScene && destination.TexturePath(_currentAppearance) != null
                ? _currentAppearance : destination.DefaultAppearance;
            _festival = _appearance != "normal";
            Refresh();
        }

        private void SelectFestival(bool festival)
            => SelectAppearance(festival ? "spring" : "normal");

        private void SelectAppearance(string appearance)
        {
            if (_busy || _selected == null || string.IsNullOrEmpty(_selected.TexturePath(appearance))) return;
            _appearance = appearance;
            _festival = appearance != "normal";
            Refresh();
        }

        private void Refresh()
        {
            RefreshTideBanner(_overviewAgeSeconds);
            RefreshWorldMapPins();
            RefreshRegionModulePins();
            _onlineTab.interactable = !_busy;
            RefreshDestinationPagination();
            foreach (var entry in _destinationButtons)
            {
                SetTab(entry.Value, entry.Key == _selected);
                entry.Value.interactable = !_busy && entry.Key.Available && entry.Key.OnlineAvailable;
            }
            if (_selected == null)
            {
                _name.text = UiText.Get(UiTextIds.UI_GAMEPLAY_0297);
                _description.text = "";
                _appearanceHint.text = "";
                _preview.texture = null;
                _preview.gameObject.SetActive(false);
                foreach (var button in _appearanceButtons) button.gameObject.SetActive(false);
                _zoneButton.gameObject.SetActive(false);
                _travel.interactable = false;
                _travelLabel.text = UiText.Get(UiTextIds.UI_GAMEPLAY_0298);
                return;
            }

            string selectedName = ResolveWorldMapName(_selected.SceneConfigId);
            string badges = WorldMapOverviewModels.FormatDestinationBadges(_overview, _selected.SceneConfigId);
            _name.text = string.IsNullOrEmpty(badges) ? selectedName : selectedName + "  [" + badges + "]";
            string habitatSummary = _selected.OnlineAvailable
                ? WorldMapOverviewModels.FormatDrawerHabitatSummary(
                    _overview, _selected.SceneConfigId, WorldMapOverviewModels.EstimateServerNowMs(_overview, _overviewAgeSeconds))
                : "";
            _description.text = string.IsNullOrEmpty(habitatSummary)
                ? _selected.Description
                : string.IsNullOrEmpty(_selected.Description)
                    ? habitatSummary
                    : _selected.Description + " · " + habitatSummary;
            _preview.texture = ResolvePreviewTexture(_selected, _appearance);
            _preview.gameObject.SetActive(_preview.texture != null);
            if (_preview.texture != null) _previewAspect.aspectRatio = (float)_preview.texture.width / _preview.texture.height;
            for(int i=0;i<AppearanceIds.Length;i++)
            {
                bool delivered=!string.IsNullOrEmpty(_selected.TexturePath(AppearanceIds[i]));
                _appearanceButtons[i].gameObject.SetActive(delivered);
                _appearanceButtons[i].interactable=!_busy;
                SetTab(_appearanceButtons[i],_appearance==AppearanceIds[i]);
            }
            _festivalLabel.text = _selected.FestivalName ?? UiText.Get(UiTextIds.UI_GAMEPLAY_0299);
            bool sameScene = _selected.SceneConfigId == _currentScene;
            // 跨区时“同一张地图”不再等于“原地换景”：别的区服的同名地图是另一处地方，必须能前往。
            var zone = SelectedZone;
            bool crossZone = zone != null;
            _zoneLabel.text = crossZone ? zone.Name : UiText.Get(UiTextIds.UI_GAMEPLAY_0294);
            SetTab(_zoneButton, crossZone);
            _zoneButton.interactable = !_busy && _selected.OnlineAvailable;
            _zoneButton.gameObject.SetActive(_selected.OnlineAvailable && _zones != null && _zones.Count > 0);
            string overviewHint = _selected.OnlineAvailable && !crossZone
                ? WorldMapOverviewModels.FormatDestinationHint(_overview, _selected.SceneConfigId) : "";
            string baseHint = crossZone
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0300)
                : _selected.HasFestival
                    ? sameScene ? UiText.Get(UiTextIds.UI_GAMEPLAY_0301) : UiText.Get(UiTextIds.UI_GAMEPLAY_0302)
                    : UiText.Get(UiTextIds.UI_GAMEPLAY_0303);
            _appearanceHint.text = string.IsNullOrEmpty(overviewHint) ? baseHint : overviewHint;
            _travelLabel.text = _busy ? UiText.Get(UiTextIds.GAME_GAMECLIENT_0052)
                : crossZone ? UiText.Format(UiTextIds.UI_GAMEPLAY_1251, zone.Name + " · " + selectedName)
                : sameScene ? (_selected.HasFestival ? UiText.Get(UiTextIds.UI_GAMEPLAY_0304) : UiText.Get(UiTextIds.UI_GAMEPLAY_0305)) : UiText.Format(UiTextIds.UI_GAMEPLAY_1251, selectedName);
            _travel.interactable = CanTravelToSelected();
            if (_autoWalk != null)
            {
                _autoWalk.gameObject.SetActive(!crossZone && _selected.OnlineAvailable);
                _autoWalk.interactable = !_busy && _selected.Available && _selected.OnlineAvailable && !sameScene;
            }
            RefreshCityPreviewPanel();
        }

        private const string FidelityResourceRoot="UI/Ugui/WorldMapOriginal/Fidelity20261016/";
        private static Button FidelityButton(UnityEngine.Transform parent,string value,float x,float y,float w,float h,Action click,float size)
        {
            var button=QdaoRefreshArt.Button(value,parent,x,y,w,h,"tab_normal",out var image);
            button.navigation=new Navigation{mode=Navigation.Mode.Automatic};button.onClick.AddListener(()=>click?.Invoke());
            ShrinkToFit(Text(button.transform,value,12,0,w-24,h,size,Ink,alignment:TextAlignmentOptions.Center));return button;
        }

        /// <summary>牌匾和按钮按汉字定宽；英文地名放不下时缩字而不是截断，否则「轩辕坟一、二、三层」截完都一样。</summary>
        private static void ShrinkToFit(TMP_Text label)
        {
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = 12f;
            label.enableAutoSizing = true;
        }

        private static void SetTab(Button button,bool selected)
        {
            var image=button.targetGraphic as Image;
            if(image!=null&&image.sprite!=null)image.color=selected?new Color(1f,.94f,.75f):Color.white;
            var label=button.GetComponentInChildren<TMP_Text>();if(label!=null)label.color=button.name=="DayAppearance"||button.name=="FestivalAppearance"?(selected?Ink:Muted):Ink;
        }
    }
}
