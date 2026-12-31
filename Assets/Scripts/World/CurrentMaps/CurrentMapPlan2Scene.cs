using System;
using System.Collections.Generic;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World.CurrentMaps
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 方案2 角色同款极清画风（True-16K / 桌面端 True-32K，WebGL 自动降半压缩）实时流式场景运行时：
    /// 1. 仅保留角色同款极清正式目录（Plan2_32K_CharStyle / Plan2_16K_CharStyle），不再保留旧经典版与纯 Q 版重复目录；
    /// 2. 视口裁剪按需流式挂载 &lt;=2048x2048 分块 + GPU 5-tap 锐化与世界空间微纹理（显存可控、近景清晰）；
    /// 3. 39 件道家 Q 版透明节庆/十二生肖摆件按脚底 Z 遮挡 + 柔和接触阴影，支持 0ms 原地切换春节/中秋/常态。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CurrentMapPlan2Scene : MonoBehaviour
    {
        public const string Plan2RootName = "[Plan2Scene]";
        public const string Plan2_16KCharStyleRootPrefix = "World/ShowcasePreview/Plan2_16K_CharStyle/";
        public const string Plan2_32KCharStyleRootPrefix = "World/ShowcasePreview/Plan2_32K_CharStyle/";

        private const float GroundHeightY = -0.044f;
        private const float OverviewHeightY = -0.046f;
        private const float ShadowHeightY = -0.041f;
        private const float LowPropHeightY = -0.026f;
        private const float PropHeightY = 0.0f;

        private sealed class StreamingTileSlot
        {
            public Transform Parent;
            public string MaterialName;
            public string Id;
            public string RootPrefix;
            public string MapPrefix;
            public string RelTexture;
            public Rect WorldBounds;
            public GameObject Quad;
            public Material Mat;
            public Texture2D Tex;
        }

        [Serializable]
        private sealed class Plan2SceneDoc
        {
            public string mapKey, revision, appearance, layoutSha256;
            public uint sceneId;
            public string planTag;
            public string displayName;
            public string name;
            public float worldScaleFactor;
            public RectDoc worldRect;
            public TerrainDoc terrain;
            public PropSpecDoc[] props;
            public PlacementDoc[] placements;
        }

        [Serializable]
        private sealed class RectDoc { public float x, y, width, height; }

        [Serializable]
        private sealed class TerrainDoc
        {
            public string plate;
            public bool tiled;
            public bool streaming;
            public int masterWidth;
            public int masterHeight;
            public TerrainTileDoc[] tiles;
        }

        [Serializable]
        private sealed class TerrainTileDoc
        {
            public string id;
            public string texture;
            public int x;
            public int y;
            public int width;
            public int height;
        }

        [Serializable]
        private sealed class PropSpecDoc
        {
            public string id;
            public string texture;
            public float[] pivotNorm;
            public float worldHeightM;
            public float worldWidthM;
            public string occlusionClass;
            public string festivalLayer;
            public bool castShadow = true;
        }

        [Serializable]
        private sealed class PlacementDoc
        {
            public string prop;
            public float x;
            public float z;
            public float scale;
            public float rotateDeg;
            public bool flipX;
            public string layer;
            public float shadowRx;
            public float shadowRy;
            public float shadowDx;
            public float shadowDy;
            public float shadowOpacity;
            public float shadowAngleDeg;
            public float sortZ;
        }

        private static Texture2D _sharedShadowTex;
        private static Sprite _sharedShadowSprite;
        private static Texture2D _sharedMicroDetailTex;

        private readonly List<StreamingTileSlot> _streamingSlots = new();
        private readonly List<GameObject> _springObjects = new();
        private readonly List<GameObject> _midAutumnObjects = new();
        private readonly List<Sprite> _ownedSprites = new();
        private readonly List<Material> _ownedMaterials = new();

        public string ActiveAppearance { get; private set; } = "spring";
        public string ActiveTierRoot { get; private set; } = string.Empty;
        public int SpawnedPropCount { get; private set; }
        public int TotalTileCount => _streamingSlots.Count;
        public int ResidentTileCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _streamingSlots.Count; i++)
                    if (_streamingSlots[i].Quad != null) count++;
                return count;
            }
        }

        /// <summary>按运行平台解析当前地图应使用的 Plan 2 资源档位与目录。</summary>
        public static bool TryResolveTier(string mapKey, out string rootPrefix, out string mapPrefix, out TextAsset sceneAsset, CurrentMapDefinition definition = null)
        {
            rootPrefix = null;
            mapPrefix = null;
            sceneAsset = null;
            if (string.IsNullOrEmpty(mapKey)) return false;

            // 仅加载正式保留的角色同款极清画风目录（32K 优先，16K 兜底；WebGL 通过 TextureImporter 自动降半压缩）。
            definition ??= CurrentMapCatalog.Find(mapKey);
            bool signed = !string.IsNullOrEmpty(definition?.Plan2SceneSha256);
            string[] candidates = { Plan2_32KCharStyleRootPrefix, Plan2_16KCharStyleRootPrefix };

            for (int i = 0; i < candidates.Length; i++)
            {
                string r = candidates[i];
                string mp = r + mapKey + "/" + (signed ? definition.Revision + "/" : "");
                var asset = Resources.Load<TextAsset>(mp + "scene");
                if (asset != null)
                {
                    if (signed)
                    {
                        using var sha = System.Security.Cryptography.SHA256.Create();
                        var bytes = System.Text.Encoding.UTF8.GetBytes(asset.text.Replace("\r\n", "\n"));
                        var digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                        if (!string.Equals(digest, definition.Plan2SceneSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException($"Plan 2 scene checksum mismatch: {mp}");
                    }
                    rootPrefix = r;
                    mapPrefix = mp;
                    sceneAsset = asset;
                    return true;
                }
            }
            return false;
        }

        /// <summary>同步 Plan 2 高清像素密度（解锁近景推镜上限，不破坏服务端导航坐标系）。</summary>
        public static bool TryApplyMetadataOverride(string mapKey, CurrentMapData data, CurrentMapDefinition definition = null)
        {
            if (string.IsNullOrEmpty(mapKey) || data == null) return false;
            definition ??= CurrentMapCatalog.Find(mapKey);
            if (!TryResolveTier(mapKey, out _, out _, out var sceneAsset, definition)) return false;

            Plan2SceneDoc doc;
            try { doc = JsonUtility.FromJson<Plan2SceneDoc>(sceneAsset.text); }
            catch { return false; }
            if (doc?.terrain == null) return false;

            if (!string.IsNullOrEmpty(definition?.Plan2SceneSha256))
            {
                var terrain = doc.terrain;
                if (doc.mapKey != mapKey || doc.sceneId != definition.SceneConfigId || doc.revision != data.Revision ||
                    doc.appearance != data.Appearance || doc.layoutSha256 != data.LayoutSha256 ||
                    !terrain.tiled || !terrain.streaming || terrain.plate != "plates/overview_4k" ||
                    terrain.masterWidth <= 0 || terrain.masterHeight <= 0 ||
                    terrain.masterWidth > 32768 || terrain.masterHeight > 32768) return false;
                const int size = 2048;
                int columns = (terrain.masterWidth + size - 1) / size;
                int rows = (terrain.masterHeight + size - 1) / size;
                if (terrain.tiles == null || terrain.tiles.Length != columns * rows) return false;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < terrain.tiles.Length; ++i)
                {
                    var tile = terrain.tiles[i];
                    int x = i % columns * size, y = i / columns * size;
                    if (tile == null || !MapDeliveryContract.IsKey(tile.id) || !ids.Add(tile.id) ||
                        tile.texture != "tiles/" + tile.id || tile.x != x || tile.y != y ||
                        tile.width != Math.Min(size, terrain.masterWidth - x) ||
                        tile.height != Math.Min(size, terrain.masterHeight - y)) return false;
                }
            }

            float effW = data.EffectiveWorldRect.width > 0f ? data.EffectiveWorldRect.width : data.WorldRect.width;
            if (doc.terrain.masterWidth > 0 && effW > 0.1f)
            {
                float ppu = doc.terrain.masterWidth / effW;
                if (ppu > data.PixelsPerWorldUnit) data.SetPixelsPerWorldUnit(ppu);
            }
            return true;
        }

        public static CurrentMapPlan2Scene TryAttach(GameObject mapRoot, TianyongMapInstance instance, CurrentMapDefinition definition)
        {
            if (mapRoot == null || definition == null || string.IsNullOrEmpty(definition.Key)) return null;
            if (!TryResolveTier(definition.Key, out var rootPrefix, out var mapPrefix, out var sceneAsset, definition))
            {
                if (!string.IsNullOrEmpty(definition.Plan2SceneSha256))
                    throw new InvalidOperationException($"Signed Plan 2 scene disappeared: {definition.Key}");
                return null;
            }

            Plan2SceneDoc doc;
            try { doc = JsonUtility.FromJson<Plan2SceneDoc>(sceneAsset.text); }
            catch (Exception error)
            {
                Debug.LogError($"[CurrentMapPlan2] {definition.Key} scene manifest parse failed; falling back: {error.Message}");
                return null;
            }
            if (doc?.terrain == null) return null;

            var comp = mapRoot.GetComponent<CurrentMapPlan2Scene>();
            if (comp == null) comp = mapRoot.AddComponent<CurrentMapPlan2Scene>();
            if (!comp.Build(mapRoot, rootPrefix, mapPrefix, doc, definition))
            {
                DestroyOwned(comp);
                return null;
            }
            instance?.ConfigurePlan2Scene(comp);
            return comp;
        }

        private bool Build(GameObject mapRoot, string rootPrefix, string mapPrefix, Plan2SceneDoc doc, CurrentMapDefinition definition)
        {
            bool hasTiles = doc.terrain.tiled && doc.terrain.tiles != null && doc.terrain.tiles.Length > 0;
            bool hasPlate = !string.IsNullOrEmpty(doc.terrain.plate);
            if (!hasTiles && !hasPlate) return false;

            // 隐藏旧底图并停用旧分片流式加载，避免双重绘制与显存浪费
            var legacyGround = mapRoot.transform.Find(CurrentMapBuilder.GroundName);
            if (legacyGround != null) legacyGround.gameObject.SetActive(false);
            var legacyStreaming = mapRoot.GetComponent<CurrentMapTileStreaming>();
            if (legacyStreaming != null)
            {
                legacyStreaming.ReleaseAll();
                legacyStreaming.enabled = false;
            }

            ActiveTierRoot = rootPrefix;
            Rect worldRect = definition.WorldRect;
            Rect effRect = definition.EffectiveWorldRect.width > 0f && definition.EffectiveWorldRect.height > 0f
                ? definition.EffectiveWorldRect
                : worldRect;
            if (worldRect.width <= 0f || worldRect.height <= 0f) worldRect = effRect;

            var plan2Root = new GameObject(Plan2RootName);
            plan2Root.transform.SetParent(mapRoot.transform, false);

            // 1. 地表（支持 <=2048 流式瓦片 + 可选底板预览防空白闪帧）
            if (hasTiles)
            {
                float mw = doc.terrain.masterWidth > 0 ? doc.terrain.masterWidth : (doc.worldRect != null ? doc.worldRect.width : effRect.width);
                float mh = doc.terrain.masterHeight > 0 ? doc.terrain.masterHeight : (doc.worldRect != null ? doc.worldRect.height : effRect.height);

                // 若同目录存在 overview_4k，先垫一张轻底板防快速传送瞬帧露底
                if (hasPlate)
                {
                    var ovTex = LoadPlan2Texture(rootPrefix, mapPrefix, doc.terrain.plate);
                    if (ovTex != null)
                        CreateTerrainQuad(plan2Root.transform, "Plan2_OverviewBackdrop", effRect, OverviewHeightY, ovTex, (int)RenderQueue.Geometry - 1);
                }

                for (int i = 0; i < doc.terrain.tiles.Length; i++)
                {
                    var t = doc.terrain.tiles[i];
                    if (t == null || string.IsNullOrEmpty(t.texture)) continue;
                    float cx = effRect.xMin + effRect.width * ((t.x + t.width * 0.5f) / mw);
                    float cz = effRect.yMax - effRect.height * ((t.y + t.height * 0.5f) / mh);
                    float qw = effRect.width * (t.width / mw);
                    float qh = effRect.height * (t.height / mh);
                    var bounds = new Rect(cx - qw * 0.5f, cz - qh * 0.5f, qw, qh);

                    if (doc.terrain.streaming)
                    {
                        _streamingSlots.Add(new StreamingTileSlot
                        {
                            Parent = plan2Root.transform,
                            MaterialName = $"Plan2_{definition.Key}_{t.id}",
                            Id = t.id,
                            RootPrefix = rootPrefix,
                            MapPrefix = mapPrefix,
                            RelTexture = t.texture,
                            WorldBounds = bounds,
                        });
                    }
                    else
                    {
                        var tileTex = LoadPlan2Texture(rootPrefix, mapPrefix, t.texture);
                        if (tileTex != null)
                            CreateTerrainQuad(plan2Root.transform, "Tile_" + t.id, bounds, GroundHeightY, tileTex, (int)RenderQueue.Geometry);
                    }
                }
            }
            else
            {
                var plateTex = LoadPlan2Texture(rootPrefix, mapPrefix, doc.terrain.plate);
                if (plateTex == null) return false;
                CreateTerrainQuad(plan2Root.transform, "Plan2_TerrainPlate", effRect, GroundHeightY, plateTex, (int)RenderQueue.Geometry);
            }

            // 2. 构建共享透明道家 Q 版节庆 + 十二生肖物件
            var spriteMap = new Dictionary<string, (Sprite sprite, PropSpecDoc spec)>(StringComparer.Ordinal);
            if (doc.props != null)
            {
                for (int i = 0; i < doc.props.Length; i++)
                {
                    var spec = doc.props[i];
                    if (spec == null || string.IsNullOrEmpty(spec.id)) continue;
                    var tex = LoadPlan2Texture(rootPrefix, mapPrefix, spec.texture);
                    if (tex == null) continue;
                    float px = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[0] : 0.5f;
                    float py = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[1] : 0.08f;
                    float ppu = spec.worldHeightM > 0.01f ? tex.height / spec.worldHeightM : 64f;
                    var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(px, py), ppu, 0, SpriteMeshType.FullRect);
                    sprite.name = spec.id;
                    _ownedSprites.Add(sprite);
                    spriteMap[spec.id] = (sprite, spec);
                }
            }

            if (doc.placements != null && doc.placements.Length > 0)
            {
                var propsRoot = new GameObject("[Plan2Props]");
                propsRoot.transform.SetParent(plan2Root.transform, false);
                var shadowSprite = EnsureSharedShadowSprite();
                var propOcclusionMat = MapOcclusionRenderer.ResolvePropOcclusionMaterial();
                var groundOverlayMat = MapOcclusionRenderer.ResolveGroundOverlayMaterial();

                float srcX = doc.worldRect != null ? doc.worldRect.x : 0f;
                float srcY = doc.worldRect != null ? doc.worldRect.y : 0f;
                float srcW = doc.worldRect != null && doc.worldRect.width > 0f ? doc.worldRect.width : effRect.width;
                float srcH = doc.worldRect != null && doc.worldRect.height > 0f ? doc.worldRect.height : effRect.height;
                float scaleRatio = effRect.height / srcH;
                int minMapOrder = Mathf.RoundToInt(-worldRect.yMax * 10f);

                SpawnedPropCount = 0;
                for (int i = 0; i < doc.placements.Length; i++)
                {
                    var pl = doc.placements[i];
                    if (pl == null || !spriteMap.TryGetValue(pl.prop, out var entry)) continue;

                    float wx = effRect.xMin + ((pl.x - srcX) / srcW) * effRect.width;
                    float wz = effRect.yMin + ((pl.z - srcY) / srcH) * effRect.height;
                    float plScale = pl.scale > 0.01f ? pl.scale : 1f;
                    float s = plScale * scaleRatio;

                    var go = new GameObject($"Prop_{i:00}_{pl.prop}");
                    go.transform.SetParent(propsRoot.transform, false);

                    bool isDecal = string.Equals(entry.spec.occlusionClass, "decal", StringComparison.OrdinalIgnoreCase);
                    bool isLow = string.Equals(entry.spec.occlusionClass, "low", StringComparison.OrdinalIgnoreCase);
                    bool isEave = string.Equals(entry.spec.occlusionClass, "eave", StringComparison.OrdinalIgnoreCase);
                    float sortWorldZ = pl.sortZ > 0.01f
                        ? (effRect.yMin + ((pl.sortZ - srcY) / srcH) * effRect.height)
                        : wz;
                    float posY = isDecal
                        ? (GroundHeightY + 0.004f)
                        : isLow
                            ? LowPropHeightY
                            : propOcclusionMat != null
                                ? OcclusionDepthMapper.WorldZToDepthY(sortWorldZ, worldRect) + (isEave ? 0.02f : 0f)
                                : PropHeightY;
                    go.transform.localPosition = new Vector3(wx, posY, wz);
                    go.transform.localRotation = Quaternion.Euler(90f, -pl.rotateDeg, 0f);
                    go.transform.localScale = new Vector3(s, s, 1f);

                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = entry.sprite;
                    sr.flipX = pl.flipX;
                    sr.spriteSortPoint = SpriteSortPoint.Pivot;
                    if (isDecal || isLow)
                    {
                        if (groundOverlayMat != null) sr.sharedMaterial = groundOverlayMat;
                    }
                    else if (propOcclusionMat != null)
                    {
                        sr.sharedMaterial = propOcclusionMat;
                    }
                    sr.sortingOrder = isDecal
                        ? (minMapOrder - 350)
                        : isLow
                            ? (minMapOrder - 200)
                            : Mathf.RoundToInt(-sortWorldZ * 10f) + (isEave ? 5 : 0);

                    if (entry.spec.castShadow && !isDecal && !isEave && shadowSprite != null)
                    {
                        var sh = new GameObject("ContactShadow");
                        sh.transform.SetParent(go.transform, false);
                        bool customSh = pl.shadowRx > 0.01f && pl.shadowRy > 0.01f;
                        sh.transform.localPosition = customSh
                            ? new Vector3(pl.shadowDx / plScale, -pl.shadowDy / plScale, -(ShadowHeightY - posY))
                            : new Vector3(0.45f, -0.25f, -(ShadowHeightY - posY));
                        sh.transform.localRotation = Quaternion.Euler(0f, 0f, -pl.rotateDeg - pl.shadowAngleDeg);
                        float shW = customSh ? (pl.shadowRx * 2f / plScale) : Math.Max(1.5f, entry.spec.worldWidthM * 0.72f);
                        float shH = customSh ? (pl.shadowRy * 2f / plScale) : (shW * 0.28f);
                        sh.transform.localScale = new Vector3(shW, shH, 1f);
                        var shSr = sh.AddComponent<SpriteRenderer>();
                        shSr.sprite = shadowSprite;
                        if (groundOverlayMat != null) shSr.sharedMaterial = groundOverlayMat;
                        float op = pl.shadowOpacity > 0.01f ? Mathf.Clamp(pl.shadowOpacity, 0.05f, 0.65f) : 0.30f;
                        shSr.color = new Color(0.18f, 0.14f, 0.10f, op * 0.78f);
                        shSr.sortingOrder = minMapOrder - 500;
                    }

                    string resolvedLayer = ResolveFestivalLayer(pl.layer, entry.spec.festivalLayer);
                    if (string.Equals(resolvedLayer, "spring", StringComparison.OrdinalIgnoreCase))
                        _springObjects.Add(go);
                    else if (string.Equals(resolvedLayer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                        _midAutumnObjects.Add(go);
                    SpawnedPropCount++;
                }
            }

            SetAppearance(definition.Appearance);
            // 首帧立即围绕出生点预载核心可视片，进图零白屏
            TickRect(new Rect(definition.Spawn.x - 45f, definition.Spawn.z - 30f, 90f, 60f));
            return true;
        }

        private void CreateTerrainQuad(Transform parent, string name, Rect bounds, float y, Texture2D tex, int renderQueue)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = new Vector3(bounds.center.x, y, bounds.center.y);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(bounds.width, bounds.height, 1f);
            var col = quad.GetComponent<Collider>();
            if (col != null) DestroyOwned(col);

            var mat = CurrentMapSurfaceMaterial.Create(name, tex, true, renderQueue);
            ApplyHdClarity(mat);
            _ownedMaterials.Add(mat);

            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static string ResolveFestivalLayer(string placementLayer, string specFestivalLayer)
        {
            if (string.Equals(placementLayer, "spring", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(placementLayer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                return placementLayer;
            if (string.Equals(specFestivalLayer, "spring", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(specFestivalLayer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                return specFestivalLayer;
            return placementLayer ?? "common";
        }

        public void SetAppearance(string appearance)
        {
            bool isMidAutumn = string.Equals(appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            bool isNormal = string.Equals(appearance, "normal", StringComparison.OrdinalIgnoreCase);
            ActiveAppearance = isMidAutumn ? "mid-autumn" : (isNormal ? "normal" : "spring");
            bool showSpring = !isMidAutumn && !isNormal;
            bool showMidAutumn = isMidAutumn;
            for (int i = 0; i < _springObjects.Count; i++)
                if (_springObjects[i] != null) _springObjects[i].SetActive(showSpring);
            for (int i = 0; i < _midAutumnObjects.Count; i++)
                if (_midAutumnObjects[i] != null) _midAutumnObjects[i].SetActive(showMidAutumn);
        }

        public void Tick(Camera camera, Vector3? worldFocus = null)
        {
            if (_streamingSlots.Count == 0 || !isActiveAndEnabled) return;
            Rect vis;
            if (camera != null && TryComputeCameraGroundRect(camera, out var camRect))
            {
                vis = camRect;
            }
            else if (worldFocus.HasValue)
            {
                vis = new Rect(worldFocus.Value.x - 45f, worldFocus.Value.z - 30f, 90f, 60f);
            }
            else
            {
                return;
            }
            TickRect(vis);
        }

        private void TickRect(Rect vis)
        {
            if (_streamingSlots.Count == 0) return;
            float tileW = _streamingSlots[0].WorldBounds.width;
            float tileH = _streamingSlots[0].WorldBounds.height;
            float loadPadX = tileW * 0.75f, loadPadZ = tileH * 0.75f;
            float unloadPadX = tileW * 1.6f, unloadPadZ = tileH * 1.6f;
            var loadRect = Rect.MinMaxRect(vis.xMin - loadPadX, vis.yMin - loadPadZ, vis.xMax + loadPadX, vis.yMax + loadPadZ);
            var keepRect = Rect.MinMaxRect(vis.xMin - unloadPadX, vis.yMin - unloadPadZ, vis.xMax + unloadPadX, vis.yMax + unloadPadZ);

            for (int i = 0; i < _streamingSlots.Count; i++)
            {
                var slot = _streamingSlots[i];
                if (slot.Quad == null)
                {
                    if (!slot.WorldBounds.Overlaps(loadRect)) continue;
                    var tex = LoadPlan2Texture(slot.RootPrefix, slot.MapPrefix, slot.RelTexture);
                    if (tex == null) continue;
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "Tile_" + slot.Id;
                    quad.transform.SetParent(slot.Parent, false);
                    quad.transform.localPosition = new Vector3(slot.WorldBounds.center.x, GroundHeightY, slot.WorldBounds.center.y);
                    quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    quad.transform.localScale = new Vector3(slot.WorldBounds.width, slot.WorldBounds.height, 1f);
                    var col = quad.GetComponent<Collider>();
                    if (col != null) DestroyOwned(col);

                    var mat = CurrentMapSurfaceMaterial.Create(slot.MaterialName, tex, true, (int)RenderQueue.Geometry);
                    ApplyHdClarity(mat);
                    var mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;

                    slot.Quad = quad;
                    slot.Mat = mat;
                    slot.Tex = tex;
                }
                else if (!slot.WorldBounds.Overlaps(keepRect))
                {
                    UnloadSlot(slot);
                }
            }
        }

        private static bool TryComputeCameraGroundRect(Camera camera, out Rect rect)
        {
            var plane = new Plane(Vector3.up, new Vector3(0f, GroundHeightY, 0f));
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            int hits = 0;
            for (int sy = 0; sy <= 1; sy++)
            {
                for (int sx = 0; sx <= 1; sx++)
                {
                    var ray = camera.ViewportPointToRay(new Vector3(sx, sy, 0f));
                    if (plane.Raycast(ray, out float enter) && enter > 0f)
                    {
                        var pt = ray.GetPoint(enter);
                        if (pt.x < minX) minX = pt.x;
                        if (pt.x > maxX) maxX = pt.x;
                        if (pt.z < minZ) minZ = pt.z;
                        if (pt.z > maxZ) maxZ = pt.z;
                        hits++;
                    }
                }
            }
            if (hits == 4)
            {
                rect = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
                return true;
            }
            rect = default;
            return false;
        }

        private static Texture2D LoadPlan2Texture(string rootPrefix, string mapPrefix, string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            if (relPath.StartsWith("shared_props/", StringComparison.OrdinalIgnoreCase))
            {
                return Resources.Load<Texture2D>(rootPrefix + relPath)
                    ?? Resources.Load<Texture2D>(Plan2_16KCharStyleRootPrefix + relPath)
                    ?? Resources.Load<Texture2D>(mapPrefix + relPath);
            }
            return Resources.Load<Texture2D>(mapPrefix + relPath)
                ?? Resources.Load<Texture2D>(rootPrefix + relPath)
                ?? Resources.Load<Texture2D>(Plan2_16KCharStyleRootPrefix + relPath);
        }

        private static void ApplyHdClarity(Material mat)
        {
            if (mat == null) return;
            if (_sharedMicroDetailTex == null)
            {
                _sharedMicroDetailTex = Resources.Load<Texture2D>(Plan2_16KCharStyleRootPrefix + "shared_props/ground_micro_detail");
            }
            if (mat.HasProperty("_SharpenStrength")) mat.SetFloat("_SharpenStrength", 0.55f);
            if (mat.HasProperty("_DetailTex") && _sharedMicroDetailTex != null) mat.SetTexture("_DetailTex", _sharedMicroDetailTex);
            if (mat.HasProperty("_DetailWorldScale")) mat.SetFloat("_DetailWorldScale", 0.22f);
            if (mat.HasProperty("_DetailStrength")) mat.SetFloat("_DetailStrength", _sharedMicroDetailTex != null ? 0.16f : 0f);
        }

        private static Sprite EnsureSharedShadowSprite()
        {
            if (_sharedShadowSprite != null) return _sharedShadowSprite;
            const int size = 64;
            _sharedShadowTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Plan2ContactShadowTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.25f, 1.0f, d));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            _sharedShadowTex.SetPixels32(pixels);
            _sharedShadowTex.Apply(false, true);
            _sharedShadowSprite = Sprite.Create(_sharedShadowTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return _sharedShadowSprite;
        }

        private static void UnloadSlot(StreamingTileSlot slot)
        {
            if (slot.Quad != null) { DestroyOwned(slot.Quad); slot.Quad = null; }
            if (slot.Mat != null) { DestroyOwned(slot.Mat); slot.Mat = null; }
            if (slot.Tex != null) { Resources.UnloadAsset(slot.Tex); slot.Tex = null; }
        }

        public void ReleaseAll()
        {
            for (int i = 0; i < _streamingSlots.Count; i++) UnloadSlot(_streamingSlots[i]);
            _streamingSlots.Clear();
            for (int i = 0; i < _ownedSprites.Count; i++) DestroyOwned(_ownedSprites[i]);
            for (int i = 0; i < _ownedMaterials.Count; i++) DestroyOwned(_ownedMaterials[i]);
            _ownedSprites.Clear();
            _ownedMaterials.Clear();
            _springObjects.Clear();
            _midAutumnObjects.Clear();
        }

        private void OnDestroy() => ReleaseAll();

        private static void DestroyOwned(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
