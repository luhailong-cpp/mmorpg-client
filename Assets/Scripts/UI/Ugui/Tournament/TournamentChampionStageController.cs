using Match;
using MmorpgClient.Game.CityNpc;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Localization;
using MmorpgClient.World;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.UI.Ugui.Tournament
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 《群仙问道赛》V2 模块 B · 归元城冠军玉座（纯荣誉展示，没有点击与领取）：
    /// - 不改城里的地图，在出生点旁的广场上摆玉座（champion-pedestal）、冠军队长的形象、牌匾（champion-plaque）和名牌；
    /// - 只在归元城、且服务端下发过已诞生的总冠军时显示；开着赛事界面、进战斗、去别的地图时收起；
    /// - 冠军名单里没有可用的外观（没存快照、形象已下架）时不立人像，只摆玉座、牌匾和名牌，不拿别的形象顶替。
    /// </summary>
    internal sealed class TournamentChampionStageController
    {
        private const string StageRootName = "[TournamentChampionPedestal]";
        // 出生点旁的开阔广场（PaintingWorldRect 内）
        private static readonly Vector3 AnchorOffsetFromSpawn = new Vector3(7.5f, 0f, 5.2f);
        // 城里是正俯视相机，屏幕向上就是世界 +Z：玉座台面中心，也就是人像的落脚点
        private static readonly Vector3 PedestalTop = new Vector3(0f, 0f, 2.12f);
        private const float PlaqueHeight = 3.2f;
        private const float PlaqueHeightAboveFigure = 6.8f;

        private GameObject _worldRoot;
        private Transform _boundMapRoot;
        private Transform _billboard;
        private SpriteRenderer _pedestal;
        private SpriteRenderer _plaque;
        private TextMeshPro _plaqueText;
        private TMP_Text _nameplate;
        private GameObject _figure;
        private string _figureCharacterId;
        private TournamentSeasonView _boundSeason;
        private int _boundTextVersion;

        public void Tick(TournamentOverviewSnapshot overview, bool cityHudAvailable)
        {
            var season = overview?.FindLatestChampionSeason();
            var worldMap = AppBootstrap.Instance != null ? AppBootstrap.Instance.WorldMap : null;
            var mapObject = worldMap != null && worldMap.Map != null ? worldMap.Map.Root : null;
            var camera = worldMap != null ? worldMap.WorldCamera : null;
            if (!cityHudAvailable || season == null || season.ChampionSquadId == 0UL
                || mapObject == null || !mapObject.activeInHierarchy || camera == null
                || worldMap.ActiveSceneConfigId != CityNpcCatalog.GuiyuanCitySceneConfigId)
            {
                if (_worldRoot != null) _worldRoot.SetActive(false);
                return;
            }

            if (_worldRoot == null || _boundMapRoot != mapObject.transform)
            {
                Dispose();
                Build(mapObject.transform, worldMap.CurrentSpawn + AnchorOffsetFromSpawn,
                    MapVisualScalePolicy.ResolveActorVisualScale(worldMap.ActiveSceneConfigId));
            }
            _worldRoot.SetActive(true);

            if (!ReferenceEquals(_boundSeason, season) || _boundTextVersion != UiText.SnapshotVersion)
            {
                _boundSeason = season;
                _boundTextVersion = UiText.SnapshotVersion;
                _plaqueText.text = UiText.Get(UiTextIds.GAME_TOURNAMENT_0098);
                _nameplate.text = TournamentFormatting.FormatChampionNameplate(season);
                ShowFigure(TournamentArtCatalog.ResolveMemberCharacterId(TournamentFormatting.FindChampionCaptain(season)));
            }

            _billboard.rotation = camera.transform.rotation;
            // 前后关系跟城里的人用同一套：走到玉座前面的人挡住它，站到后面的人被它挡住
            int figureOrder = QdaoBoySpriteAnimator.WorldSortingOrder(_worldRoot.transform.position + PedestalTop, camera);
            _pedestal.sortingOrder = figureOrder + QdaoBoySpriteAnimator.ShadowSortingOffset - 1;
            _plaque.sortingOrder = figureOrder + 1;
            _plaqueText.sortingOrder = figureOrder + 2;
        }

        public void Dispose()
        {
            if (_worldRoot != null) UnityEngine.Object.Destroy(_worldRoot);
            _worldRoot = null;
            _boundMapRoot = null;
            _boundSeason = null;
            _figureCharacterId = null;
        }

        private void Build(Transform mapRoot, Vector3 worldPos, float actorScale)
        {
            _boundMapRoot = mapRoot;
            _worldRoot = new GameObject(StageRootName);
            _worldRoot.transform.SetParent(mapRoot, false);
            _worldRoot.transform.position = worldPos;

            _billboard = CreateNode("Billboard", _worldRoot.transform);
            _pedestal = CreateSprite("ChampionPedestal", "v2-b-champion-pedestal", 1.35f, 1.1f);
            _plaque = CreateSprite("ChampionPlaque", "v2-b-champion-plaque", PlaqueHeight, 1.5f);

            // 牌匾的玉面只有整张图的一半宽、三分之一高，写不下整行队名：匾上只写「全服总冠军」，是哪一队由下面的名牌说
            _plaqueText = CreateNode("PlaqueText", _plaque.transform).gameObject.AddComponent<TextMeshPro>();
            _plaqueText.rectTransform.sizeDelta = new Vector2(2.3f, 0.38f);
            _plaqueText.transform.localPosition = new Vector3(0f, -0.03f, -0.05f);
            _plaqueText.enableAutoSizing = true;
            _plaqueText.fontSizeMin = 1f;
            _plaqueText.fontSizeMax = 4f;
            _plaqueText.textWrappingMode = TextWrappingModes.NoWrap;
            _plaqueText.alignment = TextAlignmentOptions.Center;
            _plaqueText.color = TournamentArtCatalog.PrimaryBtnText;
            QdaoUguiTheme.ApplyTypography(_plaqueText, QdaoUiTypographyRole.Primary);

            // 名牌用城里角色通用的那一套，大小、描边、压在人物上面都和别人的名字一样
            var nameplateAnchor = CreateNode("NameplateAnchor", _worldRoot.transform);
            nameplateAnchor.localScale = Vector3.one * actorScale;
            _nameplate = WorldNameplate.Create(nameplateAnchor, string.Empty, WorldNameplate.NpcColor);
            WorldLabelBillboard.Attach(_nameplate.gameObject);

            // 人像自己会正对相机，不能再套一层旋转，所以不放在 Billboard 下面
            var figure = CreateNode("ChampionFigure", _worldRoot.transform);
            figure.localPosition = PedestalTop;
            figure.localScale = Vector3.one * actorScale;
            _figure = figure.gameObject;
            _figure.SetActive(false);
        }

        /// <summary>characterId 为 null，或者形象资源加载不出来时不立人像，牌匾落回玉座上方。</summary>
        private void ShowFigure(string characterId)
        {
            if (_figureCharacterId == characterId) return;
            _figureCharacterId = characterId;
            _figure.SetActive(characterId != null);
            bool shown = characterId != null && QdaoBoySpriteAnimator.TryAttach(_figure, characterId);
            _figure.SetActive(shown);
            _plaque.transform.localPosition = new Vector3(0f, shown ? PlaqueHeightAboveFigure : PlaqueHeight, 0f);
        }

        private static Transform CreateNode(string name, Transform parent)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }

        private SpriteRenderer CreateSprite(string name, string spriteKey, float height, float scale)
        {
            var node = CreateNode(name, _billboard);
            node.localPosition = new Vector3(0f, height, 0f);
            node.localScale = Vector3.one * scale;
            var renderer = node.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = TournamentArtCatalog.Load(spriteKey);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
