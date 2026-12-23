using System;
using System.Collections.Generic;
using MmorpgClient.Table;
using UnityEngine;

namespace MmorpgClient.World
{
    /// <summary>Pet art identities are separate from player roles and persistent pet instance IDs.</summary>
    public static class QdaoPetCatalog
    {
        public const string ResourceRoot = QdaoActionResources.PetResourceRoot;
        public const string PureQResourceRoot = QdaoActionResources.PureQPetResourceRoot;
        public const string UnknownIdentity = "unmapped-pet";

        [Serializable]
        public sealed class Entry
        {
            public string id, displayName;
            public uint[] petTableIds, modelIds;

            /// <summary>
            /// 给玩家看的名字：有宠物编号就取 Pet 配置表的名字（随语种），目录里的 displayName 是美术整理用的中文名；
            /// 没有编号的换装条目只用于骨骼与立绘，不单独显示。
            /// </summary>
            public string PlayerFacingName =>
                petTableIds != null && petTableIds.Length > 0
                    ? PetTableManager.Instance.FindById(petTableIds[0])?.Name ?? displayName
                    : displayName;
        }
        [Serializable] private sealed class Catalog { public int schemaVersion; public Entry[] pets; }
        private static Entry[] _entries;
        private static Entry[] _pureQEntries;
        private static readonly Dictionary<string, Sprite> Portraits = new();

        private static Entry[] LoadCatalogEntries(string resourceRoot)
        {
            var json = Resources.Load<TextAsset>(resourceRoot + "/catalog");
            Catalog catalog = null;
            try { if (json != null) catalog = JsonUtility.FromJson<Catalog>(json.text); }
            catch (ArgumentException) { }
            return catalog?.schemaVersion == 1 ? catalog.pets ?? Array.Empty<Entry>() : Array.Empty<Entry>();
        }

        public static IReadOnlyList<Entry> Entries => _entries ??= LoadCatalogEntries(ResourceRoot);

        public static IReadOnlyList<Entry> PureQEntries => _pureQEntries ??= LoadCatalogEntries(PureQResourceRoot);

        private static string ResourceRootFor(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var entry in Entries) if (entry != null && entry.id == id) return ResourceRoot;
            foreach (var entry in PureQEntries) if (entry != null && entry.id == id) return PureQResourceRoot;
            return null;
        }

        public static Entry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var entry in Entries) if (entry != null && entry.id == id) return entry;
            foreach (var entry in PureQEntries) if (entry != null && entry.id == id) return entry;
            return null;
        }

        /// <summary>A known table ID is authoritative; conflicting/unknown table IDs never fall through to a model.</summary>
        public static Entry Resolve(uint petTableId, uint modelId = 0)
        {
            Entry match = null;
            bool ambiguous = false;
            void Scan(IReadOnlyList<Entry> list)
            {
                foreach (var entry in list)
                {
                    if (entry == null) continue;
                    var ids = petTableId != 0 ? entry.petTableIds : entry.modelIds;
                    var value = petTableId != 0 ? petTableId : modelId;
                    if (value == 0 || ids == null || Array.IndexOf(ids, value) < 0) continue;
                    if (match != null) { ambiguous = true; return; }
                    match = entry;
                }
            }
            Scan(Entries);
            if (!ambiguous) Scan(PureQEntries);
            if (ambiguous) return null; // Ambiguous configuration must not choose arbitrary art.
            if (match != null && petTableId != 0 && modelId != 0 &&
                (match.modelIds == null || Array.IndexOf(match.modelIds, modelId) < 0)) return null;
            return match;
        }

        public static QdaoActionResources.Lease Acquire(string id, string action, string direction)
        {
            var root = ResourceRootFor(id);
            return root != null ? QdaoActionResources.Acquire(id, action, direction, root) : null;
        }
        public static bool HasAction(string id, string action, string direction)
        {
            if (Qdao2DSkeletalRigCatalog.HasPetRig(id) &&
                (action == "idle" || action == "attack" || action == "hit" || action == "cast" || action == "run"))
                return true;
            var root = ResourceRootFor(id);
            return root != null && QdaoActionResources.GetDurationSeconds(id, action, direction, root) > 0f;
        }
        public static Sprite LoadPortrait(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (Portraits.TryGetValue(id, out var sprite) && sprite != null) return sprite;
            Texture2D texture = null;
            var rigPortraitPath = Qdao2DSkeletalRigCatalog.PetPortraitResourcePath(id);
            if (!string.IsNullOrEmpty(rigPortraitPath))
                texture = Resources.Load<Texture2D>(rigPortraitPath);
            if (texture == null)
            {
                var root = ResourceRootFor(id);
                if (root != null) texture = Resources.Load<Texture2D>(root + "/" + id + "/portrait");
            }
            if (texture == null) return null;
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f);
            sprite.name = id + "_portrait";
            Portraits[id] = sprite;
            return sprite;
        }
    }
}
