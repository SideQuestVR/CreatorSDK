// BS/Mobile/Toon Outline: BS/Mobile/Toon plus an inverse-hull outline. The outline is a second draw of the mesh.
// Reads a baked lightmap where the renderer has one.
// Adapted from Poiyomi Toon Shader (https://github.com/poiyomi/PoiyomiToonShader), MIT License,
// Copyright (c) 2026 Poiyomi Labs. See BSMobileToonForward.hlsl for what was taken, and THIRD-PARTY-NOTICES.md.
Shader "BS/Mobile/Toon Outline"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5
        [ToggleUI] _VertexColor("Vertex Color", Float) = 0
        [Normal][NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 1
        [Enum(Ramp Texture, 0, Step, 1, Flat, 5)] _LightingMode("Lighting Type", Float) = 1
        [NoScaleOffset] _ToonRamp("Ramp", 2D) = "white" {}
        _ShadowOffset("Ramp Offset", Range(-1, 1)) = 0
        _ShadowColor("Shadow Color", Color) = (0.82, 0.76, 0.85, 1)
        [NoScaleOffset] _ShadowColorTex("Shadow Color Map", 2D) = "white" {}
        _ShadowBorder("Shadow Border", Range(0, 1)) = 0.5
        _ShadowBlur("Shadow Blur", Range(0, 1)) = 0.1
        _ShadowStrength("Shadow Strength", Range(0, 1)) = 1
        _LightingMinLightBrightness("Min Brightness", Range(0, 1)) = 0
        _LightingCap("Max Brightness", Range(0, 10)) = 1
        _SpecularColor("Specular Color", Color) = (1, 1, 1, 1)
        _SpecularStrength("Specular Strength", Range(0, 1)) = 0
        _SpecularSize("Specular Size", Range(0, 1)) = 0.2
        _SpecularBlur("Specular Blur", Range(0, 1)) = 0.05
        [ToggleUI] _MatcapEnable("Matcap", Float) = 0
        [NoScaleOffset] _Matcap("Matcap", 2D) = "white" {}
        _MatcapColor("Matcap Color", Color) = (1, 1, 1, 1)
        _MatcapIntensity("Matcap Intensity", Range(0, 5)) = 1
        _MatcapBorder("Matcap Border", Range(0, 5)) = 0.43
        [NoScaleOffset] _MatcapMask("Matcap Mask (R)", 2D) = "white" {}
        _MatcapReplace("Matcap Replace", Range(0, 1)) = 1
        _MatcapMultiply("Matcap Multiply", Range(0, 1)) = 0
        _MatcapAdd("Matcap Add", Range(0, 1)) = 0
        [ToggleUI] _EnableRimLighting("Rim Light", Float) = 0
        _RimLightColor("Rim Color", Color) = (1, 1, 1, 1)
        _RimWidth("Rim Width", Range(0, 1)) = 0.8
        _RimBlur("Rim Blur", Range(0, 1)) = 0.65
        _RimPower("Rim Power", Range(0, 10)) = 1
        _RimBrightness("Rim Brightness", Range(0, 10)) = 1
        _RimStrength("Rim Emission", Range(0, 20)) = 0
        [NoScaleOffset] _EmissionMap("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _LineWidth("Outline Width (cm)", Range(0, 10)) = 0.5
        _LineColor("Outline Color", Color) = (0.1, 0.1, 0.1, 1)
        [NoScaleOffset] _OutlineMask("Outline Mask (R)", 2D) = "white" {}

        // Render state. The inspector and BS.MobileShaders.SetupKeywordsAndRenderState set these from _RenderMode.
        [HideInInspector] _RenderMode("Render Mode", Float) = 0
        [HideInInspector] _ShadowColorMapOn("Shadow Color Map On", Float) = 0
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
            half _BumpScale;
            half _LightingMode;
            half _ShadowOffset;
            half4 _ShadowColor;
            half _ShadowColorMapOn;
            half _ShadowBorder;
            half _ShadowBlur;
            half _ShadowStrength;
            half _LightingMinLightBrightness;
            half _LightingCap;
            half4 _SpecularColor;
            half _SpecularStrength;
            half _SpecularSize;
            half _SpecularBlur;
            half _MatcapEnable;
            half4 _MatcapColor;
            half _MatcapIntensity;
            half _MatcapBorder;
            half _MatcapReplace;
            half _MatcapMultiply;
            half _MatcapAdd;
            half _EnableRimLighting;
            half4 _RimLightColor;
            half _RimWidth;
            half _RimBlur;
            half _RimPower;
            half _RimBrightness;
            half _RimStrength;
            half4 _EmissionColor;
            half _LineWidth;
            half4 _LineColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_ShadowColorTex); // read with sampler_BaseMap
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_ToonRamp); SAMPLER(sampler_ToonRamp);
        TEXTURE2D(_Matcap); SAMPLER(sampler_Matcap);
        TEXTURE2D(_MatcapMask); SAMPLER(sampler_MatcapMask);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
        TEXTURE2D(_OutlineMask); SAMPLER(sampler_OutlineMask);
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

            #define BS_TOON_OUTLINE
            #include "BSMobileToonForward.hlsl"
            ENDHLSL
        }

        // Inverse-hull outline: a second draw of the mesh, front faces culled, pushed out along the normal.
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            Cull Front
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BSOutlineVertex
            #pragma fragment BSOutlineFragment

            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_vertex _ PROBE_VOLUMES_L1 PROBE_VOLUMES_L2
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #define BS_TOON_OUTLINE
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
