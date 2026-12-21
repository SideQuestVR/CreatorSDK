// ShadowCaster, DepthOnly and DepthNormals passes shared by the BS/Mobile surface shaders.
//
// Needs _BaseMap, _BaseColor and _Cutoff from the shader's HLSLINCLUDE. Cutout reads the base map's alpha; normal maps
// are not read here (DepthNormals writes the vertex normal, which is all PC's SSAO needs).
//
// Define BS_SHADOW_CASTER_PASS, BS_DEPTH_ONLY_PASS or BS_DEPTH_NORMALS_PASS before including, and BS_STEREO_UV when
// cutout reads each eye's half of the base map through the shader's BSStereoUV and BSStereoClamp (Stereo).
// BS_UV_SCROLL and BS_WIND, defined in the shader's HLSLINCLUDE, move the cutout and the vertices here exactly as in
// the forward pass (BSMobileVertex.hlsl), so holes, depth and shadows follow the surface. The shadow pass sways only
// under the _WIND_ON keyword (see the ShadowCaster pass of a shader with wind for why).
#ifndef BS_MOBILE_DEPTH_PASSES_INCLUDED
#define BS_MOBILE_DEPTH_PASSES_INCLUDED

#include "BSMobileVertex.hlsl"

#if defined(BS_SHADOW_CASTER_PASS)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

    // Set by URP's shadow pass: the directional light's direction, or the punctual light's position.
    float3 _LightDirection;
    float3 _LightPosition;
#endif

struct BSDepthAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 texcoord   : TEXCOORD0;
#if defined(BS_WIND)
    float2 texcoord1  : TEXCOORD1; // UV2 for the wind mask
    half4 color       : COLOR;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BSDepthVaryings
{
    float4 positionCS : SV_POSITION;
#if defined(_ALPHATEST_ON)
    float2 uv         : TEXCOORD0;
    #if defined(BS_STEREO_UV)
    nointerpolation float4 stereoBounds : TEXCOORD2;
    #endif
#endif
#if defined(BS_DEPTH_NORMALS_PASS)
    half3 normalWS    : TEXCOORD1;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

BSDepthVaryings BSDepthVertex(BSDepthAttributes input)
{
    BSDepthVaryings output = (BSDepthVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

#if defined(_ALPHATEST_ON)
    output.uv = BSBaseUV(input.texcoord);
    #if defined(BS_STEREO_UV)
    output.uv = BSStereoUV(output.uv, output.stereoBounds);
    #endif
#endif

#if defined(BS_SHADOW_CASTER_PASS)
    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    #if defined(BS_WIND) && defined(_WIND_ON)
    positionWS = BSWind(positionWS, input.color, input.texcoord, input.texcoord1);
    #endif
    float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
        float3 lightDirectionWS = normalize(_LightPosition - positionWS);
    #else
        float3 lightDirectionWS = _LightDirection;
    #endif
    output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
#elif defined(BS_WIND)
    output.positionCS = TransformWorldToHClip(BSWind(TransformObjectToWorld(input.positionOS.xyz), input.color, input.texcoord, input.texcoord1));
#else
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
#endif

#if defined(BS_DEPTH_NORMALS_PASS)
    output.normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
#endif
    return output;
}

void BSDepthClip(BSDepthVaryings input)
{
#if defined(_ALPHATEST_ON)
    #if defined(BS_STEREO_UV)
    float2 uv = BSStereoClamp(input.uv, input.stereoBounds);
    #else
    float2 uv = input.uv;
    #endif
    half alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a;
    clip(alpha - _Cutoff);
#endif
}

#if defined(BS_DEPTH_NORMALS_PASS)
half4 BSDepthFragment(BSDepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    BSDepthClip(input);
    return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
}
#else
half BSDepthFragment(BSDepthVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    BSDepthClip(input);
    return input.positionCS.z;
}
#endif

#endif // BS_MOBILE_DEPTH_PASSES_INCLUDED
