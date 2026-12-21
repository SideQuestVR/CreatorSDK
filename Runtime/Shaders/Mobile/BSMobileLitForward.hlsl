// Forward pass for the Lambert / Blinn-Phong BS/Mobile shaders: Standard Lit, Diffuse, Bumped Diffuse, Bumped Specular,
// Parallax and MatCap Lit. Each shader picks its features with defines before including this file:
//
//   BS_NORMALMAP_ALWAYS  the normal map is always read (Bumped Diffuse, Bumped Specular, Parallax)
//   BS_SPECULAR          Blinn-Phong highlight from the main light (_SpecColor, _Smoothness)
//   BS_GLOSS_FROM_ALPHA  _GlossFromBaseAlpha: the base map's alpha masks the highlight
//   BS_PARALLAX          one-sample offset parallax from _ParallaxMap (G) and _Parallax
//   BS_VERTEX_COLOR      _VertexColor: blend of the mesh's vertex colour into the base colour
//   BS_MATCAP            _Matcap added to, or multiplied into, the base colour before lighting
//
// _NORMALMAP and _EMISSION are material keywords where the shader declares them. LIGHTMAP_ON reads the renderer's
// baked lightmap per pixel in place of the probe ambient; on a complete bake (BSMobileCore.hlsl) the lightmap is all
// of the diffuse light and the highlight is the baked sun's.
// BS_UV_SCROLL and BS_WIND, defined in the shader's HLSLINCLUDE, are in BSMobileVertex.hlsl.
#ifndef BS_MOBILE_LIT_FORWARD_INCLUDED
#define BS_MOBILE_LIT_FORWARD_INCLUDED

#include "BSMobileCore.hlsl"
#if defined(BS_PARALLAX)
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ParallaxMapping.hlsl"
#endif

#if defined(_NORMALMAP) || defined(BS_NORMALMAP_ALWAYS)
    #define BS_USE_NORMALMAP 1
#endif

#if defined(BS_SPECULAR) || defined(BS_MATCAP) || BS_ADDITIONAL_LIGHTS_PER_PIXEL
    #define BS_NEEDS_POSITION_WS 1
#endif

struct BSLitAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
#if defined(BS_USE_NORMALMAP)
    float4 tangentOS  : TANGENT;
#endif
    float2 texcoord   : TEXCOORD0;
#if defined(LIGHTMAP_ON) || defined(BS_WIND)
    float2 texcoord1  : TEXCOORD1; // lightmap UV; UV2 for the wind mask
