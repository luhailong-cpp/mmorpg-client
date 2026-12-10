using System;
using System.Collections.Generic;

namespace MmorpgClient.Game.WorldTravel
{
    /// <summary>
    /// 纯 C# 不可变世界传送门图索引（零 UnityEngine 依赖，无表行缓存，支持按开放策略实时过滤）。
    /// </summary>
    public sealed class WorldPortalGraph
    {
        private readonly Dictionary<uint, WorldPortalEdge> _byId;
        private readonly Dictionary<uint, List<WorldPortalEdge>> _outgoing;
        private readonly Dictionary<uint, List<WorldPortalEdge>> _incoming;
        private readonly Dictionary<(uint sceneId, uint fromPortalId, uint toPortalId), float> _innerDistances;
        private readonly Dictionary<uint, WorldSceneTopologyMeta> _scenes;
        private readonly IReadOnlyList<WorldRegionModule> _regions;
        private readonly IReadOnlyList<WorldPortalEdge> _allPortals;
        private readonly uint[] _allSceneIds;

        public uint MainCitySceneId { get; }
        public IReadOnlyList<WorldPortalEdge> AllPortals => _allPortals;
        public IReadOnlyList<WorldRegionModule> Regions => _regions;
        public IReadOnlyList<uint> AllSceneIds => _allSceneIds;

        public WorldPortalGraph(
            uint mainCitySceneId,
            IEnumerable<WorldPortalEdge> portals,
            IEnumerable<MapPortalInnerDistance> innerDistances = null,
            IEnumerable<WorldRegionModule> regions = null,
            IEnumerable<WorldSceneTopologyMeta> scenes = null)
        {
            MainCitySceneId = mainCitySceneId != 0u ? mainCitySceneId : 1u;
            _byId = new Dictionary<uint, WorldPortalEdge>();
            _outgoing = new Dictionary<uint, List<WorldPortalEdge>>();
            _incoming = new Dictionary<uint, List<WorldPortalEdge>>();
            _innerDistances = new Dictionary<(uint, uint, uint), float>();
            _scenes = new Dictionary<uint, WorldSceneTopologyMeta>();

            var sceneSet = new HashSet<uint>();
            var portalList = new List<WorldPortalEdge>();
            if (scenes != null)
            {
                foreach (var meta in scenes)
                {
                    if (meta == null || meta.SceneId == 0u) continue;
                    _scenes[meta.SceneId] = meta;
                    sceneSet.Add(meta.SceneId);
                }
            }

            if (portals != null)
            {
                foreach (var edge in portals)
                {
                    portalList.Add(edge);
                    if (edge.PortalId != 0u && !_byId.ContainsKey(edge.PortalId))
                        _byId[edge.PortalId] = edge;
                    if (edge.FromSceneId != 0u)
                    {
                        sceneSet.Add(edge.FromSceneId);
                        if (!_outgoing.TryGetValue(edge.FromSceneId, out var outList))
                        {
                            outList = new List<WorldPortalEdge>();
                            _outgoing[edge.FromSceneId] = outList;
                        }
                        outList.Add(edge);
                    }
                    if (edge.ToSceneId != 0u)
                    {
                        sceneSet.Add(edge.ToSceneId);
                        if (!_incoming.TryGetValue(edge.ToSceneId, out var inList))
                        {
                            inList = new List<WorldPortalEdge>();
                            _incoming[edge.ToSceneId] = inList;
                        }
                        inList.Add(edge);
                    }
                }
            }

            if (innerDistances != null)
            {
                foreach (var item in innerDistances)
                {
                    if (item.SceneId == 0u || item.ToPortalId == 0u) continue;
                    _innerDistances[(item.SceneId, item.FromPortalId, item.ToPortalId)] = item.WalkDistanceMeters;
                }
            }

            var regionList = new List<WorldRegionModule>();
            if (regions != null)
            {
                foreach (var region in regions)
                {
                    if (region == null) continue;
                    regionList.Add(region);
                    foreach (uint sid in region.SceneIds)
                        if (sid != 0u) sceneSet.Add(sid);
                }
            }

            _regions = regionList.AsReadOnly();
            _allPortals = portalList.AsReadOnly();
            _allSceneIds = new uint[sceneSet.Count];
            sceneSet.CopyTo(_allSceneIds);
            Array.Sort(_allSceneIds);
        }

        public bool TryGetPortal(uint portalId, out WorldPortalEdge edge)
            => _byId.TryGetValue(portalId, out edge);

        public IReadOnlyList<WorldPortalEdge> GetOutgoingPortals(uint sceneId)
            => _outgoing.TryGetValue(sceneId, out var list) ? list : Array.Empty<WorldPortalEdge>();

        public IReadOnlyList<WorldPortalEdge> GetIncomingPortals(uint sceneId)
            => _incoming.TryGetValue(sceneId, out var list) ? list : Array.Empty<WorldPortalEdge>();

        public WorldSceneTopologyMeta FindSceneMeta(uint sceneId)
            => _scenes.TryGetValue(sceneId, out var meta) ? meta : null;

        public WorldRegionModule FindRegionForScene(uint sceneId)
        {
            if (_scenes.TryGetValue(sceneId, out var meta) && !string.IsNullOrEmpty(meta.RegionId))
            {
                for (int i = 0; i < _regions.Count; ++i)
                    if (string.Equals(_regions[i].Id, meta.RegionId, StringComparison.Ordinal))
                        return _regions[i];
            }
            for (int i = 0; i < _regions.Count; ++i)
            {
                var ids = _regions[i].SceneIds;
                for (int j = 0; j < ids.Count; ++j)
                    if (ids[j] == sceneId) return _regions[i];
            }
            return null;
        }

        public bool TryGetInnerWalkDistance(uint sceneId, uint fromPortalId, uint toPortalId, out float distanceMeters)
            => _innerDistances.TryGetValue((sceneId, fromPortalId, toPortalId), out distanceMeters);
    }
}
