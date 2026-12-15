using System;
using System.Collections.Generic;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    using Object = UnityEngine.Object;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 路线 A 共享组件库模块化高清场景运行时：
    /// 当 Resources/World/ModularMaps/Scenes/{mapKey}/modular-scene.json 存在时自动接管地表与透明组件层：
    /// 1. 4 层无缝 1024x1024 共享地表（8m 平铺 = 全局恒定 128 PPU、零拼缝、WorldRect 全域无缝延展零黑边、含实时水波）；
    /// 2. 独立透明建筑/植被/码头/船只/摆件全部复用 Shared 贴图库，按脚底 SpriteSortPoint.Pivot 与主角（-z*10）真遮挡；
    /// 3. 春节/中秋装饰层原地显隐切换，不重画整张地图。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CurrentMapModularScene : MonoBehaviour
    {
        public const string SharedResourcePrefix = "World/ModularMaps/Shared/";
        public const string ScenesResourcePrefix = "World/ModularMaps/Scenes/";
        public const string ModularRootName = "[ModularScene]";
        public const string TerrainShaderResourcePath = "World/Shaders/CurrentMapModularTerrain";
        public const string TerrainShaderName = "World/CurrentMapModularTerrain";

        private const float TerrainHeightY = -0.044f;
        private const float ShadowHeightY = -0.041f;
        private const float DecalHeightY = -0.036f;
        private const float LowPropHeightY = -0.026f;
        private const float PropHeightY = 0.0f;

        [Serializable]
        private sealed class ModularSceneDoc
        {
            public int schemaVersion;
            public string mapKey;
            public uint sceneId;
            public string name;
            public RectDoc worldRect;
            public NavigationDoc navigation;
            public TerrainDoc terrain;
            public PropSpecDoc[] props;
            public PlacementDoc[] placements;
        }

        [Serializable]
        private sealed class NavigationDoc
        {
            public bool enabled;
            public string walkmask;
            public float cellSize;
            public int columns;
            public int rows;
            public float spawnX;
            public float spawnZ;
            public float pixelsPerWorldUnit;
        }

        [Serializable]
        private sealed class RectDoc { public float x, y, width, height; }

        [Serializable]
        private sealed class TerrainDoc
        {
            public string plate;
            public string macroMap;
            public bool tintOnly;
            public float detailStrength;
            public bool isoPlaza;
            public string splatMap;
            public float repeatMeters;
            public string plaza;
            public string path;
            public string grass;
            public string water;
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
        }

        private static Texture2D _sharedShadowTex;
        private static Sprite _sharedShadowSprite;

        private readonly List<GameObject> _springObjects = new();
        private readonly List<GameObject> _midAutumnObjects = new();
        private readonly List<Sprite> _ownedSprites = new();
        private readonly List<Material> _ownedMaterials = new();

        public string ActiveAppearance { get; private set; } = "spring";
        public int SpawnedPropCount { get; private set; }

        /// <summary>
        /// 若模块化场景清单声明了独立高可走率导航（如 320x200m / ≥80% 可走 / 128 PPU），
        /// 在不破坏 QdaoMaps20261102 原签名底图的前提下覆盖运行期世界边界、可行走掩码与镜头近景缩放密度。
        /// </summary>
        public static bool TryApplyNavigationOverride(string mapKey, CurrentMapData data)
        {
            if (string.IsNullOrEmpty(mapKey) || data == null) return false;
            string sceneFolder = ScenesResourcePrefix + mapKey + "/";
            var jsonAsset = Resources.Load<TextAsset>(sceneFolder + "modular-scene");
            if (jsonAsset == null) return false;

            ModularSceneDoc doc;
            try { doc = JsonUtility.FromJson<ModularSceneDoc>(jsonAsset.text); }
            catch { return false; }
            if (doc == null) return false;

            // 即使不替换导航，只要采用 128 PPU 无缝地表也同步放开近景推镜上限
            float targetPpu = doc.navigation != null && doc.navigation.pixelsPerWorldUnit > 0f
                ? doc.navigation.pixelsPerWorldUnit
                : (doc.terrain != null && string.IsNullOrEmpty(doc.terrain.plate) && doc.terrain.repeatMeters > 0.1f
                    ? 1024f / doc.terrain.repeatMeters
                    : 0f);
            if (targetPpu > data.PixelsPerWorldUnit) data.SetPixelsPerWorldUnit(targetPpu);

            var nav = doc.navigation;
            if (nav == null || !nav.enabled || doc.worldRect == null || doc.worldRect.width <= 0f || doc.worldRect.height <= 0f)
                return false;
            if (nav.cellSize < 0.5f || nav.columns < 1 || nav.rows < 1) return false;

            string maskName = string.IsNullOrEmpty(nav.walkmask) ? "walkmask" : nav.walkmask;
            var maskAsset = Resources.Load<TextAsset>(sceneFolder + maskName);
            if (maskAsset == null) return false;

            byte[] mask;
            try { mask = Convert.FromBase64String(maskAsset.text.Trim()); }
            catch { return false; }
            int bits = nav.columns * nav.rows;
            if (mask.Length != (bits + 7) / 8) return false;

            var rect = new Rect(doc.worldRect.x, doc.worldRect.y, doc.worldRect.width, doc.worldRect.height);
            var spawn = new Vector3(nav.spawnX, 0f, nav.spawnZ);
            data.ApplyModularNavigationOverride(rect, rect, spawn, nav.cellSize, nav.columns, nav.rows, mask, targetPpu > 0f ? targetPpu : 128f);
            return true;
        }

        public static CurrentMapModularScene TryAttach(GameObject mapRoot, TianyongMapInstance instance, CurrentMapDefinition definition)
        {
            if (mapRoot == null || definition == null || string.IsNullOrEmpty(definition.Key)) return null;
            string sceneFolder = ScenesResourcePrefix + definition.Key + "/";
            var jsonAsset = Resources.Load<TextAsset>(sceneFolder + "modular-scene");
            if (jsonAsset == null) return null;

            ModularSceneDoc doc;
            try { doc = JsonUtility.FromJson<ModularSceneDoc>(jsonAsset.text); }
            catch (Exception error)
            {
                Debug.LogError($"[CurrentMapModular] {definition.Key} manifest cannot be parsed; falling back to the regular base map: {error.Message}");
                return null;
            }
            if (doc == null || doc.terrain == null || doc.props == null || doc.placements == null) return null;

            var comp = mapRoot.GetComponent<CurrentMapModularScene>();
            if (comp == null) comp = mapRoot.AddComponent<CurrentMapModularScene>();
            if (!comp.Build(mapRoot, sceneFolder, doc, definition))
            {
                DestroyOwned(comp);
                return null;
            }
            return comp;
        }

        private static Texture2D LoadModularTexture(string sceneFolder, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return Resources.Load<Texture2D>(sceneFolder + path)
                ?? Resources.Load<Texture2D>(SharedResourcePrefix + path);
        }

        private bool Build(GameObject mapRoot, string sceneFolder, ModularSceneDoc doc, CurrentMapDefinition definition)
        {
            bool usePlate = !string.IsNullOrEmpty(doc.terrain.plate);
            Texture2D plateTex = null;
            Texture2D macroTex = null;
            Shader shader = null;
            Texture2D splat = null, layerR = null, layerG = null, layerB = null, layerA = null;

            if (usePlate)
            {
                plateTex = LoadModularTexture(sceneFolder, doc.terrain.plate);
                if (plateTex == null)
                {
                    Debug.LogWarning($"[CurrentMapModular] {definition.Key} hand-painted terrain plate is missing; falling back to the regular base map: {doc.terrain.plate}");
                    return false;
                }
            }
            else
            {
                shader = Resources.Load<Shader>(TerrainShaderResourcePath) ?? Shader.Find(TerrainShaderName);
                if (shader == null || !shader.isSupported)
                {
                    Debug.LogWarning("[CurrentMapModular] CurrentMapModularTerrain shader is missing; falling back to the regular base map.");
                    return false;
                }

                splat = LoadModularTexture(sceneFolder, doc.terrain.splatMap);
                layerR = LoadModularTexture(sceneFolder, doc.terrain.plaza);
                layerG = LoadModularTexture(sceneFolder, doc.terrain.path);
                layerB = LoadModularTexture(sceneFolder, doc.terrain.grass);
                layerA = LoadModularTexture(sceneFolder, doc.terrain.water);
                if (!string.IsNullOrEmpty(doc.terrain.macroMap))
                    macroTex = LoadModularTexture(sceneFolder, doc.terrain.macroMap);
                if (splat == null || layerR == null || layerG == null || layerB == null || layerA == null)
                {
                    Debug.LogWarning($"[CurrentMapModular] {definition.Key} seamless ground texture is missing; falling back to the regular base map.");
                    return false;
                }
            }

            // 隐藏旧平面底图并停用旧分片流式加载，彻底零重绘冗余
            var legacyGround = mapRoot.transform.Find(CurrentMapBuilder.GroundName);
            if (legacyGround != null) legacyGround.gameObject.SetActive(false);
            var legacyStreaming = mapRoot.GetComponent<CurrentMapTileStreaming>();
            if (legacyStreaming != null)
            {
                legacyStreaming.ReleaseAll();
                legacyStreaming.enabled = false;
            }

            Rect worldRect = definition.WorldRect;
            Rect effRect = definition.EffectiveWorldRect.width > 0f && definition.EffectiveWorldRect.height > 0f
                ? definition.EffectiveWorldRect
                : worldRect;
            if (worldRect.width <= 0f || worldRect.height <= 0f) worldRect = effRect;

            float srcX = doc.worldRect != null ? doc.worldRect.x : 0f;
            float srcY = doc.worldRect != null ? doc.worldRect.y : 0f;
            float srcW = doc.worldRect != null && doc.worldRect.width > 0f ? doc.worldRect.width : effRect.width;
            float srcH = doc.worldRect != null && doc.worldRect.height > 0f ? doc.worldRect.height : effRect.height;
            float repeatM = doc.terrain.repeatMeters > 0.1f ? doc.terrain.repeatMeters : 8f;

            // 单一顶层容器，保持 mapRoot 子节点结构整洁
            var modularRoot = new GameObject(ModularRootName);
            modularRoot.transform.SetParent(mapRoot.transform, false);

            // 1. 铺设地表（支持 HD-2D 有机手绘透明底盘，或 4 层无缝 128 PPU 地表）
            var terrainGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            terrainGo.name = "CurrentMapModularTerrain";
            terrainGo.transform.SetParent(modularRoot.transform, false);
            Rect terrainRect = usePlate ? effRect : worldRect;
            terrainGo.transform.localPosition = new Vector3(terrainRect.center.x, TerrainHeightY, terrainRect.center.y);
            terrainGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            terrainGo.transform.localScale = new Vector3(terrainRect.width, terrainRect.height, 1f);
            var col = terrainGo.GetComponent<Collider>();
            if (col != null) DestroyOwned(col);

            Material terrainMat;
            if (usePlate)
            {
                terrainMat = CurrentMapSurfaceMaterial.Create(
                    "CurrentMapHd2dPlate:" + definition.Key,
                    plateTex,
                    true,
                    (int)UnityEngine.Rendering.RenderQueue.Geometry);
            }
            else
            {
                terrainMat = new Material(shader) { name = "CurrentMapModularTerrain:" + definition.Key };
                terrainMat.SetTexture("_SplatMap", splat);
                terrainMat.SetTexture("_PlazaTex", layerR);
                terrainMat.SetTexture("_PathTex", layerG);
                terrainMat.SetTexture("_GrassTex", layerB);
                terrainMat.SetTexture("_WaterTex", layerA);
                if (macroTex != null)
                {
                    terrainMat.SetTexture("_MacroMap", macroTex);
                    terrainMat.SetFloat("_MacroBlend", doc.terrain.tintOnly ? 2f : 1f);
                    terrainMat.SetFloat("_DetailStrength", doc.terrain.detailStrength > 0.01f ? doc.terrain.detailStrength : 0.95f);
                }
                else
                {
                    terrainMat.SetFloat("_MacroBlend", 0f);
                }
                terrainMat.SetFloat("_IsoPlaza", doc.terrain.isoPlaza ? 1f : 0f);
                terrainMat.SetVector("_TileScale", new Vector4(worldRect.width / repeatM, worldRect.height / repeatM, 0f, 0f));
                terrainMat.SetVector("_SplatUvTransform", new Vector4(
                    worldRect.width / effRect.width,
                    worldRect.height / effRect.height,
                    (worldRect.xMin - effRect.xMin) / effRect.width,
                    (worldRect.yMin - effRect.yMin) / effRect.height));
            }
            _ownedMaterials.Add(terrainMat);

            var mr = terrainGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = terrainMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // 2. 构建每个独立透明 Prop 的底边锚点 Sprite 缓存
            var spriteMap = new Dictionary<string, (Sprite sprite, PropSpecDoc spec)>(StringComparer.Ordinal);
            foreach (var spec in doc.props)
            {
                if (spec == null || string.IsNullOrEmpty(spec.id)) continue;
                var tex = LoadModularTexture(sceneFolder, spec.texture);
                if (tex == null) continue;
                float px = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[0] : 0.5f;
                float py = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[1] : 0.02f;
                float ppu = spec.worldHeightM > 0.01f ? tex.height / spec.worldHeightM : 64f;
                var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(px, py), ppu, 0, SpriteMeshType.FullRect);
                sprite.name = spec.id;
                _ownedSprites.Add(sprite);
                spriteMap[spec.id] = (sprite, spec);
            }

            // 3. 批量生成带接触投影、像素级顶视深度遮挡（角色走至门洞/建筑/树冠后自动半透明透视）的透明 Prop
            var propsRoot = new GameObject("[ModularProps]");
            propsRoot.transform.SetParent(modularRoot.transform, false);
            var shadowSprite = EnsureSharedShadowSprite();
            var propOcclusionMat = MapOcclusionRenderer.ResolvePropOcclusionMaterial();
            var groundOverlayMat = MapOcclusionRenderer.ResolveGroundOverlayMaterial();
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
                float posY = isDecal
                    ? DecalHeightY
                    : isLow
                        ? LowPropHeightY
                        : propOcclusionMat != null
                            ? OcclusionDepthMapper.WorldZToDepthY(wz, worldRect)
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
                // 与 QdaoBoySpriteAnimator.WorldSortingOrder（俯视相机 -z*10）严格同轨，保证主角与建筑按脚底 Z 真遮挡
                sr.sortingOrder = isDecal
                    ? (minMapOrder - 600)
                    : isLow
                        ? (minMapOrder - 200)
                        : Mathf.RoundToInt(-wz * 10f);

                // 柔和冷青接触投影（贴花不投射投影；其余始终位于桥面、建筑与主角下方）
                if (!isDecal && entry.spec.castShadow && shadowSprite != null)
                {
                    var sh = new GameObject("ContactShadow");
                    sh.transform.SetParent(go.transform, false);
                    bool customSh = pl.shadowRx > 0.01f && pl.shadowRy > 0.01f;
                    sh.transform.localPosition = customSh
                        ? new Vector3(pl.shadowDx / plScale, -pl.shadowDy / plScale, -(ShadowHeightY - posY))
                        : new Vector3(0.45f, -0.25f, -(ShadowHeightY - posY));
                    sh.transform.localRotation = Quaternion.identity;
                    float shW = customSh ? (pl.shadowRx * 2f / plScale) : Math.Max(1.5f, entry.spec.worldWidthM * 0.72f);
                    float shH = customSh ? (pl.shadowRy * 2f / plScale) : (shW * 0.28f);
                    sh.transform.localScale = new Vector3(shW, shH, 1f);
                    var shSr = sh.AddComponent<SpriteRenderer>();
                    shSr.sprite = shadowSprite;
                    if (groundOverlayMat != null) shSr.sharedMaterial = groundOverlayMat;
                    float op = pl.shadowOpacity > 0.01f ? pl.shadowOpacity : 0.34f;
                    shSr.color = new Color(0.10f, 0.20f, 0.22f, op);
                    shSr.sortingOrder = minMapOrder - 500;
                }

                if (string.Equals(pl.layer, "spring", StringComparison.OrdinalIgnoreCase))
                    _springObjects.Add(go);
                else if (string.Equals(pl.layer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                    _midAutumnObjects.Add(go);
                SpawnedPropCount++;
            }

            SetAppearance(definition.Appearance);
            return true;
        }

        public void SetAppearance(string appearance)
        {
            bool isMidAutumn = string.Equals(appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            ActiveAppearance = isMidAutumn ? "mid-autumn" : "spring";
            for (int i = 0; i < _springObjects.Count; i++)
                if (_springObjects[i] != null) _springObjects[i].SetActive(!isMidAutumn);
            for (int i = 0; i < _midAutumnObjects.Count; i++)
                if (_midAutumnObjects[i] != null) _midAutumnObjects[i].SetActive(isMidAutumn);
        }

        private static Sprite EnsureSharedShadowSprite()
        {
            if (_sharedShadowSprite != null) return _sharedShadowSprite;
            const int size = 64;
            _sharedShadowTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ModularContactShadowTex",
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

        private void OnDestroy()
        {
            foreach (var sp in _ownedSprites) DestroyOwned(sp);
            foreach (var mat in _ownedMaterials) DestroyOwned(mat);
            _ownedSprites.Clear();
            _ownedMaterials.Clear();
            _springObjects.Clear();
            _midAutumnObjects.Clear();
        }

        private static void DestroyOwned(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
