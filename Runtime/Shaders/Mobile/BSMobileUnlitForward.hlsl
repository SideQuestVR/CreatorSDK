// Forward pass for BS/Mobile/Unlit, BS/Mobile/Stereo and the BS/Mobile/Particles shaders: base map x colour x vertex
// colour, fog, no light.
//
//   BS_VERTEX_COLOR_TOGGLE  _VertexColor blends the vertex colour in (Unlit). Without it the vertex colour is always
//                           used (particles take their colour from it).
//   BS_ALPHA_ONLY_TOGGLE    _AlphaOnly reads the texture's colour as white: for alpha-only textures such as
//                           TextMeshPro font atlases (Alpha8), whose colour channels read black (Unlit).
//   BS_FIXED_RENDER_MODE    the particle shaders' fixed blend (see BSMobileCore.hlsl).
//   BS_STEREO_UV            each eye samples its own half of the base map, through the shader's BSStereoUV and
//                           BSStereoClamp (Stereo).
//   BS_UV_SCROLL, BS_WIND   defined in the shader's HLSLINCLUDE (Unlit): see BSMobileVertex.hlsl.
#ifndef BS_MOBILE_UNLIT_FORWARD_INCLUDED
#define BS_MOBILE_UNLIT_FORWARD_INCLUDED

#include "BSMobileCore.hlsl"

struct BSUnlitAttributes
{
    float4 positionOS : POSITION;
    float2 texcoord   : TEXCOORD0;
#if defined(BS_WIND)
    float2 texcoord1  : TEXCOORD1; // UV2 for the wind mask
#endif
    half4 color       : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BSUnlitVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    half fogFactor    : TEXCOORD1;
    half4 color       : COLOR;
#if defined(BS_STEREO_UV)
    nointerpolation float4 stereoBounds : TEXCOORD2;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

BSUnlitVaryings BSUnlitVertex(BSUnlitAttributes input)
{
    BSUnlitVaryings output = (BSUnlitVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

#if defined(BS_WIND)
    output.positionCS = TransformWorldToHClip(BSWind(TransformObjectToWorld(input.positionOS.xyz), input.color, input.texcoord, input.texcoord1));
#else
    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
#endif
    output.uv = BSBaseUV(input.texcoord);
#if defined(BS_STEREO_UV)
    output.uv = BSStereoUV(output.uv, output.stereoBounds);
#endif
#if defined(BS_VERTEX_COLOR_TOGGLE)
    output.color = lerp(half4(1.0, 1.0, 1.0, 1.0), input.color, _VertexColor) * _BaseColor;
#else
    output.color = input.color * _BaseColor;
#endif
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
    return output;
}

half4 BSUnlitFragment(BSUnlitVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

#if defined(BS_STEREO_UV)
    float2 uv = BSStereoClamp(input.uv, input.stereoBounds);
#else
    float2 uv = input.uv;
#endif
    half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
#if defined(BS_ALPHA_ONLY_TOGGLE)
    texel.rgb = lerp(texel.rgb, half3(1.0, 1.0, 1.0), _AlphaOnly);
#endif
    half4 color = texel * input.color;
    half alpha = BSAlphaTest(color.a);
    return BSOutput(color.rgb, alpha, input.fogFactor);
}

#endif // BS_MOBILE_UNLIT_FORWARD_INCLUDED
