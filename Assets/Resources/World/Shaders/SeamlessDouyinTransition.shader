// 抖音式类无缝地图过渡着色器（URP HLSL、单变体、WebGL2 / OpenGL ES 3.0 / IL2CPP 全兼容）：
// 叠加在实时新场景之上的全屏 RawImage 使用：
// - _MainTex：切图瞬间截取的旧场景实时 RenderTexture；
// - Mode 0（陆路/渡口方向流转）：沿走路出口方向 (_MoveDir) 顺滑推离旧画面 + 7 采样方向动态模糊
//   + 柔和推镜微缩放 (_ZoomScale) + 双层有机噪声羽化融合带（无硬直线切割）+ 极淡阳光玉气边雾；
// - Mode 1（地宫/云坛径向穿越）：从画面中心向四周推进放大穿越 + 7 采样径向速度模糊 + 有机旋纹中心融开。
Shader "World/SeamlessDouyinTransition"
{
    Properties
    {
        [MainTexture] _MainTex ("Outgoing Snapshot", 2D) = "white" {}
        _Progress ("Transition Progress", Range(0, 1)) = 0
        _SlideAmount ("Eased Slide Factor", Range(0, 1.5)) = 0
        _BlurStrength ("Motion Blur Strength", Range(0, 1)) = 0
        _ZoomScale ("Outgoing Zoom Scale", Range(1, 1.5)) = 1
        _MoveDir ("Exit Screen Direction XY", Vector) = (0, 1, 0, 0)
        _TransitionMode ("0=DirectionalFlow 1=RadialZoom", Float) = 0
        _FeatherWidth ("Organic Seam Feather Width", Range(0.08, 0.6)) = 0.34
        _SeamTint ("Seam Atmospheric Mist Tint", Color) = (0.95, 0.98, 0.94, 0.22)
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
        }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "SEAMLESS_DOUYIN_TRANSITION"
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
                float  _Progress;
                float  _SlideAmount;
                float  _BlurStrength;
                float  _ZoomScale;
                float4 _MoveDir;
                float  _TransitionMode;
                float  _FeatherWidth;
                half4  _SeamTint;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color;
                return OUT;
            }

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

            float OrganicNoise(float2 uv, float shift)
            {
                float n1 = ValueNoise(uv * 4.5 + float2(shift * 1.4, -shift * 0.9));
                float n2 = ValueNoise(uv * 11.0 - float2(shift * 2.1, shift * 1.6));
                return n1 * 0.68 + n2 * 0.32;
            }

            half3 SampleMotionBlur(float2 baseUv, float2 blurStep)
            {
                // 7 采样对称高斯权重：中段丝滑动态拖影，起止 blurStep=0 时自动退化为原生锐利单像素
                static const float kOffsets[7] = { -3.0, -2.0, -1.0, 0.0, 1.0, 2.0, 3.0 };
                static const half  kWeights[7] = { 0.06h, 0.12h, 0.19h, 0.26h, 0.19h, 0.12h, 0.06h };

                half3 acc = 0.0h;
                [unroll]
                for (int i = 0; i < 7; ++i)
                {
                    float2 suv = clamp(baseUv + blurStep * kOffsets[i], float2(0.001, 0.001), float2(0.999, 0.999));
                    acc += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, suv).rgb * kWeights[i];
                }
                return acc;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float p = saturate(_Progress);
                if (p >= 0.999)
                    return half4(0.0h, 0.0h, 0.0h, 0.0h);

                float2 dir = _MoveDir.xy;
                float dirLen = length(dir);
                dir = dirLen > 0.001 ? (dir / dirLen) : float2(0.0, 1.0);

                float zoom = max(1.0, _ZoomScale);
                float feather = max(0.08, _FeatherWidth);
                float2 centered = IN.uv - 0.5;

                float2 sampleUv;
                float2 blurStep;
                float keepOutgoing;
                float seamBand;

                if (_TransitionMode < 0.5)
                {
                    // Mode 0: 抖音式方向推镜惯性流转
                    // 玩家朝 dir（如向北 y=+1）走出时，旧画面沿 -dir 顺滑退去，同时新场景从 +dir 侧有机羽化滑入
                    float2 zoomedUv = centered / zoom + 0.5;
                    float slideOffset = _SlideAmount * 0.42;
                    sampleUv = zoomedUv + dir * slideOffset;

                    blurStep = dir * (_BlurStrength * 0.014);

                    // 沿 dir 轴投影坐标：前沿（+dir 侧，靠近出口前方）最先融出新地图，后沿顺势消散
                    float proj = dot(centered, dir) + 0.5; // 约 [0, 1]，出口前方接近 1
                    float noise = (OrganicNoise(IN.uv, p) - 0.5) * 0.18;
                    float front = 1.0 - proj + noise; // 0 = 出口前沿（最先切入新图），1 = 身后（最后滑走）
                    float sweep = p * (1.0 + feather * 1.45) - feather * 0.35;
                    keepOutgoing = smoothstep(sweep - feather, sweep + feather * 0.45, front);

                    // 叠一层极柔全局淡出收尾，确保 p->1 零残留
                    float globalFade = 1.0 - smoothstep(0.76, 1.0, p);
                    keepOutgoing *= globalFade;

                    // 仅在羽化交界带中央叠加极轻阳光云气，柔和衔接不同地貌色温（如绿镇->雪山）
                    seamBand = saturate(1.0 - abs(front - sweep) / max(0.06, feather * 0.85)) * sin(p * 3.14159265);
                }
                else
                {
                    // Mode 1: 抖音式中心推镜穿越（地宫入口 / 云海仙坛）
                    float2 zoomedUv = centered / zoom + 0.5;
                    sampleUv = zoomedUv;

                    float dist = length(centered) * 1.41421356; // 0 = 屏幕中心，~1 = 四角
                    float2 radialDir = dist > 0.001 ? normalize(centered) : float2(0.0, 1.0);
                    blurStep = radialDir * (_BlurStrength * 0.018 * saturate(dist + 0.15));

                    float angle = atan2(centered.y, centered.x);
                    float swirl = (OrganicNoise(float2(angle * 0.5, dist * 2.4), p) - 0.5) * 0.16;
                    float radialMetric = dist + swirl;
                    float sweep = p * (1.15 + feather) - feather * 0.3;
                    keepOutgoing = smoothstep(sweep - feather, sweep + feather * 0.35, radialMetric);
                    keepOutgoing *= (1.0 - smoothstep(0.78, 1.0, p));

                    seamBand = saturate(1.0 - abs(radialMetric - sweep) / max(0.06, feather * 0.8)) * sin(p * 3.14159265);
                }

                // 画面外边缘柔化裁剪，防止推离时贴图钳制拉丝
                float edgeSoftX = smoothstep(0.0, 0.035, sampleUv.x) * smoothstep(1.0, 0.965, sampleUv.x);
                float edgeSoftY = smoothstep(0.0, 0.035, sampleUv.y) * smoothstep(1.0, 0.965, sampleUv.y);
                float boundsMask = lerp(1.0, edgeSoftX * edgeSoftY, saturate(p * 3.0));

                half3 rgb = SampleMotionBlur(sampleUv, blurStep);
                half mistWeight = (half)(seamBand * _SeamTint.a);
                rgb = lerp(rgb, _SeamTint.rgb, mistWeight);

                half outAlpha = saturate((half)(keepOutgoing * boundsMask) + mistWeight * 0.45h) * IN.color.a;
                return half4(rgb, outAlpha);
            }
            ENDHLSL
        }
    }

    Fallback "UI/Default"
}
