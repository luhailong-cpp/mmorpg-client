// 地图独立透明物件（牌坊/节庆摆件/十二生肖/花灯）像素级深度遮挡 + 4 档自适应超采样着色器（URP HLSL、单变体、WebGL2 / IL2CPP 兼容）：
// 位于 AlphaTest (2450) 队列，严格早于 Transparent (3000) 角色层绘制：
// 1. 与主角 ActorOcclusionSprite 共用 4 档 ddx/ddy 预乘二项式帐篷超采样（SamplePropSpriteCrisp），
//    搭配关 Mipmap 贴图，根除默认视距掉进模糊低级 Mip 及边缘暗边毛刺；
// 2. Pass 0 (SRPDefaultUnlit)：实心不透明像素 (alpha >= _Cutoff) 写入顶视深度 Y_depth，令后方角色触发半透明透视；
// 3. Pass 1 (UniversalForward)：柔和抗锯齿边缘 (0.015 <= alpha < _Cutoff) 仅做混合、不写深度，保持丝带/毛边/月晕柔滑零锯齿。
Shader "World/MapPropOcclusionSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Depth Alpha Cutoff", Range(0.05, 0.95)) = 0.5
        _ForegroundSaturation ("Foreground Saturation", Range(0, 2)) = 1.05
        _ForegroundContrast ("Foreground Contrast", Range(0, 2)) = 1.04
        _ForegroundBrightness ("Foreground Brightness", Range(0, 2)) = 1.02
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="AlphaTest"
            "IgnoreProjector"="True"
            "RenderType"="TransparentCutout"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
            "DisableBatching"="True"
        }

        Cull Off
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
            half   _Cutoff;
            half   _ForegroundSaturation;
            half   _ForegroundContrast;
            half   _ForegroundBrightness;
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

        half4 SamplePropSpriteCrisp(float2 uv)
        {
            float texW = 1.0;
            float texH = 1.0;
            _MainTex.GetDimensions(texW, texH);
            float2 texSize = max(float2(texW, texH), float2(1.0, 1.0));
            float2 invTexSize = 1.0 / texSize;

            float2 duvdx = ddx(uv);
            float2 duvdy = ddy(uv);
            float2 footprintUv = float2(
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

        half3 GradePropColor(half3 rgb)
        {
            half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
            rgb = lerp(luma.xxx, rgb, _ForegroundSaturation);
            rgb = saturate((rgb - 0.5h) * _ForegroundContrast + 0.5h);
            return saturate(rgb * _ForegroundBrightness);
        }
        ENDHLSL

        Pass
        {
            Name "MAP_PROP_SOLID_DEPTH"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragSolid

            half4 fragSolid(Varyings IN) : SV_Target
            {
                half4 tex = SamplePropSpriteCrisp(IN.uv);
                half alpha = tex.a * IN.color.a;
                clip(alpha - _Cutoff);
                half3 rgb = GradePropColor(tex.rgb * IN.color.rgb);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MAP_PROP_SOFT_FRINGE"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment fragFringe

            half4 fragFringe(Varyings IN) : SV_Target
            {
                half4 tex = SamplePropSpriteCrisp(IN.uv);
                half alpha = tex.a * IN.color.a;
                clip(_Cutoff - 0.0001h - alpha);
                clip(alpha - 0.015h);
                half3 rgb = GradePropColor(tex.rgb * IN.color.rgb);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
