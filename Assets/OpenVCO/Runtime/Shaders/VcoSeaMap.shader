// The world map's water sheet (scene INI Technic=sea_map, Motive=wave): DLL/Techniques/Island/island.sha block sea_map
// draws it additively over the seabed (SrcBlend srcalpha, DestBlend one; colour = texture x vertex colour (the COL);
// alpha = texture alpha x TextureFactor 0x60), z-tested and z-written, no fog, both faces. The texture is the motive's
// .ifl frame sequence (motive/wave.tsx -> textures/wave.ifl, WAVE_0000..0031), stored as a (gamma-valued) texture array.
// The 2004 client blends in gamma space; this project renders in linear space, where an additive blend lifts the dark
// seabed far too much (red +25). So the pass does the blend itself: the opaque scene behind it (URP opaque texture, the
// seabed) is taken back to gamma, the sheet added there, and the sum written as linear.
Shader "OpenVCO/SeaMap"
{
    Properties
    {
        _Frames ("Frames", 2DArray) = "" {}
        _FrameCount ("Frame count", Float) = 1
        _Fps ("Frames per second", Float) = 30
        _Factor ("Texture factor alpha (0x60/255)", Float) = 0.376
        _BlendSeabedDepth ("Blend overlapping seabed colours", Float) = 0
        _WesternChart ("Western chart colours", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One Zero
            ZWrite On
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "VcoWater.hlsl"
            // enhanced world-map water (Water quality Enhanced): sun of the hour (SceneEnvironment)
            float4 _VcoSunDirG, _VcoSunColorG, _VcoSkyFog;
            float _VcoDarkness, _VcoReflFlipY, _VcoWaterDebug;
            TEXTURE2D_ARRAY(_Frames); SAMPLER(sampler_Frames);
            CBUFFER_START(UnityPerMaterial)
                float _FrameCount, _Fps, _Factor, _BlendSeabedDepth, _WesternChart;
            CBUFFER_END
            // gradual hour change for baked geometry (SceneEnvironment), as SceneUnlit
            float4 _VcoBakedTint; float _VcoBakedSet;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float3 world : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = i.uv;
                o.col = i.col;
                o.world = TransformObjectToWorld(i.pos.xyz);
                return o;
            }

            // Vertical depth to the visible bottom. The ship-centred shore field is only used for foam placement.
            float WaterDepth(float2 uv, float waterHeight)
            {
                float raw = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    if (raw <= 1e-7) return 60.0;
                #else
                    if (raw >= 1.0 - 1e-7) return 60.0;
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
                #endif
                float3 bottom = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                return max(0.0, waterHeight - bottom.y);
            }

            // Blend out the baked seabed in deeper water. Its overlapping meshes use different colours even where
            // their edges meet underwater. These tones approximate the chart's tropical and North Pacific water.
            float3 OpenWaterColour(float2 xz)
            {
                float pacific = 1.0 - smoothstep(-3150.0, -2530.0, xz.x);
                float northAsia = (1.0 - smoothstep(-1250.0, -600.0, xz.x))
                    * (1.0 - smoothstep(-350.0, 10.0, xz.y));
                float3 colour = lerp(float3(3.0, 49.0, 101.0), float3(1.0, 29.0, 72.0), max(pacific, northAsia)) / 255.0;
                colour = lerp(colour, float3(10.0, 62.0, 114.0) / 255.0, _WesternChart);
                float light = _VcoBakedSet > 0.5 ? _VcoBakedTint.a : 1.0;
                return colour * light * lerp(1.0, 0.42, saturate(_VcoDarkness));
            }

            half4 frag(V i) : SV_Target
            {
                float frame = fmod(floor(_Time.y * _Fps), max(_FrameCount, 1));
                half4 t = SAMPLE_TEXTURE2D_ARRAY(_Frames, sampler_Frames, i.uv, frame);
                // D3D: dest += (texture x diffuse) x (texture alpha x 0x60), all in gamma space
                float3 add = t.rgb * i.col.rgb * (t.a * _Factor);
                if (_VcoBakedSet > 0.5) add *= _VcoBakedTint.rgb;
                float2 suv = GetNormalizedScreenSpaceUV(i.pos);
                float3 behind = SampleSceneColor(suv);
                float3 painted = LinearToSRGB(behind);
                float depth = WaterDepth(suv, i.world.y);
                // Fade the surface into the beach before it crosses the tops of the submerged triangles.
                float coverage = smoothstep(0.0, 0.65, depth);
                float coastD = VcoShore(i.world.xz).x;
                float deep = smoothstep(0.65, 2.6, depth);
                // The western chart has small islands with a shallow mesh lip. Fade the painted colour at its
                // distance from dry land too, so the water tint stays continuous across the edge of that lip.
                if (_WesternChart > 0.5)
                {
                    // Some painted shoals have submerged grass and sand. Keep that shore colour without preserving
                    // the blue rectangle where the submerged mesh meets the wider seabed.
                    float shoal = smoothstep(-0.09, 0.04, max(painted.r, painted.g) - painted.b);
                    if (_VcoShoreOn > 0.5)
                    {
                        deep = max(deep, smoothstep(0.8, 3.2, coastD));
                        coverage = max(coverage, smoothstep(0.2, 1.3, coastD));
                    }
                    else
                    {
                        float blueBottom = (1.0 - shoal) * smoothstep(0.005, 0.12, depth);
                        deep = max(deep, blueBottom);
                        coverage = max(coverage, blueBottom);
                    }
                    deep *= 1.0 - shoal * (1.0 - smoothstep(0.55, 2.4, depth));
                }
                deep *= _BlendSeabedDepth;
                float3 openWater = OpenWaterColour(i.world.xz);
                if (_VcoWaterQuality < 0.5)
                {
                    float3 water = SRGBToLinear(saturate(lerp(painted, openWater, deep) + add));
                    return half4(lerp(behind, water, coverage), 1);
                }
                // Enhanced: the same sheet over a miniature water surface (1/22 of the port scale): detail normals, the
                // painted seabed refracted through them, planar reflection of the toy ships and islands, the sun's glint
                float tt = _VcoOceanTime;
                float2 wd = normalize(_VcoWindDir.xy + 1e-4);
                float2 b = i.world.xz;
                // three rotated layers mixed by slow noise (VcoDetailSlopes): no tile grid in the glint
                VcoDetail det = VcoDetailSlopes(b, 0.55, 0.12, tt, wd);
                float4 d1 = det.d1, d2 = det.d2;
                float2 slope = det.slope * 0.85;
                float3 n = normalize(float3(-slope.x * (0.35 + 0.3 * _VcoWindDir.z), 1.0, -slope.y * (0.35 + 0.3 * _VcoWindDir.z)));
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                float ndv = saturate(dot(n, view));
                float shallow = (1.0 - smoothstep(0.15, 2.4, depth)) * (1.0 - smoothstep(1.3, 4.0, coastD));
                if (_VcoWaterDebug > 4.5) return half4(saturate(depth / 4.0), coverage, shallow, 1);
                // Keep the refraction tap underwater so it cannot pull in a sharp edge from dry land.
                float2 refractedUv = saturate(suv + n.xz * 0.006 * coverage);
                float refractedDepth = WaterDepth(refractedUv, i.world.y);
                float3 refracted = LinearToSRGB(SampleSceneColor(refractedUv));
                float3 bed = lerp(painted, refracted, smoothstep(0.05, 0.65, refractedDepth));
                bed = lerp(bed, openWater, deep);
                float3 water = SRGBToLinear(saturate(bed + add));
                // turquoise shallows over the painted seabed (kept visible), deep blue further out
                float lit = 1.0 - 0.8 * saturate(_VcoDarkness);
                water = lerp(water, water * 0.75 + float3(0.02, 0.15, 0.16) * lit, shallow * 0.17);
                float3 refl = _VcoSkyFog.rgb;
                if (_VcoReflOn > 0.5)
                {
                    float2 ruv = suv + n.xz * 0.02;
                    if (_VcoReflFlipY > 0.5) ruv.y = 1.0 - ruv.y;
                    refl = SAMPLE_TEXTURE2D(_VcoReflTex, sampler_VcoReflTex, saturate(ruv)).rgb;
                }
                float fres = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                float3 c = lerp(water, refl, saturate(fres * 1.2));
                float3 L = -normalize(_VcoSunDirG.xyz + float3(0, -1e-4, 0));
                float3 hv = normalize(L + view);
                float spec = pow(saturate(dot(n, hv)), 220.0) * 3.0 + pow(saturate(dot(n, hv)), 30.0) * 0.08;
                // the glint breaks up into brighter and duller patches with the slow noise
                spec *= lerp(0.55, 1.3, det.macro);
                c += _VcoSunColorG.rgb * spec * (1.0 - 0.85 * saturate(_VcoDarkness)) * saturate(L.y * 4.0 + 0.2);
                // a thin surf line along the coasts (miniature scale): bands rolling in over the last ~0.5 units of depth,
                // broken by noise, and a soft fade into the island at the waterline
                float ph = frac(coastD / 0.9 + tt / 5.0 - d1.b * 1.3);
                float band = smoothstep(0.0, 0.12, ph) * (1.0 - smoothstep(0.12, 0.6, ph));
                // smooth falloffs of the coast distance (field blurred on the CPU), no hard mask
                float nearC = exp(-abs(coastD) / 0.6) * smoothstep(-0.6, 0.3, coastD);
                float bandsC = exp(-max(coastD, 0.0) / 1.6) * smoothstep(-0.3, 0.6, coastD);
                float surf = band * 0.45 * bandsC + nearC * 0.5;
                float pat = d2.a * 0.7 + d1.a * 0.4;
                float foam = smoothstep(0.0, 1.0, saturate(surf * (0.6 + 0.8 * pat) - 0.12)) * 0.75;
                c = lerp(c, float3(0.88, 0.92, 0.94) * lit, foam * smoothstep(-0.4, 0.3, coastD));
                return half4(lerp(behind, c, coverage), 1);
            }
            ENDHLSL
        }
    }
}
