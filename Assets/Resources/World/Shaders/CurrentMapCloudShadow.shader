// 世界地图缓慢云影氛围着色器（URP HLSL、单变体、SRP Batcher / WebGL2 / IL2CPP 兼容）：
// 使用世界坐标二维渐变噪声叠加柔和云影暗斑，保持 80%+ 晴朗日光直照且绝不泛白/光污染。
Shader "World/CurrentMapCloudShadow"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.14, 0.18, 0.26, 0.07)
        _WindVelocity ("Wind Velocity XZ", Vector) = (0.9, 0.42, 0.011, 0.0065)
        _CoverageThreshold ("Cloud Threshold", Range(0.2, 0.85)) = 0.48
        _Softness ("Edge Softness", Range(0.05, 0.5)) = 0.28
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry+50"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "CURRENT_MAP_CLOUD_SHADOW"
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
                float2 worldXZ     : TEXCOORD0;
                float2 uv          : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4  _ShadowColor;
                float4 _WindVelocity;
                half   _CoverageThreshold;
                half   _Softness;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.worldXZ = posWS.xz;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.worldXZ * _WindVelocity.zw - _WindVelocity.xy * (_Time.y * 0.015);
                float n1 = ValueNoise(p);
                float n2 = ValueNoise(p * 2.13 + float2(7.3, 11.7));
                half cloud = (half)(n1 * 0.68 + n2 * 0.32);

                half patchMask = smoothstep(_CoverageThreshold, _CoverageThreshold + _Softness, cloud);
                float2 edge = smoothstep(0.0, 0.14, IN.uv) * smoothstep(1.0, 0.86, IN.uv);
                half alpha = _ShadowColor.a * patchMask * (half)(edge.x * edge.y);
                return half4(_ShadowColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
