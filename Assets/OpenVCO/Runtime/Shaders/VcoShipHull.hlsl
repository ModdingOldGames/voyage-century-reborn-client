// Ship-water interaction shared by OpenVCO/OceanEnhanced (displacement, attached foam) and OpenVCO/FoamField (persistent
// foam stamps). Ships come from ShipWakes: _VcoShipA = position xz, heading xz; _VcoShipB = wake speed, waterline length,
// waterline beam, stem offset along the heading (frontmost waterline point, not the bowsprit); _VcoShipC/D = half beams
// at 8 stations stern -> stem (ShipModel.ComputeWaterline). Everything is measured from the hull outline: the bow wave
// starts at the stem, foam hugs the sides and flares out along the Kelvin angle behind the bow, soft falloffs, no boxes.
#ifndef VCO_SHIP_HULL_INCLUDED
#define VCO_SHIP_HULL_INCLUDED
float4 _VcoShipA[8], _VcoShipB[8], _VcoShipC[8], _VcoShipD[8];
float _VcoShipCount, _VcoWakeAmp;
// the wake path of each ship (ShipWakes, 12 points a ship): x, z, path length from the stem, age / tau; and the speed
float4 _VcoTrail[96];
float _VcoTrailU[96];

// where a point lies relative to the path the ship's stem has sailed (world space, so the wake stays where it was made):
// x = path length back from the stem to the nearest path point, av = distance from the path, age (in tau), speed then
struct VcoTrail { float x; float av; float age; float u; float ok; };

VcoTrail VcoTrailAt(float2 p, int i)
{
    VcoTrail o; o.x = 0; o.av = 1e4; o.age = 10; o.u = 0; o.ok = 0;
    // the path covers at most ~4.4 hull lengths: nothing to find further away from the ship
    float reachT = 6.0 * _VcoShipB[i].y + 3.0 * _VcoShipB[i].z;
    if (dot(p - _VcoShipA[i].xy, p - _VcoShipA[i].xy) > reachT * reachT) return o;
    int b0 = i * 12;
    // the nearest segment first, then a soft blend of the segments about as near (no creases where the nearest segment
    // changes on the outside of a bend)
    float best = 1e9;
    float4 a = _VcoTrail[b0];
    int n = 0;
    for (int k = 1; k < 12; k++)
    {
        float4 b = _VcoTrail[b0 + k];
        if (b.z <= 0.0) break;
        float2 d = b.xy - a.xy;
        float t = saturate(dot(p - a.xy, d) / max(dot(d, d), 1e-6));
        float2 q = a.xy + d * t;
        best = min(best, dot(p - q, p - q));
        a = b; n = k;
    }
    if (n == 0) return o;
    float bestD = sqrt(best);
    float soft = 0.25 * _VcoShipB[i].y + 0.5;
    float wsum = 0.0, sx = 0.0, sav = 0.0, sage = 0.0, su = 0.0;
    a = _VcoTrail[b0];
    float ua = _VcoTrailU[b0];
    for (int k2 = 1; k2 <= n; k2++)
    {
        float4 b = _VcoTrail[b0 + k2];
        float ub = _VcoTrailU[b0 + k2];
        float2 d = b.xy - a.xy;
        float t = saturate(dot(p - a.xy, d) / max(dot(d, d), 1e-6));
        float2 q = a.xy + d * t;
        float dist = length(p - q);
        float w = exp(-(dist - bestD) / soft);
        wsum += w; sx += w * lerp(a.z, b.z, t); sav += w * dist; sage += w * lerp(a.w, b.w, t); su += w * lerp(ua, ub, t);
        a = b; ua = ub;
    }
    o.x = sx / wsum; o.av = sav / wsum; o.age = sage / wsum; o.u = su / wsum; o.ok = 1;
    return o;
}

struct VcoHull
{
    float x;    // distance behind the stem along the keel (negative ahead of it)
    float v;    // sideways (starboard +)
    float av;
    float U, L, B;
    float hb;   // half beam of the outline at x (stem / stern value beyond the ends)
    float d;    // distance outside the outline (negative inside)
};

float VcoHalfBeam(int i, float x, float L)
{
    float s = saturate(1.0 - x / L) * 7.0;
    int k = min((int)floor(s), 6);
    float f = s - k;
    float4 c = _VcoShipC[i], e = _VcoShipD[i];
    float h[8] = { c.x, c.y, c.z, c.w, e.x, e.y, e.z, e.w };
    float hb = lerp(h[k], h[k + 1], f);
    // the outline closes at the stem: the last station holds the widest point near it, taper over the front 6 %
    hb *= saturate(x / max(L * 0.06, 0.05)) * 0.85 + 0.15;
    return hb;
}

VcoHull VcoHullAt(float2 p, int i)
{
    VcoHull o;
    float4 a = _VcoShipA[i], b = _VcoShipB[i];
    o.U = b.x; o.L = max(b.y, 1.0); o.B = max(b.z, 0.5);
    float2 f = a.zw;
    float2 r = float2(f.y, -f.x);
    float2 dd = p - (a.xy + f * b.w);
    o.x = -dot(dd, f);
    o.v = dot(dd, r);
    o.av = abs(o.v);
    if (o.x < 0.0) { o.hb = 0.0; o.d = length(float2(o.x, o.av)); }
    else if (o.x > o.L) { o.hb = VcoHalfBeam(i, o.L, o.L); o.d = length(float2(o.x - o.L, max(o.av - o.hb, 0.0))); }
    else { o.hb = VcoHalfBeam(i, o.x, o.L); o.d = o.av - o.hb; }
    return o;
}

