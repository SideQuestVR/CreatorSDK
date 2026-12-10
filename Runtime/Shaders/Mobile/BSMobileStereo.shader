// BS/Mobile/Stereo: Unlit for stereo pictures and video. The base map holds a picture for each eye, side by side or
// over under, and each eye draws its own half. Anything that draws for no eye in particular (desktop, cameras, mirrors)
// shows the left eye's half. Opaque, cutout, transparent, additive or multiply by render mode.
Shader "BS/Mobile/Stereo"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [Enum(Side By Side, 0, Over Under, 1)] _StereoLayout("Stereo Layout", Float) = 0
        [ToggleUI] _SwapEyes("Swap Eyes", Float) = 0
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5
        [ToggleUI] _VertexColor("Vertex Color", Float) = 0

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
            float4 _BaseMap_TexelSize;
            half4 _BaseColor;
            half _Cutoff;
            half _RenderMode;
            half _VertexColor;
            half _StereoLayout;
            half _SwapEyes;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        // Vertex stage, after UNITY_SETUP_INSTANCE_ID: moves uv into the eye's half of the base map and gives the bounds
        // to clamp it to per pixel (BSStereoClamp). Side by side, the left eye's picture is the left half; over under,
        // it's the top half (v 0.5 to 1). The bounds sit half a texel inside the half, so filtering doesn't bleed the
        // other eye's picture in at the middle; the other axis isn't clamped. unity_StereoEyeIndex is 0 for the left
        // eye and for anything drawn for no eye in particular. Worked out per vertex: the eye is the same for the whole
        // triangle, and the move is linear, so it interpolates exactly.
        float2 BSStereoUV(float2 uv, out float4 bounds)
        {
            float eye = (float)unity_StereoEyeIndex;
            eye = _SwapEyes > 0.5 ? 1.0 - eye : eye;
            const float open = 65000.0;
            if (_StereoLayout > 0.5)
            {
                float start = (1.0 - eye) * 0.5;
                float inset = _BaseMap_TexelSize.y * 0.5;
                bounds = float4(-open, start + inset, open, start + 0.5 - inset);
                return float2(uv.x, uv.y * 0.5 + start);
            }
            float start = eye * 0.5;
            float inset = _BaseMap_TexelSize.x * 0.5;
            bounds = float4(start + inset, -open, start + 0.5 - inset, open);
            return float2(uv.x * 0.5 + start, uv.y);
        }

        // Fragment stage: keeps the uv inside its eye's half.
        float2 BSStereoClamp(float2 uv, float4 bounds)
        {
            return clamp(uv, bounds.xy, bounds.zw);
        }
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
            #pragma vertex BSUnlitVertex
            #pragma fragment BSUnlitFragment

            // Feature toggles are multi_compile_local: materials are converted on players' devices, so every
            // combination has to be in the app build.
            #pragma multi_compile_local_fragment _ _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #define BS_VERTEX_COLOR_TOGGLE
            #define BS_STEREO_UV
            #include "BSMobileUnlitForward.hlsl"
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
            #define BS_STEREO_UV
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
            #define BS_STEREO_UV
            #include "BSMobileDepthPasses.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "BS.SDKEditor.BSMobileShaderGUI"
}
