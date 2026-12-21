// BS/Mobile/PBR: metallic / smoothness with a packed mask map (R metallic, G occlusion, A smoothness), normal map,
// one reflection probe sample and emission. URP Lit and VRChat/Mobile/Standard Lite equivalent.
// Reads a baked lightmap where the renderer has one.
Shader "BS/Mobile/PBR"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5
        [ToggleUI] _VertexColor("Vertex Color", Float) = 0
        [NoScaleOffset] _MaskMap("Mask Map (R Metallic, G Occlusion, A Smoothness)", 2D) = "white" {}
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 1
        [ToggleUI] _SpecularHighlights("Specular Highlights", Float) = 1
        [ToggleUI] _EnvironmentReflections("Environment Reflections", Float) = 1
        [Normal][NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 1
        [NoScaleOffset] _EmissionMap("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)

        // Render state. The inspector and BS.MobileShaders.SetupKeywordsAndRenderState set these from _RenderMode.
        [HideInInspector] _RenderMode("Render Mode", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _QueueOffset("Queue Offset", Float) = 0
        [HideInInspector] _SrcBlend("Src Blend", Float) = 1
        [HideInInspector] _DstBlend("Dst Blend", Float) = 0
        [HideInInspector] _SrcBlendAlpha("Src Blend Alpha", Float) = 1
        [HideInInspector] _DstBlendAlpha("Dst Blend Alpha", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _AlphaToMask("Alpha To Mask", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 100

        // One UnityPerMaterial for every pass, holding every property the passes read (SRP Batcher).
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _VertexColor;
            half _RenderMode;
            half _Metallic;
            half _Smoothness;
            half _OcclusionStrength;
            half _SpecularHighlights;
            half _EnvironmentReflections;
            half _BumpScale;
            half4 _EmissionColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            Cull [_Cull]
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSPBRVertex
            #pragma fragment BSPBRFragment

            // Feature toggles are multi_compile_local: materials are converted on players' devices, so every
            // combination has to be in the app build.
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local_fragment _ _EMISSION
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_vertex _ PROBE_VOLUMES_L1 PROBE_VOLUMES_L2
            // A renderer with a baked lightmap: the lightmap is the ambient, or all of the light when the app baked it
            // (plain lightmaps only).
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"


            #include "BSMobilePBRForward.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSDepthVertex
            #pragma fragment BSDepthFragment

            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_instancing
            // Directional and punctual lights apply the normal bias differently.
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #define BS_SHADOW_CASTER_PASS
            #include "BSMobileDepthPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSDepthVertex
            #pragma fragment BSDepthFragment

            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_instancing

            #define BS_DEPTH_ONLY_PASS
            #include "BSMobileDepthPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSDepthVertex
            #pragma fragment BSDepthFragment

            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_instancing

            #define BS_DEPTH_NORMALS_PASS
            #include "BSMobileDepthPasses.hlsl"
            ENDHLSL
        }

        // Only Unity's lightmap bake runs this pass: it reads the surface's colour and emission for the baked light.
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSMetaVertex
            #pragma fragment BSMetaFragment

            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature EDITOR_VISUALIZATION

            #include "BSMobileMetaPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "BS.SDKEditor.BSMobileShaderGUI"
}
