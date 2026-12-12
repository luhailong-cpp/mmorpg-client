using System;
using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>加载全量 52 图世界传送门拓扑、7 大地理模块与图内预烘焙步行距离。</summary>
    public static class WorldPortalCatalog
    {
        public const string ResourcePath = "World/QdaoMaps20261102/world_portals";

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

        /// <summary>返回更具可读性的地图显示名（对数字占位名如“地图 01000”自动提供中文地名）。</summary>
        public static string ResolveFriendlyName(uint sceneId, string fallback)
        {
            var meta = Graph?.FindSceneMeta(sceneId);
            if (meta != null && !string.IsNullOrWhiteSpace(meta.DisplayName))
                return meta.DisplayName;
            return fallback ?? "";
        }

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
