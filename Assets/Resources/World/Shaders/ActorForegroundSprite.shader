// 角色/宠物/NPC 单 Pass 前景分层着色器（URP HLSL、单变体、SRP Batcher / WebGL2 / IL2CPP 兼容）：
// 用于暂无前景深度遮挡网格的当前交付地图，让角色、NPC 与宠物在不产生发光轮廓与光污染的前提下，
// 保持略高于背景地面层的对比度与色彩鲜明度，并为单图立绘角色提供克制的内缘墨线轮廓分离。
Shader "World/ActorForegroundSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _ForegroundSaturation ("Foreground Saturation", Range(0, 2)) = 1.07
        _ForegroundContrast ("Foreground Contrast", Range(0, 2)) = 1.06
        _ForegroundBrightness ("Foreground Brightness", Range(0, 2)) = 1.02
        _ContourStrength ("Contour Strength", Range(0, 1)) = 0
        _ContourColor ("Contour Color", Color) = (0.14, 0.11, 0.08, 0.62)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
            "DisableBatching"="True"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ACTOR_FOREGROUND"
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

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4  _Color;
                half   _ForegroundSaturation;
                half   _ForegroundContrast;
                half   _ForegroundBrightness;
                half   _ContourStrength;
                half4  _ContourColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half3 rgb = tex.rgb * IN.color.rgb;
                half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
                rgb = lerp(luma.xxx, rgb, _ForegroundSaturation);
                rgb = saturate((rgb - 0.5h) * _ForegroundContrast + 0.5h);
                rgb = saturate(rgb * _ForegroundBrightness);

                if (_ContourStrength > 0.001h && tex.a > 0.12h)
                {
                    float2 stepUv = _MainTex_TexelSize.xy * 1.25;
                    float2 uvMin = 0.5 * _MainTex_TexelSize.xy;
                    float2 uvMax = 1.0 - uvMin;
                    half aN = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(IN.uv + float2(0, stepUv.y), uvMin, uvMax), 0).a;
                    half aS = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(IN.uv - float2(0, stepUv.y), uvMin, uvMax), 0).a;
                    half aE = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(IN.uv + float2(stepUv.x, 0), uvMin, uvMax), 0).a;
                    half aW = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(IN.uv - float2(stepUv.x, 0), uvMin, uvMax), 0).a;
                    half minAlpha = min(min(aN, aS), min(aE, aW));
                    half innerRim = saturate((tex.a - minAlpha) * 1.35h) * _ContourStrength * _ContourColor.a;
                    rgb = lerp(rgb, _ContourColor.rgb, innerRim);
                }

                return half4(rgb, tex.a * IN.color.a);
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
