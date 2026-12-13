// Procedural sea in the spirit of the client's Sea.dll: a camera-following grid displaced by the weather file's wave
// harmonics (Gerstner), the animated bump frames TEXTURES/WEATHER/SEA/BUMP_G2MX/seabump00xx for detail, fresnel
// sky reflection, a sun glint ("sea road"), shore foam from the PENA texture where the scene is shallow, and fog.
Shader "OpenVCO/Ocean"
{
    Properties
    {
        _BumpArray ("Bump frames", 2DArray) = "" {}
        _Foam ("Foam (pena)", 2D) = "black" {}
        _WaterColor ("Water", Color) = (0.04,0.16,0.35,1)
        _SkyColor ("Sky", Color) = (0.8,0.9,1,1)
        _SunColor ("Sun", Color) = (1,0.9,0.8,1)
        _PenaColor ("Foam colour", Color) = (0.7,0.7,0.65,1)
        _SunDir ("Sun direction (travel)", Vector) = (0.3,-0.6,0.3,0)
        _BumpTile ("Bump tile", Float) = 0.05
        _BumpScale ("Bump strength", Float) = 0.6
        _BumpFrames ("Bump frames", Float) = 32
        _BumpAnimSpeed ("Bump anim speed", Float) = 15
        _BumpMean ("Bump mean rgb", Vector) = (0.5,0.5,0.5,0)
        _Fresnel ("Fresnel", Float) = 0.7
        _Reflection ("Reflection", Float) = 0.7
        _FoamDistance ("Shore foam depth", Float) = 1.5
        _ClearDepth ("Depth to opaque", Float) = 4
        _ShallowAlpha ("Alpha at shore", Float) = 0.35
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D_ARRAY(_BumpArray); SAMPLER(sampler_BumpArray);
            TEXTURE2D(_Foam); SAMPLER(sampler_Foam);
            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor, _SkyColor, _SunColor, _PenaColor, _SunDir, _BumpMean;
                float _BumpTile, _BumpScale, _BumpFrames, _BumpAnimSpeed, _Fresnel, _Reflection, _FoamDistance, _ClearDepth, _ShallowAlpha;
                float4 _Foam_ST;
            CBUFFER_END
            // Shared with the CPU sampler (OceanWaves.cs): xy = direction, z = wave number k, w = amplitude.
            float4 _VcoWaves[8];
            float _VcoWaveCount, _VcoOceanTime, _VcoWaveFadeDistance;
            // colour fit against the audit sea shots (set by Ocean.cs, tunable by the agent bridge "global"):
            // reflection share, deep-water colour scale and the bump normals' strength
            float _VcoSeaFres, _VcoSeaDeep, _VcoSeaBump;
            // 0 by day .. 1 at night (SceneEnvironment): the hour files keep a bright SkyColor at night, so the reflected sky is
            // dimmed by it (audit 2 sea-w5-h22: night water (11,23,28))
            float _VcoDarkness;
            // the hour's sky box (SkyDome: sky_side = four stacked side panels, sky_up = zenith) reflected like Sea.dll's sky
            // cube, its tint and horizon fog; sea fog (exponential, FogSeaDensity of the scene's WEATHERINI) and colour;
            // share of the sky reflection and the shallow-water clarity (Ocean.cs SeaSky / SeaShallow / SeaClear)
            TEXTURE2D(_VcoSkySide); SAMPLER(sampler_VcoSkySide);
            TEXTURE2D(_VcoSkyUp); SAMPLER(sampler_VcoSkyUp);
            // the next hour's sky picture and its share (SkyDome: the 0.70 pictures cross-fade over the hour)
            TEXTURE2D(_VcoSkySide2); TEXTURE2D(_VcoSkyUp2);
            float _VcoSkyBlend, _VcoSunStreak;
            float4 _VcoSkyTint, _VcoSkyFog, _VcoSeaFogColor;
            float _VcoSkySet, _VcoSeaFogDensity, _VcoSeaSky, _VcoSeaShallow, _VcoSeaClear, _VcoSeaSkyPow, _VcoSeaNearRefl;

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

            struct A { float4 pos : POSITION; };
            struct V
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 screen : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            void Waves(float2 xz, float fade, out float3 offset, out float3 normal)
            {
                offset = 0; float3 n = float3(0, 1, 0);
                int count = (int)_VcoWaveCount;
                for (int i = 0; i < 8; i++)
                {
                    if (i >= count) break;
                    float4 w = _VcoWaves[i];
                    float k = w.z, a = w.w * fade;
                    float omega = sqrt(9.81 * k);
                    float ph = k * dot(w.xy, xz) - omega * _VcoOceanTime;
                    float s = sin(ph), c = cos(ph);
                    float q = 0.6 / max(k * a * (float)count, 1e-4);
                    q = min(q, 1.0);
                    offset.xz += q * a * w.xy * c;
                    offset.y += a * s;
                    n.xz -= w.xy * k * a * c;
                    n.y -= q * k * a * s;
                }
                normal = normalize(n);
            }

            V vert(A i)
            {
                V o;
                float3 world = TransformObjectToWorld(i.pos.xyz);
                float d = distance(world.xz, _WorldSpaceCameraPos.xz);
                float fade = saturate(1 - d / max(_VcoWaveFadeDistance, 1));
                float3 off, n;
                Waves(world.xz, fade, off, n);
                world += off;
                o.world = world;
                o.normal = n;
                o.pos = TransformWorldToHClip(world);
                o.screen = ComputeScreenPos(o.pos);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            float3 Bump(float2 uv, float frame)
            {
                float f0 = floor(frame);
                float t = frame - f0;
                float f1 = fmod(f0 + 1, _BumpFrames);
                float3 a = SAMPLE_TEXTURE2D_ARRAY(_BumpArray, sampler_BumpArray, uv, f0).rgb;
                float3 b = SAMPLE_TEXTURE2D_ARRAY(_BumpArray, sampler_BumpArray, uv, f1).rgb;
                return lerp(a, b, t) - _BumpMean.rgb;
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                float frame = fmod(_VcoOceanTime * _BumpAnimSpeed * 0.1, _BumpFrames);
                float3 b1 = Bump(i.world.xz * _BumpTile, frame);
                float3 b2 = Bump(i.world.xz * _BumpTile * 0.37 + 0.31, fmod(frame + 11, _BumpFrames));
                float3 bump = (b1 + b2 * 0.7);
                float dist = distance(i.world, _WorldSpaceCameraPos);
                float detail = _BumpScale * saturate(1.5 - dist / 400) * _VcoSeaBump;
                float3 n = normalize(i.normal + float3(bump.r, 0, bump.g) * 2 * detail);

                float ndv = saturate(dot(n, view));
                float fres = 0.04 + 0.96 * pow(1 - ndv, 5);
                fres = min(0.65, fres * _Reflection * (0.6 + 0.4 * _Fresnel)) * _VcoSeaFres;
                // Sea.dll mixes a water colour with a sky colour; the client's sky colours are near white, so the
                // reflection is kept tinted by the water to stay a deep sea blue as in the original.
                float3 sky = (_SkyColor.rgb * 0.55 + _WaterColor.rgb * 0.6 + float3(0.02, 0.06, 0.12)) * lerp(1.0, 0.25, _VcoDarkness);
                if (_VcoSkySet > 0.5)
                {
                    // the reflected sky picture (dusk pinks, overcast greys) instead of the flat SkyColor; the reflection share
                    // grows towards grazing angles as in Sea.dll's fresnel term
                    float3 refl = SkyReflection(reflect(-view, n));
                    sky = lerp(sky, refl, saturate(_VcoSeaSky));
                    fres = saturate(fres * _VcoSeaNearRefl + _VcoSeaSky * pow(1 - ndv, max(_VcoSeaSkyPow, 0.5)) * _Reflection);
                }
                float3 deep = (_WaterColor.rgb * 2.2 + float3(0.01, 0.04, 0.07) * lerp(1.0, 0.35, _VcoDarkness)) * _VcoSeaDeep;
                float3 c = lerp(deep, sky, fres);

                float3 L = -normalize(_SunDir.xyz);
                float3 r = reflect(-view, n);
                float spec = pow(saturate(dot(r, L)), 180) * 2.5 + pow(saturate(dot(r, L)), 24) * 0.15;
                c += _SunColor.rgb * spec * _VcoSunStreak;

                // Depth behind the surface: shallow water is clearer and foams against the shore.
                float2 suv = i.screen.xy / i.screen.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float surfEye = i.screen.w;
                float thick = sceneEye - surfEye;
                thick = thick < 0 ? 1000 : thick;
                float foamMask = saturate(1 - thick / _FoamDistance);
                float2 fuv = i.world.xz * 0.06 + float2(_VcoOceanTime * 0.01, _VcoOceanTime * 0.006);
                float foam = SAMPLE_TEXTURE2D(_Foam, sampler_Foam, fuv).r;
                float edge = foamMask * saturate(foam * 2.2 + foamMask * 0.6 - 0.2);
                c = lerp(c, _PenaColor.rgb * 1.3, saturate(edge));
                float alpha = lerp(_VcoSeaShallow, 1, saturate(thick / max(_VcoSeaClear, 0.05)));
                alpha = saturate(alpha + edge);

                // Sea.dll fogs the water with its own FogSeaDensity (exponential) only: the land's linear city fog (30-400 m)
                // would grey the Athens Port sea that the 0.70 captures show deep blue at 100-300 m
                // sea fog of the scene's weather file (exponential, distance from the camera)
                float sf = 1 - exp(-_VcoSeaFogDensity * dist);
                c = lerp(c, _VcoSeaFogColor.rgb, saturate(sf));
                return half4(c, alpha);
            }
            ENDHLSL
        }
    }
}
