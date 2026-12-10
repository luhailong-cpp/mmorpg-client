// 世界水体区域微动波光着色器（URP HLSL、单变体、WebGL2 / IL2CPP 兼容）：
// 专用于经坐标核实的水道/湖泊区域遮罩（椭圆边界柔化），双波干涉呈现克制清透的水波微光，不畸变建筑与地面文本。
Shader "World/CurrentMapWaterRipple"
{
    Properties
    {
        _RippleColor ("Ripple Color", Color) = (0.90, 0.98, 1.0, 0.14)
        _WaveScale ("Wave Scale", Range(0.2, 4.0)) = 1.15
        _WaveSpeed ("Wave Speed", Range(0.1, 3.0)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry+10"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "CURRENT_MAP_WATER_RIPPLE"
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
                half4 _RippleColor;
                float _WaveScale;
                float _WaveSpeed;
            CBUFFER_END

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
                float dist = length((IN.uv - 0.5) * 2.0);
                half edgeMask = smoothstep(1.0h, 0.25h, (half)dist);

                float t = _Time.y * _WaveSpeed;
                float2 p = IN.worldXZ * _WaveScale;
                float w1 = sin(p.x * 1.15 + p.y * 0.72 + t * 1.1);
                float w2 = sin(p.x * 0.68 - p.y * 1.24 - t * 0.85);
                half crest = saturate((half)(w1 * w2 * 0.5 + 0.5));
                half shimmer = pow(crest, 3.0h);

                return half4(_RippleColor.rgb, _RippleColor.a * edgeMask * shimmer);
            }
            ENDHLSL
        }
    }
}