#endif
#if defined(BS_VERTEX_COLOR) || defined(BS_WIND)
    half4 color       : COLOR;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BSLitVaryings
{
    float4 positionCS  : SV_POSITION;
    float2 uv          : TEXCOORD0;
    half3 normalWS     : TEXCOORD1;
    half4 vertexLight  : TEXCOORD2; // rgb: ambient + additional lights, a: fog factor
#if defined(BS_USE_NORMALMAP)
    half4 tangentWS    : TEXCOORD3; // w: bitangent sign
#endif
#if defined(BS_NEEDS_POSITION_WS)
    float3 positionWS  : TEXCOORD4;
#endif
#if defined(BS_PARALLAX)
    half3 viewDirTS    : TEXCOORD5;
#endif
#if defined(LIGHTMAP_ON)
    float2 lightmapUV  : TEXCOORD6;
#endif
#if defined(BS_VERTEX_COLOR)
    half4 color        : COLOR;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

BSLitVaryings BSLitVertex(BSLitAttributes input)
{
    BSLitVaryings output = (BSLitVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
#if defined(BS_WIND)
    positionWS = BSWind(positionWS, input.color, input.texcoord, input.texcoord1);
#endif
    output.positionCS = TransformWorldToHClip(positionWS);
    output.uv = BSBaseUV(input.texcoord);

    half3 normalWS = half3(TransformObjectToWorldNormal(input.normalOS));
    output.normalWS = normalWS;

#if defined(BS_USE_NORMALMAP)
    output.tangentWS = BSTangentWS(input.tangentOS);
#endif
#if defined(BS_NEEDS_POSITION_WS)
    output.positionWS = positionWS;
#endif
#if defined(BS_PARALLAX)
    output.viewDirTS = GetViewDirectionTangentSpace(output.tangentWS, normalWS, GetWorldSpaceNormalizeViewDir(positionWS));
#endif
#if defined(BS_VERTEX_COLOR)
    output.color = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color, _VertexColor);
#endif

#if defined(LIGHTMAP_ON)
    // The baked lightmap is the ambient, read per pixel.
    output.lightmapUV = BSLightmapUV(input.texcoord1);
    half3 light = BSAdditionalLightsVertex(positionWS, normalWS, 0.0);
#else
    half3 light = BSAmbient(positionWS, normalWS) + BSAdditionalLightsVertex(positionWS, normalWS, 0.0);
#endif
    output.vertexLight = half4(light, ComputeFogFactor(output.positionCS.z));
    return output;
}

half4 BSLitFragment(BSLitVaryings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    float2 uv = input.uv;
#if defined(BS_PARALLAX)
    uv += ParallaxMapping(TEXTURE2D_ARGS(_ParallaxMap, sampler_ParallaxMap), input.viewDirTS, _Parallax, uv);
#endif

    half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
#if defined(BS_VERTEX_COLOR)
    base *= input.color;
#endif
    half alpha = BSAlphaTest(base.a);

#if defined(BS_USE_NORMALMAP)
    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
    half3 normalWS = BSNormalFromMap(normalTS, input.normalWS, input.tangentWS);
#else
    half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
#endif
    normalWS = BSFaceNormal(normalWS, facing);

#if defined(BS_NEEDS_POSITION_WS)
    half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
#endif

    half3 albedo = base.rgb;
#if defined(BS_MATCAP)
    half3 matcap = SAMPLE_TEXTURE2D(_Matcap, sampler_Matcap, BSMatcapUV(normalWS, viewDirWS, _MatcapBorder)).rgb * _MatcapColor.rgb;
    // _MatcapMode 0: add to the base colour, 1: multiply it.
    albedo = _MatcapMode > 0.5 ? albedo * lerp(half3(1.0, 1.0, 1.0), matcap, _MatcapColor.a) : albedo + matcap * _MatcapColor.a;
#endif

    Light mainLight = GetMainLight();
    half3 mainColor = BSMainLightColor(mainLight);
    half3 diffuseLight = mainColor * saturate(dot(normalWS, mainLight.direction)) + input.vertexLight.rgb;
#if defined(LIGHTMAP_ON)
    // A Unity bake's lightmap is added to the realtime light. A complete bake's lightmap is all of the light.
    diffuseLight = BSBakedLight(input.lightmapUV, normalWS, diffuseLight);
#endif
#if BS_ADDITIONAL_LIGHTS_PER_PIXEL
    diffuseLight += BSAdditionalLightsPixel(input.positionCS, input.positionWS, normalWS, 0.0);
#endif
    half3 color = albedo * diffuseLight;

#if defined(BS_SPECULAR)
    half3 highlightDirection = mainLight.direction;
    half3 highlightColor = mainColor;
    #if defined(LIGHTMAP_ON)
        // On a complete bake the highlight is the baked sun's.
        BSBakedSunHighlight(input.lightmapUV, highlightDirection, highlightColor);
    #endif
    float3 halfDir = SafeNormalize(float3(highlightDirection) + float3(viewDirWS));
    half ndh = half(saturate(dot(float3(normalWS), halfDir)));
    half shininess = exp2(half(10.0) * _Smoothness + half(1.0));
    half gloss = half(1.0);
    #if defined(BS_GLOSS_FROM_ALPHA)
        gloss = lerp(half(1.0), base.a, _GlossFromBaseAlpha);
    #endif
    color += _SpecColor.rgb * highlightColor * (half(pow(float(ndh), float(shininess))) * gloss);
#endif

#if defined(_EMISSION)
    color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * _EmissionColor.rgb;
#endif

    return BSOutput(color, alpha, input.vertexLight.a);
}

#endif // BS_MOBILE_LIT_FORWARD_INCLUDED
