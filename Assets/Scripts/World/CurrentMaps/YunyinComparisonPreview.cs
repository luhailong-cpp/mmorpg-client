using System;
using System.Collections.Generic;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World.CurrentMaps
{
    using Object = UnityEngine.Object;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 独立离线对比预览：默认展示「方案 1 · 云隐仙府 16K 原生重画整图 (16384×9216 · 40×2048px)」，
    /// 并支持原地 0ms 切换至「方案 2 · HD-2D v2 有机手绘底盘 + 14 透明分层物件 (春节 / 中秋)」。
    /// 直接读取原版云隐仙府 source/walkmask，不受 ModularMaps 目录并发改动影响，无需连接服务器。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class YunyinComparisonPreview : MonoBehaviour
    {
        public enum PreviewMode
        {
            Plan1_16K = 0,
            Plan2_Hd2dSpring = 1,
            Plan2_Hd2dMidAutumn = 2,
        }

        private const string FallbackResourceRoot =
            "World/QdaoMaps20261102/yunyin-estate/yunyin-estate-20261128-v001/spring/d18e9e1be0694d14a204be227180971d5f9b20c99c6a5ac56bab45967fb6c518/";
        private const string Plan1TilePrefix = "World/ShowcasePreview/Plan1_16K/tiles/";
        private const string Plan2Prefix = "World/ShowcasePreview/Plan2_HD2D/";

        private const int Plan1Cols = 8;
        private const int Plan1Rows = 5;
        private const float Plan1TilePixels = 2048f;
        private const float Plan1MasterHeight = 9216f;

        private const float GroundHeightY = -0.044f;
        private const float ShadowHeightY = -0.041f;
        private const float LowPropHeightY = -0.026f;
        private const float PropHeightY = 0.0f;

        [SerializeField] private PreviewMode initialMode = PreviewMode.Plan1_16K;
        [SerializeField] private string characterId = QdaoCharacterCatalog.DefaultId;
        [SerializeField] private bool showHud = true;

        [Serializable]
        private sealed class Hd2dSceneDoc
        {
            public RectDoc worldRect;
            public TerrainDoc terrain;
            public PropSpecDoc[] props;
            public PlacementDoc[] placements;
        }

        [Serializable]
        private sealed class RectDoc { public float x, y, width, height; }

        [Serializable]
        private sealed class TerrainDoc { public string plate; }

        [Serializable]
        private sealed class PropSpecDoc
        {
            public string id;
            public string texture;
            public float[] pivotNorm;
            public float worldHeightM;
            public float worldWidthM;
            public string occlusionClass;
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

        private Camera _worldCamera;
        private Light _directionalLight;
        private TianyongCameraController _cameraController;
        private TianyongPlayerController _playerController;
        private TMP_Text _playerLabel;

        private GameObject _plan1Root;
        private GameObject _plan2Root;
        private readonly List<GameObject> _plan2SpringObjects = new();
        private readonly List<GameObject> _plan2MidAutumnObjects = new();
        private readonly List<Material> _ownedMaterials = new();
        private readonly List<Sprite> _ownedSprites = new();
        private Texture2D _shadowTex;
        private Sprite _shadowSprite;

        private PreviewMode _activeMode = PreviewMode.Plan1_16K;
        private int _plan1LoadedTiles;
        private int _plan2SpawnedProps;
        private string _errorMessage = string.Empty;

        private void Start()
        {
            try
            {
                ResolveSceneRig();
                var mapData = LoadOriginalYunyinData();
                var navigation = new TianyongNavigationGrid(
                    mapData.CellSize,
                    mapData.IsWalkable,
                    mapData.WorldRect,
                    mapData.EffectiveWorldRect);

                BuildGroundCollider(mapData.WorldRect);
                _plan1Root = BuildPlan1_16K(mapData.EffectiveWorldRect);
                _plan2Root = BuildPlan2_Hd2d(mapData.WorldRect, mapData.EffectiveWorldRect);

                SpawnPlayer(navigation, mapData.Spawn);

                _cameraController = new TianyongCameraController(_worldCamera, 8f, 55f, 22f);
                _cameraController.SetTheme(TianyongTheme.City, true);
                _cameraController.SetMapMinimumZoom(8f);
                _cameraController.SetWorldBounds(mapData.EffectiveWorldRect);
                _cameraController.SetTarget(_playerController.transform);
                TianyongLighting.Apply(TianyongTheme.City, _directionalLight);

                SetMode(initialMode);
                Debug.Log($"[YunyinComparisonPreview] Ready mode={_activeMode} plan1Tiles={_plan1LoadedTiles}/40 plan2Props={_plan2SpawnedProps}");
            }
            catch (Exception error)
            {
                _errorMessage = error.Message;
                Debug.LogError("[YunyinComparisonPreview] Init failed: " + error);
            }
        }

        private void Update()
        {
            if (_playerController == null || GameplayInputGate.IsKeyboardBlocked) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetMode(PreviewMode.Plan1_16K);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) SetMode(PreviewMode.Plan2_Hd2dSpring);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) SetMode(PreviewMode.Plan2_Hd2dMidAutumn);
            else if (Input.GetKeyDown(KeyCode.F5)) CycleCharacter();
        }

        private void LateUpdate()
        {
            _cameraController?.Tick(Time.deltaTime, !GameplayInputGate.IsPointerBlocked);
        }

        public void SetMode(PreviewMode mode)
        {
            _activeMode = mode;
            bool isPlan1 = mode == PreviewMode.Plan1_16K;
            if (_plan1Root != null) _plan1Root.SetActive(isPlan1);
            if (_plan2Root != null) _plan2Root.SetActive(!isPlan1);

            if (!isPlan1)
            {
                bool isMidAutumn = mode == PreviewMode.Plan2_Hd2dMidAutumn;
                for (int i = 0; i < _plan2SpringObjects.Count; i++)
                    if (_plan2SpringObjects[i] != null) _plan2SpringObjects[i].SetActive(!isMidAutumn);
                for (int i = 0; i < _plan2MidAutumnObjects.Count; i++)
                    if (_plan2MidAutumnObjects[i] != null) _plan2MidAutumnObjects[i].SetActive(isMidAutumn);
            }
        }

        private static CurrentMapData LoadOriginalYunyinData()
        {
            var def = CurrentMapCatalog.Find("yunyin-estate");
            string sourcePath = def != null ? def.SourcePath : FallbackResourceRoot + "source";
            string maskPath = def != null ? def.MaskPath : FallbackResourceRoot + "walkmask";
            string key = def != null ? def.AssetKey : "yunyin-estate";
            uint sceneId = def != null ? def.AssetSceneConfigId : 15u;

            var sourceAsset = Resources.Load<TextAsset>(sourcePath);
            if (sourceAsset == null)
                throw new InvalidOperationException("Missing original yunyin-estate source.json: " + sourcePath);
            var maskAsset = Resources.Load<TextAsset>(maskPath);
            if (maskAsset == null)
                throw new InvalidOperationException("Missing original yunyin-estate walkmask.txt: " + maskPath);

            // 直接解析原版 source + walkmask，绕开 ModularMaps 并发改动对云隐仙府坐标系的覆盖。
            return CurrentMapData.Parse(key, sceneId, sourceAsset.text, maskAsset.text);
        }

        private void BuildGroundCollider(Rect worldRect)
        {
            var floor = new GameObject(TianyongMapBuilder.GroundColliderName);
            floor.transform.SetParent(transform, false);
            var collider = floor.AddComponent<BoxCollider>();
            collider.center = new Vector3(worldRect.center.x, -0.55f, worldRect.center.y);
            collider.size = new Vector3(worldRect.width, 1f, worldRect.height);
        }

        private GameObject BuildPlan1_16K(Rect effRect)
        {
            var root = new GameObject("[Plan1_16K_Root]");
            root.transform.SetParent(transform, false);

            float tileW = effRect.width / Plan1Cols;
            float tileH = effRect.height * (Plan1TilePixels / Plan1MasterHeight);
            _plan1LoadedTiles = 0;

            for (int r = 1; r <= Plan1Rows; r++)
            {
                for (int c = 1; c <= Plan1Cols; c++)
                {
                    string tileName = $"r{r:00}_c{c:00}";
                    var tex = Resources.Load<Texture2D>(Plan1TilePrefix + tileName);
                    if (tex == null)
                    {
                        Debug.LogError("[YunyinComparisonPreview] Missing 16K tile: " + Plan1TilePrefix + tileName);
                        continue;
                    }

                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "Tile_" + tileName;
                    quad.transform.SetParent(root.transform, false);
                    float cx = effRect.xMin + (c - 0.5f) * tileW;
                    float cz = effRect.yMax - (r - 0.5f) * tileH;
                    quad.transform.localPosition = new Vector3(cx, GroundHeightY, cz);
                    quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    quad.transform.localScale = new Vector3(tileW, tileH, 1f);

                    var mc = quad.GetComponent<Collider>();
                    if (mc != null) DestroyOwned(mc);

                    var mat = CurrentMapSurfaceMaterial.Create(
                        "Plan1_16K_" + tileName,
                        tex,
                        true,
                        (int)RenderQueue.Geometry);
                    _ownedMaterials.Add(mat);

                    var mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    _plan1LoadedTiles++;
                }
            }

            return root;
        }

        private GameObject BuildPlan2_Hd2d(Rect worldRect, Rect effRect)
        {
            var root = new GameObject("[Plan2_HD2D_Root]");
            root.transform.SetParent(transform, false);

            var jsonAsset = Resources.Load<TextAsset>(Plan2Prefix + "scene");
            if (jsonAsset == null)
            {
                Debug.LogWarning("[YunyinComparisonPreview] Missing Plan 2 scene.json at " + Plan2Prefix + "scene");
                return root;
            }

            var doc = JsonUtility.FromJson<Hd2dSceneDoc>(jsonAsset.text);
            if (doc?.terrain == null || string.IsNullOrEmpty(doc.terrain.plate)) return root;

            var plateTex = Resources.Load<Texture2D>(Plan2Prefix + doc.terrain.plate);
            if (plateTex == null)
            {
                Debug.LogWarning("[YunyinComparisonPreview] Missing Plan 2 plate: " + Plan2Prefix + doc.terrain.plate);
                return root;
            }

            var plateQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plateQuad.name = "Plan2_TerrainPlate";
            plateQuad.transform.SetParent(root.transform, false);
            plateQuad.transform.localPosition = new Vector3(effRect.center.x, GroundHeightY, effRect.center.y);
            plateQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            plateQuad.transform.localScale = new Vector3(effRect.width, effRect.height, 1f);
            var col = plateQuad.GetComponent<Collider>();
            if (col != null) DestroyOwned(col);

            var plateMat = CurrentMapSurfaceMaterial.Create(
                "Plan2_HD2D_Plate",
                plateTex,
                true,
                (int)RenderQueue.Geometry);
            _ownedMaterials.Add(plateMat);

            var mr = plateQuad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = plateMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var spriteMap = new Dictionary<string, (Sprite sprite, PropSpecDoc spec)>(StringComparer.Ordinal);
            if (doc.props != null)
            {
                foreach (var spec in doc.props)
                {
                    if (spec == null || string.IsNullOrEmpty(spec.id)) continue;
                    var tex = Resources.Load<Texture2D>(Plan2Prefix + spec.texture);
                    if (tex == null) continue;
                    float px = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[0] : 0.5f;
                    float py = spec.pivotNorm != null && spec.pivotNorm.Length >= 2 ? spec.pivotNorm[1] : 0.05f;
                    float ppu = spec.worldHeightM > 0.01f ? tex.height / spec.worldHeightM : 64f;
                    var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(px, py), ppu, 0, SpriteMeshType.FullRect);
                    sprite.name = spec.id;
                    _ownedSprites.Add(sprite);
                    spriteMap[spec.id] = (sprite, spec);
                }
            }

            if (doc.placements == null) return root;

            var propsRoot = new GameObject("[Plan2_Props]");
            propsRoot.transform.SetParent(root.transform, false);
            var shadowSprite = EnsureShadowSprite();

            float srcX = doc.worldRect != null ? doc.worldRect.x : 0f;
            float srcY = doc.worldRect != null ? doc.worldRect.y : 0f;
            float srcW = doc.worldRect != null && doc.worldRect.width > 0f ? doc.worldRect.width : effRect.width;
            float srcH = doc.worldRect != null && doc.worldRect.height > 0f ? doc.worldRect.height : effRect.height;
            float scaleRatio = effRect.height / srcH;
            int minMapOrder = Mathf.RoundToInt(-worldRect.yMax * 10f);

            _plan2SpawnedProps = 0;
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
                bool isLow = string.Equals(entry.spec.occlusionClass, "low", StringComparison.OrdinalIgnoreCase);
                float posY = isLow ? LowPropHeightY : PropHeightY;
                go.transform.localPosition = new Vector3(wx, posY, wz);
                go.transform.localRotation = Quaternion.Euler(90f, -pl.rotateDeg, 0f);
                go.transform.localScale = new Vector3(s, s, 1f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = entry.sprite;
                sr.flipX = pl.flipX;
                sr.spriteSortPoint = SpriteSortPoint.Pivot;
                sr.sortingOrder = isLow ? (minMapOrder - 200) : Mathf.RoundToInt(-wz * 10f);

                if (entry.spec.castShadow && shadowSprite != null)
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
                    float op = pl.shadowOpacity > 0.01f ? pl.shadowOpacity : 0.30f;
                    shSr.color = new Color(0.10f, 0.20f, 0.22f, op);
                    shSr.sortingOrder = minMapOrder - 500;
                }

                if (string.Equals(pl.layer, "spring", StringComparison.OrdinalIgnoreCase))
                    _plan2SpringObjects.Add(go);
                else if (string.Equals(pl.layer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                    _plan2MidAutumnObjects.Add(go);

                _plan2SpawnedProps++;
            }

            return root;
        }

        private void SpawnPlayer(IMapNavigation navigation, Vector3 spawn)
        {
            var config = TianyongMapConfig.LoadDefault();
            var feet = TianyongPlayerController.ResolveFallbackSpawn(navigation, spawn, spawn);
            var prefab = config?.DebugPlayerPrefab;
            var player = prefab != null ? Instantiate(prefab, transform) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "[Plan1PreviewPlayer]";
            if (player.transform.parent == null) player.transform.SetParent(transform, true);
            player.transform.position = feet;

            characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
            QdaoBoySpriteAnimator.TryAttach(player, characterId);
            var displayName = QdaoCharacterCatalog.Find(characterId)?.Name ?? "云隐道童";
            _playerLabel = WorldNameplate.Create(player.transform, displayName, WorldNameplate.LocalPlayerColor);
            WorldLabelBillboard.Attach(_playerLabel.gameObject);

            _playerController = player.GetComponent<TianyongPlayerController>();
            if (_playerController == null) _playerController = player.AddComponent<TianyongPlayerController>();
            _playerController.Initialize(null, navigation, _worldCamera, config, spawn);
            _playerController.WarpTo(feet);
        }

        private void CycleCharacter()
        {
            var roster = QdaoCharacterCatalog.AvailableAll;
            if (roster == null || roster.Count == 0 || _playerController == null) return;
            int next = 0;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i].Id == characterId) { next = (i + 1) % roster.Count; break; }
            var nextId = roster[next].Id;
            if (QdaoBoySpriteAnimator.TryAttach(_playerController.gameObject, nextId))
            {
                characterId = nextId;
                if (_playerLabel != null) _playerLabel.text = roster[next].Name;
            }
        }

        private void ResolveSceneRig()
        {
            _worldCamera = Camera.main ?? FindAnyObjectByType<Camera>();
            if (_worldCamera == null)
            {
                var go = new GameObject("[MainCamera]");
                go.tag = "MainCamera";
                go.transform.SetParent(transform, false);
                _worldCamera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }

            foreach (var light in FindObjectsByType<Light>())
            {
                if (light.type != LightType.Directional) continue;
                _directionalLight = light;
                break;
            }
            if (_directionalLight == null)
            {
                var go = new GameObject("[TianyongSun]");
                go.transform.SetParent(transform, false);
                _directionalLight = go.AddComponent<Light>();
                _directionalLight.type = LightType.Directional;
            }
        }

        private Sprite EnsureShadowSprite()
        {
            if (_shadowSprite != null) return _shadowSprite;
            const int size = 64;
            _shadowTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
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
            _shadowTex.SetPixels32(pixels);
            _shadowTex.Apply(false, true);
            _shadowSprite = Sprite.Create(_shadowTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return _shadowSprite;
        }

        private void OnGUI()
        {
            if (!showHud) return;
            GUI.Box(new Rect(16f, 16f, 488f, 152f), "方案 1 · 云隐仙府离线对比预览（16K 整图 vs HD-2D）");
            GUI.Label(new Rect(30f, 44f, 460f, 24f), "WASD / 鼠标左键移动，滚轮缩放到近景看清晰度，F5 换角色，1/2/3 秒切");

            if (GUI.Button(new Rect(30f, 74f, 148f, 34f),
                _activeMode == PreviewMode.Plan1_16K ? "▶ 方案1·16K整图" : "方案1·16K整图"))
                SetMode(PreviewMode.Plan1_16K);

            if (GUI.Button(new Rect(186f, 74f, 148f, 34f),
                _activeMode == PreviewMode.Plan2_Hd2dSpring ? "▶ 方案2·HD2D春节" : "方案2·HD2D春节"))
                SetMode(PreviewMode.Plan2_Hd2dSpring);

            if (GUI.Button(new Rect(342f, 74f, 148f, 34f),
                _activeMode == PreviewMode.Plan2_Hd2dMidAutumn ? "▶ 方案2·HD2D中秋" : "方案2·HD2D中秋"))
                SetMode(PreviewMode.Plan2_Hd2dMidAutumn);

            string modeDesc = _activeMode switch
            {
                PreviewMode.Plan1_16K => $"当前：方案 1 · 16K 原生重画整图 (16384×9216 · {_plan1LoadedTiles}/40 片)",
                PreviewMode.Plan2_Hd2dSpring => $"当前：方案 2 · HD-2D v2 春节 (手绘底盘 + {_plan2SpawnedProps} 分层物件 · 12.4MB)",
                _ => $"当前：方案 2 · HD-2D v2 中秋 (手绘底盘 + {_plan2SpawnedProps} 分层物件 · 12.4MB)",
            };
            float zoom = _worldCamera != null ? _worldCamera.orthographicSize : 0f;
            string line = string.IsNullOrEmpty(_errorMessage)
                ? $"{modeDesc} | 视距 {zoom:F1}m"
                : "初始化失败：" + _errorMessage;
            GUI.Label(new Rect(30f, 118f, 460f, 36f), line);
        }

        private void OnDestroy()
        {
            foreach (var sp in _ownedSprites) DestroyOwned(sp);
            foreach (var mat in _ownedMaterials) DestroyOwned(mat);
            _ownedSprites.Clear();
            _ownedMaterials.Clear();
            if (_shadowSprite != null) DestroyOwned(_shadowSprite);
            if (_shadowTex != null) DestroyOwned(_shadowTex);
            _plan2SpringObjects.Clear();
            _plan2MidAutumnObjects.Clear();
            GameplayInputGate.ResetForTests();
        }

        private static void DestroyOwned(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
