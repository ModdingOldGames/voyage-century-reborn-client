#ifndef VCO_SKY_SAMPLING_INCLUDED
#define VCO_SKY_SAMPLING_INCLUDED

TEXTURE2D(_VcoSkySide); SAMPLER(sampler_VcoSkySide);
TEXTURE2D(_VcoSkyUp); SAMPLER(sampler_VcoSkyUp);
TEXTURE2D(_VcoSkySide2); TEXTURE2D(_VcoSkyUp2);
float _VcoSkyBlend, _VcoSkySet;
float4 _VcoSkyTint, _VcoSkyFog;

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
    return c;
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
    return c;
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
    return lerp(_VcoSkyFog.rgb, colour * _VcoSkyTint.rgb, saturate(height / 0.12));
}

#endif
