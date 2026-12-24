// 世界空间双图边沿无缝拼接着色器（URP HLSL、单变体、WebGL2 / OpenGL ES 3.0 / IL2CPP 全兼容）：
// 零马赛克、零模糊、零全屏特效：直接在 3D 世界空间渲染相邻地图实景，
// 仅在两图交界边沿（沿 _SeamOrigin / _SeamNormal 方向，半宽 _SeamHalfWidth）做清晰柔和的边沿 Alpha 羽化融合，
// 并严格复用 CurrentMapUnlitTransparent 同款 ddx/ddy 清晰盒滤采样与 ApplyGroundGrading 地面色彩校正；
// 数学恒等式：过界互换主图/邻图并取反 _SeamNormal 与 _ContourSign 时，smoothstep(-W, W, -d) == 1 - smoothstep(-W, W, d)，
// 保证过界帧全屏像素颜色 100% 连续零跳变。
Shader "World/AdjacentMapEdgeStitch"
{
    Properties
    {
        [MainTexture] _MainTex ("Adjacent Map Texture", 2D) = "white" {}
        [MainColor] _Color ("Color", Color) = (1, 1, 1, 1)
        _GroundSaturation ("Ground Saturation", Range(0, 2)) = 1
        _GroundContrast ("Ground Contrast", Range(0, 2)) = 1
        _GroundBrightness ("Ground Brightness", Range(0, 2)) = 1
        _GroundTint ("Ground Tint", Color) = (1, 1, 1, 1)
        // xy = 世界空间 XZ 交界中点，zw = 指向邻图外侧的单位法线 XZ
        _SeamOriginNormal ("Seam Origin(XY) Normal(ZW)", Vector) = (0, 0, 1, 0)
        // x = 边沿羽化半宽(米), y = 轮廓振幅(米), z = 轮廓方向符号(+1 / -1), w = 整体不透明度(0..1)
        _SeamParams ("HalfWidth(X) ContourAmp(Y) ContourSign(Z) Opacity(W)", Vector) = (6.5, 1.0, 1, 1)
        // xy = 拼接底图世界宽高(米), z = 边沿羽化展开度(0=首帧100%纯旧图零跳变, 1=完全展开13m双边融合), w = 保留
        _StitchExtra ("QuadWidth(X) QuadHeight(Y) SeamReveal(Z) Unused(W)", Vector) = (320, 160, 1, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry+5"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ADJACENT_MAP_EDGE_STITCH"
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
                float2 uv          : TEXCOORD0;
                float2 worldXZ     : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half4  _Color;
                half   _GroundSaturation;
                half   _GroundContrast;
                half   _GroundBrightness;
                half4  _GroundTint;
                float4 _SeamOriginNormal;
                float4 _SeamParams;
                float4 _StitchExtra;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.worldXZ = posWS.xz;
                return OUT;
            }

            // 与主地图着色器一致的屏幕像素足迹自适应盒滤采样，保证移动时边缘清晰不发虚、无马赛克。
            half4 SampleCrispMap(float2 uv)
            {
                float2 duvdx = ddx(uv);
                float2 duvdy = ddy(uv);
                float2 footprint = float2(
                    length(float2(duvdx.x, duvdy.x)),
                    length(float2(duvdx.y, duvdy.y)));
                float2 texelFootprint = footprint * _MainTex_TexelSize.zw;
                float maxFootprint = max(texelFootprint.x, texelFootprint.y);

                float2 halfTexel = 0.5 * _MainTex_TexelSize.xy;
                float2 uvMin = halfTexel;
                float2 uvMax = 1.0 - halfTexel;

                if (maxFootprint <= 1.25)
                {
                    return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv, uvMin, uvMax), 0);
                }

                if (maxFootprint <= 3.6)
                {
                    float2 dx = duvdx * 0.25;
                    float2 dy = duvdy * 0.25;
                    half4 s0 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx - dy, uvMin, uvMax), 0);
                    half4 s1 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx - dy, uvMin, uvMax), 0);
                    half4 s2 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv - dx + dy, uvMin, uvMax), 0);
                    half4 s3 = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, clamp(uv + dx + dy, uvMin, uvMax), 0);
                    return (s0 + s1 + s2 + s3) * 0.25h;
                }

                float2 sx = duvdx * (1.0 / 3.0);
                float2 sy = duvdy * (1.0 / 3.0);
                half4 sum = 0.0h;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 suv = clamp(uv + sx * (float)x + sy * (float)y, uvMin, uvMax);
                        sum += SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, suv, 0);
                    }
                }
                return sum * (1.0h / 9.0h);
            }

            half3 ApplyGroundGrading(half3 rgb)
            {
                half luma = dot(rgb, half3(0.2126h, 0.7152h, 0.0722h));
                half3 graded = lerp(luma.xxx, rgb, _GroundSaturation);
                graded = saturate((graded - 0.5h) * _GroundContrast + 0.5h);
                return saturate(graded * (_GroundBrightness * _GroundTint.rgb));
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 seamOrigin = _SeamOriginNormal.xy;
                float2 seamNormal = _SeamOriginNormal.zw;
                float nLen = length(seamNormal);
                seamNormal = nLen > 1e-4 ? (seamNormal / nLen) : float2(0.0, 1.0);

                float halfWidth = max(0.5, _SeamParams.x);
                float contourAmp = _SeamParams.y;
                float contourSign = _SeamParams.z >= 0.0 ? 1.0 : -1.0;
                float opacity = saturate(_SeamParams.w);

                // 切向坐标：当主/邻图互换且法线取反时，tangent 也反向，故用 contourSign 保持沿同一世界线的自然波纹完全互补
                float2 rel = IN.worldXZ - seamOrigin;
                float signedDist = dot(rel, seamNormal);
                float2 tangent = float2(-seamNormal.y, seamNormal.x) * contourSign;
                float along = dot(rel, tangent);

                // 极柔和的大尺度地形起伏曲线（波长 ~25–50m，绝无高频噪点/马赛克颗粒）
                float wave = (sin(along * 0.13) * 0.65 + sin(along * 0.27 + 1.2) * 0.35) * contourAmp * contourSign;
                float edgeAlpha = smoothstep(-halfWidth, halfWidth, signedDist + wave);

                // seamReveal=0（过界首帧）时旧图 100% 实景覆盖零闪切；随镜头滚过交界线平滑展开至 13m 清晰双边融合。
                float seamReveal = saturate(_StitchExtra.z);
                float revealedEdge = lerp(1.0, edgeAlpha, seamReveal);

                // 当拼接底图比当前图窄时，垂直于交界法线的两侧边沿在重叠区内 6m 柔和淡入，消除矩形侧切线。
                float2 uvMargin = min(IN.uv, 1.0 - IN.uv) * max(_StitchExtra.xy, float2(1.0, 1.0));
                float2 absN = abs(seamNormal);
                float sideDist = absN.x >= absN.y ? uvMargin.y : uvMargin.x;
                float sideFade = smoothstep(0.0, 6.0, sideDist);
                float overlapWeight = (1.0 - smoothstep(halfWidth * 0.35, halfWidth, signedDist)) * seamReveal;
                float finalAlpha = revealedEdge * lerp(1.0, sideFade, overlapWeight) * opacity;

                if (finalAlpha <= 0.002)
                    discard;

                half4 tex = SampleCrispMap(IN.uv);
                half3 rgb = ApplyGroundGrading(tex.rgb * _Color.rgb);
                return half4(rgb, tex.a * _Color.a * (half)finalAlpha);
            }
            ENDHLSL
        }
    }

    Fallback "World/CurrentMapUnlitTransparent"
}
