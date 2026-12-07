// Shared helpers for the BS/Mobile shaders.
//
// Include this from a pass after the shader's HLSLINCLUDE has included URP's Core.hlsl and declared the
// UnityPerMaterial CBUFFER. The CBUFFER must hold _RenderMode and _Cutoff, unless the shader defines
// BS_FIXED_RENDER_MODE (the particle shaders).
//
// Lighting, kept as cheap as it can be:
//   - main light: per pixel, no shadows received.
//   - additional lights: per vertex on the Forward path (Quest). On the Forward+ path (_CLUSTER_LIGHT_LOOP, the PC
//     renderer) the cluster loop needs a screen position, so they are added per pixel there. Diffuse only.
//   - ambient: light probes (SH) per vertex, or Adaptive Probe Volumes per vertex when a world turns them on.
//   - light layers, light cookies, SSAO and lightmaps are not read.
#ifndef BS_MOBILE_CORE_INCLUDED
#define BS_MOBILE_CORE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Render modes, matching BS.MobileShaders.RenderMode.
#define BS_MODE_OPAQUE      0
#define BS_MODE_CUTOUT      1
#define BS_MODE_TRANSPARENT 2
#define BS_MODE_ADDITIVE    3
#define BS_MODE_MULTIPLY    4

#if defined(BS_FIXED_RENDER_MODE)
    #define BS_RENDER_MODE BS_FIXED_RENDER_MODE
#else
    #define BS_RENDER_MODE _RenderMode
#endif

#if USE_CLUSTER_LIGHT_LOOP
    #define BS_ADDITIONAL_LIGHTS_PER_PIXEL 1
#else
    #define BS_ADDITIONAL_LIGHTS_PER_PIXEL 0
#endif

// ---------------------------------------------------------------------------------------------------------------------
// Alpha and output

// Cutout: clips below _Cutoff, or sharpens alpha for alpha-to-coverage when MSAA is on (URP's AlphaClip).
half BSAlphaTest(half alpha)
{
#if defined(_ALPHATEST_ON) && !defined(BS_FIXED_RENDER_MODE)
    return AlphaClip(alpha, _Cutoff);
#else
    return alpha;
#endif
}

// Fog, alpha and premultiplication for every render mode. Blended modes output premultiplied colour, so one set of
// blend factors per mode works: transparent One/OneMinusSrcAlpha, additive One/One, multiply DstColor/OneMinusSrcAlpha.
// Opaque and cutout write alpha 1 (alpha-to-coverage alpha for cutout), so the framebuffer alpha stays solid.
half4 BSOutput(half3 color, half alpha, half fogFactor)
{
    half mode = half(BS_RENDER_MODE);
    half blended = step(half(1.5), mode);

    // Additive fades to black in fog, multiply to white, the rest to the fog colour.
    half3 fogColor = mode > half(3.5) ? half3(1.0, 1.0, 1.0) : (mode > half(2.5) ? half3(0.0, 0.0, 0.0) : half3(unity_FogColor.rgb));
    color = MixFogColor(color, fogColor, fogFactor);

#if defined(_ALPHATEST_ON) && !defined(BS_FIXED_RENDER_MODE)
    half solidAlpha = IsAlphaToMaskAvailable() ? alpha : half(1.0);
#else
    half solidAlpha = half(1.0);
#endif
    half outAlpha = lerp(solidAlpha, alpha, blended);
    color *= lerp(half(1.0), alpha, blended);
    return half4(color, outAlpha);
}

// ---------------------------------------------------------------------------------------------------------------------
// Normals

// tangentWS.w holds the bitangent sign (tangentOS.w * odd negative scale).
half4 BSTangentWS(float4 tangentOS)
{
    real sign = real(tangentOS.w) * GetOddNegativeScale();
    return half4(TransformObjectToWorldDir(tangentOS.xyz), sign);
}

half3 BSNormalFromMap(half3 normalTS, half3 normalWS, half4 tangentWS)
{
    half3 bitangentWS = tangentWS.w * cross(normalWS, tangentWS.xyz);
    return NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, half3x3(tangentWS.xyz, bitangentWS, normalWS)));
}

// ---------------------------------------------------------------------------------------------------------------------
// Light

