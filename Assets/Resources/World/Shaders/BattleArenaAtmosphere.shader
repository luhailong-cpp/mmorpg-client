// 回合战斗背景克制氛围着色器（URP HLSL、单变体、WebGL2 / IL2CPP 兼容）：
// 供 BattleUiRoot 战斗底图可选挂载：下缘柔和水面反光微动 + 上方稀疏日光浮动微尘 + 地面低饱和压稳焦点，
// 保持明亮柔和日景，绝不使用刺眼泛光、全屏雾或高对比噪声干扰站位和字号可读性。
Shader "World/BattleArenaAtmosphere"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _BackdropSaturation ("Backdrop Saturation", Range(0.5, 1.2)) = 0.88
        _BackdropContrast ("Backdrop Contrast", Range(0.7, 1.2)) = 0.94
        _WaterRippleStrength ("Water Ripple Strength", Range(0, 0.25)) = 0.08
        _BreezeMotesStrength ("Breeze Motes Strength", Range(0, 0.25)) = 0.06
        _WaterCutoffY ("Water Region Max V", Range(0, 0.6)) = 0.34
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
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "BATTLE_ARENA_ATMOSPHERE"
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
                half4  _Color;
                half   _BackdropSaturation;
                half   _BackdropContrast;
                half   _WaterRippleStrength;
                half   _BreezeMotesStrength;
                half   _WaterCutoffY;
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
                rgb = lerp(luma.xxx, rgb, _BackdropSaturation);
                rgb = saturate((rgb - 0.5h) * _BackdropContrast + 0.5h);

                // 下方溪流/云水带温和波光（随颜色限制避免石桥和沙地误闪）。
                half waterZone = (1.0h - smoothstep(_WaterCutoffY * 0.5h, _WaterCutoffY, (half)IN.uv.y));
                half waterTone = smoothstep(0.05h, 0.16h, tex.b - tex.r) * smoothstep(0.03h, 0.14h, tex.g - tex.r);
                float waveA = sin(IN.uv.x * 58.0 + IN.uv.y * 24.0 + _Time.y * 1.15);
                float waveB = sin(IN.uv.x * 37.0 - IN.uv.y * 31.0 - _Time.y * 0.85);
                half ripple = pow(saturate((half)(waveA * waveB * 0.5 + 0.5)), 3.0h);
                rgb = saturate(rgb + half3(0.86h, 0.96h, 1.0h) * (ripple * waterZone * waterTone * _WaterRippleStrength));

                // 中上景极轻的斜向日光微粒。
                float driftU = IN.uv.x * 16.0 - _Time.y * 0.14;
                float driftV = IN.uv.y * 9.0 - _Time.y * 0.08 + sin(driftU * 1.3) * 0.15;
                float2 cell = frac(float2(driftU, driftV)) - 0.5;
                float d = length(cell) * 2.0;
                half mote = smoothstep(0.35h, 0.0h, (half)d) * smoothstep(0.32h, 0.65h, (half)IN.uv.y);
                rgb = saturate(rgb + half3(1.0h, 0.97h, 0.88h) * (mote * _BreezeMotesStrength));

                return half4(rgb, tex.a * IN.color.a);
            }
            ENDHLSL
        }
    }
}
