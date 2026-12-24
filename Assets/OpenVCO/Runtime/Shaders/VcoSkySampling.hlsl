#ifndef VCO_SKY_SAMPLING_INCLUDED
#define VCO_SKY_SAMPLING_INCLUDED

TEXTURE2D(_VcoSkySide); SAMPLER(sampler_VcoSkySide);
TEXTURE2D(_VcoSkyUp); SAMPLER(sampler_VcoSkyUp);
TEXTURE2D(_VcoSkySide2); TEXTURE2D(_VcoSkyUp2);
float _VcoSkyBlend, _VcoSkySet;
float4 _VcoSkyTint, _VcoSkyFog;
// city weather: the overcast sky (by day and by night) drawn over the hour's, and how far the mist climbs up the sky
TEXTURE2D(_VcoSkySide3); TEXTURE2D(_VcoSkyUp3); TEXTURE2D(_VcoSkySide4); TEXTURE2D(_VcoSkyUp4);
float _VcoOvercast, _VcoOvercastNight, _VcoSkyMist;

float3 VcoOvercastSky(float3 c, TEXTURE2D_PARAM(byDay, smp), TEXTURE2D(byNight), float2 uv, float lod)
{
    if (_VcoOvercast < 0.001) return c;
    float l = max(lod, 0.0);
    float3 o = 0.0;
    if (_VcoOvercastNight < 0.999) o += SAMPLE_TEXTURE2D_LOD(byDay, smp, uv, l).rgb * (1.0 - _VcoOvercastNight);
    if (_VcoOvercastNight > 0.001) o += SAMPLE_TEXTURE2D_LOD(byNight, smp, uv, l).rgb * _VcoOvercastNight;
    return lerp(c, o, _VcoOvercast);
}

// Each side occupies one quarter of the atlas. Keep filtering inside its own panel.
float3 VcoSkySide(float face, float u, float height, float lod)
{
    float lo = 1.0 - (face + 1.0) * 0.25;
    float v = lerp(lo + 0.003, lo + 0.247, saturate((height + 0.08) / 1.08));
    float2 uv = float2(saturate(u), v);
    float3 c = lod < 0.0
        ? SAMPLE_TEXTURE2D(_VcoSkySide, sampler_VcoSkySide, uv).rgb
        : SAMPLE_TEXTURE2D_LOD(_VcoSkySide, sampler_VcoSkySide, uv, lod).rgb;
    if (_VcoSkyBlend > 0.001)
    {
        float3 next = lod < 0.0
            ? SAMPLE_TEXTURE2D(_VcoSkySide2, sampler_VcoSkySide, uv).rgb
            : SAMPLE_TEXTURE2D_LOD(_VcoSkySide2, sampler_VcoSkySide, uv, lod).rgb;
        c = lerp(c, next, _VcoSkyBlend);
    }
    return VcoOvercastSky(c, TEXTURE2D_ARGS(_VcoSkySide3, sampler_VcoSkySide), _VcoSkySide4, uv, lod);
}

float3 VcoSkyTop(float2 uv, float lod)
{
    float3 c = lod < 0.0
        ? SAMPLE_TEXTURE2D(_VcoSkyUp, sampler_VcoSkyUp, uv).rgb
        : SAMPLE_TEXTURE2D_LOD(_VcoSkyUp, sampler_VcoSkyUp, uv, lod).rgb;
    if (_VcoSkyBlend > 0.001)
    {
        float3 next = lod < 0.0
            ? SAMPLE_TEXTURE2D(_VcoSkyUp2, sampler_VcoSkyUp, uv).rgb
            : SAMPLE_TEXTURE2D_LOD(_VcoSkyUp2, sampler_VcoSkyUp, uv, lod).rgb;
        c = lerp(c, next, _VcoSkyBlend);
    }
    return VcoOvercastSky(c, TEXTURE2D_ARGS(_VcoSkyUp3, sampler_VcoSkyUp), _VcoSkyUp4, uv, lod);
}

// Sample by direction so neighbouring faces agree at their join. The source pictures have
// different colours and clouds at the edges, so cross-fade them over a small angular band.
float3 VcoSampleSky(float3 direction, float lod)
{
    if (_VcoSkySet < 0.5 || direction.y <= 0.0) return _VcoSkyFog.rgb;

    float ax = abs(direction.x), az = abs(direction.z);
    float horizontal = max(max(ax, az), 1e-4);
    float height = direction.y / horizontal;
    float zenith = smoothstep(0.82, 1.18, height);
    float3 colour = 0.0;
    if (zenith < 1.0)
    {
        float xWeight = smoothstep(-0.15, 0.15, (ax - az) / horizontal);
        float3 alongZ = 0.0, alongX = 0.0;
        if (xWeight < 1.0)
        {
            float scale = rcp(max(az, 1e-4));
            float u = direction.x * scale * (direction.z >= 0.0 ? 1.0 : -1.0);
            alongZ = VcoSkySide(direction.z >= 0.0 ? 0.0 : 2.0, 0.5 + 0.5 * u, direction.y * scale, lod);
        }
        if (xWeight > 0.0)
        {
            float scale = rcp(max(ax, 1e-4));
            float u = direction.z * scale * (direction.x >= 0.0 ? -1.0 : 1.0);
            alongX = VcoSkySide(direction.x >= 0.0 ? 1.0 : 3.0, 0.5 + 0.5 * u, direction.y * scale, lod);
        }
        colour = lerp(alongZ, alongX, xWeight);
    }
    if (zenith > 0.0)
    {
        float2 uv = saturate(0.5 + 0.5 * direction.xz / direction.y);
        colour = lerp(colour, VcoSkyTop(uv, lod), zenith);
    }
    return lerp(_VcoSkyFog.rgb, colour * _VcoSkyTint.rgb, saturate(height / lerp(0.12, 2.5, _VcoSkyMist)));
}

#endif
