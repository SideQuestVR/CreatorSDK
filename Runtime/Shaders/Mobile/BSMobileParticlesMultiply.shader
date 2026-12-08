// BS/Mobile/Particles/Multiply: particle texture x tint x vertex colour, unlit, fogged. Darkens what is behind it by the texture; white is invisible.
// No soft particles, flipbook blending or lighting. VRChat/Mobile/Particles/* equivalent.
Shader "BS/Mobile/Particles/Multiply"
{
    Properties
    {
        [MainTexture] _BaseMap("Particle Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Tint Color", Color) = (1, 1, 1, 1)

        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _QueueOffset("Queue Offset", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        LOD 100

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend DstColor OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSUnlitVertex
            #pragma fragment BSUnlitFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #define BS_FIXED_RENDER_MODE 4
            #include "BSMobileUnlitForward.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "BS.SDKEditor.BSMobileShaderGUI"
}
