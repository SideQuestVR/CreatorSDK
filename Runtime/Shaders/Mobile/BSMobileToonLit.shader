// BS/Mobile/Toon Lit: flat colour with one hard shadow step. VRChat/Mobile/Toon Lit equivalent.
// Reads a baked lightmap where the renderer has one. The mesh can sway in the wind.
// Adapted from Poiyomi Toon Shader (https://github.com/poiyomi/PoiyomiToonShader), MIT License,
// Copyright (c) 2026 Poiyomi Labs. See BSMobileToonForward.hlsl for what was taken, and THIRD-PARTY-NOTICES.md.
Shader "BS/Mobile/Toon Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5
        [ToggleUI] _VertexColor("Vertex Color", Float) = 1
        _ShadowColor("Shadow Color", Color) = (0.7, 0.7, 0.75, 1)
        _ShadowBorder("Shadow Border", Range(0, 1)) = 0.5
        _WindStrength("Wind Strength", Range(0, 1)) = 0
        _WindSpeed("Wind Speed", Range(0, 10)) = 1
        [Enum(Whole Mesh, 0, Vertex Color Red, 1, Vertex Color Alpha, 2, UV1 Y, 3, UV2 Y, 4)] _WindMask("Wind Mask", Float) = 0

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
            half _RenderMode;
            half _VertexColor;
            half4 _ShadowColor;
            half _ShadowBorder;
            float _WindStrength;
            float _WindSpeed;
            float _WindMask;
        CBUFFER_END

        // Vertex extras, the same in every pass (BSMobileVertex.hlsl).
        #define BS_WIND

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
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
            #pragma vertex BSToonVertex
            #pragma fragment BSToonFragment

            // Feature toggles are multi_compile_local: materials are converted on players' devices, so every
            // combination has to be in the app build.
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_vertex _ PROBE_VOLUMES_L1 PROBE_VOLUMES_L2
            // A renderer with a baked lightmap: the lightmap is the ambient, or all of the light when the app baked it
            // (plain lightmaps only).
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #define BS_TOON_LITE
            #include "BSMobileToonForward.hlsl"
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
            // The shadow sways under this keyword, which BS.MobileShaders switches on while Wind Strength is above zero.
            // Without it this pass reads none of the material's values, as before: Unity draws a shader's first frame
            // with wrong material values when its ShadowCaster pass reads some of them.
            #pragma multi_compile_local_vertex _ _WIND_ON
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

        // Only Unity's lightmap bake runs this pass: it reads the surface's colour for the baked light.
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSMetaVertex
            #pragma fragment BSMetaFragment

            #pragma shader_feature EDITOR_VISUALIZATION

            #include "BSMobileMetaPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "BS.SDKEditor.BSMobileShaderGUI"
}
