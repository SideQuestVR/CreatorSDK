// Forward pass for BS/Mobile/PBR: metallic / smoothness with URP's mobile GGX (DirectBRDFSpecular) for the main light,
// one reflection probe sample, and per-vertex ambient and additional lights (diffuse).
//
// _MaskMap: R metallic, G occlusion, A smoothness (B unused). It is always read; left empty it reads white, so the
// Metallic, Smoothness and Occlusion Strength sliders alone set the surface.
//
// LIGHTMAP_ON reads the renderer's baked lightmap per pixel in place of the probe light. On a complete bake
// (BSMobileCore.hlsl) the lightmap is all of the diffuse light and the highlight is the baked sun's. The reflection
// probe sample is the same either way.
#ifndef BS_MOBILE_PBR_FORWARD_INCLUDED
#define BS_MOBILE_PBR_FORWARD_INCLUDED

#include "BSMobileCore.hlsl"

struct BSPBRAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
#if defined(_NORMALMAP)
    float4 tangentOS  : TANGENT;
#endif
    float2 texcoord   : TEXCOORD0;
#if defined(LIGHTMAP_ON)
    float2 texcoord1  : TEXCOORD1; // lightmap UV
#endif
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BSPBRVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    half3 normalWS    : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    half4 ambient     : TEXCOORD3; // rgb: probe light, a: fog factor
    half3 addLights   : TEXCOORD4; // additional lights (Forward path)
#if defined(_NORMALMAP)
    half4 tangentWS   : TEXCOORD5;
#endif
#if defined(LIGHTMAP_ON)
    float2 lightmapUV : TEXCOORD6;
#endif
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

BSPBRVaryings BSPBRVertex(BSPBRAttributes input)
{
    BSPBRVaryings output = (BSPBRVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(positionWS);
    output.positionWS = positionWS;
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.color = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color, _VertexColor);

    half3 normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
    output.normalWS = normalWS;
#if defined(_NORMALMAP)
    output.tangentWS = BSTangentWS(input.tangentOS);
#endif

#if defined(LIGHTMAP_ON)
    // The baked lightmap takes the place of the probe light, read per pixel.
    output.lightmapUV = BSLightmapUV(input.texcoord1);
    output.ambient = half4(0.0, 0.0, 0.0, ComputeFogFactor(output.positionCS.z));
#else
    output.ambient = half4(BSAmbient(positionWS, normalWS), ComputeFogFactor(output.positionCS.z));
#endif
    output.addLights = BSAdditionalLightsVertex(positionWS, normalWS, 0.0);
    return output;
}

half4 BSPBRFragment(BSPBRVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 uv = input.uv;
    half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor * input.color;
    half alpha = BSAlphaTest(base.a);

    half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
    half metallic = _Metallic * mask.r;
    half smoothness = _Smoothness * mask.a;
    half occlusion = lerp(half(1.0), mask.g, _OcclusionStrength);

#if defined(_NORMALMAP)
    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
    half3 normalWS = BSNormalFromMap(normalTS, input.normalWS, input.tangentWS);
#else
    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
#endif
    normalWS = BSFaceNormal(normalWS, facing);
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

    BRDFData brdf;
    half brdfAlpha = alpha;
    InitializeBRDFData(base.rgb, metallic, half3(0.0, 0.0, 0.0), smoothness, brdfAlpha, brdf);

    // Indirect: probe light (or the baked lightmap) for diffuse, one reflection probe sample (or the flat environment
    // colour) for specular.
    half fresnelTerm = Pow4(half(1.0) - saturate(dot(normalWS, viewDirWS)));
    half3 indirectSpecular = _GlossyEnvironmentColor.rgb;
    UNITY_BRANCH if (_EnvironmentReflections > 0.5)
        indirectSpecular = BSReflection(reflect(-viewDirWS, normalWS), brdf.perceptualRoughness);
#if defined(LIGHTMAP_ON)
    half3 indirectDiffuse = BSBakedLight(input.lightmapUV, normalWS, half3(0.0, 0.0, 0.0));
#else
    half3 indirectDiffuse = input.ambient.rgb;
#endif
    half3 color = EnvironmentBRDF(brdf, indirectDiffuse * occlusion, indirectSpecular * occlusion, fresnelTerm);

    // Main light.
    Light mainLight = GetMainLight();
    half3 mainDirection = mainLight.direction;
    half3 mainColor = BSMainLightColor(mainLight);
    half3 brdfColor = brdf.diffuse;
#if defined(LIGHTMAP_ON)
    // A complete bake holds the main light's diffuse light: only a highlight is added, and it is the baked sun's.
    BSBakedSunHighlight(input.lightmapUV, mainDirection, mainColor);
    brdfColor *= BSRealtimeLightShare();
#endif
    half3 radiance = mainColor * saturate(dot(normalWS, mainDirection));
    UNITY_BRANCH if (_SpecularHighlights > 0.5)
        brdfColor += brdf.specular * DirectBRDFSpecular(brdf, normalWS, mainDirection, viewDirWS);
    color += brdfColor * radiance;

    // Additional lights: diffuse only.
    half3 addLights = input.addLights;
#if BS_ADDITIONAL_LIGHTS_PER_PIXEL
    addLights += BSAdditionalLightsPixel(input.positionCS, input.positionWS, normalWS, 0.0);
#endif
    color += brdf.diffuse * addLights;

#if defined(_EMISSION)
    color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _EmissionColor.rgb;
#endif

    return BSOutput(color, alpha, input.ambient.a);
}

#endif // BS_MOBILE_PBR_FORWARD_INCLUDED
