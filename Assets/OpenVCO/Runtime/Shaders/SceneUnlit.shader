// Scene geometry with the original game's baked per-vertex lighting (.COL) modulating the diffuse texture.
Shader "OpenVCO/SceneUnlit"
{
    Properties
    {
        _BaseMap ("Base", 2D) = "white" {}
        // GM material layer 2 (kind != 0): Geometry.dll's material setup draws stage 0 SELECTARG2 (base texture only),
        // stage 1 ADDSIGNED (current + detail - 0.5, texture coordinate set 1), stage 2 MODULATE2X with the baked colour
        _DetailMap ("Detail (GM layer 2, UV1, D3D addsigned)", 2D) = "gray" {}
        _UseDetail ("Use detail layer", Float) = 0
        _SkinMask ("Exposed garment skin", 2D) = "black" {}
        _SkinGain ("Skin RGB gains and enable", Vector) = (1,1,1,0)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _UseVertexColor ("Use vertex color", Float) = 1
        _ColorScale ("Vertex color scale", Float) = 1
        _Gamma2x ("D3D modulate2x in gamma space", Float) = 0
        _GammaScale ("Unbaked: texture x scale in gamma space (0 = off)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        // .sha technique states (ShaMaterials): blend, depth write and the tfactor alpha of alpha-blended blocks (alpha1..9)
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 0
        _ZWrite ("Z write", Float) = 1
        // -1: solid, whatever the picture keeps in its alpha; -2: the vertex colour's alpha instead (the soft ground layers of our own outdoor maps, VcoAssets.GroundLayer)
        _AlphaFactor ("Alpha factor (tfactor alpha)", Float) = 1
        // above 0: the picture is laid on from the sides, this many metres wide, by the place in the world (cliffs of our own outdoor maps)
        _SideMetres ("Side projection, metres", Float) = 0
        // corpse removal (EntityView): 0 = drawn, 1 = dithered away; set per renderer by a MaterialPropertyBlock
        [HideInInspector] _VcoModelFade ("Whole model fade", Float) = -1
        _VcoDissolve ("Dissolve", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            // OpenVCO dynamic lighting: the scene's lamps as URP point lights (Forward+ cluster loop / forward per-object list)
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            // sun / moon shadows (the scene's directional light, URP cascades) and screen-space ambient occlusion (PC_Renderer)
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "VcoWater.hlsl"
            #include "VcoRain.hlsl"
            #include "VcoFade.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            TEXTURE2D(_SkinMask); SAMPLER(sampler_SkinMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float _Cutoff; float _UseVertexColor; float _ColorScale; float _Cull; float _Gamma2x; float _GammaScale;
                float4 _DetailMap_ST; float _UseDetail; float _VcoDissolve; float _VcoModelFade; float4 _SkinGain;
                float _AlphaFactor; float _SideMetres;
            CBUFFER_END
            // Time-of-day tint for geometry without baked light (actors, ships), set by SceneEnvironment.
            float4 _VcoUnbakedTint; float _VcoTintSet;
            // Gradual hour change for baked geometry: how far the scene sun moved since the COL set was loaded.
            float4 _VcoBakedTint; float _VcoBakedSet;
            // Colour rule of the D3D8 client (set once by SceneEnvironment, tunable live by the agent bridge "global"):
            // _VcoGammaBaked 1 = baked COL x texture in gamma space for every scene, x _VcoBakedGain (2 = stage modulate2x);
            // _VcoGammaActors > 0 = unbaked geometry (actors, ships) x tint in gamma space, x that scale.
            float _VcoGammaBaked; float _VcoBakedGain; float _VcoGammaActors;
            // COL set change while in a scene: the previous colours are in UV2, faded out by _VcoColFrom (1 -> 0)
            float _VcoColFrom;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; float4 col : COLOR; float4 col2 : TEXCOORD2; float3 nrm : NORMAL; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float fog : TEXCOORD1; float2 uv1 : TEXCOORD3; float3 world : TEXCOORD4; float3 normal : TEXCOORD5; };

            // OpenVCO dynamic lighting (ClientConfig.DynamicLight, set by SceneEnvironment): geometry without baked light
            // (actors, ships, props) is shaded by a key light from the sun or moon direction, balanced so the average stays
            // the original flat brightness (no darker nights, no brighter noons: the hour's tint does that as before); every
            // surface also takes the light of nearby lamps (SceneLights point lights), on top of its baked colour.
            float _VcoLighting; float4 _VcoKeyDir; float4 _VcoKeyColor; float _VcoKeyStrength; float _VcoLampGain;

            float3 VcoLamps(float3 world, float3 n, float4 positionCS)
            {
                float3 sum = 0;
                #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
                InputData inputData = (InputData)0;
                inputData.positionWS = world;
                inputData.normalWS = n;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light l = GetAdditionalLight(lightIndex, world);
                    float wrap = saturate(dot(n, l.direction) * 0.6 + 0.4);
                    sum += l.color * l.distanceAttenuation * wrap;
                LIGHT_LOOP_END
                #endif
                return sum;
            }

            // _VcoBump: metres of relief per unit texture luminance (bump from the albedo, there are no normal maps);
            // _VcoSpec: Blinn-Phong highlight strength; _VcoShadow: how dark the sun's shadow makes characters / scenery;
            // _VcoAo: share of the screen-space occlusion applied
            float _VcoBump; float _VcoSpec; float _VcoShadow; float _VcoBakedShadow; float _VcoAo; float _VcoLightDebug;

            // Surface-gradient bump mapping (Mikkelsen) from screen derivatives of a height: no tangents needed
            float3 VcoBumpNormal(float3 n, float3 world, float h)
            {
                float3 dpdx = ddx(world), dpdy = ddy(world);
                float dhdx = ddx(h), dhdy = ddy(h);
                float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                float det = dot(dpdx, r1);
                float3 grad = sign(det) * (dhdx * r1 + dhdy * r2);
                return normalize(abs(det) * n - grad);
            }

            float VcoSunShadow(float3 world, float4 positionCS)
            {
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                        float4 sc = ComputeScreenPos(TransformWorldToHClip(world));
                    #else
                        float4 sc = TransformWorldToShadowCoord(world);
                    #endif
                    return MainLightRealtimeShadow(sc);
                #else
                    return 1.0;
                #endif
            }

            // t: the surface's own colour (texture), c: what the original shading made of it
            float3 VcoLight(float3 c, float3 t, float3 world, float3 normal, float4 positionCS, bool unbaked)
            {
                if (_VcoLighting < 0.5) return c;
                float3 n0 = normalize(normal);
                float3 view = normalize(GetCameraPositionWS() - world);
                float dist = length(GetCameraPositionWS() - world);
                // the relief fades out with distance (the derivatives get noisy far away)
                float lum = dot(t, float3(0.299, 0.587, 0.114));
                // characters and ships get half the relief (skin and cloth are smooth; their textures paint the folds)
                float relief = _VcoBump * saturate(1.5 - dist / 25.0) * (unbaked ? 0.5 : 1.0);
                float3 n = _VcoBump > 0 ? VcoBumpNormal(n0, world, lum * relief) : n0;
                float3 L = -_VcoKeyDir.xyz;
                float sun = VcoSunShadow(world, positionCS);
                float ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aof = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(positionCS));
                    ao = lerp(1.0, aof.indirectAmbientOcclusion, _VcoAo);
                #endif
                if (unbaked)
                {
                    // half-Lambert wrap squared averages 1/3 over a sphere, so 0.7 + 0.9 x wrap^2 averages 1: the shaded side keeps
                    // 70 %, the lit side gets up to 1.6x; the sun's shadow takes the key light away
                    float wrap = saturate(dot(n, L) * 0.5 + 0.5);
                    float keyed = 0.9 * wrap * wrap * lerp(1.0 - _VcoShadow, 1.0, sun);
                    float shade = lerp(1.0, 0.7 + keyed, _VcoKeyStrength) * ao;
                    float rim = pow(1.0 - saturate(dot(n, view)), 3.0) * 0.1 * _VcoKeyStrength;
                    // Material from the texel, as there is no material data: metal is a neutral grey of middle brightness
                    // (blades, buckles, fittings); skin, wood and cloth are coloured, and white cloth is brighter than any
                    // metal here. Metal: a tight highlight in its own colour; everything else: a faint, broad dielectric
                    // sheen that only shows at grazing angles (Schlick Fresnel from 4 %).
                    float mx = max(t.r, max(t.g, t.b)), mn = min(t.r, min(t.g, t.b));
                    float sat = mx > 1e-3 ? (mx - mn) / mx : 0.0;
                    float metal = (1.0 - smoothstep(0.08, 0.2, sat)) * smoothstep(0.22, 0.38, lum) * (1.0 - smoothstep(0.62, 0.78, lum));
                    float3 h = normalize(L + view);
                    float fresnel = 0.04 + 0.96 * pow(1.0 - saturate(dot(h, view)), 5.0);
                    float nl = saturate(dot(n, L) * 4.0);
                    float glossy = pow(saturate(dot(n, h)), lerp(10.0, 64.0, metal));
                    float3 specColor = lerp(float3(1, 1, 1) * fresnel * 0.35, t * 2.0, metal);
                    float3 spec = glossy * specColor * _VcoSpec * sun * nl;
                    c = c * shade * _VcoKeyColor.rgb + c * rim + spec * _VcoKeyColor.rgb;
                }
                else
                {
                    // baked scenery: its light is in the vertex colours; the relief, the sun's shadows of characters, ships
                    // and buildings, and the occlusion are relative to that (flat ground under the open sky stays as baked)
                    float base = 0.7 + 0.9 * pow(saturate(dot(n0, L) * 0.5 + 0.5), 2.0);
                    float bumped = 0.7 + 0.9 * pow(saturate(dot(n, L) * 0.5 + 0.5), 2.0);
                    float relief = lerp(1.0, bumped / max(base, 0.05), _VcoKeyStrength);
                    c *= relief * lerp(1.0 - _VcoBakedShadow, 1.0, sun) * ao;
                }
                // QA (AgentBridge "lighting debug 1"): red = sun shadow (1 lit), green = ambient occlusion, blue = lamps
                if (_VcoLightDebug > 0.5) return float3(sun, ao, saturate(dot(VcoLamps(world, n, positionCS), 1)));
                return c + t * VcoLamps(world, n, positionCS) * _VcoLampGain;
            }

            // The player's own lantern in dark dungeons (World/Sky/Lantern.cs; ours, not 0.70's): xyz = the light, w = 0..1. On
            // painted scenery only, without shadow, and also with dynamic lighting off. Falls off as a point light of 10 m.
            float4 _VcoLantern;
            float _VcoDungeonLight; // light everywhere on the painted scenery of a dungeon in which the way cannot be found (Lantern.Everywhere)
            static const float3 LanternColour = float3(1.2, 0.767, 0.382);

            float3 VcoLantern(float3 world, float3 normal)
            {
                float3 to = _VcoLantern.xyz - world;
                float d2 = dot(to, to);
                float edge = saturate(1.0 - d2 * d2 / 10000.0);
                float wrap = saturate(dot(normal, to) * rsqrt(max(d2, 1e-4)) * 0.6 + 0.4);
                return LanternColour * (_VcoLantern.w * wrap * edge * edge / max(d2, 2.0)); // a wall beside the player does not glare
            }

            // Enhanced water on the beach (WaterQuality >= Enhanced and a shore field): the sand / rock band the swash reaches is
            // darkened (wet), a thin translucent film runs up and back with the breaker sets (same phase as the ocean's bands)
            // and carries a foam line on its leading edge. Only near the waterline of the shore field.
            float3 Swash(float3 c, float3 world)
            {
                float h = world.y - _VcoSeaLevel;
                float runMax = max(_VcoSwashRunup, 0.05);
                if (_VcoShoreOn < 0.5 || h < -0.3 || h > runMax * 1.5 + 0.25) return c;
                float2 sh = VcoShore(world.xz);
                if (sh.x < -45.0 || sh.x > 6.0) return c;
                float s = VcoSwashPhase(world.xz);
                float ru = VcoRunup(s);
                float run = runMax * ru - 0.03;
                // on flat sand the swash is limited by how far it runs (m inland of the waterline), on walls and rocks by height
                float land = max(0.0, -sh.x);
                float reach = _VcoSwashReach;
                float runH = reach * ru;
                // wet band below the highest run-up; dries towards its top
                float wet = saturate((runMax * 1.12 + 0.05 - h) / (0.35 * runMax + 0.06)) * saturate((reach * 1.1 - land) / 1.5);
                c *= lerp(1.0, 0.6, wet);
                // the film
                float film = min(saturate((run - h) / 0.035), saturate((runH - land) / 0.35));
                float depth = saturate((run - h) / max(runMax * 0.6, 0.05));
                c = lerp(c, c * 0.55 + _VcoSwashTint.rgb * 0.45, film * (0.35 + 0.35 * depth));
                // foam on the leading edge, strongest while the bore runs up
                float lead = film * max(saturate(1.0 - (run - h) / (0.06 + 0.12 * runMax)), saturate(1.0 - (runH - land) / 0.8));
                float2 fuv = world.xz * 0.35 + float2(_VcoOceanTime * 0.05, _VcoOceanTime * 0.031);
                float pat = SAMPLE_TEXTURE2D(_VcoWaterDetail, sampler_VcoWaterDetail, fuv).a;
                float rising = 1.0 - smoothstep(0.2, 0.55, s);
                float foam = saturate(lead * (0.5 + 0.8 * rising) * 1.6 - (1.0 - pat) * 0.9);
                // backwash leaves a fading lace of bubbles inside the film
                foam = max(foam, film * saturate(pat * 1.8 - 1.15) * 0.6);
                float lit = max(_VcoSwashTint.a, 0.12);
                return lerp(c, float3(0.9, 0.93, 0.95) * lit, foam);
            }
            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.uv1 = TRANSFORM_TEX(i.uv1, _DetailMap);
                o.world = TransformObjectToWorld(i.pos.xyz);
                float4 baked = _VcoColFrom > 0.001 ? lerp(i.col, i.col2, _VcoColFrom) : i.col;
                o.col = lerp(float4(1,1,1,1), baked, _UseVertexColor);
                o.fog = ComputeFogFactor(o.pos.z);
                o.normal = TransformObjectToWorldNormal(i.nrm);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                if (_SideMetres > 0)
                {
                    // from east/west and from north/south, mixed where a cliff turns; a slope that is nearly flat keeps both
                    float2 side = pow(abs(normalize(i.normal + 1e-5).xz) + 1e-3, 6.0);
                    half4 across = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(i.world.z, i.world.y) / _SideMetres + 0.37);
                    t = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(i.world.x, i.world.y) / _SideMetres), across, side.x / (side.x + side.y));
                }
                clip(t.a - _Cutoff);
                VcoFadeClip(i.world, i.pos.xy, _VcoModelFade);
                VcoDissolveClip(i.pos.xy, _VcoDissolve);
                // detail layer: D3D8 ADDSIGNED in gamma space (fixed-function stages clamp to 0..1); alpha stays the base's
                // (stage 1+ alpha ops are disabled). The terrain colour maps are ~4 texels/m, the detail ~60 texels/m.
                if (_UseDetail > 0.5)
                {
                    half3 d = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv1).rgb;
                    t.rgb = SRGBToLinear(saturate(LinearToSRGB(t.rgb) + LinearToSRGB(d) - 0.5));
                }
                if (_SkinGain.w > 0)
                {
                    half coverage = SAMPLE_TEXTURE2D(_SkinMask, sampler_SkinMask, i.uv).a;
                    // w = 2: the wearer's own body is drawn under the garment's painted skin (CharacterAuditExposed)
                    if (_SkinGain.w > 1.5) clip(0.5 - coverage);
                    half3 gain = lerp(half3(1,1,1), _SkinGain.rgb, coverage);
                    #ifdef UNITY_COLORSPACE_GAMMA
                        t.rgb *= gain;
                    #else
                        t.rgb = SRGBToLinear(LinearToSRGB(t.rgb) * gain);
                    #endif
                }
                half3 c = t.rgb * i.col.rgb * _ColorScale;
                // _Gamma2x: texture x 2 x baked COL computed in gamma space, as the D3D8 client's stage modulate2x (world map:
                // the 1000001 islands measured ~1.25x brighter than the linear-space product, audit 3 180-ocean-59)
                bool gammaBaked = _UseVertexColor > 0.5 && (_Gamma2x > 0.5 || _VcoGammaBaked > 0.5);
                if (gammaBaked)
                {
                    // the hour's brightness drift (_VcoBakedTint) scales the gamma-space product too, as the client's tfactor would
                    float gain = _Gamma2x > 0.5 ? 2.0 : _VcoBakedGain;
                    float3 k = _VcoBakedSet > 0.5 ? _VcoBakedTint.rgb : float3(1, 1, 1);
                    c = SRGBToLinear(saturate(LinearToSRGB(t.rgb) * i.col.rgb * gain * k));
                }
                // _GammaScale: lit objects of the world map (technicexp [2] island_obj: D3D lighting, stage modulate2x) seen
                // from above come out ~1.1x their texture in gamma space (audit 3, 183-ocean-sailing sails); the hour only
                // darkens them (brightest channel of the time-of-day tint)
                if (_GammaScale > 0 && _UseVertexColor < 0.5)
                {
                    float k = _VcoTintSet > 0.5 ? max(_VcoUnbakedTint.r, max(_VcoUnbakedTint.g, _VcoUnbakedTint.b)) : 1.0;
                    c = SRGBToLinear(saturate(LinearToSRGB(t.rgb) * _GammaScale * min(k, 1.0)));
                }
                if (_UseVertexColor < 0.5 && _GammaScale <= 0 && _VcoGammaActors > 0)
                {
                    float3 tint = _VcoTintSet > 0.5 ? _VcoUnbakedTint.rgb : float3(1, 1, 1);
                    c = SRGBToLinear(saturate(LinearToSRGB(t.rgb) * tint * _VcoGammaActors));
                }
                else if (_UseVertexColor < 0.5 && _VcoTintSet > 0.5) c *= _VcoUnbakedTint.rgb;
                if (_UseVertexColor > 0.5 && _VcoBakedSet > 0.5 && !gammaBaked) c *= _VcoBakedTint.rgb;
                c = VcoLight(c, t.rgb, i.world, i.normal, i.pos, _UseVertexColor < 0.5);
                if (_UseVertexColor > 0.5) c = VcoWetGround(VcoCloudShade(c), i.world, normalize(i.normal + 1e-5));
                if (_VcoDungeonLight > 0 && _UseVertexColor > 0.5) c += t.rgb * _VcoDungeonLight;
                if (_VcoLantern.w > 0 && _UseVertexColor > 0.5) c += t.rgb * VcoLantern(i.world, normalize(i.normal + 1e-5));
                if (_VcoShoreOn > 0.5) c = Swash(c, i.world);
                c = MixFog(c, i.fog);
                // a solid material keeps something else in its texture's alpha; a picture of it (ShipDoll) must not be see-through there
                return half4(c, _AlphaFactor < -1.5 ? i.col.a : _AlphaFactor < 0 ? 1 : t.a * _AlphaFactor);
            }
            ENDHLSL
        }
        // Sun / moon shadows of the scene, characters and ships (OpenVCO dynamic lighting); blended materials switch it off
        // (ShaMaterials, ShipFactory: SetShaderPassEnabled)
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float _Cutoff; float _UseVertexColor; float _ColorScale; float _Cull; float _Gamma2x; float _GammaScale;
                float4 _DetailMap_ST; float _UseDetail; float _VcoDissolve; float _VcoModelFade; float4 _SkinGain;
                float _AlphaFactor; float _SideMetres;
            CBUFFER_END
            #include "VcoFade.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            float _VcoLighting;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float3 normal : NORMAL; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                float3 n = TransformObjectToWorldNormal(i.normal);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 ld = normalize(_LightPosition - w);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(w, n, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                // lighting off: nothing casts (the shadow map stays empty)
                if (_VcoLighting < 0.5) cs = float4(0, 0, -2, 1);
                o.pos = cs;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                VcoDissolveClip(i.pos.xy, _VcoDissolve);
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull]
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float _Cutoff; float _UseVertexColor; float _ColorScale; float _Cull; float _Gamma2x; float _GammaScale;
                float4 _DetailMap_ST; float _UseDetail; float _VcoDissolve; float _VcoModelFade; float4 _SkinGain;
                float _AlphaFactor; float _SideMetres;
            CBUFFER_END
            #include "VcoFade.hlsl"
            TEXTURE2D(_SkinMask); SAMPLER(sampler_SkinMask);
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.world = TransformObjectToWorld(i.pos.xyz); return o; }
            half frag(V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); if (_SkinGain.w > 1.5) clip(0.5 - SAMPLE_TEXTURE2D(_SkinMask, sampler_SkinMask, i.uv).a); VcoFadeClip(i.world, i.pos.xy, _VcoModelFade); VcoDissolveClip(i.pos.xy, _VcoDissolve); return 0; }
            ENDHLSL
        }
        // SSAO (PC_Renderer, source Depth Normals) makes URP fill _CameraDepthTexture from a DepthNormals prepass instead of
        // copying the opaque depth; a shader without this pass is missing from the depth texture (the world map's islands were,
        // so the water's soft shore found no bottom).
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float _Cutoff; float _UseVertexColor; float _ColorScale; float _Cull; float _Gamma2x; float _GammaScale;
                float4 _DetailMap_ST; float _UseDetail; float _VcoDissolve; float _VcoModelFade; float4 _SkinGain;
                float _AlphaFactor; float _SideMetres;
            CBUFFER_END
            #include "VcoFade.hlsl"
            TEXTURE2D(_SkinMask); SAMPLER(sampler_SkinMask);
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float3 normal : NORMAL; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 world : TEXCOORD2; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.n = TransformObjectToWorldNormal(i.normal); o.world = TransformObjectToWorld(i.pos.xyz); return o; }
            half4 frag(V i) : SV_Target
            {
                // The side one sees, from the surface itself and not from the winding: 0.70 winds its skinned models against
                // their normals and its rigid ones with them. Judged by the winding, the normals of every skinned body pointed
                // into it, and the ambient occlusion darkened the whole body (and drew a hard patch on a cheek that is partly
                // body, partly head).
                float3 side = cross(ddy(i.world), ddx(i.world));
                side *= dot(side, GetCameraPositionWS() - i.world) < 0.0 ? -1.0 : 1.0;
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                if (_SkinGain.w > 1.5) clip(0.5 - SAMPLE_TEXTURE2D(_SkinMask, sampler_SkinMask, i.uv).a);
                VcoFadeClip(i.world, i.pos.xy, _VcoModelFade);
                VcoDissolveClip(i.pos.xy, _VcoDissolve);
                float3 n = normalize(i.n + 1e-5);
                n *= dot(n, side) < 0.0 ? -1.0 : 1.0;
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
                #else
                    return half4(n, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
}
