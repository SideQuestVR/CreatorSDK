// Meta pass for the BS/Mobile shaders that read baked lightmaps (the ten lit ones): it gives Unity's lightmapper the
// surface's colour (base map x base colour x vertex colour when ticked) and, where the shader has _EMISSION, its
// emission. Only a bake in the Unity editor runs it: nothing in the app draws it.
//
// Needs _BaseMap, _BaseColor and _VertexColor from the shader's HLSLINCLUDE, and _EmissionMap and _EmissionColor
// where the pass declares _EMISSION.
#ifndef BS_MOBILE_META_PASS_INCLUDED
#define BS_MOBILE_META_PASS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"

struct BSMetaAttributes
{
    float4 positionOS : POSITION;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    half4 color       : COLOR;
};

struct BSMetaVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    half4 color       : COLOR;
#ifdef EDITOR_VISUALIZATION
    float2 VizUV      : TEXCOORD1;
    float4 LightCoord : TEXCOORD2;
#endif
};

BSMetaVaryings BSMetaVertex(BSMetaAttributes input)
{
    BSMetaVaryings output = (BSMetaVaryings)0;
    output.positionCS = UnityMetaVertexPosition(input.positionOS.xyz, input.uv1, input.uv2);
    output.uv = TRANSFORM_TEX(input.uv0, _BaseMap);
    output.color = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color, _VertexColor);
#ifdef EDITOR_VISUALIZATION
    UnityEditorVizData(input.positionOS.xyz, input.uv0, input.uv1, input.uv2, output.VizUV, output.LightCoord);
#endif
    return output;
}

half4 BSMetaFragment(BSMetaVaryings input) : SV_Target
{
    MetaInput metaInput = (MetaInput)0;
    metaInput.Albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb * input.color.rgb;
#if defined(_EMISSION)
    metaInput.Emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
#endif
#ifdef EDITOR_VISUALIZATION
    metaInput.VizUV = input.VizUV;
    metaInput.LightCoord = input.LightCoord;
#endif
    return UnityMetaFragment(metaInput);
}

#endif // BS_MOBILE_META_PASS_INCLUDED
