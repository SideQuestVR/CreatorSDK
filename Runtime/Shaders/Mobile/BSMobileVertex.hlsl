// Vertex-stage extras shared by the BS/Mobile forward and depth passes, so a surface and its shadow and depth move
// together. A shader switches each on with a define in its HLSLINCLUDE, after the UnityPerMaterial CBUFFER:
//
//   BS_UV_SCROLL  _ScrollSpeed.xy scrolls the base map, in UV units a second (Unlit, Diffuse)
//   BS_WIND       _WindStrength, _WindSpeed and _WindMask sway the vertices (Unlit, Diffuse, Standard Lit, Toon Lit)
//
// Without the defines the functions here do what the passes did before.
#ifndef BS_MOBILE_VERTEX_INCLUDED
#define BS_MOBILE_VERTEX_INCLUDED

// The base map's UV: tiling and offset, then the scroll. The scroll is wrapped to one tile so the UV stays small and
// the texture stays sharp however long the app has run.
float2 BSBaseUV(float2 texcoord)
{
    float2 uv = TRANSFORM_TEX(texcoord, _BaseMap);
#if defined(BS_UV_SCROLL)
    uv += frac(_ScrollSpeed.xy * _Time.y);
#endif
    return uv;
}

#if defined(BS_WIND)

// How much of the sway a vertex takes, 0 to 1, by _WindMask:
// 0 whole mesh, 1 vertex colour red, 2 vertex colour alpha, 3 UV1 Y, 4 UV2 Y.
half BSWindWeight(half4 color, float2 uv0, float2 uv1)
{
    half weight = half(1.0);
    if (_WindMask > 3.5)
        weight = half(uv1.y);
    else if (_WindMask > 2.5)
        weight = half(uv0.y);
    else if (_WindMask > 1.5)
        weight = color.a;
    else if (_WindMask > 0.5)
        weight = color.r;
    return saturate(weight);
}

// Wind sway: a horizontal push in world space of up to _WindStrength metres, two sines of different speed. The phase
// comes from the world position, so the sway travels across the world like gusts and neighbouring trees don't move
// in step. Skipped when _WindStrength is 0.
float3 BSWind(float3 positionWS, half4 color, float2 uv0, float2 uv1)
{
    UNITY_BRANCH if (_WindStrength > 0.0)
    {
        float time = _Time.y * _WindSpeed;
        float slow = time + dot(positionWS.xz, float2(0.31, 0.17));
        float fast = time * 2.3 + dot(positionWS.xz, float2(-0.9, 1.3));
        float2 sway = float2(sin(slow) + 0.35 * sin(fast), 0.6 * sin(slow * 0.7 + 1.3) + 0.35 * cos(fast));
        // 0.74: the widest the two sines reach is 1.35.
        positionWS.xz += sway * (0.74 * _WindStrength * BSWindWeight(color, uv0, uv1));
    }
    return positionWS;
}

#endif // BS_WIND

#endif // BS_MOBILE_VERTEX_INCLUDED
