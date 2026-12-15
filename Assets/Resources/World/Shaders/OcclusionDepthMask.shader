// 地图前景遮挡纯深度写入着色器（URP HLSL、无颜色输出、无贴图依赖、单变体）：
// 在底图、地表叠层、水波与云影之后（Queue=Geometry+60）将前景城门/建筑/树木轮廓按接地线映射后的顶视深度写入 Z-Buffer，
// 供角色双 Pass 着色器在 WebGL2 / GLES3 / Metal / Vulkan / DX 下精确区分未遮挡与被遮挡像素。
Shader "World/OcclusionDepthMask"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline"="UniversalPipeline"
            "Queue"="Geometry+60"
            "RenderType"="Opaque"
            "IgnoreProjector"="True"
        }

        ColorMask 0
        ZWrite On
        ZTest LEqual
        Cull Off

        Pass
        {
            Name "OCCLUSION_DEPTH_MASK"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return half4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }
}
