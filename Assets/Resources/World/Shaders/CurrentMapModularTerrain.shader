// 路线A模块化 4 层无缝地表着色器（URP HLSL、单变体、SRP Batcher / Desktop / Mobile / WebGL2 兼容）：
// 使用 1 张非 sRGB RGBA 混合权重图（R/G/B/A 自由绑定各场景 4 张 1024x1024 无缝地表），
// 全局恒定 128 PPU（8m/循环），任意近景缩放 100% 锐利、零接缝、边缘自然延展零黑边，含克制实时水波微动，零光污染。
Shader "World/CurrentMapModularTerrain"
{
    Properties
    {
        _SplatMap ("Splat Map (RGBA)", 2D) = "blue" {}
        _MacroMap ("Macro Hand-Painted Terrain (RGB)", 2D) = "white" {}
        _PlazaTex ("Layer R (Plaza/Sand)", 2D) = "white" {}
        _PathTex  ("Layer G (Cobble Path)", 2D) = "white" {}
        _GrassTex ("Layer B (Lush Grass)", 2D) = "green" {}
        _WaterTex ("Layer A (Emerald Water)", 2D) = "cyan" {}
        _TileScale ("World Tile Repeats (XY)", Vector) = (20, 11.25, 0, 0)
        _SplatUvTransform ("Splat UV Scale(XY) Offset(ZW)", Vector) = (1, 1, 0, 0)
        _WaterDrift ("Water Ripple Drift Speed", Float) = 0.018
        _MacroBlend ("Macro Mode (0=Splat, 1=MacroDetail, 2=Sharp170PPU+Tint)", Range(0, 2)) = 0.0
        _DetailStrength ("128-PPU Detail Modulation", Range(0, 2)) = 0.95
        _IsoPlaza ("Isometric 2:1 Plaza UV", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry"
            "IgnoreProjector"="True"
            "RenderType"="Opaque"
        }

        Cull Off
        ZWrite On
        ZTest LEqual

        Pass
        {
            Name "CURRENT_MAP_MODULAR_TERRAIN"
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
            };

            TEXTURE2D(_SplatMap); SAMPLER(sampler_SplatMap);
            TEXTURE2D(_MacroMap); SAMPLER(sampler_MacroMap);
            TEXTURE2D(_PlazaTex); SAMPLER(sampler_PlazaTex);
            TEXTURE2D(_PathTex);  SAMPLER(sampler_PathTex);
            TEXTURE2D(_GrassTex); SAMPLER(sampler_GrassTex);
            TEXTURE2D(_WaterTex); SAMPLER(sampler_WaterTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _TileScale;
                float4 _SplatUvTransform;
                float  _WaterDrift;
                half   _MacroBlend;
                half   _DetailStrength;
                half   _IsoPlaza;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // EffectiveWorldRect 内 [0..1]，外部按 Clamp 自动无缝延展边界地形，彻底消灭黑边
                float2 splatUv = saturate(IN.uv * _SplatUvTransform.xy + _SplatUvTransform.zw);
                half4 rawSplat = SAMPLE_TEXTURE2D(_SplatMap, sampler_SplatMap, splatUv);
                half weightSum = max(rawSplat.r + rawSplat.g + rawSplat.b + rawSplat.a, 0.0001h);
                half4 splat = rawSplat / weightSum;

                // 纯无缝 170 PPU 模式（_MacroBlend >= 1.5 表示纯低频日光调色，彻底消灭低分底图糊边）时锐化地块接缝，消除喷枪糊边
                half isTintOnly = step(1.5h, _MacroBlend);
                half4 sharpW = splat * splat * splat;
                sharpW /= max(sharpW.r + sharpW.g + sharpW.b + sharpW.a, 0.0001h);
                splat = lerp(splat, sharpW, isTintOnly);

                float2 tiledUv = IN.uv * _TileScale.xy;
                // 斜 2.5D（45°顺时针偏航 + 30°俯角 = 2:1 轴测投影）时将石板砖缝投影到斜菱格
                float2 plazaUv = _IsoPlaza > 0.5h
                    ? float2(tiledUv.x * 0.5 + tiledUv.y, -tiledUv.x * 0.5 + tiledUv.y)
                    : tiledUv;
                half3 layerR = SAMPLE_TEXTURE2D(_PlazaTex, sampler_PlazaTex, plazaUv).rgb;
                half3 layerG = SAMPLE_TEXTURE2D(_PathTex,  sampler_PathTex,  tiledUv).rgb;
                half3 layerB = SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, tiledUv).rgb;

                // 轻柔双层水波微动，保持清爽日景无泛光
                float t = _Time.y * _WaterDrift;
                half3 waterA = SAMPLE_TEXTURE2D(_WaterTex, sampler_WaterTex, tiledUv + float2(t, t * 0.6)).rgb;
                half3 waterB = SAMPLE_TEXTURE2D(_WaterTex, sampler_WaterTex, tiledUv * 1.13 + float2(-t * 0.7, t * 0.45)).rgb;
                half3 layerA = lerp(waterA, waterB, 0.42h);

                half3 rgb = layerR * splat.r + layerG * splat.g + layerB * splat.b + layerA * splat.a;

                // 缘石与池岸 crisp 微暗收边（避免大范围脏黑边，同时清晰勾勒石缘与岸线）
                half rEdge = saturate(splat.r * (1.0h - splat.r) * 4.0h);
                half wEdge = saturate(splat.a * (1.0h - splat.a) * 4.0h);
                rgb *= (1.0h - 0.14h * rEdge) * (1.0h - 0.22h * wEdge);

                if (isTintOnly > 0.5h)
                {
                    // 纯低频日光冷暖调色乘算（_MacroMap 仅存 0.85..1.12 柔和光影色温，绝无低分硬轮廓 -> 100% 原生 170 PPU 刀锋锐利）
                    half3 tint = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap, splatUv).rgb;
                    rgb = saturate(rgb * lerp(half3(1.0h, 1.0h, 1.0h), tint * 2.0h, saturate(_DetailStrength)));
                }
                else if (_MacroBlend > 0.001h)
                {
                    // 兼容旧 Macro x Micro 叠乘模式
                    half3 macroRgb = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap, splatUv).rgb;
                    half3 lumaW = half3(0.299h, 0.587h, 0.114h);
                    half dR = (dot(layerR, lumaW) - 0.815h) / 0.815h;
                    half dG = (dot(layerG, lumaW) - 0.770h) / 0.770h;
                    half dB = (dot(layerB, lumaW) - 0.620h) / 0.620h;
                    half dA = (dot(layerA, lumaW) - 0.447h) / 0.447h;
                    half microRel = dR * splat.r * 0.88h + dG * splat.g * 0.78h + dB * splat.b * 1.15h + dA * splat.a * 0.88h;
                    half3 detailFused = saturate(
                        macroRgb * (1.0h + microRel * _DetailStrength)
                        + (layerB - half3(0.573h, 0.730h, 0.174h)) * (0.16h * splat.b * _DetailStrength)
                        + (layerA - half3(0.115h, 0.606h, 0.500h)) * (0.26h * splat.a * _DetailStrength));
                    rgb = lerp(rgb, detailFused, _MacroBlend);
                }

                return half4(rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
