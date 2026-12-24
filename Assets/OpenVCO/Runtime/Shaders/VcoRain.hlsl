#ifndef VCO_RAIN_INCLUDED
#define VCO_RAIN_INCLUDED
// City weather on surfaces (World/Sky/CityWeatherFx.cs sets the globals): wet ground and puddles, rings of falling drops,
// and the map of the roofs that keeps all of it off covered places.
TEXTURE2D_FLOAT(_VcoRoofs);       // height of the top surface over every half metre; -1000 = none
float4 _VcoRoofRect;              // min x, min z, cells across, cells deep (0 = no map: open sky everywhere)
float4 _VcoRainState;             // x rain 0..1, y wet ground 0..1, z 1 = puddles and rings, w seconds (wrapped)
float4 _VcoWetSky;                // the sky as wet ground mirrors it; a clouds before the sun, 0 at night
TEXTURE2D(_VcoWetNoise); SAMPLER(sampler_VcoWetNoise);

float VcoRoofCell(int2 c)
{
    if (c.x < 0 || c.y < 0 || c.x >= (int)_VcoRoofRect.z || c.y >= (int)_VcoRoofRect.w) return -1000.0;
    return LOAD_TEXTURE2D_LOD(_VcoRoofs, c, 0).r;
}

float VcoRoofTop(float2 xz) { return VcoRoofCell((int2)floor((xz - _VcoRoofRect.xy) * 2.0)); }

// 1 under the open sky, 0 under a roof, soft over half a metre at the eaves
float VcoOpenSky(float3 world)
{
    if (_VcoRoofRect.z < 1.0) return 1.0;
    float2 p = (world.xz - _VcoRoofRect.xy) * 2.0 - 0.5;
    int2 c = (int2)floor(p);
    float2 f = p - floor(p);
    float4 top = float4(VcoRoofCell(c), VcoRoofCell(c + int2(1, 0)), VcoRoofCell(c + int2(0, 1)), VcoRoofCell(c + int2(1, 1)));
    float4 open = step(top, world.y + 1.4);
    return lerp(lerp(open.x, open.y, f.x), lerp(open.z, open.w, f.x), f.y);
}

float3 VcoRainHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yxz + 33.33);
    return frac((q.xxy + q.yzz) * q.zyx);
}

// slopes of the rings that drops draw on water and wet stone
float2 VcoRainRings(float2 p, float amount)
{
    float2 g = 0;
    for (int i = 0; i < 2; i++)
    {
        float2 q = p * (2.3 + 1.3 * i) + 17.3 * i;
        float2 cell = floor(q);
        float3 h = VcoRainHash(cell);
        float at = _VcoRainState.w * (1.3 + 0.5 * i) + h.z;
        float phase = frac(at), turn = fmod(floor(at), 61.0);
        float3 k = VcoRainHash(cell + turn * 3.7);
        float2 d = frac(q) - (0.3 + 0.4 * k.xy);
        float r = max(length(d), 1e-3);
        float x = (r - phase * 0.28) / 0.045;
        g += d / r * x * exp(-x * x) * (1.0 - phase) * step(k.z, amount);
    }
    return g;
}

// The town's light is baked with the sun: under clouds the sunlit patches lose their shine, the shade stays as it is
float3 VcoCloudShade(float3 c)
{
    return c * (1.0 - 0.35 * _VcoWetSky.a * smoothstep(0.12, 0.55, dot(c, float3(0.299, 0.587, 0.114))));
}

// Ground in and after the rain: darker, and mirroring the sky where the noise lets puddles stand
float3 VcoWetGround(float3 c, float3 world, float3 n)
{
    float wet = _VcoRainState.y;
    if (wet < 0.01 || n.y < 0.35) return c;
    float k = wet * smoothstep(0.35, 0.75, n.y) * VcoOpenSky(world);
    if (k < 0.01) return c;
    if (_VcoRainState.z < 0.5) return c * lerp(1.0, 0.74, k);
    float3 to = GetCameraPositionWS() - world;
    float dist = length(to);
    float3 view = to / max(dist, 1e-3);
    float lod = max(0.0, log2(dist / 14.0));
    float broad = SAMPLE_TEXTURE2D_LOD(_VcoWetNoise, sampler_VcoWetNoise, world.xz * 0.037, lod).r;
    float fine = SAMPLE_TEXTURE2D_LOD(_VcoWetNoise, sampler_VcoWetNoise, world.xz * 0.23, lod).g;
    float puddle = smoothstep(0.60, 0.72, broad * 0.8 + fine * 0.2 + (wet - 1.0) * 0.3) * smoothstep(0.955, 0.992, n.y) * k;
    float2 ring = 0;
    if (_VcoRainState.x > 0.02 && dist < 26.0) ring = VcoRainRings(world.xz, _VcoRainState.x * 0.9 + 0.1) * saturate(1.6 - dist / 16.0) * k;
    float3 m = normalize(n + float3(ring.x, 0, ring.y) * (0.12 + 0.55 * puddle));
    float ndv = saturate(dot(m, view));
    float mirror = 0.03 + 0.97 * pow(1.0 - ndv, 5.0);
    c *= lerp(1.0, lerp(0.74, 0.55, puddle), k);
    c = lerp(c, _VcoWetSky.rgb, saturate(mirror * lerp(0.35, 0.75, puddle) + 0.06 * puddle) * k);
    return c + _VcoWetSky.rgb * saturate(ring.x + ring.y) * (0.10 + 0.22 * puddle);
}
#endif
