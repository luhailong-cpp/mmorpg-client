// 角色/宠物/NPC 双 Pass 遮挡透视着色器（URP HLSL、单变体、WebGL2 / IL2CPP 兼容）：
// Pass 0 (SRPDefaultUnlit + ZTest LEqual)：未被前景遮挡的像素按正常不透明度绘制（同时兼容区域半透明 color.a）；
// Pass 1 (UniversalForward + ZTest Greater)：被前景深度遮挡的像素按 min(color.a, _OccludedAlpha) 绘制半透明人影。
// 双 Pass 共用 ddx/ddy 像素足迹 4 档预乘二项式帐篷滤波，确保远景缩小下正常层与遮挡层同样平滑清晰。
// URP DrawObjectsPass(Transparent) 按 SRPDefaultUnlit / UniversalForward 标签成对执行双 Pass，
// DisableBatching 保证严格按单角色 sortingOrder 绘制，避免屋后人影反盖站在屋前的其他角色。
Shader "World/ActorOcclusionSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OccludedAlpha ("Occluded Alpha", Range(0, 1)) = 0.45
        _OccludedTint ("Occluded Tint", Color) = (1,1,1,1)
        _ForegroundSaturation ("Foreground Saturation", Range(0, 2)) = 1.07
        _ForegroundContrast ("Foreground Contrast", Range(0, 2)) = 1.06
        _ForegroundBrightness ("Foreground Brightness", Range(0, 2)) = 1.02
        _ContourStrength ("Contour Strength", Range(0, 1)) = 0
        _ContourColor ("Contour Color", Color) = (0.14,0.11,0.08,0.62)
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
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        HLSLINCLUDE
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
            half4  _Color;
            half   _OccludedAlpha;
            half4  _OccludedTint;
            half   _ForegroundSaturation;
            half   _ForegroundContrast;
            half   _ForegroundBrightness;
            half   _ContourStrength;
            half4  _ContourColor;
        CBUFFER_END

        Varyings vert(Attributes IN)
        {
            Varyings OUT;
            uint flipBits = asuint(unity_SpriteProps.x);
            float3 posOS = IN.positionOS.xyz;
            posOS.x *= (flipBits & 1u) != 0u ? -1.0f : 1.0f;
            posOS.y *= (flipBits & 2u) != 0u ? -1.0f : 1.0f;
            OUT.positionHCS = TransformObjectToHClip(posOS);
            OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
            OUT.color = IN.color * _Color * half4(unity_SpriteColor);
            return OUT;
        }

        half4 SampleActorSpriteCrisp(float2 uv, out float2 footprintUv, out float2 invTexSize)
        {
            float texW = 1.0;
            float texH = 1.0;
            _MainTex.GetDimensions(texW, texH);
            float2 texSize = max(float2(texW, texH), float2(1.0, 1.0));
            invTexSize = 1.0 / texSize;

            float2 duvdx = ddx(uv);
            float2 duvdy = ddy(uv);
            footprintUv = float2(
                length(float2(duvdx.x, duvdy.x)),
                length(float2(duvdx.y, duvdy.y)));
            float2 texelFootprint = footprintUv * texSize;
            float maxFootprint = max(texelFootprint.x, texelFootprint.y);

            if (maxFootprint <= 1.25)
                return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0);

            float2 stMin = min(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
            float2 stMax = max(_MainTex_ST.zw, _MainTex_ST.zw + _MainTex_ST.xy);
            float2 halfTexel = 0.5 * invTexSize;
            float2 uvMin = max(stMin, halfTexel);
            float2 uvMax = min(stMax, 1.0 - halfTexel);
            uvMin = min(uvMin, uvMax);

            half3 rgbSum = 0.0h;
            half alphaSum = 0.0h;
            half invWeight = 1.0h;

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
                invWeight = 0.25h;
            }
            else if (maxFootprint <= 6.4)
            {
                float2 sx = duvdx * (1.0 / 3.0);
                float2 sy = duvdy * (1.0 / 3.0);
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    half wy = (y == 0) ? 2.0h : 1.0h;
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        half wx = (x == 0) ? 2.0h : 1.0h;
                        half w = wx * wy;
                        float2 sampleUv = clamp(uv + sx * (float)x + sy * (float)y, uvMin, uvMax);
                        half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                        rgbSum += (s.rgb * s.a) * w;
                        alphaSum += s.a * w;
                    }
                }
                invWeight = 1.0h / 16.0h;
            }
            else
            {
                float2 sx4 = duvdx * 0.25;
                float2 sy4 = duvdy * 0.25;
                [unroll]
                for (int j = 0; j < 4; j++)
                {
                    half wy = (j == 1 || j == 2) ? 3.0h : 1.0h;
                    float oy = (float)j - 1.5;
                    [unroll]
                    for (int i = 0; i < 4; i++)
                    {
                        half wx = (i == 1 || i == 2) ? 3.0h : 1.0h;
                        half w = wx * wy;
                        float ox = (float)i - 1.5;
                        float2 sampleUv = clamp(uv + sx4 * ox + sy4 * oy, uvMin, uvMax);
                        half4 s = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, sampleUv, 0);
                        rgbSum += (s.rgb * s.a) * w;
                        alphaSum += s.a * w;
                    }
                }
                invWeight = 1.0h / 64.0h;
            }

            half outAlpha = alphaSum * invWeight;
            half3 outRgb = alphaSum > 1e-4h ? (rgbSum / alphaSum) : 0.0h;
            return half4(outRgb, outAlpha);
        }
        ENDHLSL

        Pass
        {
            Name "ACTOR_NORMAL"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragNormal

            half4 fragNormal(Varyings IN) : SV_Target
            {
                float2 footprintUv;
                float2 invTexSize;
                half4 tex = SampleActorSpriteCrisp(IN.uv, footprintUv, invTexSize);
                half3 rgb = tex.rgb * IN.color.rgb;
                half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
                rgb = lerp(luma.xxx, rgb, _ForegroundSaturation);
                rgb = saturate((rgb - 0.5h) * _ForegroundContrast + 0.5h);
                rgb = saturate(rgb * _ForegroundBrightness);

                if (_ContourStrength > 0.001h && tex.a > 0.12h)
                {
                    float2 stepUv = max(invTexSize * 1.25, footprintUv * 0.65);
                    float2 uvMin = 0.5 * invTexSize;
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

        Pass
        {
            Name "ACTOR_OCCLUDED_SILHOUETTE"
            Tags { "LightMode"="UniversalForward" }
            ZTest Greater

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragOccluded

            half4 fragOccluded(Varyings IN) : SV_Target
            {
                float2 footprintUv;
                float2 invTexSize;
                half4 tex = SampleActorSpriteCrisp(IN.uv, footprintUv, invTexSize);
                half alpha = tex.a * min(IN.color.a, _OccludedAlpha);
                half3 rgb = tex.rgb * IN.color.rgb * _OccludedTint.rgb;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
