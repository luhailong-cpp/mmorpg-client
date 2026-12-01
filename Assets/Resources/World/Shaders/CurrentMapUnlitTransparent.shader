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
            #pragma target 2.0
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
                half4  _Color;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                return tex * _Color;
            }
            ENDHLSL
        }
    }
}
