// Forward pass for BS/Mobile/Toon Lit (BS_TOON_LITE) and BS/Mobile/Toon and Toon Outline.
//
// Adapted from Poiyomi Toon Shader (https://github.com/poiyomi/PoiyomiToonShader, MIT License,
// Copyright (c) 2026 Poiyomi Labs). Taken from it, simplified to one layer each:
//   - the half-Lambert light map and the shadow edge with border, blur and fwidth anti-aliasing (its "Multilayer Math"
//     lighting with one layer), the ramp texture lookup with an offset ("Texture Ramp"), shadow strength,
//     minimum brightness and the brightness cap;
//   - the matcap UV ("Normal / UTS" mode, in BSMobileCore.hlsl) and its replace / multiply / add blend with a mask;
//   - the rim light's width, blur and power shaping;
//   - the property names, so a Poiyomi material's values carry over when the shader is swapped.
// Everything else (audio link, decals, multiple layers, the light-volume code and so on) is left out.
//
// LIGHTMAP_ON: on a renderer with a baked lightmap the lightmap is the ambient, read per pixel. Baked light holds
// its own shadows, so the shadow step or ramp then shades the realtime main light only. On a complete bake
// (BSMobileCore.hlsl) the lighting is the lightmap alone, and Toon's highlight is the baked sun's.
// BS_WIND, defined in Toon Lit's HLSLINCLUDE, is in BSMobileVertex.hlsl.
#ifndef BS_MOBILE_TOON_FORWARD_INCLUDED
#define BS_MOBILE_TOON_FORWARD_INCLUDED

#include "BSMobileCore.hlsl"

#define BS_TOON_WRAP 0.5

struct BSToonAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
#if defined(_NORMALMAP)
    float4 tangentOS  : TANGENT;
#endif
    float2 texcoord   : TEXCOORD0;
#if defined(LIGHTMAP_ON) || defined(BS_WIND)
    float2 texcoord1  : TEXCOORD1; // lightmap UV; UV2 for the wind mask
#endif
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BSToonVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    half3 normalWS    : TEXCOORD1;
    half4 ambient     : TEXCOORD2; // rgb: probe light, a: fog factor
    half3 addLights   : TEXCOORD3; // additional lights (Forward path)
#if !defined(BS_TOON_LITE) || BS_ADDITIONAL_LIGHTS_PER_PIXEL
    float3 positionWS : TEXCOORD4;
#endif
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

BSToonVaryings BSToonVertex(BSToonAttributes input)
{
    BSToonVaryings output = (BSToonVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
#if defined(BS_WIND)
    positionWS = BSWind(positionWS, input.color, input.texcoord, input.texcoord1);
#endif
    output.positionCS = TransformWorldToHClip(positionWS);
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);

    half3 normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
    output.normalWS = normalWS;
#if !defined(BS_TOON_LITE) || BS_ADDITIONAL_LIGHTS_PER_PIXEL
    output.positionWS = positionWS;
#endif
#if defined(_NORMALMAP)
    output.tangentWS = BSTangentWS(input.tangentOS);
#endif
    output.color = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color, _VertexColor);

#if defined(LIGHTMAP_ON)
    // The baked lightmap is the ambient, read per pixel.
    output.lightmapUV = BSLightmapUV(input.texcoord1);
    output.ambient = half4(0.0, 0.0, 0.0, ComputeFogFactor(output.positionCS.z));
#else
    output.ambient = half4(BSAmbient(positionWS, normalWS), ComputeFogFactor(output.positionCS.z));
#endif
    output.addLights = BSAdditionalLightsVertex(positionWS, normalWS, BS_TOON_WRAP);
    return output;
}

// Poiyomi's linear edge: 0 below border - blur / 2, 1 above border + blur / 2, at least one pixel wide.
half BSToonEdge(half value, half border, half blur, half fw)
{
    half borderMin = saturate(border - blur * half(0.5));
    half borderMax = saturate(border + blur * half(0.5));
    return saturate((value - borderMin) / max(saturate(borderMax - borderMin + fw), half(0.0001)));
}

