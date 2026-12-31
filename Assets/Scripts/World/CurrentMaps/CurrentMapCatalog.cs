using System;
using System.Collections.Generic;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>Formal QdaoMaps20261102 map deliveries and their matching navigation masks.</summary>
    public static class CurrentMapCatalog
    {
        private static IReadOnlyList<CurrentMapDefinition> _all = Array.Empty<CurrentMapDefinition>();
        private static bool _catalogRead;
        public static IReadOnlyList<CurrentMapDefinition> All
        {
            get { if (!_catalogRead) ReloadDeliveries(); return _all; }
        }

        public static void ReloadDeliveries()
        {
            var text = Resources.Load<TextAsset>(MapDeliveryContract.CatalogPath);
            if (text == null) { _all = Array.Empty<CurrentMapDefinition>(); _catalogRead = true; return; }
            try { ApplyDeliveries(JsonUtility.FromJson<MapDeliveryCatalog>(text.text)); }
            catch (Exception error)
            {
                _catalogRead = true;
                Debug.LogError("[CurrentMap] Rejected an invalid formal delivery catalog; keeping the existing registrations: " + error.Message);
            }
        }

        public static void ApplyDeliveries(MapDeliveryCatalog catalog)
        {
            catalog?.Validate();
            if (catalog == null) throw new InvalidOperationException("Formal map delivery catalog is empty.");
            var next = new List<CurrentMapDefinition>(catalog.maps.Length);
            foreach (var delivery in catalog.maps)
                next.Add(new CurrentMapDefinition(delivery.Snapshot(), delivery.DefaultAppearance));
            _all = next.AsReadOnly();
            _catalogRead = true;
        }

        public static CurrentMapDefinition Find(string key)
        {
            foreach (var map in All) if (string.Equals(map.Key, key, StringComparison.Ordinal)) return map;
            return null;
        }

        public static CurrentMapDefinition Find(uint sceneConfigId)
        {
            foreach (var map in All) if (map.SceneConfigId == sceneConfigId) return map;
            return null;
        }

        /// <summary>Resolve server-published online map definition.</summary>
        public static CurrentMapDefinition FindForOnline(uint sceneConfigId)
        {
            var installed = Find(sceneConfigId);
            return installed != null && installed.CanTravelOnline ? installed : null;
        }

        public static CurrentMapDefinition FindForOnline(string key)
        {
            var installed = Find(key);
            return installed != null ? FindForOnline(installed.SceneConfigId) : null;
        }
    }

    public sealed class CurrentMapDefinition
    {
        private CurrentMapData _data;
        private readonly MapDeliveryRegistration _delivery;
        private readonly MapAppearanceDelivery _appearance;
        internal CurrentMapDefinition(MapDeliveryRegistration delivery, string appearance)
        {
            _delivery = delivery ?? throw new ArgumentNullException(nameof(delivery));
            _appearance = delivery.Find(appearance) ?? throw new InvalidOperationException("Map appearance has not been delivered: " + appearance);
            Key = delivery.key; Name = delivery.name; SceneConfigId = delivery.sceneId;
        }
        public string Key { get; }
        public string Name { get; }
        public uint SceneConfigId { get; }
        public string AssetKey => _delivery.AssetKey;
        public uint AssetSceneConfigId => _delivery.AssetSceneId;
        public bool IsModern => true;
        internal bool IsYuexiBay => SceneConfigId == 3 && Key == "village" &&
            (Revision == "yuexi-hd8x-20261128-v001" || Revision == "yuexi-bay-20261115");
        public bool CanTravelOnline => !_delivery.clientOnly;
        public string Appearance => _appearance.id;
        public string Revision => _delivery.revision;
        internal string Plan2SceneSha256 => _delivery.plan2SceneSha256;
        public string ResourceFolder => _appearance.resourceRoot;
        public string ContentIdentity => Key + ":" + Revision + ":" + Appearance + ":" + _appearance.layoutSha256;
        public string TexturePath => ResourceFolder + "layout";
        public string SourcePath => ResourceFolder + "source";
        public string MaskPath => ResourceFolder + "walkmask";
        public Vector3 Spawn => Data.Spawn;
        public Rect WorldRect => Data.WorldRect;
        public Rect EffectiveWorldRect => Data.EffectiveWorldRect;
        public Rect NavigationWorldRect => WorldRect;
        public float PixelsPerWorldUnit => Data.PixelsPerWorldUnit;
        public bool IsWalkable(Vector3 world) => Data.IsWalkable(world);
        public TianyongNavigationGrid CreateNavigation()
            => new(Data.CellSize, IsWalkable, NavigationWorldRect, EffectiveWorldRect,
                preciseNetworkMovement: CanTravelOnline && !string.IsNullOrEmpty(Plan2SceneSha256));

        public CurrentMapDefinition ForAppearance(string appearance)
            => !MapDeliveryContract.IsAppearance(appearance) ? null :
                _delivery.Find(appearance) == null ? null : new CurrentMapDefinition(_delivery, appearance);

        public bool SharesNavigationWith(CurrentMapDefinition other)
            => other != null && Data.SharesNavigationWith(other.Data);

        public Texture2D LoadTexture()
        {
            var texture = Resources.Load<Texture2D>(TexturePath);
            if (texture == null) throw new InvalidOperationException($"Current map source image is missing: {TexturePath}");
            if (texture.width != Data.LayoutWidth || texture.height != Data.LayoutHeight)
                throw new InvalidOperationException($"Map base image has the wrong size: {TexturePath}; expected {Data.LayoutWidth}x{Data.LayoutHeight}.");
            return texture;
        }

        internal CurrentMapData Data
        {
            get
            {
                if (_data != null) return _data;
                var source = Resources.Load<TextAsset>(SourcePath);
                if (source == null) throw new InvalidOperationException($"Current map source manifest is missing: {SourcePath}");
                var mask = Resources.Load<TextAsset>(MaskPath);
                if (mask == null) throw new InvalidOperationException($"Current map navigation is missing: {MaskPath}");
                var loaded = CurrentMapData.Parse(AssetKey, AssetSceneConfigId, source.text, mask.text);
                if (IsModern && (loaded.SchemaVersion != 2 || loaded.Revision != Revision || loaded.Appearance != Appearance ||
                    loaded.LayoutSha256 != _appearance.layoutSha256))
                    throw new InvalidOperationException("Actual map source does not match the selected revision/appearance/SHA.");
                if (IsModern && string.IsNullOrEmpty(Plan2SceneSha256))
                {
                    var tiles = Resources.Load<TextAsset>(ResourceFolder + "tiles");
                    if (tiles == null) throw new InvalidOperationException("Formal runtime tile manifest of the new map is missing.");
                    var manifest = CurrentMapTilesManifest.Parse(AssetKey, source.text, tiles.text, ResourceFolder, Revision, Appearance);
                    if (manifest.worldRect.width > 0f && manifest.columns > 0 && manifest.tilePixels > 0)
                        loaded.SetPixelsPerWorldUnit((float)((double)manifest.columns * manifest.tilePixels / manifest.worldRect.width));
                }
                // Plan 2 正式场景（True-16K/32K/WebGL）以自身签名导航为准，不得被退役的 ModularMaps 覆盖边界与可走格。
                if (!CurrentMapPlan2Scene.TryApplyMetadataOverride(Key, loaded, this))
                {
                    if (!string.IsNullOrEmpty(Plan2SceneSha256))
                        throw new InvalidOperationException($"Missing or invalid signed Plan 2 scene: {Key} {Revision}");
                    CurrentMapModularScene.TryApplyNavigationOverride(Key, loaded);
                }
                if (!loaded.IsWalkable(loaded.Spawn))
                    throw new InvalidOperationException($"Current map spawn is not walkable: {Key} {loaded.Spawn}");
                _data = loaded;
                return _data;
            }
        }
    }

    /// <summary>Validated immutable mask shared by runtime construction and resource checks.</summary>
    public sealed class CurrentMapData
    {
        [Serializable]
        private sealed class Source
        {
            public int schemaVersion;
            public string key;
            public uint sceneId;
            public PixelSize layoutPixels;
            public float cellSize;
            public CityTileWorldRect worldRect;
            public MapDeliveryRect effectiveWorldRect;
            public string revision, appearance, layoutSha256, artStatus;
            public int walkmaskColumns, walkmaskRows;
            public Vector3 spawnWorld;
        }

        [Serializable]
        private sealed class PixelSize { public int width; public int height; }

        private byte[] _walkMask;
        public Rect WorldRect { get; private set; }
        public Rect EffectiveWorldRect { get; private set; }
        public float CellSize { get; private set; }
        public int Columns { get; private set; }
        public int Rows { get; private set; }
        public int LayoutWidth { get; }
        public int LayoutHeight { get; }
        public int SchemaVersion { get; }
        public string Revision { get; }
        public string Appearance { get; }
        public string LayoutSha256 { get; }
        public Vector3 Spawn { get; private set; }
        public float PixelsPerWorldUnit { get; private set; }

        internal void SetPixelsPerWorldUnit(float value)
        {
            if (Finite(value) && value > 0f) PixelsPerWorldUnit = value;
        }

        internal void ApplyModularNavigationOverride(Rect worldRect, Rect effectiveRect, Vector3 spawn,
            float cellSize, int columns, int rows, byte[] walkMask, float pixelsPerWorldUnit)
        {
            WorldRect = worldRect;
            EffectiveWorldRect = effectiveRect;
            Spawn = spawn;
            CellSize = cellSize;
            Columns = columns;
            Rows = rows;
            _walkMask = walkMask;
            if (Finite(pixelsPerWorldUnit) && pixelsPerWorldUnit > 0f)
                PixelsPerWorldUnit = pixelsPerWorldUnit;
        }

        private CurrentMapData(Source source, byte[] walkMask)
        {
            WorldRect = source.worldRect; Spawn = source.spawnWorld; _walkMask = walkMask;
            SchemaVersion = source.schemaVersion; CellSize = source.cellSize;
            Columns = source.walkmaskColumns;
            Rows = source.walkmaskRows;
            EffectiveWorldRect = new Rect(source.effectiveWorldRect.x,
                source.effectiveWorldRect.y, source.effectiveWorldRect.width, source.effectiveWorldRect.height);
            LayoutWidth = source.layoutPixels.width; LayoutHeight = source.layoutPixels.height;
            Revision = source.revision; Appearance = source.appearance; LayoutSha256 = source.layoutSha256;
        }

        public static CurrentMapData Parse(string key, string sourceJson, string maskBase64)
            => Parse(key, CurrentMapCatalog.Find(key)?.AssetSceneConfigId ?? 0, sourceJson, maskBase64);

        public static CurrentMapData Parse(string key, uint sceneId, string sourceJson, string maskBase64)
        {
            if (string.IsNullOrWhiteSpace(sourceJson))
                throw new InvalidOperationException($"Current map source manifest is empty: {key}");
            Source source;
            try { source = JsonUtility.FromJson<Source>(sourceJson); }
            catch (Exception error) { throw new InvalidOperationException($"Current map source manifest is malformed: {key}", error); }
            if (source == null || source.schemaVersion != 2)
                throw new InvalidOperationException($"Current map manifest version mismatch: {key}; schemaVersion 2 is required.");
            if (sceneId == 0 || source.key != key || source.sceneId != sceneId)
                throw new InvalidOperationException($"Current map manifest identity mismatch: {key}");
            Rect rect = source.worldRect;
            if (!Finite(rect.x) || !Finite(rect.y) || !Finite(rect.width) || !Finite(rect.height) ||
                rect.width <= 0 || rect.height <= 0)
                throw new InvalidOperationException($"Current map world bounds are invalid: {key}");
            if (source.artStatus != "formal_tiles_overview" || string.IsNullOrWhiteSpace(source.revision) ||
                !MapDeliveryContract.IsAppearance(source.appearance) || !MapDeliveryContract.IsSha256(source.layoutSha256) ||
                source.layoutPixels == null || source.layoutPixels.width < 1 || source.layoutPixels.height < 1 ||
                source.layoutPixels.width > 8192 || source.layoutPixels.height > 8192 ||
                Math.Abs((double)source.layoutPixels.width * rect.height - (double)source.layoutPixels.height * rect.width) >
                    Math.Max(rect.width, rect.height) ||
                !Finite(source.cellSize) || source.cellSize < .5f || source.walkmaskColumns < 1 || source.walkmaskRows < 1 ||
                (long)source.walkmaskColumns * source.walkmaskRows > 4000000 ||
                source.walkmaskColumns != Mathf.CeilToInt(rect.width / source.cellSize) ||
                source.walkmaskRows != Mathf.CeilToInt(rect.height / source.cellSize) ||
                !new MapDeliveryRect { x = rect.x, y = rect.y, width = rect.width, height = rect.height }.Contains(source.effectiveWorldRect))
                throw new InvalidOperationException($"New map must include the formal tile overview, effective bounds and rectangular navigation from the same source: {key}");
            var spawn = source.spawnWorld;
            if (!Finite(spawn.x) || !Finite(spawn.y) || !Finite(spawn.z) || spawn.y != 0f ||
                spawn.x < rect.xMin || spawn.x >= rect.xMax || spawn.z < rect.yMin || spawn.z >= rect.yMax)
                throw new InvalidOperationException($"Current map spawn is out of bounds: {key} {spawn}");
            byte[] mask;
            try { mask = Convert.FromBase64String(maskBase64?.Trim() ?? ""); }
            catch (FormatException error) { throw new InvalidOperationException($"Current map navigation is not valid Base64: {key}", error); }
            int bits = source.walkmaskColumns * source.walkmaskRows;
            if (mask.Length != (bits + 7) / 8)
                throw new InvalidOperationException($"Current map navigation has the wrong length: {key}; expected {(bits + 7) / 8} bytes.");
            if (bits % 8 != 0 && (mask[mask.Length - 1] & ((1 << (8 - bits % 8)) - 1)) != 0)
                throw new InvalidOperationException($"Current map navigation has invalid padding bits: {key}");
            var data = new CurrentMapData(source, mask);
            if (!data.IsWalkable(spawn))
                throw new InvalidOperationException($"Current map spawn is not walkable: {key} {spawn}");
            return data;
        }

        public bool IsWalkable(Vector3 world)
        {
            if (!Finite(world.x) || !Finite(world.z) || world.x < EffectiveWorldRect.xMin || world.x >= EffectiveWorldRect.xMax ||
                world.z < EffectiveWorldRect.yMin || world.z >= EffectiveWorldRect.yMax) return false;
            int x = Mathf.FloorToInt((world.x - WorldRect.xMin) / CellSize);
            // Navigation cells include their west/south edge, like the controller
            // and server grids. Only storage order is reversed north-to-south.
            int row = Rows - 1 - Mathf.FloorToInt((world.z - WorldRect.yMin) / CellSize);
            if (x < 0 || x >= Columns || row < 0 || row >= Rows) return false;
            int index = row * Columns + x;
            return (_walkMask[index >> 3] & (0x80 >> (index & 7))) != 0;
        }

        public bool SharesNavigationWith(CurrentMapData other)
        {
            if (other == null || WorldRect != other.WorldRect || EffectiveWorldRect != other.EffectiveWorldRect ||
                Columns != other.Columns || Rows != other.Rows || CellSize != other.CellSize || _walkMask.Length != other._walkMask.Length)
                return false;
            for (int i = 0; i < _walkMask.Length; i++) if (_walkMask[i] != other._walkMask[i]) return false;
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
