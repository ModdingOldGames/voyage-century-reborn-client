// Shared by OpenVCO/OceanEnhanced, OpenVCO/SceneUnlit and OpenVCO/SeaMap: the enhanced water's globals (EnhancedWater.cs,
// Ocean.cs), the shore field (ShoreField: R = signed distance to the waterline, + over water, metres; G = surface height) and
// the swash timing shared by the breaker bands on the water and the swash film / wet band on the beach.
#ifndef VCO_WATER_INCLUDED
#define VCO_WATER_INCLUDED

TEXTURE2D(_VcoShoreTex); SAMPLER(sampler_VcoShoreTex);
TEXTURE2D(_VcoWaterDetail); SAMPLER(sampler_VcoWaterDetail);
TEXTURE2D(_VcoCaustics); SAMPLER(sampler_VcoCaustics);
TEXTURE2D(_VcoReflTex); SAMPLER(sampler_VcoReflTex);
float4 _VcoShoreRect;
float _VcoShoreOn, _VcoWaterQuality, _VcoSeaLevel, _VcoOceanTime, _VcoReflOn;
// xy = wind direction, z = wind 0..1, w = significant wave height (m)
float4 _VcoWindDir;
// swash: run-up height (m), period (s); water tint of the film (linear)
float _VcoSwashRunup, _VcoSwashPeriod, _VcoSwashReach;
float4 _VcoSwashTint;

// (signed distance to the waterline, surface height); far / unknown = open water
float2 VcoShore(float2 xz)
{
    float2 uv = (xz - _VcoShoreRect.xy) * _VcoShoreRect.zw;
    if (_VcoShoreOn < 0.5 || any(uv < 0.0) || any(uv > 1.0)) return float2(80.0, -60.0);
    return SAMPLE_TEXTURE2D_LOD(_VcoShoreTex, sampler_VcoShoreTex, uv, 0).rg;
}

// slow phase offset along the coast so the sets do not arrive everywhere at once
float VcoSwashOffset(float2 xz)
{
    return SAMPLE_TEXTURE2D_LOD(_VcoWaterDetail, sampler_VcoWaterDetail, xz * 0.0045, 0).b * 1.7
         + SAMPLE_TEXTURE2D_LOD(_VcoWaterDetail, sampler_VcoWaterDetail, xz * 0.017 + 0.3, 0).a * 0.35;
}

// swash cycle position 0..1 (0 = a bore reaches the waterline)
float VcoSwashPhase(float2 xz)
{
    return frac(_VcoOceanTime / max(_VcoSwashPeriod, 1.0) - VcoSwashOffset(xz));
}

// run-up height of the swash over the cycle: a quick surge, a long backwash
float VcoRunup(float s)
{
    float up = smoothstep(0.0, 0.28, s);
    float down = 1.0 - smoothstep(0.28, 0.95, s);
    return up * down;
}


// ---- detail slopes without a visible tile period ----
// The procedural detail map (WaterTextures) repeats every 1 uv. Two axis-aligned layers (0.55 / 1.4 on the world map,
// 0.043 / 0.117 in the scenes) lined their periods up into a diagonal grid in the sun glint. Here three layers at
// non-commensurate scales (1, 2.37, 0.413), each rotated and scrolled its own way, are mixed by two very slow noise fields
// (rougher and calmer patches, like gusts on the water), so the sum is quasi-periodic and shows no repeat at any height.
float2 VcoRot(float2 p, float a) { float s, c; sincos(a, s, c); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }

struct VcoDetail
{
    float2 slope;   // world-space slope (x, z), RMS about 1.1 x the texture's
    float macro;    // 0 calm .. 1 rough patch (slow noise)
    float4 d1, d2;  // the main and the fine layer (B height, A second noise: foam break-up, surf phase)
};

// p: world xz; scale: uv per unit of the main layer; drift: its scroll speed (uv / s); wd: wind direction
VcoDetail VcoDetailSlopes(float2 p, float scale, float drift, float t, float2 wd)
{
    VcoDetail o;
    float2 perp = float2(-wd.y, wd.x);
    float m1 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, VcoRot(p, 0.61) * (scale * 0.067) + wd * (t * drift * 0.11)).b;
    float m2 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, VcoRot(p, -1.27) * (scale * 0.0291) + 0.37).a;
    o.macro = saturate((m1 * 0.6 + m2 * 0.4 - 0.5) * 2.5 + 0.5);
    const float a1 = 0.31, a2 = -0.94, a3 = 2.03;
    o.d1 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, VcoRot(p, a1) * scale + wd * (t * drift));
    o.d2 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, VcoRot(p, a2) * (scale * 2.37) + perp * (t * drift * 1.6) + 0.41);
    float4 d3 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, VcoRot(p, a3) * (scale * 0.413) - perp * (t * drift * 0.45) + 0.73);
    // the layers are rotated: their slopes are turned back into world axes
    float2 s1 = VcoRot(o.d1.rg - 0.5, -a1), s2 = VcoRot(o.d2.rg - 0.5, -a2), s3 = VcoRot(d3.rg - 0.5, -a3);
    o.slope = s1 * lerp(0.6, 1.0, o.macro) + s2 * lerp(0.75, 0.4, o.macro) + s3 * lerp(0.3, 0.65, m2);
    return o;
}

#endif
