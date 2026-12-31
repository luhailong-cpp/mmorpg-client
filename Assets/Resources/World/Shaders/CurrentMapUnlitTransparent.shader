// 世界地图透明非光照着色器（URP HLSL、单变体、SRP Batcher / WebGL2 / IL2CPP 兼容）：
// 用于含 Alpha 通道的世界地图底图、流式分片、原图预览块及 Mesh 前景（如听竹里、云隐仙府、轩辕坟三层、10100、15000）。
// Unity 7 + URP 下内置 Sprites/Default 依赖仅由 SpriteRenderer 填充的 unity_SpriteColor，
// 挂在 MeshRenderer（Quad/Mesh）上会被乘以 (0,0,0,0) 导致整张地图全透明消失，且不支持 _MainTex_ST 边缘裁切；
// 本着色器不依赖 unity_SpriteColor、支持 _MainTex_ST，并以 SRPDefaultUnlit 兼容 Geometry / Transparent 队列。
Shader "World/CurrentMapUnlitTransparent"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        [MainColor] _Color ("Color", Color) = (1, 1, 1, 1)
        _GroundSaturation ("Ground Saturation", Range(0, 2)) = 1
        _GroundContrast ("Ground Contrast", Range(0, 2)) = 1
        _GroundBrightness ("Ground Brightness", Range(0, 2)) = 1
        _GroundTint ("Ground Tint", Color) = (1, 1, 1, 1)
        _DetailTex ("Micro Detail", 2D) = "gray" {}
        _DetailStrength ("Detail Strength", Range(0, 0.5)) = 0
        _DetailWorldScale ("Detail World Scale", Float) = 0.22
        _SharpenStrength ("Micro Sharpen", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        Pass
        {
            Name "CURRENT_MAP_UNLIT_TRANSPARENT"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float2 worldXZ     : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_DetailTex);
            SAMPLER(sampler_DetailTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4  _Color;
                half   _GroundSaturation;
                half   _GroundContrast;
                half   _GroundBrightness;
                half4  _GroundTint;
                half   _DetailStrength;
                float  _DetailWorldScale;
                half   _SharpenStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.worldXZ = posWS.xz;
                return OUT;
            }

            // 地面切片缩小到屏幕时仍保留盒滤，用屏幕像素控制锐化半径，远景平滑退出。
            half4 SharpenGround(half4 c, float2 uv, float2 uvMin, float2 uvMax, float2 footprint, float maxFootprint)
            {
                if (_SharpenStrength <= 0.001h || c.a < 0.999h || maxFootprint >= 3.6)
                    return c;

                float2 radius = max(_MainTex_TexelSize.xy, footprint * 1.75);
                float2 tx = float2(radius.x, 0.0);
                float2 ty = float2(0.0, radius.y);
                half4 n = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + ty, uvMin, uvMax), 0);
                half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - ty, uvMin, uvMax), 0);
                half4 e = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + tx, uvMin, uvMax), 0);
                half4 w = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - tx, uvMin, uvMax), 0);
                if (min(min(n.a, s.a), min(e.a, w.a)) < 0.999h)
                    return c;

                half3 avg = (n.rgb + s.rgb + e.rgb + w.rgb) * 0.25h;
                half3 mn = min(c.rgb, min(min(n.rgb, s.rgb), min(e.rgb, w.rgb)));
                half3 mx = max(c.rgb, max(max(n.rgb, s.rgb), max(e.rgb, w.rgb)));
                half gain = _SharpenStrength * 2.0h * (1.0h - smoothstep(2.0, 3.6, maxFootprint));
                half delta = dot(c.rgb - avg, half3(0.2126h, 0.7152h, 0.0722h)) * gain;
                // 限制超出邻域的明暗变化，在高光和暗部保留余量。
                half3 lower = max(mn - 0.015h, c.rgb * 0.7h);
                half3 upper = min(mx + 0.015h, c.rgb + (1.0h - c.rgb) * 0.3h);
                c.rgb = clamp(c.rgb + clamp(delta, -0.07h, 0.07h), lower, upper);
                return c;
            }

            // 透明分片采用预乘权重累加后还原，避免透明边缘黑像素混入不透明边沿导致暗边。
            half4 SampleCurrentMapTransparent(float2 uv)
            {
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float2 footprint = float2(
                    length(float2(duvdx.x, duvdy.x)),
                    length(float2(duvdx.y, duvdy.y)));
                float2 texelFootprint = footprint * _MainTex_TexelSize.zw;
                float maxFootprint = max(texelFootprint.x, texelFootprint.y);

                float2 stMin = min(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
                float2 stMax = max(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
                float2 halfTexel = 0.5 * _MainTex_TexelSize.xy;
                float2 uvMin = max(stMin, halfTexel);
                float2 uvMax = min(stMax, 1.0 - halfTexel);
                uvMin = min(uvMin, uvMax);

                if (maxFootprint <= 1.25)
                {
                    half4 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);
                    return SharpenGround(c, uv, uvMin, uvMax, footprint, maxFootprint);
                }

                half3 rgbSum = 0.0h;
                half alphaSum = 0.0h;
                half invCount = 1.0h;

                if (maxFootprint <= 3.6)
                {
                    float2 dx = duvdx * 0.25;
                    float2 dy = duvdy * 0.25;
                    half4 s0 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx - dy, uvMin, uvMax), 0);
                    half4 s1 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx - dy, uvMin, uvMax), 0);
                    half4 s2 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx + dy, uvMin, uvMax), 0);
                    half4 s3 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx + dy, uvMin, uvMax), 0);
                    rgbSum = s0.rgb * s0.a + s1.rgb * s1.a + s2.rgb * s2.a + s3.rgb * s3.a;
                    alphaSum = s0.a + s1.a + s2.a + s3.a;
                    invCount = 0.25h;
                }
                else if (maxFootprint <= 6.2)
                {
                    float2 sx = duvdx * (1.0 / 3.0);
                    float2 sy = duvdy * (1.0 / 3.0);
                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        [unroll]
                        for (int x = -1; x <= 1; x++)
                        {
                            float2 sampleUv = clamp(uv + sx * (float)x + sy * (float)y, uvMin, uvMax);
                            half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                            rgbSum += s.rgb * s.a;
                            alphaSum += s.a;
                        }
                    }
                    invCount = 1.0h / 9.0h;
                }
                else
                {
                    float2 sx4 = duvdx * 0.25;
                    float2 sy4 = duvdy * 0.25;
                    [unroll]
                    for (int j = 0; j < 4; j++)
                    {
                        float oy = (float)j - 1.5;
                        [unroll]
                        for (int i = 0; i < 4; i++)
                        {
                            float ox = (float)i - 1.5;
                            float2 sampleUv = clamp(uv + sx4 * ox + sy4 * oy, uvMin, uvMax);
                            half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                            rgbSum += s.rgb * s.a;
                            alphaSum += s.a;
                        }
                    }
                    invCount = 0.0625h;
                }

                half outAlpha = alphaSum * invCount;
                half3 outRgb = alphaSum > 1e-4h ? (rgbSum / alphaSum) : 0.0h;
                return SharpenGround(half4(outRgb, outAlpha), uv, uvMin, uvMax, footprint, maxFootprint);
            }

            half3 ApplyGroundGrading(half3 rgb)
            {
                half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
                half3 graded = lerp(luma.xxx, rgb, _GroundSaturation);
                graded = saturate((graded - 0.5h) * _GroundContrast + 0.5h);
                return saturate(graded * (_GroundBrightness * _GroundTint.rgb));
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SampleCurrentMapTransparent(IN.uv);
                half3 rgb = ApplyGroundGrading(tex.rgb * _Color.rgb);
                // 世界坐标连续平铺 512×512 手绘纸石微纹，跨 2048 瓦片零接缝，远距由 MipMap 自动柔化。
                if (_DetailStrength > 0.001h && tex.a > 0.5h)
                {
                    half3 det = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, IN.worldXZ * _DetailWorldScale).rgb;
                    half lumaDelta = (dot(det, half3(0.299h, 0.587h, 0.114h)) - 0.5h) * 2.0h;
                    rgb = saturate(rgb * (1.0h + lumaDelta * _DetailStrength));
                }
                return half4(rgb, tex.a * _Color.a);
            }
            ENDHLSL
        }
    }
}