half4 BSToonFragment(BSToonVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 uv = input.uv;
    half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor * input.color;
    half alpha = BSAlphaTest(base.a);

#if defined(_NORMALMAP)
    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
    half3 normalWS = BSNormalFromMap(normalTS, input.normalWS, input.tangentWS);
#else
    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
#endif
    normalWS = BSFaceNormal(normalWS, facing);

    Light mainLight = GetMainLight();
    half3 lightDirection = mainLight.direction;
    half3 direct = BSMainLightColor(mainLight);
#if !defined(BS_TOON_LITE)
    half3 highlightColor = direct;
    #if defined(LIGHTMAP_ON)
        // On a complete bake the highlight, and the shading that hides it in shadow, are the baked sun's.
        BSBakedSunHighlight(input.lightmapUV, lightDirection, highlightColor);
    #endif
#endif
    half3 lit = direct + input.ambient.rgb;

    // Half-Lambert light map and the shadow edge.
    half lightMap = saturate(dot(normalWS, lightDirection) * half(0.5) + half(0.5));
    half fwLightMap = half(fwidth(lightMap));

#if defined(BS_TOON_LITE)
    // One hard step at _ShadowBorder, anti-aliased over a pixel.
    half edge = BSToonEdge(lightMap, _ShadowBorder, half(0.0), fwLightMap);
    #if defined(LIGHTMAP_ON)
        // A Unity bake's lightmap is added to the shaded main light. A complete bake's lightmap is all of the light.
        half3 lighting = BSBakedLight(input.lightmapUV, normalWS, direct * lerp(_ShadowColor.rgb, half3(1.0, 1.0, 1.0), edge));
    #else
        half3 lighting = lerp(lit * _ShadowColor.rgb, lit, edge);
    #endif
    lighting += input.addLights;
    #if BS_ADDITIONAL_LIGHTS_PER_PIXEL
        lighting += BSAdditionalLightsPixel(input.positionCS, input.positionWS, normalWS, BS_TOON_WRAP);
    #endif
    half3 albedo = base.rgb;
#else
    half edge = BSToonEdge(lightMap, _ShadowBorder, _ShadowBlur, fwLightMap);
    half3 ramp = half3(edge, edge, edge);
    // _LightingMode (Poiyomi's numbers): 0 ramp texture, 5 flat, anything else the step above.
    UNITY_BRANCH if (_LightingMode < 0.5)
        ramp = SAMPLE_TEXTURE2D_LOD(_ToonRamp, sampler_ToonRamp, float2(clamp(lightMap + _ShadowOffset, 0.004, 0.996), 0.5), 0).rgb;
    else if (_LightingMode > 4.5 && _LightingMode < 5.5)
        ramp = half3(1.0, 1.0, 1.0);
    ramp = lerp(half3(1.0, 1.0, 1.0), ramp, _ShadowStrength);

    // Shadow colour map, no keyword (_ShadowColorMapOn is set when one is assigned). As Poiyomi: the map's alpha blends
    // its colour in over white, then the shadow colour multiplies it.
    half3 shadowColor = _ShadowColor.rgb;
    float2 uvDx = ddx(uv), uvDy = ddy(uv);
    UNITY_BRANCH if (_ShadowColorMapOn > 0.5)
    {
        half4 shadowMap = SAMPLE_TEXTURE2D_GRAD(_ShadowColorTex, sampler_BaseMap, uv, uvDx, uvDy);
        shadowColor *= lerp(half3(1.0, 1.0, 1.0), shadowMap.rgb, shadowMap.a);
    }
    #if defined(LIGHTMAP_ON)
        half3 lighting = BSBakedLight(input.lightmapUV, normalWS, direct * lerp(shadowColor, half3(1.0, 1.0, 1.0), ramp));
    #else
        half3 lighting = lerp(lit * shadowColor, lit, ramp);
    #endif
    lighting += input.addLights;
    #if BS_ADDITIONAL_LIGHTS_PER_PIXEL
        lighting += BSAdditionalLightsPixel(input.positionCS, input.positionWS, normalWS, BS_TOON_WRAP);
    #endif
    lighting = min(max(lighting, _LightingMinLightBrightness), _LightingCap);

    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    half3 albedo = base.rgb;
    half3 emission = half3(0.0, 0.0, 0.0);

    // Matcap, blended into the base colour before lighting.
    UNITY_BRANCH if (_MatcapEnable > 0.5)
    {
        float2 matcapUV = BSMatcapUV(normalWS, viewDirWS, _MatcapBorder);
        half3 matcap = SAMPLE_TEXTURE2D_LOD(_Matcap, sampler_Matcap, matcapUV, 0).rgb * _MatcapColor.rgb * _MatcapIntensity;
        half mask = SAMPLE_TEXTURE2D_LOD(_MatcapMask, sampler_MatcapMask, uv, 0).r * _MatcapColor.a;
        albedo = lerp(albedo, matcap, _MatcapReplace * mask);
        albedo *= lerp(half3(1.0, 1.0, 1.0), matcap, _MatcapMultiply * mask);
        albedo += matcap * (_MatcapAdd * mask);
    }

    // Rim light: added to the base colour (lit), plus _RimStrength of it as emission.
    half viewDotNormal = abs(dot(viewDirWS, normalWS));
    half fwViewDotNormal = half(fwidth(viewDotNormal));
    UNITY_BRANCH if (_EnableRimLighting > 0.5)
    {
        half shaped = pow(max(viewDotNormal, half(0.0001)), _RimPower);
        half rimWidth = lerp(half(-0.05), half(1.0), _RimWidth);
        half borderMin = saturate(rimWidth - _RimBlur);
        half range = rimWidth - borderMin;
        half rim = rimWidth <= half(0.0) ? half(0.0) : half(1.0) - saturate((shaped - borderMin) / max(range + min(fwViewDotNormal, range), half(0.0001)));
        half3 rimColor = _RimLightColor.rgb * (rim * _RimLightColor.a);
        albedo += rimColor * _RimBrightness;
        emission += rimColor * _RimStrength;
    }
#endif

    half3 color = albedo * lighting;

#if !defined(BS_TOON_LITE)
    // Toon highlight: a hard-edged spot from the main light, hidden in shadow.
    UNITY_BRANCH if (_SpecularStrength > 0.0)
    {
        half ndh = saturate(dot(normalWS, SafeNormalize(lightDirection + viewDirWS)));
        half threshold = half(1.0) - _SpecularSize * _SpecularSize;
        half spot = smoothstep(threshold - _SpecularBlur * half(0.5), threshold + _SpecularBlur * half(0.5) + half(0.0001), ndh);
        color += _SpecularColor.rgb * highlightColor * (spot * _SpecularStrength * Luminance(ramp));
    }
    color += emission;
#endif

#if defined(_EMISSION)
    color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _EmissionColor.rgb;
#endif

    return BSOutput(color, alpha, input.ambient.a);
}

