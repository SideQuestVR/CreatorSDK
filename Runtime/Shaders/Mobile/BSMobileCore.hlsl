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
//   - ambient: light probes (SH) per vertex, or Adaptive Probe Volumes per vertex when a world turns them on. The
//     lit shaders' forward passes declare LIGHTMAP_ON and read the baked lightmap per pixel instead, on a renderer
//     that has one.
//   - a complete bake (a lightmap made by the app's own light baker, BSBakedLightIsComplete): the lightmap holds the
//     sun, the sky and the lamps as well, so that renderer takes no realtime light at all. Its highlight is the baked
//     sun's (BSBakedSunHighlight). See "Baked lightmaps" below.
//   - back faces: the per-pixel light (main light, highlight, matcap, Forward+ lights) is worked out for the side
//     that is drawn (BSFaceNormal). The per-vertex ambient and Forward lights are the front side's on both.
//   - light layers, light cookies, SSAO, directional lightmaps and shadow masks are not read.
#ifndef BS_MOBILE_CORE_INCLUDED
#define BS_MOBILE_CORE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LIGHTMAP_ON)
    // The app's light baker: which lightmaps are complete, and how they are read. Only this file names its functions.
    #include "../SQBakedLightmap.hlsl"
#endif
#include "BSMobileVertex.hlsl"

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

// How grey the world shows avatars (its AvatarSaturation, set by the app): 0 full colour, also when nobody has set it.
half _AvatarGrey;

