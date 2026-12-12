using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace MmorpgClient.World.CurrentMaps
{
    /// <summary>
    /// 统一创建世界地图 MeshRenderer（底图 Quad、流式分片、预览块、前景 Mesh 与简易特效）使用的非光照材质。
    /// Unity 7 + URP 下内置 Sprites/Default 依赖仅由 SpriteRenderer 填充的 unity_SpriteColor，
    /// 挂在 MeshRenderer 上会得到 (0,0,0,0) 全透明，因此透明表面使用单变体 URP HLSL 着色器并回退到透明 URP/Unlit。
    /// </summary>
    public static class CurrentMapSurfaceMaterial
    {
        public const string OpaqueCustomShaderName = "World/CurrentMapUnlitOpaque";
        public const string OpaqueCustomShaderResourcePath = "World/Shaders/CurrentMapUnlitOpaque";
        public const string TransparentShaderName = "World/CurrentMapUnlitTransparent";
        public const string TransparentShaderResourcePath = "World/Shaders/CurrentMapUnlitTransparent";
        public const string OpaqueShaderName = "Universal Render Pipeline/Unlit";

        private static readonly int GroundSaturationId = Shader.PropertyToID("_GroundSaturation");
        private static readonly int GroundContrastId = Shader.PropertyToID("_GroundContrast");
        private static readonly int GroundBrightnessId = Shader.PropertyToID("_GroundBrightness");
        private static readonly int GroundTintId = Shader.PropertyToID("_GroundTint");

        public static void ApplyGroundLayerSeparation(Material material, string appearance)
        {
            if (material == null) return;
            bool isMidAutumn = string.Equals(appearance, "mid-autumn", StringComparison.OrdinalIgnoreCase);
            float saturation = isMidAutumn ? 0.86f : 0.88f;
            float contrast = 0.94f;
            float brightness = isMidAutumn ? 0.945f : 0.96f;
            Color tint = isMidAutumn
                ? new Color(0.975f, 0.985f, 1.015f, 1f)
                : new Color(1.00f, 0.992f, 0.975f, 1f);

            if (material.HasProperty(GroundSaturationId)) material.SetFloat(GroundSaturationId, saturation);
            if (material.HasProperty(GroundContrastId)) material.SetFloat(GroundContrastId, contrast);
            if (material.HasProperty(GroundBrightnessId)) material.SetFloat(GroundBrightnessId, brightness);
            if (material.HasProperty(GroundTintId)) material.SetColor(GroundTintId, tint);
        }

        public static Material Create(string materialName, Texture2D texture, bool hasAlpha, int renderQueue)
        {
            if (hasAlpha)
                return CreateTransparent(materialName, texture, renderQueue);

            var shader = ResolveOpaqueShader()
                ?? Shader.Find(OpaqueShaderName)
                ?? ResolveTransparentShader()
                ?? Shader.Find("UI/Default");
            if (shader == null)
                throw new InvalidOperationException("No unlit texture shader is available for the current map.");
            return new Material(shader)
            {
                name = materialName,
                mainTexture = texture,
                renderQueue = renderQueue,
            };
        }

        public static Material CreateTransparent(string materialName, Texture2D texture, int renderQueue)
            => CreateTransparent(materialName, texture, Color.white, renderQueue);

        public static Material CreateTransparent(string materialName, Texture2D texture, Color color, int renderQueue)
        {
            var shader = ResolveTransparentShader();
            if (shader != null)
            {
                return new Material(shader)
                {
                    name = materialName,
                    mainTexture = texture,
                    color = color,
                    renderQueue = renderQueue,
                };
            }

            var urpUnlit = Shader.Find(OpaqueShaderName);
            if (urpUnlit != null)
            {
                var fallback = new Material(urpUnlit)
                {
                    name = materialName,
                    mainTexture = texture,
                    color = color,
                };
                ConfigureUrpUnlitTransparent(fallback);
                fallback.renderQueue = renderQueue;
                return fallback;
            }

            var uiDefault = Shader.Find("UI/Default");
            if (uiDefault == null)
                throw new InvalidOperationException("No transparent unlit texture shader is available for the current map.");
            return new Material(uiDefault)
            {
                name = materialName,
                mainTexture = texture,
                color = color,
                renderQueue = renderQueue,
            };
        }

        private static Shader ResolveOpaqueShader()
        {
            var shader = Resources.Load<Shader>(OpaqueCustomShaderResourcePath)
                ?? Shader.Find(OpaqueCustomShaderName);
            return shader != null && shader.isSupported ? shader : null;
        }

        private static Shader ResolveTransparentShader()
        {
            var shader = Resources.Load<Shader>(TransparentShaderResourcePath)
                ?? Shader.Find(TransparentShaderName);
            return shader != null && shader.isSupported ? shader : null;
        }

        private static void ConfigureUrpUnlitTransparent(Material material)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", (float)CullMode.Off);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_SrcBlendAlpha")) material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (material.HasProperty("_DstBlendAlpha")) material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("DepthOnly", false);
        }
    }
}
