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
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4  _Color;
                half   _GroundSaturation;
                half   _GroundContrast;
                half   _GroundBrightness;
                half4  _GroundTint;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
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

                if (maxFootprint <= 1.25)
                {
                    return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);
                }

                float2 stMin = min(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
                float2 stMax = max(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
                float2 halfTexel = 0.5 * _MainTex_TexelSize.xy;
                float2 uvMin = max(stMin, halfTexel);
                float2 uvMax = min(stMax, 1.0 - halfTexel);
                uvMin = min(uvMin, uvMax);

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
                return half4(outRgb, outAlpha);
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
                return half4(rgb, tex.a * _Color.a);
            }
            ENDHLSL
        }
    }
}
