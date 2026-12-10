// 世界地图不透明非光照着色器（URP HLSL、单变体、SRP Batcher / WebGL2 / IL2CPP 兼容）：
// 地图运行分片为避免独立分片自动 mip 产生拼缝而关闭 mipmap（mipmapCount=1），
// 在超高清地图（如 40960x20480 归元城默认 5.7x 缩小）下用单次双线性采样会在移动时触发高频欠采样闪烁与发虚；
// 本着色器按屏幕像素在纹理空间的真实覆盖宽度（ddx/ddy）自适应做 1x / 2x2 / 3x3 / 4x4 双线性盒滤，
// 并将所有采样严格钳制在当前分片有效 UV 区间内，实现零额外显存、零拼缝渗色、移动无闪烁发虚。
Shader "World/CurrentMapUnlitOpaque"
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
            "RenderType"="Opaque"
        }

        Cull Off
        ZWrite On
        ZTest LEqual

        Pass
        {
            Name "CURRENT_MAP_UNLIT_OPAQUE"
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

            half4 SampleCurrentMapOpaque(float2 uv)
            {
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float2 footprint = float2(
                    length(float2(duvdx.x, duvdy.x)),
                    length(float2(duvdx.y, duvdy.y)));
                float2 texelFootprint = footprint * _MainTex_TexelSize.zw;
                float maxFootprint = max(texelFootprint.x, texelFootprint.y);

                // 近景 1:1 或放大时退化为单次双线性采样，零软化、零额外开销。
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

                if (maxFootprint <= 3.6)
                {
                    float2 dx = duvdx * 0.25;
                    float2 dy = duvdy * 0.25;
                    half4 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx - dy, uvMin, uvMax), 0);
                    c += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx - dy, uvMin, uvMax), 0);
                    c += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx + dy, uvMin, uvMax), 0);
                    c += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx + dy, uvMin, uvMax), 0);
                    return c * 0.25h;
                }

                if (maxFootprint <= 6.2)
                {
                    float2 sx = duvdx * (1.0 / 3.0);
                    float2 sy = duvdy * (1.0 / 3.0);
                    half4 c = 0.0h;
                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        [unroll]
                        for (int x = -1; x <= 1; x++)
                        {
                            float2 sampleUv = clamp(uv + sx * (float)x + sy * (float)y, uvMin, uvMax);
                            c += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                        }
                    }
                    return c * (1.0h / 9.0h);
                }

                float2 sx4 = duvdx * 0.25;
                float2 sy4 = duvdy * 0.25;
                half4 sum = 0.0h;
                [unroll]
                for (int j = 0; j < 4; j++)
                {
                    float oy = (float)j - 1.5;
                    [unroll]
                    for (int i = 0; i < 4; i++)
                    {
                        float ox = (float)i - 1.5;
                        float2 sampleUv = clamp(uv + sx4 * ox + sy4 * oy, uvMin, uvMax);
                        sum += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                    }
                }
                return sum * 0.0625h;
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
                half4 tex = SampleCurrentMapOpaque(IN.uv);
                half3 rgb = ApplyGroundGrading(tex.rgb * _Color.rgb);
                return half4(rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