// Ambient light for a vertex: light probes, or Adaptive Probe Volumes when the world uses them.
half3 BSAmbient(float3 positionWS, half3 normalWS)
{
#if defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2)
    float3 ambient;
    if (_EnableProbeVolumes)
        EvaluateAdaptiveProbeVolume(GetAbsolutePositionWS(positionWS), normalWS, GetWorldSpaceNormalizeViewDir(positionWS),
            float2(0, 0), GetMeshRenderingLayer(), ambient);
    else
        ambient = EvaluateAmbientProbe(normalWS);
    #ifdef UNITY_COLORSPACE_GAMMA
        ambient = LinearToSRGB(ambient);
    #endif
    return half3(ambient);
#else
    return EvaluateAmbientProbeSRGB(normalWS);
#endif
}

half3 BSMainLightColor(Light light)
{
    return light.color * light.distanceAttenuation;
}

// Diffuse from one light. wrap 0 is Lambert; wrap 0.5 is the softer wrap the toon shaders use.
half3 BSLightDiffuse(Light light, half3 normalWS, half wrap)
{
    half ndl = saturate((dot(normalWS, light.direction) + wrap) / (half(1.0) + wrap));
    return light.color * (light.distanceAttenuation * ndl);
}

// Sum of the additional lights' diffuse light. Called from the vertex shader on the Forward path and from the fragment
// shader on the Forward+ path (normalizedScreenUV is only read there).
half3 BSAdditionalLights(float3 positionWS, half3 normalWS, float2 normalizedScreenUV, half wrap)
{
    half3 sum = half3(0.0, 0.0, 0.0);

#if USE_CLUSTER_LIGHT_LOOP
    // Forward+ keeps directional lights other than the main light ahead of the clustered ones.
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, positionWS);
        sum += BSLightDiffuse(light, normalWS, wrap);
    }

    // LIGHT_LOOP_BEGIN reads these two from a variable named inputData.
    InputData inputData = (InputData)0;
    inputData.normalizedScreenSpaceUV = normalizedScreenUV;
    inputData.positionWS = positionWS;
#endif

    uint lightsCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightsCount)
        Light light = GetAdditionalLight(lightIndex, positionWS);
        sum += BSLightDiffuse(light, normalWS, wrap);
    LIGHT_LOOP_END

    return sum;
}

// Additional lights for the vertex stage: the Forward path's lights, nothing on Forward+ (added per pixel there).
half3 BSAdditionalLightsVertex(float3 positionWS, half3 normalWS, half wrap)
{
#if BS_ADDITIONAL_LIGHTS_PER_PIXEL
    return half3(0.0, 0.0, 0.0);
#else
    return BSAdditionalLights(positionWS, normalWS, float2(0, 0), wrap);
#endif
}

// Additional lights for the fragment stage: Forward+ only.
half3 BSAdditionalLightsPixel(float4 positionCS, float3 positionWS, half3 normalWS, half wrap)
{
#if BS_ADDITIONAL_LIGHTS_PER_PIXEL
    return BSAdditionalLights(positionWS, normalWS, GetNormalizedScreenSpaceUV(positionCS), wrap);
#else
    return half3(0.0, 0.0, 0.0);
#endif
}

// Reflection probe colour. Forward: the object's nearest probe. Forward+ does not hand out per-object probes when probe
// blending is on, so it reads the sky's reflection there.
half3 BSReflection(half3 reflectVector, half perceptualRoughness)
{
    half mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
#if USE_CLUSTER_LIGHT_LOOP
    half4 encoded = half4(SAMPLE_TEXTURECUBE_LOD(_GlossyEnvironmentCubeMap, sampler_GlossyEnvironmentCubeMap, reflectVector, mip));
    return DecodeHDREnvironment(encoded, _GlossyEnvironmentCubeMap_HDR);
#else
    half4 encoded = half4(SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflectVector, mip));
    return DecodeHDREnvironment(encoded, unity_SpecCube0_HDR);
#endif
}

// ---------------------------------------------------------------------------------------------------------------------
// Matcap

// Matcap UV from Poiyomi Toon Shader's "Normal / UTS" mode (MIT, Copyright (c) 2026 Poiyomi Labs): the view-space normal
// corrected by the view direction, so the matcap doesn't skew towards the edges of the view.
float2 BSMatcapUV(half3 normalWS, half3 viewDirWS, half border)
{
    float3 detail = mul((float3x3)UNITY_MATRIX_V, float3(normalWS)) * float3(-1, -1, 1);
    float3 base = mul((float3x3)UNITY_MATRIX_V, float3(viewDirWS)) * float3(-1, -1, 1) + float3(0, 0, 1);
    float3 noSkew = base * dot(base, detail) / base.z - detail;
    return noSkew.xy * border + 0.5;
}

#endif // BS_MOBILE_CORE_INCLUDED
