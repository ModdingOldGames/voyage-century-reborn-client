// Additive blending as the 0.70 client's Direct3D 8 renderer did it: in gamma space. The original adds the texel's stored
// (sRGB) value to the stored value on screen, frame buffer = min(1, screen + texel x alpha); our linear-space frame buffer
// would add the two after decoding, so a mid-grey stroke on bright sand gives a faint tint instead of the original's near
// white. The pass keeps Blend One One and outputs the linear increment that turns the colour behind (the camera's opaque
// texture, URP asset "Opaque Texture" on) into the gamma-space sum. Overlapping additive layers each add their own
// increment against the opaque scene [approx: transparent surfaces behind them, e.g. other effects, are not part of the
// estimate]. The global _VcoLinearAdd = 1 switches back to a plain linear add (comparison captures).
#ifndef VCO_GAMMA_ADD_INCLUDED
#define VCO_GAMMA_ADD_INCLUDED
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

float _VcoLinearAdd;

// colour: the source colour (linear, as sampled from an sRGB texture and tinted), alpha: its blend factor,
// positionCS: SV_POSITION of the fragment. Returns the value to add with Blend One One.
half3 VcoGammaAdd(half3 colour, half alpha, float4 positionCS)
{
    colour = max(colour, 0);
    if (_VcoLinearAdd > 0.5) return colour * alpha;
    float2 uv = GetNormalizedScreenSpaceUV(positionCS);
    half3 behind = max(SampleSceneColor(uv), 0);
    half3 sum = saturate(LinearToSRGB(behind) + LinearToSRGB(colour) * alpha);
    return max(SRGBToLinear(sum) - behind, 0);
}
#endif