// foam attached to the hull this instant: white water at the stem, a band hugging the sides (strongest forward) and the
// bow wave crest that follows the hull and flares out at the Kelvin angle (19.5 deg) where the hull narrows behind it
float VcoHullFoamAttached(VcoHull h)
{
    float spd = saturate((h.U - 0.8) / 5.0), spdB = saturate((h.U - 1.5) / 5.0);
    float dOut = max(h.d, 0.0);
    float hug = exp(-dOut / (0.6 + 0.12 * h.B)) * smoothstep(-0.35, 0.0, h.d) * lerp(1.0, 0.45, saturate(h.x / h.L));
    if (h.x > h.L) hug = 0.0;
    float crest = max(h.hb, 0.354 * max(h.x, 0.0));
    float flare = exp(-pow((h.av - crest - 0.3) / (0.4 + 0.06 * max(h.x, 0.0)), 2.0)) * exp(-max(h.x, 0.0) / (1.1 * h.L))
                * smoothstep(-0.4 * h.B, 0.0, h.x) * smoothstep(-0.2, 0.2, h.d);
    float bow = exp(-dOut / (0.5 + 0.1 * h.B)) * (h.x < 0.0 ? 1.0 : exp(-h.x / (0.15 * h.L)));
    return max(max(hug * 0.9, flare * 0.85) * spd, bow * 1.1 * spdB);
}

// the trail the ship leaves: stern churn and the wake's cusp lines (persistent in the foam field)
float VcoHullFoamTrail(VcoHull h, VcoTrail tr, bool sourcesOnly)
{
    if (h.x <= 0.0 && tr.x <= 0.0) return 0.0;
    float spd = saturate((h.U - 0.8) / 5.0);
    float L = h.L;
    // the cusp lines follow the sailed path (a turn bends them), not the hull's heading
    float cx = tr.ok > 0.5 ? tr.x : h.x, cav = tr.ok > 0.5 ? tr.av : h.av;
    float alpha = cav / max(cx, 1e-3);
    float cusp = (1.0 - smoothstep(0.0, 0.05, abs(alpha - 0.33))) * smoothstep(L * 0.2, L, cx) * exp(-tr.age) * (1.0 - smoothstep(3.0 * L, 5.0 * L, cx));
    float churnW = max(h.hb, 0.3) * (1.0 + max(0.0, h.x - L) / (L * 1.2));
    float churn = h.x > L * 0.85 ? 1.0 - smoothstep(churnW * 0.6, churnW * 1.1, h.av) : 0.0;
    if (sourcesOnly)
    {
        cusp *= exp(-cx / (1.2 * L)) * (1.0 - smoothstep(2.0 * L, 3.0 * L, cx));
        churn *= 1.0 - smoothstep(1.1 * L, 1.5 * L, h.x);
    }
    else
    {
        cusp *= exp(-cx / (3.0 * L + 8.0 * h.U));
        churn *= exp(-h.x / (3.0 * L + 8.0 * h.U));
    }
    return (cusp * 0.5 + churn * 0.85) * spd;
}

// surface displacement: bow pressure ridge from the stem along the outline, side trough, Kelvin wake behind the stem
float VcoHullWave(VcoHull h, VcoTrail tr)
{
    float U = h.U, L = h.L, B = h.B;
    float reach = L * 8.0 + U * 25.0;
    bool trailFar = tr.ok < 0.5 || tr.x > 5.0 * L || tr.av > tr.x * 0.45 + B * 3.0;
    if ((h.x > reach || h.x < -B * 3.0 || h.av > max(h.x, 0.0) * 0.45 + B * 3.0) && trailFar) return 0.0;
    float A = min(0.03 * U * sqrt(B), 0.45) * _VcoWakeAmp;
    float dOut = max(h.d, 0.0);
    float bowW = h.x < 0.0 ? exp(-pow(h.x / (0.2 * B + 0.3), 2.0)) : exp(-h.x / (0.3 * L));
    float ridge = A * 1.3 * bowW * exp(-pow(dOut / (0.3 * B + 0.4), 2.0));
    float trough = (h.x > 0.0 && h.x < L) ? -A * 0.55 * sin(3.14159 * h.x / L) * exp(-pow(dOut / B, 2.0)) : 0.0;
    float y = ridge + trough;
    // Kelvin wake laid along the sailed path in world space: wavelength and height from the speed the ship had when it
    // passed there, fading with the age (exp(-age / tau)) and over 3..5 hull lengths of path
    if (tr.ok > 0.5 && tr.x > 0.0)
    {
        float Up = max(tr.u, 0.0);
        float Ap = min(0.03 * Up * sqrt(B), 0.45) * _VcoWakeAmp;
        float x = tr.x, av = tr.av;
        float k0 = 9.81 / max(Up * Up, 0.6);
        float alpha = av / x;
        float wedge = 1.0 - smoothstep(0.30, 0.38, alpha);
        float env = Ap * exp(-tr.age) * rsqrt(1.0 + x / (1.5 * L)) * (1.0 - smoothstep(3.0 * L, 5.0 * L, x));
        float trans = cos(k0 * x) * sqrt(saturate(1.0 - alpha / 0.354)) * 0.55;
        float dv = cos(k0 * 1.6 * (0.55 * x + av)) * smoothstep(0.1, 0.32, alpha);
        y += env * wedge * (trans + dv) * smoothstep(0.0, L * 0.3, x);
    }
    return y;
}
#endif
