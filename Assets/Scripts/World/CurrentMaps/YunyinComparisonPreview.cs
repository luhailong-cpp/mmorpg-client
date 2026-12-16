using System;
using System.Collections.Generic;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World.CurrentMaps
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 全游离线地图【原版 vs 方案2】实机对比与筛选标注预览器：
    /// 自动扫描 CurrentMapCatalog 中已在 ShowcasePreview/Plan2* 落盘的所有地图，
    /// 支持同位置/同视距 0ms 秒切【原版】【方案2·2K/4K/8K/16K 春节/中秋】，并在画面顶部居中醒目标注
    /// 当前方案标签与磁盘路径（不污染正式贴图像素），方便用户试完直接筛选与删除。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class YunyinComparisonPreview : MonoBehaviour
    {
        public enum PreviewMode
        {
            Original = 0,
            Plan2_Hd2dSpring = 2,
            Plan2_Hd2dMidAutumn = 3,
            Plan2_4KSpring = 4,
            Plan2_4KMidAutumn = 5,
            Plan2_8KSpring = 6,
            Plan2_8KMidAutumn = 7,
            Plan2_16KSpring = 8,
            Plan2_16KMidAutumn = 9,
        }

        private const string LegacyYunyinRoot =
            "World/QdaoMaps20261102/yunyin-estate/yunyin-estate-20261128-v001/spring/d18e9e1be0694d14a204be227180971d5f9b20c99c6a5ac56bab45967fb6c518/";
        private const string Plan2RootPrefix = "World/ShowcasePreview/Plan2/";
        private const string Plan2_4KRootPrefix = "World/ShowcasePreview/Plan2_4K/";
        private const string Plan2_8KRootPrefix = "World/ShowcasePreview/Plan2_8K/";
        private const string Plan2_8KWebglRootPrefix = "World/ShowcasePreview/Plan2_8K_WebGL/";
        private const string Plan2_16KRootPrefix = "World/ShowcasePreview/Plan2_16K/";
        private const string Plan2_32KRootPrefix = "World/ShowcasePreview/Plan2_32K/";
        private const string LegacyYunyinPlan2Prefix = "World/ShowcasePreview/Plan2_HD2D/";

        private const float GroundHeightY = -0.044f;
        private const float ShadowHeightY = -0.041f;
        private const float LowPropHeightY = -0.026f;
        private const float PropHeightY = 0.0f;

        [SerializeField] private PreviewMode initialMode = PreviewMode.Plan2_16KSpring;
        [SerializeField] private string characterId = QdaoCharacterCatalog.DefaultId;
        [SerializeField] private bool showHud = true;

        private sealed class CandidateMap
        {
            public string Key;
            public uint SceneId;
            public string Name;
            public string SourcePath;
            public string MaskPath;
            public string OriginalLayoutPath;
            public string AssetKey;
            public uint AssetSceneId;
            public bool HasPlan2;
            public string Plan2Prefix;
            public bool HasPlan2_4K;
            public string Plan2_4KPrefix;
            public float Plan2_4KWorldScale;
            public bool HasPlan2_8K;
            public string Plan2_8KPrefix;
            public float Plan2_8KWorldScale;
            public bool HasPlan2_16K;
            public string Plan2_16KPrefix;
            public float Plan2_16KWorldScale;
            public bool HasPlan2_32K;
            public string Plan2_32KPrefix;
            public float Plan2_32KWorldScale;
        }

        private sealed class StreamingTileSlot
        {
            public Transform Parent;
            public string MaterialPrefix;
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
        private sealed class Hd2dSceneDoc
        {
            public string planTag;
            public string displayName;
            public string name;
            public string sourceDir;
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

        private Camera _worldCamera;
        private Light _directionalLight;
        private TianyongCameraController _cameraController;
        private TianyongPlayerController _playerController;
        private TMP_Text _playerLabel;

        private readonly List<CandidateMap> _maps = new();
        private int _currentMapIndex;
        private CandidateMap _currentMap;
        private CurrentMapData _currentMapData;
        private CurrentMapData _originalMapData;
        private CurrentMapData _plan2MapData;

        private GameObject _mapContainer;
        private BoxCollider _groundCollider;
        private GameObject _originalRoot;
        private GameObject _plan2Root;
        private GameObject _plan2_4kRoot;
        private GameObject _plan2_8kRoot;
        private GameObject _plan2_16kRoot;
        private readonly List<GameObject> _plan2SpringObjects = new();
        private readonly List<GameObject> _plan2MidAutumnObjects = new();
        private readonly List<GameObject> _plan2_4kSpringObjects = new();
        private readonly List<GameObject> _plan2_4kMidAutumnObjects = new();
        private readonly List<GameObject> _plan2_8kSpringObjects = new();
        private readonly List<GameObject> _plan2_8kMidAutumnObjects = new();
        private readonly List<GameObject> _plan2_16kSpringObjects = new();
        private readonly List<GameObject> _plan2_16kMidAutumnObjects = new();
        private readonly List<StreamingTileSlot> _plan2_16kTiles = new();
        private int _plan2_16kActiveTiles;
        private readonly List<Material> _ownedMaterials = new();
        private readonly List<Material> _plan2TerrainMaterials = new();
        private readonly List<Sprite> _ownedSprites = new();
        private Texture2D _shadowTex;
        private Sprite _shadowSprite;
        private Texture2D _microDetailTex;

        private PreviewMode _activeMode = PreviewMode.Plan2_16KSpring;
        private float _activeWorldScale = 1f;
        private bool _force1xDensity;
        private bool _enableHdClarity = true;
        private bool _prefer32K = true;
        private int _plan2SpawnedProps;
        private string _plan2DisplayLabel = string.Empty;
        private Vector2Int _plan2PlateSize;
        private int _plan2_4kSpawnedProps;
        private string _plan2_4kDisplayLabel = string.Empty;
        private Vector2Int _plan2_4kPlateSize;
        private int _plan2_8kSpawnedProps;
        private string _plan2_8kDisplayLabel = string.Empty;
        private Vector2Int _plan2_8kPlateSize;
        private int _plan2_16kSpawnedProps;
        private string _plan2_16kDisplayLabel = string.Empty;
        private Vector2Int _plan2_16kPlateSize;
        private string _errorMessage = string.Empty;

        private GUIStyle _bannerStyle;
        private GUIStyle _subStyle;

        private void Start()
        {
            try
            {
                ResolveSceneRig();
                DiscoverMaps();
                if (_maps.Count == 0)
                    throw new InvalidOperationException("No comparison maps found under ShowcasePreview/Plan2*.");

                int startIdx = _maps.FindIndex(m => string.Equals(m.Key, "yunyin-estate", StringComparison.Ordinal));
                if (startIdx < 0) startIdx = 0;
                LoadMapAt(startIdx, initialMode);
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
            if (Input.GetKeyDown(KeyCode.Alpha0)) SetMode(PreviewMode.Original);
            else if (Input.GetKeyDown(KeyCode.Alpha2) && _currentMap?.HasPlan2 == true) SetMode(PreviewMode.Plan2_Hd2dSpring);
            else if (Input.GetKeyDown(KeyCode.Alpha3) && _currentMap?.HasPlan2 == true) SetMode(PreviewMode.Plan2_Hd2dMidAutumn);
            else if (Input.GetKeyDown(KeyCode.Alpha4) && _currentMap?.HasPlan2_4K == true) SetMode(PreviewMode.Plan2_4KSpring);
            else if (Input.GetKeyDown(KeyCode.Alpha5) && _currentMap?.HasPlan2_4K == true) SetMode(PreviewMode.Plan2_4KMidAutumn);
            else if (Input.GetKeyDown(KeyCode.Alpha6) && _currentMap?.HasPlan2_8K == true) SetMode(PreviewMode.Plan2_8KSpring);
            else if (Input.GetKeyDown(KeyCode.Alpha7) && _currentMap?.HasPlan2_8K == true) SetMode(PreviewMode.Plan2_8KMidAutumn);
            else if (Input.GetKeyDown(KeyCode.Alpha8) && _currentMap?.HasPlan2_16K == true) SetMode(PreviewMode.Plan2_16KSpring);
            else if (Input.GetKeyDown(KeyCode.Alpha9) && _currentMap?.HasPlan2_16K == true) SetMode(PreviewMode.Plan2_16KMidAutumn);
            else if (Input.GetKeyDown(KeyCode.T)) ToggleForce1xDensity();
            else if (Input.GetKeyDown(KeyCode.H)) ToggleHdClarity();
            else if (Input.GetKeyDown(KeyCode.K) && _currentMap?.HasPlan2_32K == true) TogglePrefer32K();
            else if (Input.GetKeyDown(KeyCode.LeftBracket) && _maps.Count > 1)
                LoadMapAt((_currentMapIndex - 1 + _maps.Count) % _maps.Count, _activeMode);
            else if (Input.GetKeyDown(KeyCode.RightBracket) && _maps.Count > 1)
                LoadMapAt((_currentMapIndex + 1) % _maps.Count, _activeMode);
            else if (Input.GetKeyDown(KeyCode.F5)) CycleCharacter();
        }

        private void LateUpdate()
        {
            _cameraController?.Tick(Time.deltaTime, !GameplayInputGate.IsPointerBlocked);
            UpdateStreamingTiles();
        }

        private void DiscoverMaps()
        {
            _maps.Clear();
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            var exclAsset = Resources.Load<TextAsset>("World/ShowcasePreview/excluded_maps");
            if (exclAsset != null)
            {
                foreach (var raw in exclAsset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var key = raw.Trim();
                    if (key.Length > 0 && !key.StartsWith("#", StringComparison.Ordinal)) excluded.Add(key);
                }
            }
            foreach (var def in CurrentMapCatalog.All)
            {
                if (def != null && excluded.Contains(def.Key)) continue;
                var cand = TryBuildCandidate(def);
                if (cand != null && (cand.HasPlan2 || cand.HasPlan2_4K || cand.HasPlan2_8K || cand.HasPlan2_16K))
                    _maps.Add(cand);
            }

            if (_maps.Count == 0)
            {
                _maps.Add(new CandidateMap
                {
                    Key = "yunyin-estate",
                    SceneId = 15u,
                    Name = "云隐仙府",
                    AssetKey = "yunyin-estate",
                    AssetSceneId = 15u,
                    SourcePath = LegacyYunyinRoot + "source",
                    MaskPath = LegacyYunyinRoot + "walkmask",
                    OriginalLayoutPath = LegacyYunyinRoot + "layout",
                    HasPlan2 = true,
                    Plan2Prefix = LegacyYunyinPlan2Prefix,
                });
            }
        }

        private static CandidateMap TryBuildCandidate(CurrentMapDefinition def)
        {
            if (def == null || string.IsNullOrEmpty(def.Key)) return null;
            string key = def.Key;

            bool hasPlan2 = false;
            string p2Prefix = null;
            if (Resources.Load<TextAsset>(Plan2RootPrefix + key + "/scene") != null)
            {
                hasPlan2 = true;
                p2Prefix = Plan2RootPrefix + key + "/";
            }
            else if (string.Equals(key, "yunyin-estate", StringComparison.Ordinal) &&
                     Resources.Load<TextAsset>(LegacyYunyinPlan2Prefix + "scene") != null)
            {
                hasPlan2 = true;
                p2Prefix = LegacyYunyinPlan2Prefix;
            }

            bool hasPlan2_4K = false;
            string p2_4kPrefix = null;
            float p2_4kWorldScale = 2f;
            var p2_4kJson = Resources.Load<TextAsset>(Plan2_4KRootPrefix + key + "/scene");
            if (p2_4kJson != null)
            {
                hasPlan2_4K = true;
                p2_4kPrefix = Plan2_4KRootPrefix + key + "/";
                try
                {
                    var doc4k = JsonUtility.FromJson<Hd2dSceneDoc>(p2_4kJson.text);
                    if (doc4k != null && doc4k.worldScaleFactor > 0.01f)
                        p2_4kWorldScale = doc4k.worldScaleFactor;
                }
                catch { /* keep default 2x */ }
            }

            bool hasPlan2_8K = false;
            string p2_8kPrefix = null;
            float p2_8kWorldScale = 4f;
            var p2_8kWebglJson = Resources.Load<TextAsset>(Plan2_8KWebglRootPrefix + key + "/scene");
            var p2_8kJson = p2_8kWebglJson ?? Resources.Load<TextAsset>(Plan2_8KRootPrefix + key + "/scene");
            if (p2_8kJson != null)
            {
                hasPlan2_8K = true;
                p2_8kPrefix = (p2_8kWebglJson != null ? Plan2_8KWebglRootPrefix : Plan2_8KRootPrefix) + key + "/";
                p2_8kWorldScale = p2_8kWebglJson != null ? 1f : 4f;
                try
                {
                    var doc8k = JsonUtility.FromJson<Hd2dSceneDoc>(p2_8kJson.text);
                    if (doc8k != null && doc8k.worldScaleFactor > 0.01f)
                        p2_8kWorldScale = doc8k.worldScaleFactor;
                }
                catch { /* keep default scale */ }
            }

            bool hasPlan2_16K = false;
            string p2_16kPrefix = null;
            float p2_16kWorldScale = 1f;
            var p2_16kJson = Resources.Load<TextAsset>(Plan2_16KRootPrefix + key + "/scene");
            if (p2_16kJson != null)
            {
                hasPlan2_16K = true;
                p2_16kPrefix = Plan2_16KRootPrefix + key + "/";
                try
                {
                    var doc16k = JsonUtility.FromJson<Hd2dSceneDoc>(p2_16kJson.text);
                    if (doc16k != null && doc16k.worldScaleFactor > 0.01f)
                        p2_16kWorldScale = doc16k.worldScaleFactor;
                }
                catch { /* keep default 1x */ }
            }

            bool hasPlan2_32K = false;
            string p2_32kPrefix = null;
            float p2_32kWorldScale = 2f;
            var p2_32kJson = Resources.Load<TextAsset>(Plan2_32KRootPrefix + key + "/scene");
            if (p2_32kJson != null)
            {
                hasPlan2_32K = true;
                p2_32kPrefix = Plan2_32KRootPrefix + key + "/";
                try
                {
                    var doc32k = JsonUtility.FromJson<Hd2dSceneDoc>(p2_32kJson.text);
                    if (doc32k != null && doc32k.worldScaleFactor > 0.01f)
                        p2_32kWorldScale = doc32k.worldScaleFactor;
                }
                catch { /* keep default 2x */ }
            }

            return new CandidateMap
            {
                Key = key,
                SceneId = def.SceneConfigId,
                Name = def.Name,
                AssetKey = def.AssetKey,
                AssetSceneId = def.AssetSceneConfigId,
                SourcePath = def.SourcePath,
                MaskPath = def.MaskPath,
                OriginalLayoutPath = def.TexturePath,
                HasPlan2 = hasPlan2,
                Plan2Prefix = p2Prefix,
                HasPlan2_4K = hasPlan2_4K,
                Plan2_4KPrefix = p2_4kPrefix,
                Plan2_4KWorldScale = p2_4kWorldScale,
                HasPlan2_8K = hasPlan2_8K,
                Plan2_8KPrefix = p2_8kPrefix,
                Plan2_8KWorldScale = p2_8kWorldScale,
                HasPlan2_16K = hasPlan2_16K,
                Plan2_16KPrefix = p2_16kPrefix,
                Plan2_16KWorldScale = p2_16kWorldScale,
                HasPlan2_32K = hasPlan2_32K,
                Plan2_32KPrefix = p2_32kPrefix,
                Plan2_32KWorldScale = p2_32kWorldScale,
            };
        }

        private static Rect ScaleRect(Rect rect, float scale)
            => Mathf.Approximately(scale, 1f)
                ? rect
                : new Rect(rect.x * scale, rect.y * scale, rect.width * scale, rect.height * scale);

        private static bool IsPlan2_4KMode(PreviewMode mode)
            => mode == PreviewMode.Plan2_4KSpring || mode == PreviewMode.Plan2_4KMidAutumn;

        private static bool IsPlan2_8KMode(PreviewMode mode)
            => mode == PreviewMode.Plan2_8KSpring || mode == PreviewMode.Plan2_8KMidAutumn;

        private static bool IsPlan2_16KMode(PreviewMode mode)
            => mode == PreviewMode.Plan2_16KSpring || mode == PreviewMode.Plan2_16KMidAutumn;

        private bool Use32KActive(CandidateMap map)
            => _prefer32K && map != null && map.HasPlan2_32K;

        private float ResolveWorldScale(CandidateMap map, PreviewMode mode)
        {
            if (_force1xDensity) return 1f;
            if (IsPlan2_16KMode(mode) && map != null)
            {
                if (Use32KActive(map) && map.Plan2_32KWorldScale > 0.01f) return map.Plan2_32KWorldScale;
                if (map.Plan2_16KWorldScale > 0.01f) return map.Plan2_16KWorldScale;
            }
            if (IsPlan2_8KMode(mode) && map != null && map.Plan2_8KWorldScale > 0.01f) return map.Plan2_8KWorldScale;
            if (IsPlan2_4KMode(mode) && map != null && map.Plan2_4KWorldScale > 0.01f) return map.Plan2_4KWorldScale;
            return 1f;
        }

        private void TogglePrefer32K()
        {
            _prefer32K = !_prefer32K;
            for (int i = 0; i < _plan2_16kTiles.Count; i++) UnloadStreamingSlot(_plan2_16kTiles[i]);
            _plan2_16kTiles.Clear();
            _plan2_16kActiveTiles = 0;
            if (_plan2_16kRoot != null) { DestroyOwned(_plan2_16kRoot); _plan2_16kRoot = null; _plan2_16kSpringObjects.Clear(); _plan2_16kMidAutumnObjects.Clear(); }
            SetMode(_activeMode);
        }

        private void ToggleForce1xDensity()
        {
            _force1xDensity = !_force1xDensity;
            // 重建受尺寸倍率影响的 4K/8K 图层，让旧大尺寸版也能即时按 1× 高密度预览对比
            if (_plan2_4kRoot != null) { DestroyOwned(_plan2_4kRoot); _plan2_4kRoot = null; _plan2_4kSpringObjects.Clear(); _plan2_4kMidAutumnObjects.Clear(); }
            if (_plan2_8kRoot != null) { DestroyOwned(_plan2_8kRoot); _plan2_8kRoot = null; _plan2_8kSpringObjects.Clear(); _plan2_8kMidAutumnObjects.Clear(); }
            SetMode(_activeMode);
        }

        private void ToggleHdClarity()
        {
            _enableHdClarity = !_enableHdClarity;
            for (int i = 0; i < _plan2TerrainMaterials.Count; i++)
                ApplyPlan2Clarity(_plan2TerrainMaterials[i]);
            for (int i = 0; i < _plan2_16kTiles.Count; i++)
                ApplyPlan2Clarity(_plan2_16kTiles[i].Mat);
        }

        private void ApplyPlan2Clarity(Material mat)
        {
            if (mat == null) return;
            if (_microDetailTex == null)
                _microDetailTex = Resources.Load<Texture2D>(Plan2_16KRootPrefix + "shared_props/ground_micro_detail")
                    ?? Resources.Load<Texture2D>(Plan2RootPrefix + "shared_props/ground_micro_detail");
            if (mat.HasProperty("_SharpenStrength"))
                mat.SetFloat("_SharpenStrength", _enableHdClarity ? 0.55f : 0f);
            if (mat.HasProperty("_DetailTex") && _microDetailTex != null)
                mat.SetTexture("_DetailTex", _microDetailTex);
            if (mat.HasProperty("_DetailWorldScale"))
                mat.SetFloat("_DetailWorldScale", 0.22f);
            if (mat.HasProperty("_DetailStrength"))
                mat.SetFloat("_DetailStrength", (_enableHdClarity && _microDetailTex != null) ? 0.16f : 0f);
        }

        private void ApplyWorldScaleBinding(float worldScale, Vector3? desiredFeet)
        {
            _activeWorldScale = worldScale;
            var scaledWorld = ScaleRect(_currentMapData.WorldRect, worldScale);
            var scaledEff = ScaleRect(_currentMapData.EffectiveWorldRect, worldScale);
            var scaledSpawn = new Vector3(_currentMapData.Spawn.x * worldScale, _currentMapData.Spawn.y, _currentMapData.Spawn.z * worldScale);

            if (_groundCollider != null)
            {
                _groundCollider.center = new Vector3(scaledWorld.center.x, -0.55f, scaledWorld.center.y);
                _groundCollider.size = new Vector3(scaledWorld.width, 1f, scaledWorld.height);
            }

            float invScale = 1f / worldScale;
            var navigation = new TianyongNavigationGrid(
                _currentMapData.CellSize * worldScale,
                p => _currentMapData.IsWalkable(new Vector3(p.x * invScale, p.y, p.z * invScale)),
                scaledWorld,
                scaledEff);

            EnsurePlayer(navigation, scaledSpawn, desiredFeet ?? scaledSpawn);

            if (_cameraController == null)
                _cameraController = new TianyongCameraController(_worldCamera, 8f, 110f, 22f);
            _cameraController.SetTheme(TianyongTheme.City, true);
            _cameraController.SetSceneBackgroundColorOverride(ResolvePreviewBackdropColor(_currentMap));
            _cameraController.SetMapMinimumZoom(8f);
            _cameraController.SetWorldBounds(scaledEff);
            _cameraController.SetTarget(_playerController.transform);
            TianyongLighting.Apply(TianyongTheme.City, _directionalLight);
        }

        private void LoadMapAt(int index, PreviewMode preferredMode)
        {
            _errorMessage = string.Empty;
            ReleaseMapObjects();

            _currentMapIndex = index;
            _currentMap = _maps[index];
            _originalMapData = LoadOriginalMapData(_currentMap, out _plan2MapData);
            PreviewMode resolved = ResolveAvailableMode(_currentMap, preferredMode);
            _currentMapData = (resolved == PreviewMode.Original || _plan2MapData == null) ? _originalMapData : _plan2MapData;

            _mapContainer = new GameObject($"[CompareMap:{_currentMap.Key}]");
            _mapContainer.transform.SetParent(transform, false);

            _groundCollider = BuildGroundCollider(_mapContainer.transform, _currentMapData.WorldRect);
            ApplyWorldScaleBinding(ResolveWorldScale(_currentMap, resolved), null);
            SetMode(resolved);
            Debug.Log($"[YunyinComparisonPreview] Loaded map={_currentMap.Key} ({_currentMap.Name}) mode={resolved} scale={_activeWorldScale}x hasPlan2={_currentMap.HasPlan2} hasPlan2_4K={_currentMap.HasPlan2_4K} hasPlan2_8K={_currentMap.HasPlan2_8K} hasPlan2_16K={_currentMap.HasPlan2_16K}");
        }

        private static PreviewMode ResolveAvailableMode(CandidateMap map, PreviewMode preferred)
        {
            if ((preferred == PreviewMode.Plan2_Hd2dSpring || preferred == PreviewMode.Plan2_Hd2dMidAutumn) && map.HasPlan2) return preferred;
            if (IsPlan2_4KMode(preferred) && map.HasPlan2_4K) return preferred;
            if (IsPlan2_8KMode(preferred) && map.HasPlan2_8K) return preferred;
            if (IsPlan2_16KMode(preferred) && map.HasPlan2_16K) return preferred;
            if (preferred == PreviewMode.Original) return preferred;
            if (map.HasPlan2_16K) return PreviewMode.Plan2_16KSpring;
            if (map.HasPlan2_8K) return PreviewMode.Plan2_8KSpring;
            if (map.HasPlan2_4K) return PreviewMode.Plan2_4KSpring;
            if (map.HasPlan2) return PreviewMode.Plan2_Hd2dSpring;
            return PreviewMode.Original;
        }

        public void SetMode(PreviewMode mode)
        {
            if (_currentMap == null || _currentMapData == null || _mapContainer == null) return;
            if ((mode == PreviewMode.Plan2_Hd2dSpring || mode == PreviewMode.Plan2_Hd2dMidAutumn) && !_currentMap.HasPlan2) return;
            if (IsPlan2_4KMode(mode) && !_currentMap.HasPlan2_4K) return;
            if (IsPlan2_8KMode(mode) && !_currentMap.HasPlan2_8K) return;
            if (IsPlan2_16KMode(mode) && !_currentMap.HasPlan2_16K) return;

            var desiredData = (mode == PreviewMode.Original || _plan2MapData == null) ? _originalMapData : _plan2MapData;
            bool navChanged = desiredData != _currentMapData;
            _currentMapData = desiredData;

            float targetScale = ResolveWorldScale(_currentMap, mode);
            if (navChanged || !Mathf.Approximately(targetScale, _activeWorldScale))
            {
                float ratio = targetScale / _activeWorldScale;
                Vector3? mappedFeet = _playerController != null
                    ? new Vector3(_playerController.transform.position.x * ratio, _playerController.transform.position.y, _playerController.transform.position.z * ratio)
                    : (Vector3?)null;
                ApplyWorldScaleBinding(targetScale, mappedFeet);
            }

            _activeMode = mode;

            // 懒加载对应方案图层，切图不浪费显存
            if (mode == PreviewMode.Original && _originalRoot == null)
                _originalRoot = BuildOriginal(_mapContainer.transform, _currentMap, _currentMapData.WorldRect);
            else if ((mode == PreviewMode.Plan2_Hd2dSpring || mode == PreviewMode.Plan2_Hd2dMidAutumn) && _plan2Root == null)
                _plan2Root = BuildPlan2Layer(
                    _mapContainer.transform, _currentMap, Plan2RootPrefix, _currentMap.Plan2Prefix,
                    _currentMapData.WorldRect, _currentMapData.EffectiveWorldRect,
                    _plan2SpringObjects, _plan2MidAutumnObjects,
                    out _plan2SpawnedProps, out _plan2DisplayLabel, out _plan2PlateSize, "[Plan2_HD2D_Root]");
            else if (IsPlan2_4KMode(mode) && _plan2_4kRoot == null)
                _plan2_4kRoot = BuildPlan2Layer(
                    _mapContainer.transform, _currentMap, Plan2_4KRootPrefix, _currentMap.Plan2_4KPrefix,
                    ScaleRect(_currentMapData.WorldRect, targetScale), ScaleRect(_currentMapData.EffectiveWorldRect, targetScale),
                    _plan2_4kSpringObjects, _plan2_4kMidAutumnObjects,
                    out _plan2_4kSpawnedProps, out _plan2_4kDisplayLabel, out _plan2_4kPlateSize, "[Plan2_4K_Root]");
            else if (IsPlan2_8KMode(mode) && _plan2_8kRoot == null)
                _plan2_8kRoot = BuildPlan2Layer(
                    _mapContainer.transform, _currentMap, Plan2_8KRootPrefix, _currentMap.Plan2_8KPrefix,
                    ScaleRect(_currentMapData.WorldRect, targetScale), ScaleRect(_currentMapData.EffectiveWorldRect, targetScale),
                    _plan2_8kSpringObjects, _plan2_8kMidAutumnObjects,
                    out _plan2_8kSpawnedProps, out _plan2_8kDisplayLabel, out _plan2_8kPlateSize, "[Plan2_8K_Root]");
            else if (IsPlan2_16KMode(mode) && _plan2_16kRoot == null)
            {
                string hiPrefix = Use32KActive(_currentMap) ? _currentMap.Plan2_32KPrefix : _currentMap.Plan2_16KPrefix;
                _plan2_16kRoot = BuildPlan2Layer(
                    _mapContainer.transform, _currentMap, Plan2_16KRootPrefix, hiPrefix,
                    ScaleRect(_currentMapData.WorldRect, targetScale), ScaleRect(_currentMapData.EffectiveWorldRect, targetScale),
                    _plan2_16kSpringObjects, _plan2_16kMidAutumnObjects,
                    out _plan2_16kSpawnedProps, out _plan2_16kDisplayLabel, out _plan2_16kPlateSize,
                    Use32KActive(_currentMap) ? "[Plan2_32K_Root]" : "[Plan2_16K_Root]", _plan2_16kTiles);
            }

            if (_originalRoot != null) _originalRoot.SetActive(mode == PreviewMode.Original);
            if (_plan2Root != null) _plan2Root.SetActive(mode == PreviewMode.Plan2_Hd2dSpring || mode == PreviewMode.Plan2_Hd2dMidAutumn);
            if (_plan2_4kRoot != null) _plan2_4kRoot.SetActive(IsPlan2_4KMode(mode));
            if (_plan2_8kRoot != null) _plan2_8kRoot.SetActive(IsPlan2_8KMode(mode));
            if (_plan2_16kRoot != null) _plan2_16kRoot.SetActive(IsPlan2_16KMode(mode));

            if (mode == PreviewMode.Plan2_Hd2dSpring || mode == PreviewMode.Plan2_Hd2dMidAutumn)
            {
                bool isMidAutumn = mode == PreviewMode.Plan2_Hd2dMidAutumn;
                for (int i = 0; i < _plan2SpringObjects.Count; i++)
                    if (_plan2SpringObjects[i] != null) _plan2SpringObjects[i].SetActive(!isMidAutumn);
                for (int i = 0; i < _plan2MidAutumnObjects.Count; i++)
                    if (_plan2MidAutumnObjects[i] != null) _plan2MidAutumnObjects[i].SetActive(isMidAutumn);
            }
            else if (IsPlan2_4KMode(mode))
            {
                bool isMidAutumn = mode == PreviewMode.Plan2_4KMidAutumn;
                for (int i = 0; i < _plan2_4kSpringObjects.Count; i++)
                    if (_plan2_4kSpringObjects[i] != null) _plan2_4kSpringObjects[i].SetActive(!isMidAutumn);
                for (int i = 0; i < _plan2_4kMidAutumnObjects.Count; i++)
                    if (_plan2_4kMidAutumnObjects[i] != null) _plan2_4kMidAutumnObjects[i].SetActive(isMidAutumn);
            }
            else if (IsPlan2_8KMode(mode))
            {
                bool isMidAutumn = mode == PreviewMode.Plan2_8KMidAutumn;
                for (int i = 0; i < _plan2_8kSpringObjects.Count; i++)
                    if (_plan2_8kSpringObjects[i] != null) _plan2_8kSpringObjects[i].SetActive(!isMidAutumn);
                for (int i = 0; i < _plan2_8kMidAutumnObjects.Count; i++)
                    if (_plan2_8kMidAutumnObjects[i] != null) _plan2_8kMidAutumnObjects[i].SetActive(isMidAutumn);
            }
            else if (IsPlan2_16KMode(mode))
            {
                bool isMidAutumn = mode == PreviewMode.Plan2_16KMidAutumn;
                for (int i = 0; i < _plan2_16kSpringObjects.Count; i++)
                    if (_plan2_16kSpringObjects[i] != null) _plan2_16kSpringObjects[i].SetActive(!isMidAutumn);
                for (int i = 0; i < _plan2_16kMidAutumnObjects.Count; i++)
                    if (_plan2_16kMidAutumnObjects[i] != null) _plan2_16kMidAutumnObjects[i].SetActive(isMidAutumn);
            }

            UpdateStreamingTiles();
        }

        private static Color ResolvePreviewBackdropColor(CandidateMap map)
        {
            if (map != null)
            {
                var explicitColor = TianyongCameraController.ResolveSceneBackgroundColorOverride(map.AssetSceneId);
                if (explicitColor.HasValue) return explicitColor.Value;
                if (string.Equals(map.Key, "yunyin-estate", StringComparison.OrdinalIgnoreCase))
                    return new Color(0.84f, 0.90f, 0.89f, 1f);
            }
            // 替换默认亮青蓝，防止透空地图或缩放到地图边界外露刺眼蓝边
            return new Color(0.08f, 0.12f, 0.12f, 1f);
        }

        private static CurrentMapData LoadOriginalMapData(CandidateMap map, out CurrentMapData plan2ExpandedData)
        {
            var sourceAsset = Resources.Load<TextAsset>(map.SourcePath);
            if (sourceAsset == null)
                throw new InvalidOperationException("Missing original source.json: " + map.SourcePath);
            var maskAsset = Resources.Load<TextAsset>(map.MaskPath);
            if (maskAsset == null)
                throw new InvalidOperationException("Missing original walkmask.txt: " + map.MaskPath);

            // 直接解析原版 source + walkmask，绕开 ModularMaps 并发覆盖。
            var orig = CurrentMapData.Parse(map.AssetKey, map.AssetSceneId, sourceAsset.text, maskAsset.text);
            var plan2Mask = Resources.Load<TextAsset>(Plan2_16KRootPrefix + map.Key + "/walkmask_plan2")
                ?? Resources.Load<TextAsset>(Plan2RootPrefix + map.Key + "/walkmask_plan2");
            plan2ExpandedData = plan2Mask != null
                ? CurrentMapData.Parse(map.AssetKey, map.AssetSceneId, sourceAsset.text, plan2Mask.text)
                : null;
            return orig;
        }

        private static BoxCollider BuildGroundCollider(Transform parent, Rect worldRect)
        {
            var floor = new GameObject(TianyongMapBuilder.GroundColliderName);
            floor.transform.SetParent(parent, false);
            var collider = floor.AddComponent<BoxCollider>();
            collider.center = new Vector3(worldRect.center.x, -0.55f, worldRect.center.y);
            collider.size = new Vector3(worldRect.width, 1f, worldRect.height);
            return collider;
        }

        private GameObject BuildOriginal(Transform parent, CandidateMap map, Rect worldRect)
        {
            var root = new GameObject("[Original_Root]");
            root.transform.SetParent(parent, false);
            var tex = Resources.Load<Texture2D>(map.OriginalLayoutPath);
            if (tex == null)
            {
                Debug.LogWarning("[YunyinComparisonPreview] Missing original layout: " + map.OriginalLayoutPath);
                return root;
            }
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Original_Layout";
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = new Vector3(worldRect.center.x, GroundHeightY, worldRect.center.y);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(worldRect.width, worldRect.height, 1f);
            var mc = quad.GetComponent<Collider>();
            if (mc != null) DestroyOwned(mc);

            var mat = CurrentMapSurfaceMaterial.Create(
                "Original_" + map.Key,
                tex,
                tex.format == TextureFormat.RGBA32,
                (int)RenderQueue.Geometry);
            _ownedMaterials.Add(mat);

            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            MapOcclusionRenderer.TryAttachFromResources(
                root,
                ExtractResourceFolder(map.SourcePath),
                worldRect,
                map.Key,
                enablePropDepth: false,
                includeBakedPlateOnly: true);
            return root;
        }

        private static string ExtractResourceFolder(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return string.Empty;
            int slash = resourcePath.LastIndexOf('/');
            return slash >= 0 ? resourcePath.Substring(0, slash + 1) : string.Empty;
        }

        private static Texture2D LoadPlan2Texture(string rootPrefix, string mapPrefix, string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            if (relPath.StartsWith("shared_props/", StringComparison.OrdinalIgnoreCase))
                return Resources.Load<Texture2D>(rootPrefix + relPath)
                    ?? Resources.Load<Texture2D>(Plan2RootPrefix + relPath)
                    ?? Resources.Load<Texture2D>(mapPrefix + relPath);
            return Resources.Load<Texture2D>(mapPrefix + relPath)
                ?? Resources.Load<Texture2D>(rootPrefix + relPath)
                ?? Resources.Load<Texture2D>(Plan2RootPrefix + relPath);
        }

        private GameObject BuildPlan2Layer(
            Transform parent,
            CandidateMap map,
            string rootPrefix,
            string mapPrefix,
            Rect worldRect,
            Rect effRect,
            List<GameObject> springObjects,
            List<GameObject> midAutumnObjects,
            out int spawnedProps,
            out string displayLabel,
            out Vector2Int plateSize,
            string rootName,
            List<StreamingTileSlot> streamingSlots = null)
        {
            var root = new GameObject(rootName);
            root.transform.SetParent(parent, false);
            springObjects.Clear();
            midAutumnObjects.Clear();
            streamingSlots?.Clear();
            spawnedProps = 0;
            displayLabel = $"【方案2】{map.Name}";
            plateSize = Vector2Int.zero;

            var jsonAsset = Resources.Load<TextAsset>(mapPrefix + "scene");
            if (jsonAsset == null) return root;

            var doc = JsonUtility.FromJson<Hd2dSceneDoc>(jsonAsset.text);
            if (doc?.terrain == null) return root;
            displayLabel = !string.IsNullOrEmpty(doc.displayName) ? doc.displayName
                : (!string.IsNullOrEmpty(doc.name) ? doc.name : $"【方案2】{map.Name}");

            if (doc.terrain.tiled && doc.terrain.tiles != null && doc.terrain.tiles.Length > 0)
            {
                float mw = doc.terrain.masterWidth > 0 ? doc.terrain.masterWidth : (doc.worldRect != null ? doc.worldRect.width : effRect.width);
                float mh = doc.terrain.masterHeight > 0 ? doc.terrain.masterHeight : (doc.worldRect != null ? doc.worldRect.height : effRect.height);
                plateSize = new Vector2Int(Mathf.RoundToInt(mw), Mathf.RoundToInt(mh));
                bool useStreaming = doc.terrain.streaming && streamingSlots != null;
                for (int i = 0; i < doc.terrain.tiles.Length; i++)
                {
                    var t = doc.terrain.tiles[i];
                    if (t == null || string.IsNullOrEmpty(t.texture)) continue;
                    float cx = effRect.xMin + effRect.width * ((t.x + t.width * 0.5f) / mw);
                    float cz = effRect.yMax - effRect.height * ((t.y + t.height * 0.5f) / mh);
                    float qw = effRect.width * (t.width / mw);
                    float qh = effRect.height * (t.height / mh);
                    if (useStreaming)
                    {
                        streamingSlots.Add(new StreamingTileSlot
                        {
                            Parent = root.transform,
                            MaterialPrefix = $"{rootName}_{map.Key}",
                            Id = t.id,
                            RootPrefix = rootPrefix,
                            MapPrefix = mapPrefix,
                            RelTexture = t.texture,
                            WorldBounds = new Rect(cx - qw * 0.5f, cz - qh * 0.5f, qw, qh),
                        });
                        continue;
                    }
                    var tileTex = LoadPlan2Texture(rootPrefix, mapPrefix, t.texture);
                    if (tileTex == null) continue;
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "Tile_" + t.id;
                    quad.transform.SetParent(root.transform, false);
                    quad.transform.localPosition = new Vector3(cx, GroundHeightY, cz);
                    quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    quad.transform.localScale = new Vector3(qw, qh, 1f);
                    var col = quad.GetComponent<Collider>();
                    if (col != null) DestroyOwned(col);
                    var mat = CurrentMapSurfaceMaterial.Create(
                        $"{rootName}_{map.Key}_{t.id}", tileTex, true, (int)RenderQueue.Geometry);
                    ApplyPlan2Clarity(mat);
                    _ownedMaterials.Add(mat);
                    _plan2TerrainMaterials.Add(mat);
                    var mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }
            else
            {
                if (string.IsNullOrEmpty(doc.terrain.plate)) return root;
                var plateTex = LoadPlan2Texture(rootPrefix, mapPrefix, doc.terrain.plate);
                if (plateTex == null) return root;
                plateSize = new Vector2Int(plateTex.width, plateTex.height);

                var plateQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                plateQuad.name = "Plan2_TerrainPlate";
                plateQuad.transform.SetParent(root.transform, false);
                plateQuad.transform.localPosition = new Vector3(effRect.center.x, GroundHeightY, effRect.center.y);
                plateQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                plateQuad.transform.localScale = new Vector3(effRect.width, effRect.height, 1f);
                var col = plateQuad.GetComponent<Collider>();
                if (col != null) DestroyOwned(col);

                var plateMat = CurrentMapSurfaceMaterial.Create(
                    rootName + "_Plate_" + map.Key,
                    plateTex,
                    true,
                    (int)RenderQueue.Geometry);
                ApplyPlan2Clarity(plateMat);
                _ownedMaterials.Add(plateMat);
                _plan2TerrainMaterials.Add(plateMat);

                var mr = plateQuad.GetComponent<MeshRenderer>();
                mr.sharedMaterial = plateMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            var spriteMap = new Dictionary<string, (Sprite sprite, PropSpecDoc spec)>(StringComparer.Ordinal);
            if (doc.props != null)
            {
                foreach (var spec in doc.props)
                {
                    if (spec == null || string.IsNullOrEmpty(spec.id)) continue;
                    var tex = LoadPlan2Texture(rootPrefix, mapPrefix, spec.texture);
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

            if (doc.placements == null)
            {
                MapOcclusionRenderer.TryAttachFromResources(
                    root,
                    ExtractResourceFolder(map.SourcePath),
                    worldRect,
                    map.Key,
                    enablePropDepth: false,
                    includeBakedPlateOnly: true);
                return root;
            }

            var propsRoot = new GameObject("[Plan2_Props]");
            propsRoot.transform.SetParent(root.transform, false);
            var shadowSprite = EnsureShadowSprite();
            var propOcclusionMat = MapOcclusionRenderer.ResolvePropOcclusionMaterial();
            var groundOverlayMat = MapOcclusionRenderer.ResolveGroundOverlayMaterial();

            float srcX = doc.worldRect != null ? doc.worldRect.x : 0f;
            float srcY = doc.worldRect != null ? doc.worldRect.y : 0f;
            float srcW = doc.worldRect != null && doc.worldRect.width > 0f ? doc.worldRect.width : effRect.width;
            float srcH = doc.worldRect != null && doc.worldRect.height > 0f ? doc.worldRect.height : effRect.height;
            float scaleRatio = effRect.height / srcH;
            int minMapOrder = Mathf.RoundToInt(-worldRect.yMax * 10f);
            bool spawnedTallProp = false;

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
                    spawnedTallProp = true;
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
                    float op = pl.shadowOpacity > 0.01f ? Mathf.Clamp(pl.shadowOpacity, 0.05f, 0.65f) : 0.34f;
                    shSr.color = new Color(0.08f, 0.16f, 0.18f, op);
                    shSr.sortingOrder = minMapOrder - 500;
                }

                if (string.Equals(pl.layer, "spring", StringComparison.OrdinalIgnoreCase))
                    springObjects.Add(go);
                else if (string.Equals(pl.layer, "mid-autumn", StringComparison.OrdinalIgnoreCase))
                    midAutumnObjects.Add(go);

                spawnedProps++;
            }

            MapOcclusionRenderer.TryAttachFromResources(
                root,
                ExtractResourceFolder(map.SourcePath),
                worldRect,
                map.Key,
                enablePropDepth: spawnedTallProp,
                includeBakedPlateOnly: !spawnedTallProp);

            return root;
        }

        private Rect ComputeCameraGroundRect()
        {
            var plane = new Plane(Vector3.up, new Vector3(0f, GroundHeightY, 0f));
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            int hits = 0;
            for (int sy = 0; sy <= 1; sy++)
            {
                for (int sx = 0; sx <= 1; sx++)
                {
                    var ray = _worldCamera.ViewportPointToRay(new Vector3(sx, sy, 0f));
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
                return Rect.MinMaxRect(minX, minZ, maxX, maxZ);

            var center = _playerController != null ? _playerController.transform.position : _worldCamera.transform.position;
            float halfH = _worldCamera.orthographic ? _worldCamera.orthographicSize : 32f;
            float halfW = halfH * Mathf.Max(1f, _worldCamera.aspect);
            return new Rect(center.x - halfW, center.z - halfH, halfW * 2f, halfH * 2f);
        }

        private void UnloadStreamingSlot(StreamingTileSlot slot)
        {
            if (slot.Quad != null) { DestroyOwned(slot.Quad); slot.Quad = null; }
            if (slot.Mat != null) { DestroyOwned(slot.Mat); slot.Mat = null; }
            if (slot.Tex != null) { Resources.UnloadAsset(slot.Tex); slot.Tex = null; }
        }

        private void UpdateStreamingTiles()
        {
            if (_plan2_16kTiles.Count == 0) return;
            if (!IsPlan2_16KMode(_activeMode) || _worldCamera == null)
            {
                if (_plan2_16kActiveTiles > 0)
                {
                    for (int i = 0; i < _plan2_16kTiles.Count; i++) UnloadStreamingSlot(_plan2_16kTiles[i]);
                    _plan2_16kActiveTiles = 0;
                }
                return;
            }

            var vis = ComputeCameraGroundRect();
            float tileW = _plan2_16kTiles[0].WorldBounds.width;
            float tileH = _plan2_16kTiles[0].WorldBounds.height;
            float loadPadX = tileW * 0.75f, loadPadZ = tileH * 0.75f;
            float unloadPadX = tileW * 1.6f, unloadPadZ = tileH * 1.6f;
            var loadRect = Rect.MinMaxRect(vis.xMin - loadPadX, vis.yMin - loadPadZ, vis.xMax + loadPadX, vis.yMax + loadPadZ);
            var keepRect = Rect.MinMaxRect(vis.xMin - unloadPadX, vis.yMin - unloadPadZ, vis.xMax + unloadPadX, vis.yMax + unloadPadZ);

            int active = 0;
            for (int i = 0; i < _plan2_16kTiles.Count; i++)
            {
                var slot = _plan2_16kTiles[i];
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
                    var mat = CurrentMapSurfaceMaterial.Create(
                        $"{slot.MaterialPrefix}_{slot.Id}", tex, true, (int)RenderQueue.Geometry);
                    ApplyPlan2Clarity(mat);
                    var mr = quad.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    slot.Tex = tex;
                    slot.Mat = mat;
                    slot.Quad = quad;
                    active++;
                }
                else
                {
                    if (!slot.WorldBounds.Overlaps(keepRect))
                        UnloadStreamingSlot(slot);
                    else
                        active++;
                }
            }
            _plan2_16kActiveTiles = active;
        }

        private void EnsurePlayer(IMapNavigation navigation, Vector3 spawn, Vector3 desiredFeet)
        {
            var config = TianyongMapConfig.LoadDefault();
            var feet = TianyongPlayerController.ResolveFallbackSpawn(navigation, desiredFeet, spawn);

            if (_playerController == null)
            {
                var prefab = config?.DebugPlayerPrefab;
                var player = prefab != null ? Instantiate(prefab, transform) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
                player.name = "[PlanComparePlayer]";
                if (player.transform.parent == null) player.transform.SetParent(transform, true);
                player.transform.position = feet;

                characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
                QdaoBoySpriteAnimator.TryAttach(player, characterId);
                var displayName = QdaoCharacterCatalog.Find(characterId)?.Name ?? "云隐道童";
                _playerLabel = WorldNameplate.Create(player.transform, displayName, WorldNameplate.LocalPlayerColor);
                WorldLabelBillboard.Attach(_playerLabel.gameObject);

                _playerController = player.GetComponent<TianyongPlayerController>();
                if (_playerController == null) _playerController = player.AddComponent<TianyongPlayerController>();
            }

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
                    // Two-zone grounded AO: firm contact core + smooth ambient penumbra
                    float core = Mathf.Clamp01(1f - Mathf.SmoothStep(0.10f, 0.62f, d));
                    float penumbra = Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 1.0f, d));
                    float a = Mathf.Clamp01(core * 0.68f + penumbra * 0.48f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            _shadowTex.SetPixels32(pixels);
            _shadowTex.Apply(false, true);
            _shadowSprite = Sprite.Create(_shadowTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return _shadowSprite;
        }

        private void EnsureGuiStyles()
        {
            if (_bannerStyle == null)
            {
                _bannerStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                };
            }
            if (_subStyle == null)
            {
                _subStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    wordWrap = true,
                };
            }
        }

        private void OnGUI()
        {
            if (!showHud) return;
            EnsureGuiStyles();

            // 1. 画面顶部正中醒目大字标注：绝对区分【原版】【方案2】
            if (_currentMap != null)
            {
                string badgeText;
                Color badgeColor;
                switch (_activeMode)
                {
                    case PreviewMode.Original:
                        badgeText = $"【原版】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.92f, 0.92f, 0.92f);
                        break;
                    case PreviewMode.Plan2_Hd2dSpring:
                        badgeText = $"【方案2 · 2K底盘(1×) · 春节】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.45f, 0.96f, 0.65f);
                        break;
                    case PreviewMode.Plan2_Hd2dMidAutumn:
                        badgeText = $"【方案2 · 2K底盘(1×) · 中秋】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.50f, 0.86f, 1.0f);
                        break;
                    case PreviewMode.Plan2_4KSpring:
                        badgeText = $"【方案2 · 真4K大尺寸({_activeWorldScale:0.#}×) · 春节】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(1.0f, 0.62f, 0.35f);
                        break;
                    case PreviewMode.Plan2_4KMidAutumn:
                        badgeText = $"【方案2 · 真4K大尺寸({_activeWorldScale:0.#}×) · 中秋】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.76f, 0.68f, 1.0f);
                        break;
                    case PreviewMode.Plan2_8KSpring:
                        badgeText = $"【方案2 · 真8K({_activeWorldScale:0.#}×) · 春节】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(1.0f, 0.42f, 0.68f);
                        break;
                    case PreviewMode.Plan2_8KMidAutumn:
                        badgeText = $"【方案2 · 真8K({_activeWorldScale:0.#}×) · 中秋】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.45f, 0.92f, 0.95f);
                        break;
                    case PreviewMode.Plan2_16KSpring:
                        badgeText = Use32KActive(_currentMap)
                            ? $"【方案2 · 真32K双倍主城({_activeWorldScale:0.#}×流式) · 春节】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})"
                            : $"【方案2 · 真16K极清({_activeWorldScale:0.#}×流式) · 春节】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(1.0f, 0.92f, 0.40f);
                        break;
                    default:
                        badgeText = Use32KActive(_currentMap)
                            ? $"【方案2 · 真32K双倍主城({_activeWorldScale:0.#}×流式) · 中秋】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})"
                            : $"【方案2 · 真16K极清({_activeWorldScale:0.#}×流式) · 中秋】{_currentMap.Name}  (ID {_currentMap.SceneId} · {_currentMap.Key})";
                        badgeColor = new Color(0.55f, 0.98f, 1.0f);
                        break;
                }
                float bw = Mathf.Min(Screen.width - 40f, 820f);
                var prevColor = GUI.contentColor;
                GUI.contentColor = badgeColor;
                GUI.Box(new Rect((Screen.width - bw) * 0.5f, 12f, bw, 42f), badgeText, _bannerStyle);
                GUI.contentColor = prevColor;
            }

            // 2. 左上角对比切换与目录路径标注面板（便于对比后精准筛选删除）
            float panelHeight = (_currentMap != null && _currentMap.HasPlan2_32K) ? 422f : 390f;
            GUI.Box(new Rect(16f, 64f, 540f, panelHeight), "地图方案对比与筛选标注台（不污染贴图 · 原版完整保留）");

            if (_maps.Count > 0 && _currentMap != null)
            {
                string avail = "原版"
                    + (_currentMap.HasPlan2 ? " | 2K" : "")
                    + (_currentMap.HasPlan2_4K ? " | 4K" : "")
                    + (_currentMap.HasPlan2_8K ? " | 8K" : "")
                    + (_currentMap.HasPlan2_16K ? " | 16K" : "")
                    + (_currentMap.HasPlan2_32K ? " | 32K(2×)" : "");

                bool prevEnabled = GUI.enabled;
                GUI.enabled = _maps.Count > 1;
                if (GUI.Button(new Rect(28f, 92f, 82f, 28f), "◀ 上一图"))
                    LoadMapAt((_currentMapIndex - 1 + _maps.Count) % _maps.Count, _activeMode);
                if (GUI.Button(new Rect(462f, 92f, 82f, 28f), "下一图 ▶"))
                    LoadMapAt((_currentMapIndex + 1) % _maps.Count, _activeMode);
                GUI.enabled = prevEnabled;

                GUI.Label(new Rect(118f, 95f, 336f, 24f),
                    $"[{_currentMapIndex + 1}/{_maps.Count}] {_currentMap.Name}（{_currentMap.Key}）可用：{avail}");

                GUI.Label(new Rect(28f, 124f, 516f, 22f),
                    "0原版 2/3=2K 4/5=4K 6/7=8K 8/9=16K极清 · T切换1× · H锐化微纹 · [/]切图 · F5换角");

                if (GUI.Button(new Rect(28f, 150f, 168f, 34f),
                    _activeMode == PreviewMode.Original ? "▶ [0] 原版" : "[0] 原版"))
                    SetMode(PreviewMode.Original);

                GUI.enabled = _currentMap.HasPlan2;
                if (GUI.Button(new Rect(202f, 150f, 168f, 34f),
                    _activeMode == PreviewMode.Plan2_Hd2dSpring ? "▶ [2] 2K·春节" : (_currentMap.HasPlan2 ? "[2] 2K·春节" : "[2] 2K(待做)")))
                    SetMode(PreviewMode.Plan2_Hd2dSpring);

                if (GUI.Button(new Rect(376f, 150f, 168f, 34f),
                    _activeMode == PreviewMode.Plan2_Hd2dMidAutumn ? "▶ [3] 2K·中秋" : (_currentMap.HasPlan2 ? "[3] 2K·中秋" : "[3] 2K(待做)")))
                    SetMode(PreviewMode.Plan2_Hd2dMidAutumn);

                GUI.enabled = _currentMap.HasPlan2_4K;
                if (GUI.Button(new Rect(28f, 190f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_4KSpring ? "▶ [4] 方案2·真4K春节" : (_currentMap.HasPlan2_4K ? "[4] 方案2·真4K春节" : "[4] 真4K(待做)")))
                    SetMode(PreviewMode.Plan2_4KSpring);

                if (GUI.Button(new Rect(289f, 190f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_4KMidAutumn ? "▶ [5] 方案2·真4K中秋" : (_currentMap.HasPlan2_4K ? "[5] 方案2·真4K中秋" : "[5] 真4K(待做)")))
                    SetMode(PreviewMode.Plan2_4KMidAutumn);

                GUI.enabled = _currentMap.HasPlan2_8K;
                if (GUI.Button(new Rect(28f, 230f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_8KSpring ? "▶ [6] 方案2·真8K春节" : (_currentMap.HasPlan2_8K ? "[6] 方案2·真8K春节" : "[6] 真8K(暂止)")))
                    SetMode(PreviewMode.Plan2_8KSpring);

                if (GUI.Button(new Rect(289f, 230f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_8KMidAutumn ? "▶ [7] 方案2·真8K中秋" : (_currentMap.HasPlan2_8K ? "[7] 方案2·真8K中秋" : "[7] 真8K(暂止)")))
                    SetMode(PreviewMode.Plan2_8KMidAutumn);

                GUI.enabled = _currentMap.HasPlan2_16K;
                if (GUI.Button(new Rect(28f, 270f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_16KSpring ? "▶ [8] 方案2·真16K春节 (1×极清)" : (_currentMap.HasPlan2_16K ? "[8] 方案2·真16K春节 (1×极清)" : "[8] 真16K(生成中)")))
                    SetMode(PreviewMode.Plan2_16KSpring);

                if (GUI.Button(new Rect(289f, 270f, 255f, 34f),
                    _activeMode == PreviewMode.Plan2_16KMidAutumn ? "▶ [9] 方案2·真16K中秋 (1×极清)" : (_currentMap.HasPlan2_16K ? "[9] 方案2·真16K中秋 (1×极清)" : "[9] 真16K(生成中)")))
                    SetMode(PreviewMode.Plan2_16KMidAutumn);

                GUI.enabled = prevEnabled;
                if (GUI.Button(new Rect(28f, 310f, 516f, 28f),
                    _force1xDensity
                        ? "[T] 当前：强制 1× 极清密度模式（4K/8K 也按原尺寸渲染，清晰度立即提升 2~4 倍）"
                        : "[T] 当前：各版本默认尺寸（按 T 将 4K/8K 也切到 1× 极清密度对比）"))
                    ToggleForce1xDensity();

                if (GUI.Button(new Rect(28f, 342f, 516f, 28f),
                    _enableHdClarity
                        ? "[H] 极清微锐化 + 世界坐标纸石微纹：已开启（0.5MB 显存，按 H 实时开关对比）"
                        : "[H] 极清微锐化 + 世界坐标纸石微纹：已关闭（按 H 开启对比清晰度提升）"))
                    ToggleHdClarity();

                float statusY = 376f;
                if (_currentMap.HasPlan2_32K)
                {
                    if (GUI.Button(new Rect(28f, 374f, 516f, 28f),
                        _prefer32K
                            ? "[K] 归元城专属：当前 真32K 2×双倍主城（按 K 实时切回 16K 1×原尺寸对比）"
                            : "[K] 归元城专属：当前 16K 1×原尺寸（按 K 切回 真32K 2×双倍主城）"))
                        TogglePrefer32K();
                    statusY = 408f;
                }

                float zoom = _worldCamera != null ? _worldCamera.orthographicSize : 0f;
                float effW = _currentMapData != null ? (_currentMapData.EffectiveWorldRect.width * _activeWorldScale) : 1f;
                string detail;
                string folderHint;
                if (_activeMode == PreviewMode.Original)
                {
                    detail = $"【原版】{_currentMap.Name} | 1×尺寸 | 视距 {zoom:F1}m";
                    folderHint = "资源目录：Resources/" + _currentMap.OriginalLayoutPath;
                }
                else if (IsPlan2_16KMode(_activeMode))
                {
                    float ppm = effW > 0.1f ? _plan2_16kPlateSize.x / effW : 0f;
                    detail = $"{_plan2_16kDisplayLabel} | {_plan2_16kPlateSize.x}×{_plan2_16kPlateSize.y} ({ppm:F1} px/m · 流式 {_plan2_16kActiveTiles}/{_plan2_16kTiles.Count}片 · {_plan2_16kSpawnedProps}物件) | 视距 {zoom:F1}m";
                    folderHint = "客户端目录：Resources/" + (Use32KActive(_currentMap) ? _currentMap.Plan2_32KPrefix : _currentMap.Plan2_16KPrefix);
                }
                else if (IsPlan2_8KMode(_activeMode))
                {
                    float ppm = effW > 0.1f ? _plan2_8kPlateSize.x / effW : 0f;
                    detail = $"{_plan2_8kDisplayLabel} | {_plan2_8kPlateSize.x}×{_plan2_8kPlateSize.y} · {_activeWorldScale:0.#}× ({ppm:F1} px/m · {_plan2_8kSpawnedProps}物件) | 视距 {zoom:F1}m";
                    folderHint = "客户端目录：Resources/" + _currentMap.Plan2_8KPrefix;
                }
                else if (IsPlan2_4KMode(_activeMode))
                {
                    float ppm = effW > 0.1f ? _plan2_4kPlateSize.x / effW : 0f;
                    detail = $"{_plan2_4kDisplayLabel} | {_plan2_4kPlateSize.x}×{_plan2_4kPlateSize.y} · {_activeWorldScale:0.#}× ({ppm:F1} px/m · {_plan2_4kSpawnedProps}物件) | 视距 {zoom:F1}m";
                    folderHint = "客户端目录：Resources/" + _currentMap.Plan2_4KPrefix;
                }
                else
                {
                    float ppm = effW > 0.1f ? _plan2PlateSize.x / effW : 0f;
                    detail = $"{_plan2DisplayLabel} | {_plan2PlateSize.x}×{_plan2PlateSize.y} · 1× ({ppm:F1} px/m · {_plan2SpawnedProps}物件) | 视距 {zoom:F1}m";
                    folderHint = "客户端目录：Resources/" + _currentMap.Plan2Prefix;
                }

                string status = string.IsNullOrEmpty(_errorMessage)
                    ? $"{detail}\n{folderHint}"
                    : "初始化失败：" + _errorMessage;
                GUI.Label(new Rect(28f, statusY, 516f, 68f), status, _subStyle);
            }
            else if (!string.IsNullOrEmpty(_errorMessage))
            {
                GUI.Label(new Rect(28f, 96f, 516f, 60f), "初始化失败：" + _errorMessage, _subStyle);
            }
        }

        private void ReleaseMapObjects()
        {
            for (int i = 0; i < _plan2_16kTiles.Count; i++) UnloadStreamingSlot(_plan2_16kTiles[i]);
            _plan2_16kTiles.Clear();
            _plan2_16kActiveTiles = 0;
            _plan2TerrainMaterials.Clear();
            if (_mapContainer != null) DestroyOwned(_mapContainer);
            _mapContainer = null;
            _groundCollider = null;
            _originalRoot = null;
            _plan2Root = null;
            _plan2_4kRoot = null;
            _plan2_8kRoot = null;
            _plan2_16kRoot = null;
            _activeWorldScale = 1f;
            _plan2SpringObjects.Clear();
            _plan2MidAutumnObjects.Clear();
            _plan2_4kSpringObjects.Clear();
            _plan2_4kMidAutumnObjects.Clear();
            _plan2_8kSpringObjects.Clear();
            _plan2_8kMidAutumnObjects.Clear();
            _plan2_16kSpringObjects.Clear();
            _plan2_16kMidAutumnObjects.Clear();
            foreach (var sp in _ownedSprites) DestroyOwned(sp);
            foreach (var mat in _ownedMaterials) DestroyOwned(mat);
            _ownedSprites.Clear();
            _ownedMaterials.Clear();
            Resources.UnloadUnusedAssets();
        }

        private void OnDestroy()
        {
            ReleaseMapObjects();
            if (_shadowSprite != null) DestroyOwned(_shadowSprite);
            if (_shadowTex != null) DestroyOwned(_shadowTex);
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
