#ifndef VCO_FADE_INCLUDED
#define VCO_FADE_INCLUDED
// Camera occluder fade (CameraRig.CameraPatches.SetFade): fragments inside a tube from the camera (_VcoFadeA.xyz, w = on)
// to the player's chest (_VcoFadeB.xyz, w = radius at the player's end) are dithered out with a 4x4 ordered pattern, so
// posts, lamp posts and trees between the camera and the player do not hide him. The tube starts 0.5 m in front
// of the camera and ends 0.6 m before the target; it widens from 0.6 m. The player himself (a 0.7 m cylinder over
// _VcoFadeC.xyz, his feet) is never faded. Anything above the camera's feet closer than 1 m to the lens fades too (a column
// right in front of the camera).
float4 _VcoFadeA;
float4 _VcoFadeB;
float4 _VcoFadeC;
void VcoDissolveClip(float2 pixel, float amount);
void VcoFadeClip(float3 world, float2 pixel, float modelFade)
{
    if (_VcoFadeA.w < 0.5) return;
    // Every surface of an actor must discard exactly the same pixels, including its back faces.
    // Only baked scenery (-1) is faded by fragment position.
    if (modelFade >= 0.0)
    {
        VcoDissolveClip(pixel, modelFade);
        return;
    }
    float2 feet = world.xz - _VcoFadeC.xz;
    float up = world.y - _VcoFadeC.y;
    if (dot(feet, feet) < _VcoFadeC.w * _VcoFadeC.w && up > -0.3 && up < 2.4) return;
    float3 ab = _VcoFadeB.xyz - _VcoFadeA.xyz;
    float len = length(ab);
    float f = 0.0;
    // near the lens
    float lens = length(world - _VcoFadeA.xyz);
    if (world.y > _VcoFadeA.y - 0.3) f = saturate((1.0 - lens) / 0.4);
    if (len > 1.2)
    {
        float3 dir = ab / len;
        float t = dot(world - _VcoFadeA.xyz, dir);
        // (not the ground under the tube: nothing below both ends occludes the line of sight)
        if (t > 0.3 && t < len - 0.6 && world.y > min(_VcoFadeA.y, _VcoFadeB.y) - 0.35)
        {
            float r = lerp(0.6, _VcoFadeB.w, saturate(t / len));
            float dist = length(world - (_VcoFadeA.xyz + dir * t));
            f = max(f, saturate((r - dist) / (r * 0.35)));
        }
    }
    if (f <= 0.0) return;
    VcoDissolveClip(pixel, f * 0.75);
}
// Per-object dissolve (a corpse being removed, EntityView): the same 4x4 ordered dither, amount 0 = drawn .. 1 = gone.
void VcoDissolveClip(float2 pixel, float amount)
{
    if (amount <= 0.0) return;
    uint2 p = (uint2)pixel & 3;
    static const float bayerD[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    clip((bayerD[p.y * 4 + p.x] + 0.5) / 16.0 - amount);
}
#endif
