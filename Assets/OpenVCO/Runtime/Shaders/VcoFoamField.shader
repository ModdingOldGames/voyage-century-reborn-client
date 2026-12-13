// Persistent ship foam (Water quality Enhanced): a world-space foam field round the camera that ships write into and that
// slowly fades (FoamField.cs). One pass, ping-ponged every frame: the previous field spreads a little (4-neighbour
// diffusion, the trail widens as it ages), decays (e-folding FoamField.Decay seconds, gone after ~15-20 s), texels that
// wrapped round the toroidal window since the last frame are cleared, and every moving ship of ShipWakes stamps its
// stern churn, hull-side shedding, bow crest and Kelvin cusp foam (max, so a standing ship does not saturate the water).
// The texture is toroidal: texel uv covers world xz = uv * size (mod size); the ocean samples it at frac(xz / size).
Shader "OpenVCO/FoamField"
{
    Properties
    {
        _MainTex ("Previous field", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            // xy: field centre now, zw: centre last frame (world xz)
            float4 _FoamCenter;
            // x: size (m), y: resolution, z: dt, w: decay factor this frame
            float4 _FoamParams;
            float _FoamDiff;
            #include "VcoShipHull.hlsl"
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = i.uv; return o; }

            float2 Unwrap(float2 uv, float2 center, float size)
            {
                float2 w = uv * size;
                return center + (frac((w - center) / size + 0.5) - 0.5) * size;
            }

            // the foam a ship lays on the water this instant, from its hull outline (VcoShipHull): only the sources of the
            // trail are stamped (stern churn just behind the hull, cusps close to the ship), the field keeps what follows
            float Stamp(float2 p, int i)
            {
                VcoHull h = VcoHullAt(p, i);
                if (h.x < -h.B * 2.0 || h.x > h.L * 4.0 || h.av > max(h.x, 0.0) * 0.45 + h.B * 2.0) return 0.0;
                return max(VcoHullFoamAttached(h) * 0.8, VcoHullFoamTrail(h, VcoTrailAt(p, i), true));
            }

            float frag(V i) : SV_Target
            {
                float size = _FoamParams.x;
                float2 t = _MainTex_TexelSize.xy;
                float c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).r;
                float n4 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(t.x, 0)).r
                         + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv - float2(t.x, 0)).r
                         + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(0, t.y)).r
                         + SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv - float2(0, t.y)).r;
                float val = (c + _FoamDiff * (n4 - 4.0 * c)) * _FoamParams.w;
                float2 p = Unwrap(i.uv, _FoamCenter.xy, size);
                float2 pp = Unwrap(i.uv, _FoamCenter.zw, size);
                if (abs(p.x - pp.x) > 1.0 || abs(p.y - pp.y) > 1.0) val = 0.0;
                int n = (int)_VcoShipCount;
                for (int s = 0; s < 8; s++)
                {
                    if (s >= n) break;
                    val = max(val, Stamp(p, s));
                }
                return saturate(val);
            }
            ENDHLSL
        }
    }
}
