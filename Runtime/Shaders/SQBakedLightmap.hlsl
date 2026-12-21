#ifndef SQ_BAKED_LIGHTMAP_INCLUDED
#define SQ_BAKED_LIGHTMAP_INCLUDED

// Lightmaps written at runtime by the light baker in com.sidequest.lighting (Runtime/Bake).
// Include after URP's Core.hlsl. Call these only under LIGHTMAP_ON.
//
// A runtime bake holds ALL the light of a surface: sun, sky, lamps, bounces and ambient occlusion.
// A creator's Unity bake (BSBakedLighting) usually holds indirect light only. Both can be on screen
// in one world, so "is this lightmap complete" is asked per renderer, never from a global:
//
//     float2 lightmapUV = uv1 * unity_LightmapST.xy + unity_LightmapST.zw;
//     if (SQBakedLightIsComplete())
//         light = SQSampleBakedLightmap(lightmapUV);      // no realtime sun, lamps or probe ambient on top
//     else
//         ... URP SampleLightmap(lightmapUV, normalWS) plus the realtime lights, as before
//
// The flag is bit 31 of the renderer's shader user value (MeshRenderer.SetShaderUserValue, Unity 6.3),
// which Unity passes per draw and the SRP Batcher keeps. Shaders must go through the function, so the
// carrier can change in this file alone.

// x: 1 while a runtime bake is applied in this world (information only)
// y: 1 when unity_ShadowMask.r holds the sun's visibility for runtime-baked renderers
// z: runtime atlas size in texels, w: 1 / that size
float4 _SQ_BakedLight;

#define SQ_BAKED_COMPLETE_BIT 0x80000000u

bool SQBakedLightIsComplete()
{
	return (unity_RendererUserValue & SQ_BAKED_COMPLETE_BIT) != 0u;
}

// Runtime atlases have no mip levels, so level 0 is the whole texture. Asking for it by name (instead
// of letting the sampler pick from screen derivatives) lets the reads stay inside a branch: with a plain
// sample the compiler must take every tap on every lightmapped pixel, whichever way the branch goes.
half4 SQBakedLightmapTap(float2 uv)
{
	return SAMPLE_TEXTURE2D_LOD(unity_Lightmap, samplerunity_Lightmap, uv, 0);
}

// Cubic B-spline from four bilinear taps: removes the diamond pattern of bilinear magnification on
// low-resolution lightmaps. Needs two texels of padding around every chart, which the baker keeps.
half4 SQBakedLightmapBicubic(float2 uv, float size, float invSize)
{
	float2 st = uv * size - 0.5;
	float2 f = frac(st);
	float2 i = st - f;
	float2 w0 = (1.0 / 6.0) * (f * (f * (-f + 3.0) - 3.0) + 1.0);
	float2 w1 = (1.0 / 6.0) * (f * f * (3.0 * f - 6.0) + 4.0);
	float2 w2 = (1.0 / 6.0) * (f * (f * (-3.0 * f + 3.0) + 3.0) + 1.0);
	float2 w3 = (1.0 / 6.0) * (f * f * f);
	float2 g0 = w0 + w1;
	float2 g1 = w2 + w3;
	float2 h0 = (i - 0.5 + w1 / g0) * invSize;
	float2 h1 = (i + 1.5 + w3 / g1) * invSize;
	half4 a = SQBakedLightmapTap(float2(h0.x, h0.y));
	half4 b = SQBakedLightmapTap(float2(h1.x, h0.y));
	half4 c = SQBakedLightmapTap(float2(h0.x, h1.y));
	half4 d = SQBakedLightmapTap(float2(h1.x, h1.y));
	return g0.y * (g0.x * a + g1.x * b) + g1.y * (g0.x * c + g1.x * d);
}

// Decoded, linear, complete light of a runtime bake. Multiply the surface colour by it.
half3 SQSampleBakedLightmap(float2 lightmapUV)
{
	half4 decodeInstructions = half4(LIGHTMAP_HDR_MULTIPLIER, LIGHTMAP_HDR_EXPONENT, 0.0h, 0.0h);
#if defined(SHADER_API_MOBILE) || defined(UNITY_LIGHTMAP_RGBM_ENCODING) || defined(UNITY_LIGHTMAP_DLDR_ENCODING)
	// Encoded texels must not be mixed by more than the sampler's own bilinear filter.
	half4 encoded = SQBakedLightmapTap(lightmapUV);
#else
	half4 encoded;
	if (_SQ_BakedLight.z > 0.5)
		encoded = SQBakedLightmapBicubic(lightmapUV, _SQ_BakedLight.z, _SQ_BakedLight.w);
	else
		encoded = SQBakedLightmapTap(lightmapUV);
#endif
	return DecodeLightmap(encoded, decodeInstructions);
}

// Share of the sun that reaches the texel (0 in shadow, 1 in full sun, soft in between), for a sun
// highlight on shiny shaders. 1 when the bake carries no mask.
half SQSampleBakedSunVisibility(float2 lightmapUV)
{
	if (_SQ_BakedLight.y < 0.5)
		return 1.0h;
	return SAMPLE_TEXTURE2D_LOD(unity_ShadowMask, samplerunity_ShadowMask, lightmapUV, 0).r;
}

#endif
