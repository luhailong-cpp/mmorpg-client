using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using UnityEngine;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>加载世界传送门拓扑、地理模块与图内预烘焙步行距离，并统一给出地图和模块的显示名。</summary>
    public static class WorldPortalCatalog
    {
        public const string ResourcePath = "World/QdaoMaps20261102/world_portals";

        // 大地图、区域面板、出口路牌、寻路提示和踏入横幅都从这里取名。拓扑 JSON 里的中文名只给还没登记的新图兜底，
        // 漏登记由 WorldPortalAndTopologyTests 拦下。
        private static readonly Dictionary<uint, uint> SceneNameTextIds = new()
        {
            { 1u, UiTextIds.GAME_CITYNPC_0222 },
            { 2u, UiTextIds.GAME_WORLDTRAVEL_0088 },
            { 3u, UiTextIds.GAME_WORLDTRAVEL_0089 },
            { 4u, UiTextIds.UI_GAMEPLAY_1183 },
            { 6u, UiTextIds.UI_GAMEPLAY_1184 },
            { 7u, UiTextIds.GAME_WORLDTRAVEL_0090 },
            { 10u, UiTextIds.UI_GAMEPLAY_1188 },
            { 11u, UiTextIds.UI_GAMEPLAY_1189 },
            { 12u, UiTextIds.UI_GAMEPLAY_1190 },
            { 13u, UiTextIds.GAME_WORLDTRAVEL_0091 },
            { 14u, UiTextIds.UI_GAMEPLAY_1192 },
            { 15u, UiTextIds.UI_GAMEPLAY_1193 },
            { 16u, UiTextIds.UI_GAMEPLAY_1194 },
            { 22u, UiTextIds.UI_GAMEPLAY_1195 },
            { 23u, UiTextIds.UI_GAMEPLAY_1196 },
            { 24u, UiTextIds.UI_GAMEPLAY_1197 },
            { 25u, UiTextIds.UI_GAMEPLAY_1198 },
            { 27u, UiTextIds.UI_GAMEPLAY_1200 },
            { 28u, UiTextIds.UI_GAMEPLAY_1201 },
            { 29u, UiTextIds.UI_GAMEPLAY_1202 },
            { 30u, UiTextIds.GAME_WORLDTRAVEL_0092 },
            { 31u, UiTextIds.GAME_WORLDTRAVEL_0083 },
            { 33u, UiTextIds.GAME_WORLDTRAVEL_0084 },
            { 34u, UiTextIds.GAME_WORLDTRAVEL_0093 },
            { 35u, UiTextIds.GAME_WORLDTRAVEL_0086 },
            { 1000u, UiTextIds.UI_GAMEPLAY_1204 },
            { 1007u, UiTextIds.UI_GAMEPLAY_1205 },
            { 2000u, UiTextIds.UI_GAMEPLAY_1206 },
            { 3000u, UiTextIds.UI_GAMEPLAY_1207 },
            { 4000u, UiTextIds.UI_GAMEPLAY_1208 },
            { 6000u, UiTextIds.UI_GAMEPLAY_1209 },
            { 7000u, UiTextIds.GAME_WORLDTRAVEL_0087 },
            { 7001u, UiTextIds.UI_GAMEPLAY_1210 },
            { 8000u, UiTextIds.UI_GAMEPLAY_1211 },
            { 8100u, UiTextIds.UI_GAMEPLAY_1213 },
            { 8200u, UiTextIds.UI_GAMEPLAY_1214 },
            { 9000u, UiTextIds.GAME_WORLDTRAVEL_0094 },
            { 10100u, UiTextIds.UI_GAMEPLAY_1216 },
            { 11000u, UiTextIds.UI_GAMEPLAY_1217 },
            { 15000u, UiTextIds.UI_GAMEPLAY_1219 },
            { 18000u, UiTextIds.GAME_WORLDTRAVEL_0095 },
            { 19000u, UiTextIds.UI_GAMEPLAY_1221 },
            { 19002u, UiTextIds.UI_GAMEPLAY_1222 },
            { 20000u, UiTextIds.UI_GAMEPLAY_1223 },
            { 23000u, UiTextIds.UI_GAMEPLAY_1224 },
            { 23007u, UiTextIds.UI_GAMEPLAY_1225 },
            { 24000u, UiTextIds.UI_GAMEPLAY_1226 },
            { 33009u, UiTextIds.GAME_WORLDTRAVEL_0096 },
            { 40140u, UiTextIds.UI_GAMEPLAY_1228 },
            { 41081u, UiTextIds.UI_GAMEPLAY_1229 },
            { 50001u, UiTextIds.UI_GAMEPLAY_1230 },
            { 60000u, UiTextIds.UI_GAMEPLAY_1231 },
        };

        private static readonly Dictionary<string, (uint Name, uint Subtitle)> RegionTextIds = new(StringComparer.Ordinal)
        {
            { "central", (UiTextIds.GAME_WORLDTRAVEL_0069, UiTextIds.GAME_WORLDTRAVEL_0076) },
            { "east_sea", (UiTextIds.GAME_WORLDTRAVEL_0070, UiTextIds.GAME_WORLDTRAVEL_0077) },
            { "riverlands", (UiTextIds.GAME_WORLDTRAVEL_0071, UiTextIds.GAME_WORLDTRAVEL_0078) },
            { "woods", (UiTextIds.GAME_WORLDTRAVEL_0072, UiTextIds.GAME_WORLDTRAVEL_0079) },
            { "west_peaks", (UiTextIds.GAME_WORLDTRAVEL_0073, UiTextIds.GAME_WORLDTRAVEL_0080) },
            { "north_snow", (UiTextIds.GAME_WORLDTRAVEL_0074, UiTextIds.GAME_WORLDTRAVEL_0081) },
            { "underworld", (UiTextIds.GAME_WORLDTRAVEL_0075, UiTextIds.GAME_WORLDTRAVEL_0082) },
        };

        private static WorldPortalGraph _graph;
        private static bool _loaded;

        public static WorldPortalGraph Graph
        {
            get
            {
                if (!_loaded) Reload();
                return _graph;
            }
        }

        public static void Reload()
        {
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                _graph = new WorldPortalGraph(1u, Array.Empty<WorldPortalEdge>());
                _loaded = true;
                return;
            }
            try
            {
                ApplyJson(asset.text);
            }
            catch (Exception error)
            {
                _graph = new WorldPortalGraph(1u, Array.Empty<WorldPortalEdge>());
                _loaded = true;
                Debug.LogError("[WorldPortalCatalog] Failed to load the world portal topology: " + error.Message);
            }
        }

        public static void ApplyJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException("world_portals JSON is empty.");

            var raw = JsonUtility.FromJson<RawTopologyFile>(json);
            if (raw == null || raw.schemaVersion != 1)
                throw new InvalidOperationException("world_portals schemaVersion mismatch (expected 1).");

            var portals = new List<WorldPortalEdge>(raw.portals?.Length ?? 0);
            if (raw.portals != null)
            {
                for (int i = 0; i < raw.portals.Length; ++i)
                {
                    var p = raw.portals[i];
                    if (p == null) continue;
                    portals.Add(new WorldPortalEdge(
                        p.portalId,
                        p.pairPortalId,
                        p.fromSceneId,
                        p.toSceneId,
                        p.fromUnityX,
                        p.fromUnityZ,
                        p.toLandingUnityX,
                        p.toLandingUnityZ,
                        p.fromServerX,
                        p.fromServerY,
                        p.fromServerZ,
                        p.toLandingServerX,
                        p.toLandingServerY,
                        p.toLandingServerZ,
                        p.triggerRadiusMeters,
                        p.approachPrefetchRadiusMeters,
                        p.exitDirection,
                        p.entryDirection,
                        p.portalKind,
                        p.displayName,
                        p.enabled));
                }
            }

            var distances = new List<MapPortalInnerDistance>(raw.innerWalkDistances?.Length ?? 0);
            if (raw.innerWalkDistances != null)
            {
                for (int i = 0; i < raw.innerWalkDistances.Length; ++i)
                {
                    var d = raw.innerWalkDistances[i];
                    if (d == null) continue;
                    distances.Add(new MapPortalInnerDistance(d.sceneId, d.fromPortalId, d.toPortalId, d.walkDistanceMeters));
                }
            }

            var regions = new List<WorldRegionModule>(raw.regions?.Length ?? 0);
            if (raw.regions != null)
            {
                for (int i = 0; i < raw.regions.Length; ++i)
                {
                    var r = raw.regions[i];
                    if (r == null) continue;
                    regions.Add(new WorldRegionModule(
                        r.id, r.name, r.subtitle, r.mapX, r.mapY, r.badgeColorHex, r.sceneIds));
                }
            }

            var scenes = new List<WorldSceneTopologyMeta>(raw.scenes?.Length ?? 0);
            if (raw.scenes != null)
            {
                for (int i = 0; i < raw.scenes.Length; ++i)
                {
                    var s = raw.scenes[i];
                    if (s == null) continue;
                    scenes.Add(new WorldSceneTopologyMeta(
                        s.sceneId, s.key, s.displayName, s.regionId, s.hopsFromMainCity, s.neighborSceneIds));
                }
            }

            _graph = new WorldPortalGraph(
                raw.mainCitySceneId != 0u ? raw.mainCitySceneId : 1u,
                portals,
                distances,
                regions,
                scenes);
            _loaded = true;
        }

        public static void ApplyGraph(WorldPortalGraph graph)
        {
            _graph = graph ?? new WorldPortalGraph(1u, Array.Empty<WorldPortalEdge>());
            _loaded = true;
        }

        /// <summary>地图显示名，随界面语种变化。没登记的新图先用拓扑里的中文名，再用 <paramref name="fallback"/>。</summary>
        public static string ResolveFriendlyName(uint sceneId, string fallback)
        {
            var meta = Graph?.FindSceneMeta(sceneId);
            if ((!UiText.IsLoaded || UiText.CurrentLanguage == UiLanguageCatalog.ZhCn) &&
                meta != null && !string.IsNullOrWhiteSpace(meta.DisplayName))
                return meta.DisplayName;
            if (SceneNameTextIds.TryGetValue(sceneId, out uint textId)) return UiText.Get(textId);
            if (meta != null && !string.IsNullOrWhiteSpace(meta.DisplayName))
                return meta.DisplayName;
            return fallback ?? "";
        }

        /// <summary>地理模块显示名，随界面语种变化；没登记的新模块用拓扑里的中文名。</summary>
        public static string ResolveRegionName(WorldRegionModule region)
            => RegionTextIds.TryGetValue(region.Id, out var textIds) ? UiText.Get(textIds.Name) : region.Name;

        /// <summary>地理模块副标题，规则同 <see cref="ResolveRegionName"/>。</summary>
        public static string ResolveRegionSubtitle(WorldRegionModule region)
            => RegionTextIds.TryGetValue(region.Id, out var textIds) ? UiText.Get(textIds.Subtitle) : region.Subtitle;

        [Serializable]
        private sealed class RawTopologyFile
        {
            public int schemaVersion;
            public uint mainCitySceneId;
            public RawRegion[] regions;
            public RawSceneMeta[] scenes;
            public RawPortal[] portals;
            public RawInnerDistance[] innerWalkDistances;
        }

        [Serializable]
        private sealed class RawRegion
        {
            public string id;
            public string name;
            public string subtitle;
            public float mapX;
            public float mapY;
            public string badgeColorHex;
            public uint[] sceneIds;
        }

        [Serializable]
        private sealed class RawSceneMeta
        {
            public uint sceneId;
            public string key;
            public string displayName;
            public string regionId;
            public int hopsFromMainCity;
            public uint[] neighborSceneIds;
        }

        [Serializable]
        private sealed class RawPortal
        {
            public uint portalId;
            public uint pairPortalId;
            public uint fromSceneId;
            public uint toSceneId;
            public double fromUnityX;
            public double fromUnityZ;
            public double toLandingUnityX;
            public double toLandingUnityZ;
            public double fromServerX;
            public double fromServerY;
            public double fromServerZ;
            public double toLandingServerX;
            public double toLandingServerY;
            public double toLandingServerZ;
            public float triggerRadiusMeters;
            public float approachPrefetchRadiusMeters;
            public string exitDirection;
            public string entryDirection;
            public int portalKind;
            public string displayName;
            public bool enabled;
        }

        [Serializable]
        private sealed class RawInnerDistance
        {
            public uint sceneId;
            public uint fromPortalId;
            public uint toPortalId;
            public float walkDistanceMeters;
        }
    }
}
