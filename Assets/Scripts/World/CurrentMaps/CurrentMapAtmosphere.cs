using System;
using System.Collections.Generic;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector2 = UnityEngine.Vector2;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 场景视觉分层与克制动态氛围控制器（随当前地图生命周期挂载与销毁）：
    /// 1. 柔和慢速漂移云影（世界坐标对齐、零光污染）；
    /// 2. 经实图坐标核实的水面微光波纹；
    /// 3. 稀疏低对比飘尘/花瓣微粒（普通透明混合、绝不用刺眼 Additive）；
    /// 4. 补齐归元城专属立绘 NPC 与宠物（静态/骨骼）的柔和脚底椭圆投影，并与地面保持前景可读性分层。
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(250)]
    public sealed class CurrentMapAtmosphere : MonoBehaviour
    {
        public const string CloudShadowObjectName = "CurrentMapCloudShadow";
        public const string WaterGroupObjectName = "CurrentMapWaterRipples";
        public const string AmbientMotesObjectName = "CurrentMapAmbientMotes";

        public const string ActorForegroundShaderPath = "World/Shaders/ActorForegroundSprite";
        public const string ActorForegroundShaderName = "World/ActorForegroundSprite";
        public const string CloudShadowShaderPath = "World/Shaders/CurrentMapCloudShadow";
        public const string WaterRippleShaderPath = "World/Shaders/CurrentMapWaterRipple";
        public const string AmbientMotesShaderPath = "World/Shaders/CurrentMapAmbientMotes";

        private const float CloudShadowHeight = -0.020f;
        private const float WaterRippleHeight = -0.032f;
        private const float AmbientMotesHeight = 0.25f;
        private const float ActorScanIntervalSeconds = 0.25f;
        private const int DesktopMoteCount = 22;
        private const int CompactMoteCount = 12;

        private readonly struct WaterZoneSpec
        {
            public readonly Vector2 CenterXZ;
            public readonly Vector2 SizeXZ;
            public readonly float YawDegrees;

            public WaterZoneSpec(float x, float z, float w, float d, float yawDegrees)
            {
                CenterXZ = new Vector2(x, z);
                SizeXZ = new Vector2(w, d);
                YawDegrees = yawDegrees;
            }
        }

        private struct MoteState
        {
            public Vector2 NormalizedOffset;
            public float Phase;
            public float SpeedX;
            public float SpeedZ;
            public float BaseSize;
            public Color Tint;
        }

        private struct TrackedActorShadow
        {
            public Transform ActorRoot;
            public Transform ShadowTransform;
            public SpriteRenderer ShadowRenderer;
            public SpriteRenderer PrimaryActorRenderer;
            public Vector3 BaseScale;
        }

        private static readonly Dictionary<string, WaterZoneSpec[]> VerifiedWaterZones =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["main"] = new[]
                {
                    new WaterZoneSpec(66.8f, 96.7f, 11.0f, 5.5f, -26.5f),
                    new WaterZoneSpec(48.6f, 88.1f, 12.0f, 5.5f, -26.5f),
                    new WaterZoneSpec(128.1f, 125.0f, 8.5f, 4.2f, -26.5f),
                    new WaterZoneSpec(175.1f, 145.6f, 10.0f, 4.8f, -26.5f),
                    new WaterZoneSpec(6.4f, 45.8f, 9.5f, 5.2f, -26.5f),
                    new WaterZoneSpec(32.3f, 41.6f, 8.5f, 4.8f, -26.5f),
                    new WaterZoneSpec(131.4f, 109.1f, 7.5f, 4.5f, -26.5f),
                },
                ["hefeng-water-pavilion"] = new[]
                {
                    new WaterZoneSpec(119.5f, 135.4f, 24.0f, 12.0f, 0f),
                    new WaterZoneSpec(96.6f, 98.8f, 24.0f, 13.0f, 0f),
                    new WaterZoneSpec(203.2f, 180.8f, 22.0f, 18.0f, 0f),
                },
                ["map01000"] = new[]
                {
                    new WaterZoneSpec(86.8f, 81.6f, 38.0f, 14.0f, -20.0f),
                    new WaterZoneSpec(-70.0f, -79.4f, 40.0f, 18.0f, -24.0f),
                    new WaterZoneSpec(-137.7f, -0.4f, 24.0f, 34.0f, 0f),
                },
                ["village"] = new[]
                {
                    new WaterZoneSpec(204.1f, 111.4f, 86.0f, 96.0f, 0f),
                },
            };

        private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
        private static readonly int RippleColorId = Shader.PropertyToID("_RippleColor");
        private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
        private static readonly int ContourStrengthId = Shader.PropertyToID("_ContourStrength");

        private static Texture2D _sharedShadowTexture;
        private static Sprite _sharedShadowSprite;
        private static Material _sharedFallbackSpriteMaterial;
        private static CurrentMapAtmosphere _activeInstance;

        private readonly List<TrackedActorShadow> _trackedShadows = new();
        private readonly Dictionary<SpriteRenderer, Material> _originalActorMaterials = new();
        private readonly List<SpriteRenderer> _tempSpriteBuffer = new(16);

        private Rect _worldBounds;
        private string _mapKey;
        private string _appearance;
        private Transform _cloudTransform;
        private bool _waterQuadsCreated;
        private Material _cloudMaterial;
        private Material _waterMaterial;
        private Material _motesMaterial;
        private Material _rigForegroundMaterial;
        private Material _wholeForegroundMaterial;
        private GameObject _motesObject;
        private Mesh _motesMesh;
        private Vector3[] _moteVertices;
        private Vector2[] _moteUvs;
        private Color[] _moteColors;
        private int[] _moteTriangles;
        private MoteState[] _moteStates;
        private float _elapsed;
        private float _scanTimer;

        public Material CloudShadowMaterial => _cloudMaterial;
        public Material WaterRippleMaterial => _waterMaterial;
        public Material AmbientMotesMaterial => _motesMaterial;
        public Material RigForegroundMaterial => _rigForegroundMaterial;
        public Material WholeForegroundMaterial => _wholeForegroundMaterial;
        public int ActiveShadowCount => _trackedShadows.Count;

        public static CurrentMapAtmosphere Attach(GameObject mapRoot, TianyongMapInstance instance, CurrentMapDefinition definition)
        {
            if (mapRoot == null || definition == null) return null;
            var atmosphere = mapRoot.GetComponent<CurrentMapAtmosphere>();
            if (atmosphere == null) atmosphere = mapRoot.AddComponent<CurrentMapAtmosphere>();
            atmosphere.Initialize(instance, definition);
            return atmosphere;
        }

        private void Initialize(TianyongMapInstance instance, CurrentMapDefinition definition)
        {
            _worldBounds = definition.EffectiveWorldRect.width > 0f && definition.EffectiveWorldRect.height > 0f
                ? definition.EffectiveWorldRect
                : definition.WorldRect;
            _mapKey = definition.Key ?? "";
            _appearance = definition.Appearance ?? "spring";

            CreateForegroundSpriteMaterials(instance);
            CreateCloudShadowMaterial(instance);
            CreateWaterRippleMaterial(instance, _mapKey);
            CreateAmbientMotesMaterial(instance);
        }

        private void OnEnable()
        {
            _activeInstance = this;
            MapOcclusionRenderer.ForegroundMaterialResolver = ResolveForegroundMaterialFromActive;
        }

        private void OnDisable()
        {
            if (_activeInstance == this)
            {
                _activeInstance = null;
                if (MapOcclusionRenderer.ForegroundMaterialResolver == ResolveForegroundMaterialFromActive)
                    MapOcclusionRenderer.ForegroundMaterialResolver = null;
            }
        }

        private void OnDestroy()
        {
            OnDisable();
            RestoreActorMaterials();

            for (int i = 0; i < _trackedShadows.Count; i++)
            {
                var shadowGo = _trackedShadows[i].ShadowTransform != null
                    ? _trackedShadows[i].ShadowTransform.gameObject
                    : null;
                if (shadowGo != null) DestroyOwned(shadowGo);
            }
            _trackedShadows.Clear();

            if (_motesMesh != null)
            {
                DestroyOwned(_motesMesh);
                _motesMesh = null;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            StepAtmosphere(Camera.main, Time.unscaledDeltaTime);
        }

        /// <summary>供 EditMode 单测或离屏渲染驱动，不依赖 PlayMode 循环。</summary>
        public void RefreshAndStepForTest(Camera worldCamera, float deltaTime)
        {
            _activeInstance = this;
            MapOcclusionRenderer.ForegroundMaterialResolver = ResolveForegroundMaterialFromActive;
            _scanTimer = 0f;
            StepAtmosphere(worldCamera, deltaTime);
        }

        private void StepAtmosphere(Camera worldCamera, float deltaTime)
        {
            if (deltaTime > 0f && deltaTime < 1f) _elapsed += deltaTime;

            EnsureCloudQuadInitialized();
            EnsureWaterQuadsInitialized();
            UpdateCloudCoverage(worldCamera);
            UpdateAmbientMotes(worldCamera);

            _scanTimer -= Mathf.Max(0f, deltaTime);
            if (_scanTimer <= 0f)
            {
                _scanTimer = ActorScanIntervalSeconds;
                ScanAndAttachMissingShadowsAndMaterials(worldCamera);
            }
            UpdateTrackedShadows(worldCamera);
        }

        private static Material ResolveForegroundMaterialFromActive(SpriteRenderer sr)
        {
            if (_activeInstance == null)
            {
                if (MapOcclusionRenderer.ForegroundMaterialResolver == ResolveForegroundMaterialFromActive)
                    MapOcclusionRenderer.ForegroundMaterialResolver = null;
                return null;
            }
            return _activeInstance.ResolveSpriteMaterial(sr);
        }

        internal Material ResolveSpriteMaterial(SpriteRenderer sr)
        {
            if (sr == null || !enabled || !gameObject.activeInHierarchy) return null;
            if (string.Equals(sr.name, "shadow", StringComparison.OrdinalIgnoreCase)) return null;
            if (sr.GetComponent<TianyongCityNpcs>() != null) return null;

            bool isWholeSingleSprite =
                string.Equals(sr.name, "DedicatedNpcSprite", StringComparison.Ordinal) ||
                sr.GetComponent<QdaoPetSpriteAnimator>() != null ||
                sr.GetComponentInParent<TianyongCityNpcs>() != null;

            var target = isWholeSingleSprite ? _wholeForegroundMaterial : _rigForegroundMaterial;
            if (target != null) RememberOriginalMaterial(sr);
            return target;
        }

        private void CreateForegroundSpriteMaterials(TianyongMapInstance instance)
        {
            var shader = Resources.Load<Shader>(ActorForegroundShaderPath) ?? Shader.Find(ActorForegroundShaderName);
            if (shader == null || !shader.isSupported) return;

            _rigForegroundMaterial = new Material(shader) { name = "ActorForeground_Rig" };
            if (_rigForegroundMaterial.HasProperty(ContourStrengthId))
                _rigForegroundMaterial.SetFloat(ContourStrengthId, 0f);

            _wholeForegroundMaterial = new Material(shader) { name = "ActorForeground_WholeSprite" };
            if (_wholeForegroundMaterial.HasProperty(ContourStrengthId))
                _wholeForegroundMaterial.SetFloat(ContourStrengthId, 0.24f);

            instance?._materials.Add(_rigForegroundMaterial);
            instance?._materials.Add(_wholeForegroundMaterial);
        }

        private void CreateCloudShadowMaterial(TianyongMapInstance instance)
        {
            var shader = Resources.Load<Shader>(CloudShadowShaderPath) ?? Shader.Find("World/CurrentMapCloudShadow");
            if (shader == null || !shader.isSupported) return;

            _cloudMaterial = new Material(shader) { name = "CurrentMapCloudShadow" };
            bool isMidAutumn = string.Equals(_appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            if (_cloudMaterial.HasProperty(ShadowColorId))
            {
                _cloudMaterial.SetColor(ShadowColorId, isMidAutumn
                    ? new Color(0.14f, 0.17f, 0.27f, 0.090f)
                    : new Color(0.14f, 0.18f, 0.26f, 0.082f));
            }
            instance?._materials.Add(_cloudMaterial);
        }

        private void EnsureCloudQuadInitialized()
        {
            if (_cloudMaterial == null || _cloudTransform != null) return;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = CloudShadowObjectName;
            StripCollider(quad);
            _cloudTransform = quad.transform;
            _cloudTransform.SetParent(transform, false);
            _cloudTransform.localPosition = new Vector3(_worldBounds.center.x, CloudShadowHeight, _worldBounds.center.y);
            _cloudTransform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _cloudTransform.localScale = new Vector3(Mathf.Max(_worldBounds.width, 140f), Mathf.Max(_worldBounds.height, 100f), 1f);

            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _cloudMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void CreateWaterRippleMaterial(TianyongMapInstance instance, string mapKey)
        {
            if (string.IsNullOrEmpty(mapKey) || !VerifiedWaterZones.TryGetValue(mapKey, out var zones) || zones.Length == 0)
                return;

            var shader = Resources.Load<Shader>(WaterRippleShaderPath) ?? Shader.Find("World/CurrentMapWaterRipple");
            if (shader == null || !shader.isSupported) return;

            _waterMaterial = new Material(shader) { name = "CurrentMapWaterRipple_" + mapKey };
            bool isMidAutumn = string.Equals(_appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            if (_waterMaterial.HasProperty(RippleColorId))
            {
                _waterMaterial.SetColor(RippleColorId, isMidAutumn
                    ? new Color(0.84f, 0.94f, 1.0f, 0.12f)
                    : new Color(0.90f, 0.98f, 1.0f, 0.14f));
            }
            instance?._materials.Add(_waterMaterial);
        }

        private void EnsureWaterQuadsInitialized()
        {
            if (_waterQuadsCreated || _waterMaterial == null || string.IsNullOrEmpty(_mapKey)) return;
            _waterQuadsCreated = true;
            if (!VerifiedWaterZones.TryGetValue(_mapKey, out var zones) || zones.Length == 0) return;

            var group = new GameObject(WaterGroupObjectName);
            group.transform.SetParent(transform, false);

            for (int i = 0; i < zones.Length; i++)
            {
                var spec = zones[i];
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = $"WaterRippleZone_{i:00}";
                StripCollider(quad);
                quad.transform.SetParent(group.transform, false);
                quad.transform.localPosition = new Vector3(spec.CenterXZ.x, WaterRippleHeight, spec.CenterXZ.y);
                quad.transform.localRotation = Quaternion.Euler(90f, spec.YawDegrees, 0f);
                quad.transform.localScale = new Vector3(spec.SizeXZ.x, spec.SizeXZ.y, 1f);

                var renderer = quad.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _waterMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void CreateAmbientMotesMaterial(TianyongMapInstance instance)
        {
            var shader = Resources.Load<Shader>(AmbientMotesShaderPath) ?? Shader.Find("World/CurrentMapAmbientMotes");
            if (shader == null || !shader.isSupported) return;

            _motesMaterial = new Material(shader) { name = "CurrentMapAmbientMotes" };
            bool isMidAutumn = string.Equals(_appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            if (_motesMaterial.HasProperty(TintColorId))
            {
                _motesMaterial.SetColor(TintColorId, isMidAutumn
                    ? new Color(1.0f, 0.92f, 0.72f, 0.44f)
                    : new Color(1.0f, 0.97f, 0.92f, 0.42f));
            }
            instance?._materials.Add(_motesMaterial);
        }

        private void EnsureMotesMeshInitialized()
        {
            if (_motesMaterial == null || _motesMesh != null) return;

            bool compact = Application.platform == RuntimePlatform.WebGLPlayer || Application.isMobilePlatform;
            int count = compact ? CompactMoteCount : DesktopMoteCount;

            _moteStates = new MoteState[count];
            _moteVertices = new Vector3[count * 4];
            _moteUvs = new Vector2[count * 4];
            _moteColors = new Color[count * 4];
            _moteTriangles = new int[count * 6];

            bool isMidAutumn = string.Equals(_appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                float h1 = Mathf.Repeat(i * 0.6180339f + 0.13f, 1f);
                float h2 = Mathf.Repeat(i * 0.3819660f + 0.47f, 1f);
                float h3 = Mathf.Repeat(i * 0.7548777f + 0.29f, 1f);

                bool petal = (i % 4 == 0);
                Color moteColor = isMidAutumn
                    ? (petal ? new Color(0.99f, 0.87f, 0.56f, 0.85f) : new Color(1.0f, 0.97f, 0.88f, 0.68f))
                    : (petal ? new Color(1.00f, 0.84f, 0.90f, 0.82f) : new Color(1.0f, 0.98f, 0.92f, 0.65f));

                _moteStates[i] = new MoteState
                {
                    NormalizedOffset = new Vector2(h1, h2),
                    Phase = h3 * Mathf.PI * 2f,
                    SpeedX = Mathf.Lerp(0.010f, 0.024f, h1),
                    SpeedZ = Mathf.Lerp(-0.008f, -0.020f, h2),
                    BaseSize = petal ? Mathf.Lerp(0.55f, 0.85f, h3) : Mathf.Lerp(0.36f, 0.56f, h3),
                    Tint = moteColor
                };

                int v = i * 4;
                _moteUvs[v + 0] = new Vector2(0f, 0f);
                _moteUvs[v + 1] = new Vector2(1f, 0f);
                _moteUvs[v + 2] = new Vector2(1f, 1f);
                _moteUvs[v + 3] = new Vector2(0f, 1f);

                int t = i * 6;
                _moteTriangles[t + 0] = v + 0;
                _moteTriangles[t + 1] = v + 2;
                _moteTriangles[t + 2] = v + 1;
                _moteTriangles[t + 3] = v + 0;
                _moteTriangles[t + 4] = v + 3;
                _moteTriangles[t + 5] = v + 2;
            }

            _motesMesh = new Mesh { name = "CurrentMapAmbientMotesMesh" };
            _motesMesh.MarkDynamic();
            _motesMesh.vertices = _moteVertices;
            _motesMesh.uv = _moteUvs;
            _motesMesh.colors = _moteColors;
            _motesMesh.triangles = _moteTriangles;

            _motesObject = new GameObject(AmbientMotesObjectName);
            _motesObject.transform.SetParent(transform, false);
            var filter = _motesObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _motesMesh;
            var renderer = _motesObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _motesMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingOrder = 7800;
        }

        private void UpdateCloudCoverage(Camera worldCamera)
        {
            if (_cloudTransform == null || worldCamera == null) return;
            float halfH = worldCamera.orthographic ? worldCamera.orthographicSize : 30f;
            float halfW = halfH * Mathf.Max(0.5f, worldCamera.aspect);
            Vector3 center = worldCamera.transform.position;
            _cloudTransform.position = new Vector3(center.x, CloudShadowHeight, center.z);
            _cloudTransform.localScale = new Vector3(Mathf.Max(halfW * 2.5f, 80f), Mathf.Max(halfH * 2.5f, 60f), 1f);
        }

        private void UpdateAmbientMotes(Camera worldCamera)
        {
            if (_motesMaterial == null) return;
            EnsureMotesMeshInitialized();
            if (_motesMesh == null || _moteStates == null) return;

            float halfH = worldCamera != null && worldCamera.orthographic ? worldCamera.orthographicSize : 24f;
            float halfW = halfH * (worldCamera != null ? Mathf.Max(0.5f, worldCamera.aspect) : 1.777f);
            Vector3 camPos = worldCamera != null ? worldCamera.transform.position : new Vector3(_worldBounds.center.x, 0f, _worldBounds.center.y);
            float minX = camPos.x - halfW * 1.08f;
            float spanX = halfW * 2.16f;
            float minZ = camPos.z - halfH * 1.08f;
            float spanZ = halfH * 2.16f;

            for (int i = 0; i < _moteStates.Length; i++)
            {
                ref readonly var s = ref _moteStates[i];
                float nx = Mathf.Repeat(s.NormalizedOffset.x + _elapsed * s.SpeedX + 0.025f * Mathf.Sin(_elapsed * 0.7f + s.Phase), 1f);
                float nz = Mathf.Repeat(s.NormalizedOffset.y + _elapsed * s.SpeedZ + 0.020f * Mathf.Cos(_elapsed * 0.55f + s.Phase), 1f);

                float edgeFadeX = Mathf.SmoothStep(0f, 0.12f, nx) * Mathf.SmoothStep(1f, 0.88f, nx);
                float edgeFadeZ = Mathf.SmoothStep(0f, 0.12f, nz) * Mathf.SmoothStep(1f, 0.88f, nz);
                float breathe = 0.75f + 0.25f * Mathf.Sin(_elapsed * 1.1f + s.Phase);

                float wx = minX + nx * spanX;
                float wz = minZ + nz * spanZ;
                float half = s.BaseSize * 0.5f;

                int v = i * 4;
                _moteVertices[v + 0] = new Vector3(wx - half, AmbientMotesHeight, wz - half);
                _moteVertices[v + 1] = new Vector3(wx + half, AmbientMotesHeight, wz - half);
                _moteVertices[v + 2] = new Vector3(wx + half, AmbientMotesHeight, wz + half);
                _moteVertices[v + 3] = new Vector3(wx - half, AmbientMotesHeight, wz + half);

                Color c = s.Tint;
                c.a *= edgeFadeX * edgeFadeZ * breathe;
                _moteColors[v + 0] = c;
                _moteColors[v + 1] = c;
                _moteColors[v + 2] = c;
                _moteColors[v + 3] = c;
            }

            _motesMesh.SetVertices(_moteVertices);
            _motesMesh.SetColors(_moteColors);
            _motesMesh.RecalculateBounds();
        }

        private void ScanAndAttachMissingShadowsAndMaterials(Camera worldCamera)
        {
            bool hasDepthOccluders = MapOcclusionRenderer.Active != null && MapOcclusionRenderer.Active.HasDepthOccluders;

            var npcs = Object.FindObjectsByType<GuiyuanCityNpcActor>();
            for (int i = 0; i < npcs.Length; i++)
            {
                var npc = npcs[i];
                if (npc == null) continue;
                var dedicatedVisual = npc.transform.Find("DedicatedNpcSprite");
                if (dedicatedVisual != null)
                {
                    var sr = dedicatedVisual.GetComponent<SpriteRenderer>();
                    if (!hasDepthOccluders) ApplyForegroundMaterial(sr, _wholeForegroundMaterial);
                    EnsureActorShadow(npc.transform, sr, 2.55f);
                }
            }

            var pets = Object.FindObjectsByType<QdaoPetSpriteAnimator>();
            for (int i = 0; i < pets.Length; i++)
            {
                var pet = pets[i];
                if (pet == null) continue;
                SpriteRenderer primary = null;
                if (!pet.UsesSkeletalRig)
                {
                    primary = pet.GetComponent<SpriteRenderer>();
                    if (!hasDepthOccluders) ApplyForegroundMaterial(primary, _wholeForegroundMaterial);
                }
                else
                {
                    _tempSpriteBuffer.Clear();
                    pet.GetComponentsInChildren(true, _tempSpriteBuffer);
                    for (int r = 0; r < _tempSpriteBuffer.Count; r++)
                    {
                        var childSr = _tempSpriteBuffer[r];
                        if (childSr == null || string.Equals(childSr.name, "shadow", StringComparison.OrdinalIgnoreCase)) continue;
                        if (primary == null) primary = childSr;
                        if (!hasDepthOccluders) ApplyForegroundMaterial(childSr, _rigForegroundMaterial);
                    }
                }
                EnsureActorShadow(pet.transform, primary, pet.UsesSkeletalRig ? 2.35f : 1.95f);
            }

            if (!hasDepthOccluders && _rigForegroundMaterial != null)
            {
                var boys = Object.FindObjectsByType<QdaoBoySpriteAnimator>();
                for (int i = 0; i < boys.Length; i++)
                {
                    var boy = boys[i];
                    if (boy == null) continue;
                    _tempSpriteBuffer.Clear();
                    boy.GetComponentsInChildren(true, _tempSpriteBuffer);
                    for (int r = 0; r < _tempSpriteBuffer.Count; r++)
                    {
                        var childSr = _tempSpriteBuffer[r];
                        if (childSr == null || string.Equals(childSr.name, "shadow", StringComparison.OrdinalIgnoreCase)) continue;
                        ApplyForegroundMaterial(childSr, _rigForegroundMaterial);
                    }
                }
            }
        }

        private void EnsureActorShadow(Transform actorRoot, SpriteRenderer primaryRenderer, float width)
        {
            if (actorRoot == null || primaryRenderer == null) return;
            if (actorRoot.Find("shadow") != null || actorRoot.GetComponent<QdaoBoySpriteAnimator>() != null)
                return;

            var shadowGo = new GameObject("shadow");
            shadowGo.transform.SetParent(actorRoot, false);
            var sr = shadowGo.AddComponent<SpriteRenderer>();
            sr.sprite = GetOrCreateSharedShadowSprite();
            sr.color = new Color(0.15f, 0.11f, 0.08f, 0.62f);
            Vector3 scale = new Vector3(width, width * TianyongMapConfig.DefaultGroundDiscAspect, 1f);
            shadowGo.transform.localScale = scale;

            _trackedShadows.Add(new TrackedActorShadow
            {
                ActorRoot = actorRoot,
                ShadowTransform = shadowGo.transform,
                ShadowRenderer = sr,
                PrimaryActorRenderer = primaryRenderer,
                BaseScale = scale
            });
        }

        private void UpdateTrackedShadows(Camera worldCamera)
        {
            Quaternion rot = worldCamera != null ? worldCamera.transform.rotation : Quaternion.Euler(90f, 0f, 0f);
            for (int i = _trackedShadows.Count - 1; i >= 0; i--)
            {
                var item = _trackedShadows[i];
                if (item.ActorRoot == null || item.ShadowTransform == null || item.ShadowRenderer == null)
                {
                    _trackedShadows.RemoveAt(i);
                    continue;
                }

                bool visible = item.PrimaryActorRenderer != null && item.PrimaryActorRenderer.enabled && item.ActorRoot.gameObject.activeInHierarchy;
                item.ShadowRenderer.enabled = visible;
                if (!visible) continue;

                Vector3 feet = item.ActorRoot.position;
                float shadowX = feet.x;
                float shadowZ = feet.z - 0.06f;
                int minOrder = item.PrimaryActorRenderer.sortingOrder;

                _tempSpriteBuffer.Clear();
                item.ActorRoot.GetComponentsInChildren(false, _tempSpriteBuffer);
                bool hasBounds = false;
                Bounds combined = default;
                for (int r = 0; r < _tempSpriteBuffer.Count; r++)
                {
                    var childSr = _tempSpriteBuffer[r];
                    if (childSr == null || !childSr.enabled || childSr == item.ShadowRenderer ||
                        string.Equals(childSr.name, "shadow", StringComparison.OrdinalIgnoreCase) ||
                        childSr.sprite == null)
                        continue;
                    if (childSr.sortingOrder < minOrder) minOrder = childSr.sortingOrder;
                    var b = childSr.bounds;
                    if (b.size.sqrMagnitude <= 1e-5f) continue;
                    if (!hasBounds) { combined = b; hasBounds = true; }
                    else combined.Encapsulate(b);
                }

                if (hasBounds)
                {
                    shadowX = combined.center.x;
                    shadowZ = combined.min.z + 0.16f;
                    float targetWidth = Mathf.Clamp(combined.size.x * 0.72f, 1.9f, 3.4f);
                    item.ShadowTransform.localScale = new Vector3(
                        targetWidth,
                        targetWidth * TianyongMapConfig.DefaultGroundDiscAspect,
                        1f);
                }

                float shadowY = MapOcclusionRenderer.TryResolveTopDownDepthY(feet, worldCamera, out float depthY)
                    ? depthY + OcclusionDepthMapper.ShadowDepthOffset
                    : Mathf.Max(feet.y + OcclusionDepthMapper.ShadowDepthOffset, -0.010f);
                item.ShadowTransform.SetPositionAndRotation(new Vector3(shadowX, shadowY, shadowZ), rot);
                item.ShadowRenderer.sortingOrder = minOrder - 2;
            }
        }

        private void RememberOriginalMaterial(SpriteRenderer sr)
        {
            if (sr == null || _originalActorMaterials.ContainsKey(sr)) return;
            var current = sr.sharedMaterial;
            if (current != null && current.shader != null &&
                (current.shader.name == ActorForegroundShaderName ||
                 current.shader.name == MapOcclusionRenderer.ActorSpriteShaderName))
            {
                _originalActorMaterials[sr] = null;
            }
            else
            {
                _originalActorMaterials[sr] = current;
            }
        }

        private void ApplyForegroundMaterial(SpriteRenderer sr, Material target)
        {
            if (sr == null || target == null) return;
            RememberOriginalMaterial(sr);
            if (sr.sharedMaterial != target)
                sr.sharedMaterial = target;
        }

        private void RestoreActorMaterials()
        {
            foreach (var pair in _originalActorMaterials)
            {
                if (pair.Key == null) continue;
                if (pair.Key.sharedMaterial != _rigForegroundMaterial &&
                    pair.Key.sharedMaterial != _wholeForegroundMaterial)
                    continue;

                if (pair.Value != null)
                {
                    pair.Key.sharedMaterial = pair.Value;
                }
                else
                {
                    if (_sharedFallbackSpriteMaterial == null)
                    {
                        var defaultShader = Shader.Find("Sprites/Default");
                        if (defaultShader != null)
                            _sharedFallbackSpriteMaterial = new Material(defaultShader) { name = "Sprites-Default-Restored" };
                    }
                    if (_sharedFallbackSpriteMaterial != null)
                        pair.Key.sharedMaterial = _sharedFallbackSpriteMaterial;
                }
            }
            _originalActorMaterials.Clear();
        }

        private static Sprite GetOrCreateSharedShadowSprite()
        {
            if (_sharedShadowSprite != null) return _sharedShadowSprite;
            const int size = 64;
            _sharedShadowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "CurrentMapActorContactShadowTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.10f, 0.96f, r));
                    a = Mathf.Pow(a, 1.35f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            _sharedShadowTexture.SetPixels32(pixels);
            _sharedShadowTexture.Apply(false, true);
            _sharedShadowSprite = Sprite.Create(
                _sharedShadowTexture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                size);
            _sharedShadowSprite.name = "CurrentMapActorContactShadow";
            return _sharedShadowSprite;
        }

        private static void StripCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            col.enabled = false;
            DestroyOwned(col);
        }

        private static void DestroyOwned(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
