// 国风二次元 Q 版角色卡通赛璐璐 + 彩色细墨线描边着色器（URP HLSL、SRP Batcher / DX12 / WebGL2 兼容）：
// 1) 主 Pass：软边缘赛璐璐明暗阶梯 + 彩度保真阴影染色（杜绝 URP Lit 写实灰暗球影与塑料金属感）+ 头发/银甲克制高光带 + 柔和边缘光；
// 2) 描边 Pass：按屏幕像素等宽的反向法线彩色墨线外轮廓（同时适配透视相机与天墉城正交顶视相机，薄布片设 _OutlineWidth=0 零穿帮）。
Shader "World/QdaoAnimeToon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.76, 0.80, 0.93, 1)
        _ShadowThreshold ("Shadow Threshold", Range(-0.5, 0.6)) = 0.08
        _ShadowFeather ("Shadow Feather", Range(0.01, 0.5)) = 0.14
        _FaceFlatness ("Face Flatness (Lift Shadow)", Range(0, 1)) = 0.0
        _SpecColor ("Stylized Specular Color", Color) = (1, 0.99, 0.96, 1)
        _SpecPower ("Specular Power", Range(4, 96)) = 24
        _SpecThreshold ("Specular Cutoff", Range(0.1, 0.95)) = 0.55
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.18
        _RimColor ("Rim Color", Color) = (1, 0.97, 0.92, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.18
        _InnerInkStrength ("Interior Contour Ink", Range(0, 0.6)) = 0.08
        _OutlineColor ("Outline Ink Color", Color) = (0.24, 0.21, 0.34, 1)
        _OutlineWidth ("Outline Screen Width (px)", Range(0, 5)) = 1.45
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry"
            "RenderType"="Opaque"
        }

        Pass
        {
            Name "QDAO_ANIME_TOON_FORWARD"
            Tags { "LightMode"="UniversalForward" }

            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 positionWS  : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half4  _ShadowTint;
                half   _ShadowThreshold;
                half   _ShadowFeather;
                half   _FaceFlatness;
                half4  _SpecColor;
                half   _SpecPower;
                half   _SpecThreshold;
                half   _SpecStrength;
                half4  _RimColor;
                half   _RimStrength;
                half   _InnerInkStrength;
                half4  _OutlineColor;
                float  _OutlineWidth;
                half4  _EmissionColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;

                float3 n = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                // 正交相机下 GetWorldSpaceNormalizeViewDir 会取相机位置点，改用前向向量兼容透视与正交双视角
                float3 viewDir = unity_OrthoParams.w > 0.5
                    ? normalize(UNITY_MATRIX_V[2].xyz)
                    : GetWorldSpaceNormalizeViewDir(IN.positionWS);

                Light mainLight = GetMainLight();
                float3 lightDir = length(mainLight.direction) > 0.001
                    ? normalize(mainLight.direction)
                    : normalize(float3(0.35, 0.80, -0.48));

                // 轻柔和半兰伯特卡通阶梯：面部用 _FaceFlatness 抬升暗部避免球体灰影
                float ndotl = dot(n, lightDir);
                ndotl = lerp(ndotl, max(ndotl * 0.35 + 0.65, 0.45), _FaceFlatness);
                float feather = max(0.01, (float)_ShadowFeather);
                float ramp = smoothstep((float)_ShadowThreshold - feather, (float)_ShadowThreshold + feather, ndotl);

                half3 litGain = half3(1.03h, 1.02h, 1.01h);
                half3 shade = lerp(_ShadowTint.rgb, litGain, (half)ramp);
                half3 color = albedo * shade;

                // 克制二次元高光带（银甲、栗棕发丝、蓝宝冠）
                if (_SpecStrength > 0.001h)
                {
                    float3 halfDir = normalize(lightDir + viewDir);
                    float specVal = pow(saturate(dot(n, halfDir)), (float)_SpecPower);
                    float specStep = smoothstep((float)_SpecThreshold, (float)_SpecThreshold + 0.08, specVal);
                    color += _SpecColor.rgb * (half)(specStep * (float)_SpecStrength * (0.35 + 0.65 * ramp));
                }

                // 轻柔边缘光 + 内部彩色细描边（增强双面披风/甲片层次）
                float fresnel = 1.0 - saturate(dot(n, viewDir));
                if (_RimStrength > 0.001h)
                {
                    float rim = smoothstep(0.66, 0.92, fresnel) * (float)_RimStrength * (0.35 + 0.65 * ramp);
                    color += _RimColor.rgb * (half)rim;
                }
                if (_InnerInkStrength > 0.001h)
                {
                    float ink = smoothstep(0.76, 0.96, fresnel) * (float)_InnerInkStrength;
                    color = lerp(color, _OutlineColor.rgb, (half)ink);
                }

                color += _EmissionColor.rgb;
                return half4(saturate(color), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "QDAO_ANIME_OUTLINE"
            Tags { "LightMode"="SRPDefaultUnlit" }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half4  _ShadowTint;
                half   _ShadowThreshold;
                half   _ShadowFeather;
                half   _FaceFlatness;
                half4  _SpecColor;
                half   _SpecPower;
                half   _SpecThreshold;
                half   _SpecStrength;
                half4  _RimColor;
                half   _RimStrength;
                half   _InnerInkStrength;
                half4  _OutlineColor;
                float  _OutlineWidth;
                half4  _EmissionColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                if (_OutlineWidth <= 0.001)
                {
                    OUT.positionHCS = float4(0.0, 0.0, 0.0, 0.0);
                    return OUT;
                }

                float4 clipPos = TransformObjectToHClip(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                float3 clipNormal = mul((float3x3)UNITY_MATRIX_VP, normalWS);
                float2 dir = clipNormal.xy;
                float len = length(dir);
                dir = len > 1e-5 ? (dir / len) : float2(0.0, 0.0);

                // 屏幕空间像素等宽外扩：透视与正交相机统一按 _ScreenParams 像素换算
                float2 offset = dir * (_OutlineWidth * 2.0 / _ScreenParams.xy) * clipPos.w;
                clipPos.xy += offset;

                #if UNITY_REVERSED_Z
                    clipPos.z -= 0.00018 * clipPos.w;
                #else
                    clipPos.z += 0.00018 * clipPos.w;
                #endif

                OUT.positionHCS = clipPos;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return half4(_OutlineColor.rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