// ---------------------------------------------------------------------------------------------------------------------
// Outline (Toon Outline only): an inverse hull, pushed out along the normal in object space by _LineWidth centimetres
// (Poiyomi's units) times _OutlineMask (R). Lit by the main light and ambient without shading. On a renderer with a
// complete bake (BSMobileCore.hlsl) it is lit by the lightmap instead, and by nothing realtime.
#if defined(BS_TOON_OUTLINE)

struct BSOutlineVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    half4 light       : TEXCOORD1; // rgb: light, a: fog factor
#if defined(LIGHTMAP_ON)
    float2 lightmapUV : TEXCOORD2;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

BSOutlineVaryings BSOutlineVertex(BSToonAttributes input)
{
    BSOutlineVaryings output = (BSOutlineVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    half widthMask = SAMPLE_TEXTURE2D_LOD(_OutlineMask, sampler_OutlineMask, output.uv, 0).r;
    float3 positionOS = input.positionOS.xyz + SafeNormalize(input.normalOS) * (_LineWidth * 0.01 * widthMask);
    float3 positionWS = TransformObjectToWorld(positionOS);
    output.positionCS = TransformWorldToHClip(positionWS);

    half3 normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
    Light mainLight = GetMainLight();
    half3 light = min(BSMainLightColor(mainLight) + BSAmbient(positionWS, normalWS), half3(1.0, 1.0, 1.0));
    output.light = half4(max(light, _LightingMinLightBrightness), ComputeFogFactor(output.positionCS.z));
#if defined(LIGHTMAP_ON)
    output.lightmapUV = BSLightmapUV(input.texcoord1);
#endif
    return output;
}

half4 BSOutlineFragment(BSOutlineVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    half alpha = _LineColor.a;
#if defined(_ALPHATEST_ON)
    alpha = BSAlphaTest(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a);
#endif
    half3 light = input.light.rgb;
#if defined(LIGHTMAP_ON)
    // A complete bake holds all of the light. A Unity bake leaves the outline as it was.
    UNITY_BRANCH if (BSBakedLightIsComplete())
        light = max(min(BSCompleteBakedLight(input.lightmapUV), half3(1.0, 1.0, 1.0)), _LightingMinLightBrightness);
#endif
    return BSOutput(_LineColor.rgb * light, alpha, input.light.a);
}

#endif // BS_TOON_OUTLINE

#endif // BS_MOBILE_TOON_FORWARD_INCLUDED
