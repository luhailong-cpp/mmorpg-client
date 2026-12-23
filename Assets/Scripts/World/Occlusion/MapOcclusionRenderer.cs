using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World.Occlusion
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Owns a map's merged depth-only occluder mesh and compiled fade zones.
    /// Registered strictly while enabled so map switches, rollbacks and tests never leak state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapOcclusionRenderer : MonoBehaviour
    {
        public const string ChildObjectName = "[MapOcclusion]";
        public const string DepthMaskMaterialResourcePath = "World/Shaders/OcclusionDepthMask";
        public const string ActorSpriteMaterialResourcePath = "World/Shaders/ActorOcclusionSprite";
        public const string ActorForegroundMaterialResourcePath = "World/Shaders/ActorForegroundSprite";
        public const string PropSpriteMaterialResourcePath = "World/Shaders/MapPropOcclusionSprite";
        public const string GroundOverlaySpriteMaterialResourcePath = "World/Shaders/MapGroundOverlaySprite";
        public const string DepthMaskShaderName = "World/OcclusionDepthMask";
        public const string ActorSpriteShaderName = "World/ActorOcclusionSprite";
        public const string ActorForegroundShaderName = "World/ActorForegroundSprite";
        public const string PropSpriteShaderName = "World/MapPropOcclusionSprite";
        public const string GroundOverlaySpriteShaderName = "World/MapGroundOverlaySprite";

        private static readonly int ForegroundSaturationId = Shader.PropertyToID("_ForegroundSaturation");
        private static readonly int ForegroundContrastId = Shader.PropertyToID("_ForegroundContrast");
        private static readonly int ForegroundBrightnessId = Shader.PropertyToID("_ForegroundBrightness");
        private static readonly int ContourStrengthId = Shader.PropertyToID("_ContourStrength");

        private static readonly List<MapOcclusionRenderer> Registered = new();
        private static Material _fallbackActorMaterial;
        private static Material _fallbackNeutralActorMaterial;
        private static Material _fallbackPropMaterial;
        private static Material _fallbackGroundOverlayMaterial;
        private static Material _fallbackDefaultSpriteMaterial;

        private Mesh _ownedMesh;
        private Material _ownedDepthMaterial;
        private MeshRenderer _meshRenderer;
        private Rect _worldRect;
        private bool _hasPropDepthOccluders;
        private CompiledFadeZone[] _fadeZones = Array.Empty<CompiledFadeZone>();

        public Rect WorldRect => _worldRect;
        public bool HasDepthOccluders => _ownedMesh != null || _hasPropDepthOccluders;
        public bool HasPropDepthOccluders => _hasPropDepthOccluders;
        public bool HasFadeZones => _fadeZones.Length > 0;
        public IReadOnlyList<CompiledFadeZone> FadeZones => _fadeZones;
        public Mesh DepthMaskMesh => _ownedMesh;

        /// <summary>Most recently enabled live occlusion renderer, or null when the current map has none.</summary>
        public static MapOcclusionRenderer Active
        {
            get
            {
                for (int i = Registered.Count - 1; i >= 0; i--)
                {
                    var candidate = Registered[i];
                    if (candidate == null)
                    {
                        Registered.RemoveAt(i);
                        continue;
                    }
                    if (candidate.isActiveAndEnabled)
                        return candidate;
                }
                return null;
            }
        }

        /// <summary>True only for straight-down orthographic 2.5D map cameras where Y maps purely to depth.</summary>
        public static bool IsTopDownCamera(Camera worldCamera)
            => worldCamera != null && worldCamera.orthographic && Mathf.Abs(worldCamera.transform.forward.y) > 0.99f;

        /// <summary>Resolves top-down depth Y for an actor/shadow/marker when the active map has depth occluders.</summary>
        public static bool TryResolveTopDownDepthY(Vector3 worldFeet, Camera worldCamera, out float depthY)
        {
            var active = Active;
            if (active == null || !active.HasDepthOccluders || !IsTopDownCamera(worldCamera))
            {
                depthY = 0f;
                return false;
            }

            depthY = OcclusionDepthMapper.WorldZToDepthY(worldFeet.z, active._worldRect);
            return true;
        }

        /// <summary>Resolves forward clearance distance for nameplates/bubbles so they never clip behind occluders.</summary>
        public static bool TryResolveTopDownLabelClearance(Camera worldCamera, out float clearanceDistance)
        {
            var active = Active;
            if (active == null || !active.HasDepthOccluders || !IsTopDownCamera(worldCamera))
            {
                clearanceDistance = 0f;
                return false;
            }

            clearanceDistance = OcclusionDepthMapper.LabelClearanceY;
            return true;
        }

        /// <summary>
        /// Returns the shared dual-pass silhouette sprite material while top-down depth occlusion is active;
        /// returns null otherwise so sprites retain their default material.
        /// </summary>
        public static Material ResolveActorMaterial(Camera worldCamera)
        {
            var active = Active;
            if (active == null || !active.HasDepthOccluders || !IsTopDownCamera(worldCamera))
                return null;

            var resourceMaterial = Resources.Load<Material>(ActorSpriteMaterialResourcePath);
            if (resourceMaterial != null) return resourceMaterial;

            if (_fallbackActorMaterial == null)
            {
                var shader = Shader.Find(ActorSpriteShaderName);
                if (shader != null && shader.isSupported)
                    _fallbackActorMaterial = new Material(shader) { name = "ActorOcclusionSpriteFallback" };
            }
            return _fallbackActorMaterial;
        }

        public static Material ResolvePropOcclusionMaterial()
        {
            var resourceMaterial = Resources.Load<Material>(PropSpriteMaterialResourcePath);
            if (resourceMaterial != null) return resourceMaterial;

            if (_fallbackPropMaterial == null)
            {
                var shader = Resources.Load<Shader>(PropSpriteMaterialResourcePath) ?? Shader.Find(PropSpriteShaderName);
                if (shader != null && shader.isSupported)
                    _fallbackPropMaterial = new Material(shader) { name = "MapPropOcclusionSpriteFallback" };
            }
            return _fallbackPropMaterial;
        }

        public static Material ResolveGroundOverlayMaterial()
        {
            var resourceMaterial = Resources.Load<Material>(GroundOverlaySpriteMaterialResourcePath);
            if (resourceMaterial != null) return resourceMaterial;

            if (_fallbackGroundOverlayMaterial == null)
            {
                var shader = Resources.Load<Shader>(GroundOverlaySpriteMaterialResourcePath) ?? Shader.Find(GroundOverlaySpriteShaderName);
                if (shader != null && shader.isSupported)
                    _fallbackGroundOverlayMaterial = new Material(shader) { name = "MapGroundOverlaySpriteFallback" };
            }
            return _fallbackGroundOverlayMaterial;
        }

        public static Func<SpriteRenderer, Material> ForegroundMaterialResolver { get; set; }

        /// <summary>Returns true when <paramref name="material"/> is null or uses Unity's single-tap default sprite shader.</summary>
        public static bool IsBuiltInDefaultSpriteMaterial(Material material)
        {
            if (material == null || material.shader == null) return true;
            string shaderName = material.shader.name;
            return string.Equals(shaderName, "Sprites/Default", StringComparison.Ordinal) ||
                   string.Equals(shaderName, "Universal Render Pipeline/2D/Sprite-Lit-Default", StringComparison.Ordinal) ||
                   string.Equals(shaderName, "Universal Render Pipeline/2D/Sprite-Unlit-Default", StringComparison.Ordinal);
        }

        /// <summary>
        /// Returns the shared neutral-graded adaptive-filtering sprite material (color-identical to Sprites/Default
        /// with ddx/ddy anti-aliasing), falling back to Sprites/Default only if the shader is unsupported.
        /// </summary>
        public static Material ResolveNeutralCrispActorMaterial()
        {
            var resourceMaterial = Resources.Load<Material>(ActorForegroundMaterialResourcePath);
            if (resourceMaterial != null && resourceMaterial.shader != null && resourceMaterial.shader.isSupported)
                return resourceMaterial;

            if (_fallbackNeutralActorMaterial == null)
            {
                var shader = Resources.Load<Shader>(ActorForegroundMaterialResourcePath) ?? Shader.Find(ActorForegroundShaderName);
                if (shader != null && shader.isSupported)
                {
                    _fallbackNeutralActorMaterial = new Material(shader) { name = "ActorForegroundNeutralFallback" };
                    if (_fallbackNeutralActorMaterial.HasProperty(ForegroundSaturationId))
                        _fallbackNeutralActorMaterial.SetFloat(ForegroundSaturationId, 1f);
                    if (_fallbackNeutralActorMaterial.HasProperty(ForegroundContrastId))
                        _fallbackNeutralActorMaterial.SetFloat(ForegroundContrastId, 1f);
                    if (_fallbackNeutralActorMaterial.HasProperty(ForegroundBrightnessId))
                        _fallbackNeutralActorMaterial.SetFloat(ForegroundBrightnessId, 1f);
                    if (_fallbackNeutralActorMaterial.HasProperty(ContourStrengthId))
                        _fallbackNeutralActorMaterial.SetFloat(ContourStrengthId, 0f);
                }
            }
            return _fallbackNeutralActorMaterial != null
                ? _fallbackNeutralActorMaterial
                : ResolveFallbackDefaultSpriteMaterial();
        }

        /// <summary>Applies or restores the sprite material for an actor/pet/NPC without per-frame allocations.</summary>
        public static void SyncSpriteMaterial(SpriteRenderer spriteRenderer, Camera worldCamera, ref Material defaultMaterial)
        {
            if (spriteRenderer == null) return;
            if (defaultMaterial == null)
                defaultMaterial = spriteRenderer.sharedMaterial;
            if (IsBuiltInDefaultSpriteMaterial(defaultMaterial))
                defaultMaterial = ResolveNeutralCrispActorMaterial() ?? spriteRenderer.sharedMaterial ?? ResolveFallbackDefaultSpriteMaterial();

            var occlusionMaterial = ResolveActorMaterial(worldCamera);
            var target = occlusionMaterial != null
                ? occlusionMaterial
                : (ForegroundMaterialResolver?.Invoke(spriteRenderer) ?? defaultMaterial);
            if (target != null && spriteRenderer.sharedMaterial != target)
                spriteRenderer.sharedMaterial = target;
        }

        /// <summary>Evaluates active map fade zones at the actor's world feet position.</summary>
        public static bool EvaluateFadeZone(Vector3 worldFeet, out float targetAlpha, out float fadeDurationSec)
        {
            var active = Active;
            if (active == null || !active.HasFadeZones)
            {
                targetAlpha = 1f;
                fadeDurationSec = 0f;
                return false;
            }

            return OcclusionDepthMapper.EvaluateFadeZones(
                new Vector2(worldFeet.x, worldFeet.z),
                active._fadeZones,
                out targetAlpha,
                out fadeDurationSec);
        }

        /// <summary>
        /// Optionally loads <c>occlusion.json</c> (checking appearance leaf, revision parent, then map key folder)
        /// and attaches a renderer to <paramref name="mapRoot"/>.
        /// When <paramref name="enablePropDepth"/> is true, still activates the top-down depth band so
        /// alpha-tested transparent props (city gates, buildings, trees) occlude actors with semi-transparent silhouettes.
        /// </summary>
        public static MapOcclusionRenderer TryAttachFromResources(
            GameObject mapRoot,
            string resourceFolder,
            Rect worldRect,
            string mapKey = null,
            bool enablePropDepth = false,
            bool includeBakedPlateOnly = true)
        {
            if (mapRoot == null) return null;
            var data = TryLoadOcclusionData(resourceFolder, mapKey);
            if (data != null && !data.IsEmpty)
                return Attach(mapRoot, data, worldRect, enablePropDepth, includeBakedPlateOnly);
            return enablePropDepth ? AttachPropDepthOnly(mapRoot, worldRect) : null;
        }

        /// <summary>
        /// Activates top-down depth occlusion for maps whose foreground gates/buildings/trees are separate
        /// alpha-tested transparent prop sprites (e.g. modular scenes or layered Plan 2 maps).
        /// </summary>
        public static MapOcclusionRenderer AttachPropDepthOnly(GameObject mapRoot, Rect worldRect)
        {
            if (mapRoot == null || worldRect.width <= 0f || worldRect.height <= 0f) return null;
            var go = new GameObject(ChildObjectName);
            go.transform.SetParent(mapRoot.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var component = go.AddComponent<MapOcclusionRenderer>();
            component.ConfigurePropDepthOnly(worldRect);
            return component;
        }

        /// <summary>Attaches a depth-mask renderer and compiled fade zones built from <paramref name="data"/>.</summary>
        public static MapOcclusionRenderer Attach(
            GameObject mapRoot,
            MapOcclusionData data,
            Rect worldRect,
            bool enablePropDepth = false,
            bool includeBakedPlateOnly = true)
        {
            if (mapRoot == null || data == null || (data.IsEmpty && !enablePropDepth)) return null;
            data.Validate();

            var go = new GameObject(ChildObjectName);
            go.transform.SetParent(mapRoot.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var component = go.AddComponent<MapOcclusionRenderer>();
            try
            {
                component.Configure(data, worldRect, enablePropDepth, includeBakedPlateOnly);
                return component;
            }
            catch
            {
                component.DisposeOwnedResources();
                DestroyOwned(go);
                throw;
            }
        }

        public static string[] ResolveOcclusionResourceCandidates(string resourceFolder, string mapKey = null)
        {
            var candidates = new List<string>(3);
            if (!string.IsNullOrEmpty(resourceFolder))
            {
                string normalized = resourceFolder.Replace('\\', '/');
                if (!normalized.EndsWith("/", StringComparison.Ordinal)) normalized += "/";
                candidates.Add(normalized + MapOcclusionData.ResourceFileName);

                // Revision-level fallback: strip "/spring/<sha>/" or "/mid-autumn/<sha>/" so both festivals share one file.
                foreach (var marker in new[] { "/spring/", "/mid-autumn/", "/normal/" })
                {
                    int idx = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string revCandidate = normalized.Substring(0, idx + 1) + MapOcclusionData.ResourceFileName;
                        if (!candidates.Contains(revCandidate)) candidates.Add(revCandidate);
                        break;
                    }
                }

                // Infer mapKey from "World/QdaoMaps20261102/<mapKey>/..." when caller omitted mapKey.
                if (string.IsNullOrEmpty(mapKey))
                {
                    const string prefix = "World/QdaoMaps20261102/";
                    int pIdx = normalized.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                    if (pIdx >= 0)
                    {
                        int start = pIdx + prefix.Length;
                        int slash = normalized.IndexOf('/', start);
                        if (slash > start) mapKey = normalized.Substring(start, slash - start);
                    }
                }
            }

            if (!string.IsNullOrEmpty(mapKey))
            {
                string mapCandidate = $"World/QdaoMaps20261102/{mapKey}/{MapOcclusionData.ResourceFileName}";
                if (!candidates.Contains(mapCandidate)) candidates.Add(mapCandidate);
            }

            return candidates.ToArray();
        }

        private static MapOcclusionData TryLoadOcclusionData(string resourceFolder, string mapKey)
        {
            var candidates = ResolveOcclusionResourceCandidates(resourceFolder, mapKey);
            for (int i = 0; i < candidates.Length; i++)
            {
                var asset = Resources.Load<TextAsset>(candidates[i]);
                if (asset == null) continue;
                try
                {
                    return MapOcclusionData.Parse(asset.text);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[MapOcclusion] Failed to load {candidates[i]}: {ex.Message}");
                    return null;
                }
            }
            return null;
        }

        private void ConfigurePropDepthOnly(Rect worldRect)
        {
            _worldRect = worldRect;
            _hasPropDepthOccluders = true;
            _fadeZones = Array.Empty<CompiledFadeZone>();
            RegisterAsTopmost();
        }

        private void Configure(MapOcclusionData data, Rect worldRect, bool enablePropDepth, bool includeBakedPlateOnly)
        {
            _worldRect = worldRect;
            _hasPropDepthOccluders = enablePropDepth;
            _fadeZones = OcclusionDepthMapper.CompileFadeZones(data, worldRect);
            RegisterAsTopmost();

            if (!data.HasOccluders) return;

            var mesh = MapOcclusionMeshBuilder.BuildMergedMesh(data, worldRect, includeBakedPlateOnly);
            if (mesh == null) return;

            var material = ResolveDepthMaskMaterial(out bool owned);
            if (material == null)
            {
                DestroyOwned(mesh);
                Debug.LogError($"[MapOcclusion] Missing {DepthMaskMaterialResourcePath} material and {DepthMaskShaderName} shader; depth occlusion disabled.");
                return;
            }

            _ownedMesh = mesh;
            if (owned) _ownedDepthMaterial = material;

            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _ownedMesh;

            _meshRenderer = gameObject.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterial = material;
            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Material ResolveDepthMaskMaterial(out bool owned)
        {
            var resourceMaterial = Resources.Load<Material>(DepthMaskMaterialResourcePath);
            if (resourceMaterial != null)
            {
                owned = false;
                return resourceMaterial;
            }

            var shader = Shader.Find(DepthMaskShaderName);
            if (shader == null || !shader.isSupported)
            {
                owned = false;
                return null;
            }

            owned = true;
            return new Material(shader) { name = "MapOcclusionDepthMaskRuntime" };
        }

        private static Material ResolveFallbackDefaultSpriteMaterial()
        {
            if (_fallbackDefaultSpriteMaterial != null) return _fallbackDefaultSpriteMaterial;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
                _fallbackDefaultSpriteMaterial = new Material(shader) { name = "SpritesDefaultFallback" };
            return _fallbackDefaultSpriteMaterial;
        }

        private void RegisterAsTopmost()
        {
            Registered.Remove(this);
            Registered.Add(this);
        }

        private void OnEnable() => RegisterAsTopmost();

        public void DisposeOwnedResources()
        {
            Registered.Remove(this);
            if (_meshRenderer != null) _meshRenderer.sharedMaterial = null;
            DestroyOwned(_ownedMesh);
            DestroyOwned(_ownedDepthMaterial);
            _ownedMesh = null;
            _ownedDepthMaterial = null;
            _hasPropDepthOccluders = false;
            _fadeZones = Array.Empty<CompiledFadeZone>();
        }

        private void OnDestroy() => DisposeOwnedResources();

        public static void ResetSharedFallbackMaterialsForTests()
        {
            DestroyOwned(_fallbackActorMaterial);
            DestroyOwned(_fallbackNeutralActorMaterial);
            DestroyOwned(_fallbackPropMaterial);
            DestroyOwned(_fallbackGroundOverlayMaterial);
            DestroyOwned(_fallbackDefaultSpriteMaterial);
            _fallbackActorMaterial = null;
            _fallbackNeutralActorMaterial = null;
            _fallbackPropMaterial = null;
            _fallbackGroundOverlayMaterial = null;
            _fallbackDefaultSpriteMaterial = null;
        }

        private static void DestroyOwned(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
