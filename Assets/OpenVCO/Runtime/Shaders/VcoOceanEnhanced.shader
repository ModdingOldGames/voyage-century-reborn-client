// Enhanced sea (Water quality Enhanced / Enhanced High): a camera-following grid displaced by a wind-driven Gerstner spectrum
// (OceanWaves.SetEnhanced, the same function the ships ride), per-pixel wave normals plus two or three layers of a procedural
// detail map, Schlick fresnel between the planar reflection (PlanarReflection, distorted by the normal; the hour's sky box
// without it) and the refracted scene behind the water (URP opaque + depth textures): depth absorption, shallow-water clarity,
// caustics on the seabed, crest subsurface tint, GGX sun glint, foam on breaking crests, breaker bands rolling in on the shore
// field (ShoreField) and contact foam round rocks, piers and hulls, and a soft waterline (vertical water depth fade). Sea fog as
// OpenVCO/Ocean. The colour of the surface is written opaque (the scene behind is part of it).
Shader "OpenVCO/OceanEnhanced"
{
    Properties
    {
        _Foam ("Foam (pena)", 2D) = "white" {}
        _WaterColor ("Water", Color) = (0.04,0.16,0.35,1)
        _SkyColor ("Sky", Color) = (0.8,0.9,1,1)
        _SunColor ("Sun", Color) = (1,0.9,0.8,1)
        _PenaColor ("Foam colour", Color) = (0.7,0.7,0.65,1)
        _SunDir ("Sun direction (travel)", Vector) = (0.3,-0.6,0.3,0)
        _Reflection ("Reflection", Float) = 0.7
        _Clarity ("Clarity", Float) = 0.8
        _Detail ("Detail normal strength", Float) = 1
        _High ("High quality", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "VcoWater.hlsl"

            TEXTURE2D(_Foam); SAMPLER(sampler_Foam);
            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor, _SkyColor, _SunColor, _PenaColor, _SunDir;
                float _Reflection, _Clarity, _Detail, _High;
                float4 _Foam_ST;
            CBUFFER_END
            float4 _VcoWavesE[16];
            float _VcoWaveCountE, _VcoSteep, _VcoGravity;
            float _VcoDarkness, _VcoGlow;
            TEXTURE2D(_VcoSkySide); SAMPLER(sampler_VcoSkySide);
            TEXTURE2D(_VcoSkyUp); SAMPLER(sampler_VcoSkyUp);
            // the next hour's sky picture and its share (SkyDome: the 0.70 pictures cross-fade over the hour)
            TEXTURE2D(_VcoSkySide2); TEXTURE2D(_VcoSkyUp2);
            float _VcoSkyBlend, _VcoSunStreak;
            float4 _VcoSkyTint, _VcoSkyFog, _VcoSeaFogColor;
            float _VcoSkySet, _VcoSeaFogDensity;
            // QA: 1 reflection only, 2 under-water colour only, 3 fresnel, 4 foam; _VcoReflFlipY 1 = the reflection texture is
            // stored upside down (PlanarReflection's projection flip)
            float _VcoWaterDebug, _VcoReflFlipY;
            // live fit (Ocean.cs Enh*): fresnel share, deep colour and absorption scales
            float _VcoEnhFres, _VcoEnhDeep, _VcoEnhAbsorb;

            float3 SkyReflection(float3 r)
            {
                r.y = max(r.y, 0.015);
                float ax = abs(r.x), az = abs(r.z);
                float m = max(max(ax, az), 1e-4);
                float3 p = r / m;
                float3 c;
                if (p.y >= 1.0)
                {
                    float3 q = r / r.y;
                    float2 uvUp = float2((q.x + 1) * 0.5, (q.z + 1) * 0.5);
                    c = SAMPLE_TEXTURE2D_LOD(_VcoSkyUp, sampler_VcoSkyUp, uvUp, 4).rgb;
                    if (_VcoSkyBlend > 0.001) c = lerp(c, SAMPLE_TEXTURE2D_LOD(_VcoSkyUp2, sampler_VcoSkyUp, uvUp, 4).rgb, _VcoSkyBlend);
                }
                else
                {
                    float face, u;
                    if (az >= ax) { if (r.z > 0) { face = 0; u = (p.x + 1) * 0.5; } else { face = 2; u = (1 - p.x) * 0.5; } }
                    else { if (r.x > 0) { face = 1; u = (1 - p.z) * 0.5; } else { face = 3; u = (p.z + 1) * 0.5; } }
                    float lo = 1 - (face + 1) * 0.25, hi = 1 - face * 0.25;
                    float v = clamp(lo + saturate((p.y + 0.08) / 1.08) * 0.25, lo + 0.003, hi - 0.003);
                    c = SAMPLE_TEXTURE2D_LOD(_VcoSkySide, sampler_VcoSkySide, float2(u, v), 4).rgb;
                    if (_VcoSkyBlend > 0.001) c = lerp(c, SAMPLE_TEXTURE2D_LOD(_VcoSkySide2, sampler_VcoSkySide, float2(u, v), 4).rgb, _VcoSkyBlend);
                }
                c *= _VcoSkyTint.rgb;
                return lerp(_VcoSkyFog.rgb, c, saturate(p.y / 0.12));
            }



            // ---- ships: bow ridge, hull trough, Kelvin wake and their foam from the hull outline (ShipWakes, VcoShipHull) ----
            #include "VcoShipHull.hlsl"
            // persistent foam field (FoamField.cs): toroidal world-space texture, xy centre, z size, w on
            TEXTURE2D(_VcoFoamField); SAMPLER(sampler_VcoFoamField);
            float4 _VcoFoamCenter;

            float ShipWave(float2 p, int i, out float foam)
            {
                VcoHull h = VcoHullAt(p, i);
                VcoTrail tr = VcoTrailAt(p, i);
                // the trail (churn, cusps) lives in the persistent foam field when it runs; the hull-hugging foam and the
                // bow crest stay attached here (sharper than the field's texels)
                foam = VcoHullFoamAttached(h) + (_VcoFoamCenter.w > 0.5 ? 0.0 : VcoHullFoamTrail(h, tr, false));
                return VcoHullWave(h, tr);
            }

            float ShipWaves(float2 p, out float foam)
            {
                float h = 0.0; foam = 0.0;
                int n = (int)_VcoShipCount;
                for (int i = 0; i < 8; i++)
                {
                    if (i >= n) break;
                    float f;
                    h += ShipWave(p, i, f);
                    foam = max(foam, f);
                }
                return h;
            }
            struct A { float4 pos : POSITION; };
            struct V
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 base : TEXCOORD1;
                float4 screen : TEXCOORD2;
                float2 shore : TEXCOORD3;
                float fade : TEXCOORD4;
            };

            // per-wave fade: short waves leave the far field first (no shimmering on a sparse grid)
            float WaveFade(float k, float dist) { return saturate(1.0 - dist * k / 260.0); }

            V vert(A i)
            {
                V o;
                float3 world = TransformObjectToWorld(i.pos.xyz);
                float dist = distance(world.xz, _WorldSpaceCameraPos.xz);
                float2 sh = VcoShore(world.xz);
                float shoreK = saturate(0.12 + sh.x / 25.0);
                int count = (int)_VcoWaveCountE;
                float3 off = 0;
                for (int w = 0; w < 16; w++)
                {
                    if (w >= count) break;
                    float4 wv = _VcoWavesE[w];
                    float a0 = wv.w, a = a0 * shoreK * WaveFade(wv.z, dist);
                    float omega = sqrt(_VcoGravity * wv.z);
                    float ph = wv.z * dot(wv.xy, world.xz) - omega * _VcoOceanTime;
                    float q = min(_VcoSteep / max(wv.z * a0 * count, 1e-4), 1.0);
                    float c = cos(ph);
                    off.xz += q * a * wv.xy * c;
                    off.y += a * sin(ph);
                }
                if (_VcoShipCount > 0.5) { float sf; off.y += ShipWaves(world.xz, sf); }
                o.base = world.xz;
                o.shore = sh;
                o.fade = saturate(1.0 - dist / 3000.0);
                world += off;
                o.world = world;
                o.pos = TransformWorldToHClip(world);
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }

            float3 WorldFromDepth(float2 uv, float raw)
            {
                return ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            }

            half4 frag(V i) : SV_Target
            {
                float t = _VcoOceanTime;
                float3 camPos = _WorldSpaceCameraPos;
                float3 view = normalize(camPos - i.world);
                float dist = distance(i.world, camPos);
                float night = saturate(_VcoDarkness);
                float wind = _VcoWindDir.z;
                float2 wd = normalize(_VcoWindDir.xy + 1e-4);

                // ---- wave normal and crest compression (Jacobian) ----
                float2 sh = VcoShore(i.base);
                float shoreK = saturate(0.12 + sh.x / 25.0);
                int count = (int)_VcoWaveCountE;
                float3 n = float3(0, 1, 0);
                float jac = 1.0;
                for (int w = 0; w < 16; w++)
                {
                    if (w >= count) break;
                    float4 wv = _VcoWavesE[w];
                    float a0 = wv.w, a = a0 * shoreK * WaveFade(wv.z, dist);
                    float omega = sqrt(_VcoGravity * wv.z);
                    float ph = wv.z * dot(wv.xy, i.base) - omega * t;
                    float q = min(_VcoSteep / max(wv.z * a0 * count, 1e-4), 1.0);
                    float s = sin(ph), c = cos(ph);
                    n.xz -= wv.xy * wv.z * a * c;
                    n.y -= q * wv.z * a * s;
                    jac -= q * wv.z * a * s;
                }
                // ---- detail: procedural slopes in two (three at High) scrolling layers ----
                float2 perp = float2(-wd.y, wd.x);
                // three rotated layers mixed by slow noise (VcoDetailSlopes): no tile grid in the glint
                VcoDetail det = VcoDetailSlopes(i.base, 0.043, 0.021, t, wd);
                float4 d1 = det.d1, d2 = det.d2;
                float2 slope = det.slope;
                if (_High > 0.5)
                {
                    float2 uv3 = i.base * 0.31 - wd * t * 0.05;
                    float4 d3 = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, uv3);
                    slope += (d3.rg - 0.5) * 0.35 * saturate(1.0 - dist / 120.0);
                }
                float shipFoam = 0.0, shipH = 0.0;
                if (_VcoShipCount > 0.5)
                {
                    float f1, f2;
                    float h0 = ShipWaves(i.base, shipFoam);
                    shipH = h0;
                    float hx = ShipWaves(i.base + float2(0.3, 0.0), f1);
                    float hz = ShipWaves(i.base + float2(0.0, 0.3), f2);
                    n.xz -= float2(hx - h0, hz - h0) / 0.3;
                }
                float trail = 0.0;
                if (_VcoFoamCenter.w > 0.5)
                {
                    // laid-down wake foam: stays where the ships left it and dissolves over ~15-20 s; faded out towards the
                    // edge of the toroidal window so its wrapped copies never show
                    float2 rel = abs(i.base - _VcoFoamCenter.xy);
                    float edge = 1.0 - smoothstep(_VcoFoamCenter.z * 0.36, _VcoFoamCenter.z * 0.46, max(rel.x, rel.y));
                    trail = SAMPLE_TEXTURE2D(_VcoFoamField, sampler_VcoFoamField, i.base / _VcoFoamCenter.z).r * edge;
                }
                float ds = _Detail * (0.22 + 0.3 * wind) * saturate(1.3 - dist / 450.0);
                n = normalize(float3(n.x - slope.x * ds, n.y, n.z - slope.y * ds));
                if (dot(n, view) < 0.02) n = normalize(n + view * (0.02 - dot(n, view)));
                float ndv = saturate(dot(n, view));

                // ---- reflection: planar texture (ships, coast, sky dome) or the sky box ----
                float3 r = reflect(-view, n);
                float3 sky = _VcoSkySet > 0.5 ? SkyReflection(r) : _SkyColor.rgb * 0.8;
                float2 suv = i.screen.xy / i.screen.w;
                float3 refl = sky;
                if (_VcoReflOn > 0.5)
                {
                    float2 ruv = suv + n.xz * (0.05 / (1.0 + dist * 0.015));
                    if (_VcoReflFlipY > 0.5) ruv.y = 1.0 - ruv.y;
                    refl = SAMPLE_TEXTURE2D(_VcoReflTex, sampler_VcoReflTex, saturate(ruv)).rgb;
                }
                float fres = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                fres = min(0.9, fres * (0.45 + 0.5 * _Reflection) * _VcoEnhFres);

                // ---- the scene behind / below the water ----
                float rawFlat = SampleSceneDepth(suv);
                float3 flatW = WorldFromDepth(suv, rawFlat);
                float surfEye = i.screen.w;
#if UNITY_REVERSED_Z
                bool flatSky = rawFlat <= 1e-6;
#else
                bool flatSky = rawFlat >= 1 - 1e-6;
#endif
                float depthFlat = flatSky ? 1000.0 : i.world.y - flatW.y;
                float2 duv = suv + n.xz * 0.035 * saturate(depthFlat * 0.5) / (1.0 + dist * 0.02);
                float rawD = SampleSceneDepth(duv);
                if (LinearEyeDepth(rawD, _ZBufferParams) < surfEye) { duv = suv; rawD = rawFlat; }
                float3 behind = SampleSceneColor(duv);
                float3 bedW = WorldFromDepth(duv, rawD);
#if UNITY_REVERSED_Z
                bool sky2 = rawD <= 1e-6;
#else
                bool sky2 = rawD >= 1 - 1e-6;
#endif
                float depthV = sky2 ? 1000.0 : max(0.0, i.world.y - bedW.y);
                float eyeThick = sky2 ? 1000.0 : max(0.0, LinearEyeDepth(rawD, _ZBufferParams) - surfEye);
                float path = min(eyeThick, 1000.0) * 0.4 + depthV * 0.6;
                float clarity = max(_Clarity, 0.2);
                float3 absorb = float3(0.75, 0.26, 0.17) * _VcoEnhAbsorb / clarity;
                float3 trans = exp(-absorb * path);
                float3 deep = (_WaterColor.rgb * 2.2 + float3(0.001, 0.006, 0.012) * (1.0 - night)) * _VcoEnhDeep;
                float3 L = -normalize(_SunDir.xyz);
                float sunUp = saturate(L.y * 4.0 + 0.2);
                // caustics on the shallow bed
                if (!sky2 && depthV < 7.0)
                {
                    float2 cuv = bedW.xz * 0.11;
                    float c1 = SAMPLE_TEXTURE2D(_VcoCaustics, sampler_VcoCaustics, cuv + wd * t * 0.025).r;
                    float c2 = SAMPLE_TEXTURE2D(_VcoCaustics, sampler_VcoCaustics, cuv * 1.37 + perp * t * 0.031 + 0.5).r;
                    float caus = min(c1, c2) * 2.2 * saturate(1.0 - depthV / 7.0) * saturate(depthV * 3.0);
                    behind += behind * caus * _SunColor.rgb * (1.0 - night) * sunUp * (_High > 0.5 ? 1.0 : 0.75);
                }
                float3 under = behind * trans + deep * (1.0 - trans);
                // light through the crests facing away from the sun
                float crestH = saturate((i.world.y - _VcoSeaLevel) / max(_VcoWindDir.w * 0.5, 0.1) + 0.2);
                float sss = pow(saturate(dot(-view, L) * 0.5 + 0.5), 3.0) * crestH * (1.0 - fres);
                under += (_WaterColor.rgb * float3(0.5, 1.8, 1.6) + float3(0.0, 0.02, 0.02)) * sss * 0.9 * (1.0 - night) * sunUp;

                // dusk: the low sun warms the body of the water and the horizon's share grows (SceneEnvironment glow)
                float3 sunN = _SunColor.rgb / max(max(_SunColor.r, _SunColor.g), max(_SunColor.b, 0.05));
                under *= lerp(float3(1, 1, 1), sunN, _VcoGlow * 0.6);
                fres = min(0.92, fres * (1.0 + _VcoGlow * 0.8));
                float3 c = lerp(under, refl, fres);
                // ---- sun glint (GGX) ----
                float3 hv = normalize(L + view);
                float ndh = saturate(dot(n, hv)), ndl = saturate(dot(n, L));
                // rougher and calmer patches (slow noise) vary the glint's spread
                float rough = (0.045 + 0.08 * wind) * lerp(0.8, 1.25, det.macro);
                float a2 = rough * rough;
                float dd = ndh * ndh * (a2 - 1.0) + 1.0;
                float D = a2 / (PI * dd * dd);
                float fs = 0.02 + 0.98 * pow(1.0 - saturate(dot(hv, view)), 5.0);
                float spec = D * fs * ndl / max(4.0 * ndv, 0.15);
                c += _SunColor.rgb * min(spec, 30.0) * 1.6 * sunUp * (1.0 - 0.85 * night) * _VcoSunStreak;

                // ---- foam ----
                float crest = saturate((0.62 - jac) * 2.2) * (0.35 + 0.8 * wind);
                float sd = sh.x;
                float shoreFoam = 0.0;
                if (sd < 60.0)
                {
                    float lambda = 7.0 + 3.0 * wind;
                    float ph = frac(sd / lambda + t / max(_VcoSwashPeriod, 1.0) - VcoSwashOffset(i.base));
                    // a bore: sharp front, a wide fading tail, broken along the coast by low-frequency noise
                    float band = smoothstep(0.0, 0.1, ph) * (1.0 - smoothstep(0.1, 0.55, ph));
                    float breakup = saturate(SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, i.base * 0.021 + 0.37).a * 1.8 - 0.35);
                    shoreFoam = band * exp(-max(sd, 0.0) / 9.0) * (0.35 + 0.75 * breakup) + exp(-max(sd, 0.0) / 1.8) * 0.75;
                }
                // contact foam round rocks, piers and hulls: by the shallower of the vertical depth and the view-ray thickness, so a
                // steep rock face gets a band, not a hairline
                float contactD = min(depthV, eyeThick * 0.35);
                float contact = sky2 ? 0.0 : saturate(1.0 - contactD / 0.9) * 0.85;
                float foamAmt = saturate(max(max(max(crest, shoreFoam), contact), shipFoam));
                float pat = SAMPLE_TEXTURE2D(_Foam, sampler_Foam, i.base * 0.14 + wd * t * 0.015).r * 0.65 + d2.a * 0.55 + d1.b * 0.2;
                float foam = saturate(foamAmt * 1.45 - (1.0 - pat) * 1.25) * 0.88 * i.fade;
                // ageing wake foam: dense where it was just laid, then thinning into streaks along the break-up pattern
                foam = max(foam, saturate(trail * 2.2 - (1.0 - pat) * 1.6) * 0.85 * i.fade);
                float3 foamCol = float3(0.86, 0.9, 0.92) * lerp(1.0, 0.16, night) * (0.45 + 0.55 * _SunColor.rgb) * (1.0 - 0.5 * _VcoGlow);
                c = lerp(c, foamCol, foam);

                // ---- soft waterline: fade into the scene over the last centimetres of depth ----
                float edge = sky2 ? 1.0 : saturate(depthV / 0.12);
                c = lerp(SampleSceneColor(suv), c, edge);

                if (_VcoWaterDebug > 0.5)
                {
                    if (_VcoWaterDebug < 1.5) return half4(refl, 1);
                    if (_VcoWaterDebug < 2.5) return half4(under, 1);
                    if (_VcoWaterDebug < 3.5) return half4(fres.xxx, 1);
                    // 5: ship wave heights (red up, blue down; QA of the bow wave and the world-space Kelvin wake)
                    if (_VcoWaterDebug > 4.5) return half4(saturate(shipH * 6.0), saturate(abs(shipH) * 1.5), saturate(-shipH * 6.0), 1);
                    return half4(foam.xxx, 1);
                }
                float sf = 1.0 - exp(-_VcoSeaFogDensity * dist);
                c = lerp(c, _VcoSeaFogColor.rgb, saturate(sf));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