// Greys a custom avatar with the world: a renderer on rendering layer 8 (set by the app on custom avatars only), unless it
// is also on layer 7 (the menu's copy of your own avatar, which keeps its colours). Anything else is never changed.
half3 BSAvatarGrey(half3 color)
{
    half grey = (asuint(unity_RenderingLayer.x) & 0x180u) == 0x100u ? _AvatarGrey : half(0.0);
    return lerp(color, dot(color, half3(0.2126729, 0.7151522, 0.0721750)).xxx, grey);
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
    color = MixFogColor(BSAvatarGrey(color), fogColor, fogFactor);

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

// The shading normal for the side being drawn: turned round on a back face, so the back of a two-sided surface is lit
// from its own side. A front face multiplies by one and comes out exactly as it went in.
half3 BSFaceNormal(half3 normalWS, FRONT_FACE_TYPE facing)
{
    return normalWS * IS_FRONT_VFACE(facing, half(1.0), half(-1.0));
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

// ---------------------------------------------------------------------------------------------------------------------
// Baked lightmaps: the passes that declare LIGHTMAP_ON, on a renderer that has a lightmap.
//
// There are two kinds, and one world can show both, so the kind is asked for each renderer:
//   - a Unity bake (a creator's world): the lightmap is the ambient, and the realtime sun and lamps are added to it.
//   - a complete bake (made in the app, by its light baker): the lightmap holds the sun, the sky, the lamps, the
//     bounces and the ambient occlusion. Nothing realtime is added, and a highlight comes from the baked sun.
#if defined(LIGHTMAP_ON)

// The sun the app's light baker bakes, set by the app (as in SQFakeShadow.hlsl).
#ifndef SQ_FAKE_SUN_DECLARED
#define SQ_FAKE_SUN_DECLARED
float4 _SQ_FakeLightDir;    // xyz = surface -> light, normalised
float4 _SQ_FakeLightColor;  // rgb * intensity, linear
#endif

// True on a renderer whose lightmap is a complete bake. The same for every vertex and pixel of a draw.
bool BSBakedLightIsComplete()
{
    return SQBakedLightIsComplete();
}

// 1 where the realtime lights are added to the lightmap (a Unity bake), 0 on a complete bake.
half BSRealtimeLightShare()
{
    return BSBakedLightIsComplete() ? half(0.0) : half(1.0);
}

half3 BSBakedSunDirection()
{
    return half3(_SQ_FakeLightDir.xyz);
}

half3 BSBakedSunColor()
{
    return half3(_SQ_FakeLightColor.rgb);
}

// The share of the baked sun that reaches this point of a complete bake: 0 in its shadow, 1 in full sun.
half BSBakedSunVisibility(float2 lightmapUV)
{
    return SQSampleBakedSunVisibility(lightmapUV);
}

float2 BSLightmapUV(float2 texcoord1)
{
    return texcoord1 * unity_LightmapST.xy + unity_LightmapST.zw;
}

// All of the light on a renderer with a complete bake. Only for a complete bake: ask BSBakedLightIsComplete() first.
// Fragment stage only: the SRP Batcher refuses a shader whose passes read the lightmap in two stages.
half3 BSCompleteBakedLight(float2 lightmapUV)
{
    return SQSampleBakedLightmap(lightmapUV);
}

// The diffuse light on a lightmapped surface: every lightmap read of a forward pass is this one.
// realtimeLight is the realtime light worked out for the surface as if it had a Unity bake (the main light, and the
// per-vertex lights where they are in). A Unity bake adds its lightmap to that. A complete bake is its lightmap alone.
// The kind is the same for a whole draw, so this is a real branch and a pixel pays for the reads of its own kind only:
// one for a Unity bake, as before complete bakes existed, and the light baker's (one, or four where it smooths) for a
// complete bake. The baker's reads name their mip level, which is what lets them stay inside the branch.
half3 BSBakedLight(float2 lightmapUV, half3 normalWS, half3 realtimeLight)
{
    half3 light;
    UNITY_BRANCH if (BSBakedLightIsComplete())
    {
        light = BSCompleteBakedLight(lightmapUV);
    }
    else
    {
        light = realtimeLight + SampleLightmap(lightmapUV, normalWS);
    }
    return light;
}

// The light a highlight is worked out from. Pass the realtime main light's direction and colour in: on a complete
// bake they come back as the baked sun's, dimmed where the bake has it in shadow.
// The sun mask is read on a complete bake only.
void BSBakedSunHighlight(float2 lightmapUV, inout half3 direction, inout half3 color)
{
    UNITY_BRANCH if (BSBakedLightIsComplete())
    {
        direction = BSBakedSunDirection();
        color = BSBakedSunColor() * BSBakedSunVisibility(lightmapUV);
    }
}

#endif // LIGHTMAP_ON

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
// Nothing on a renderer with a complete bake either: its lightmap holds the lamps, so the loop is skipped.
half3 BSAdditionalLightsVertex(float3 positionWS, half3 normalWS, half wrap)
{
#if BS_ADDITIONAL_LIGHTS_PER_PIXEL
    return half3(0.0, 0.0, 0.0);
#elif defined(LIGHTMAP_ON)
    half3 sum = half3(0.0, 0.0, 0.0);
    UNITY_BRANCH if (!BSBakedLightIsComplete())
        sum = BSAdditionalLights(positionWS, normalWS, float2(0, 0), wrap);
    return sum;
#else
    return BSAdditionalLights(positionWS, normalWS, float2(0, 0), wrap);
#endif
}

// Additional lights for the fragment stage: Forward+ only, and nothing on a renderer with a complete bake.
half3 BSAdditionalLightsPixel(float4 positionCS, float3 positionWS, half3 normalWS, half wrap)
{
#if !BS_ADDITIONAL_LIGHTS_PER_PIXEL
    return half3(0.0, 0.0, 0.0);
#elif defined(LIGHTMAP_ON)
    half3 sum = half3(0.0, 0.0, 0.0);
    UNITY_BRANCH if (!BSBakedLightIsComplete())
        sum = BSAdditionalLights(positionWS, normalWS, GetNormalizedScreenSpaceUV(positionCS), wrap);
    return sum;
#else
    return BSAdditionalLights(positionWS, normalWS, GetNormalizedScreenSpaceUV(positionCS), wrap);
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
