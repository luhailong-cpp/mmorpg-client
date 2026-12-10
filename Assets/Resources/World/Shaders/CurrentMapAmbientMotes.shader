// 世界地图克制飘尘/花瓣微粒着色器（URP HLSL、单变体、WebGL2 / IL2CPP 兼容）：
// 采用普通透明混合与柔和径向衰减，绝不使用叠加发光（Additive），避免任何光污染或遮挡界面文字。
Shader "World/CurrentMapAmbientMotes"
{
    Properties
    {
        _TintColor ("Tint Color", Color) = (1, 0.96, 0.88, 0.32)
        _Softness ("Edge Softness", Range(0.1, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "CURRENT_MAP_AMBIENT_MOTES"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4  color       : COLOR;
                float2 uv          : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                half  _Softness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _TintColor;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float d = length(IN.uv - 0.5) * 2.0;
                half radial = smoothstep(1.0h, 1.0h - _Softness, (half)d);
                radial *= radial;
                return half4(IN.color.rgb, IN.color.a * radial);
            }
            ENDHLSL
        }
    }
}
