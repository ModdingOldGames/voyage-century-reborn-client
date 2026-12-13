// Grass tufts as the 0.70 client draws them (EffectAction.dll AncGrass + DLL/Techniques/Effects/maineffects.sha block
// Grass; vco-server-emulator docs/formats.md "Grass rendering (original)"): one vertical quad per tuft from the .grs
// placement, yawed by the stored rotation plus asin(r) and leaning away over the camera target (r = h / (|dx| + |dz| + h)),
// the two top vertices swayed by the six-phase wind, LOD by the distance to the camera (first count>>lod tufts of a cell,
// the next band shrunk, nothing from 100 m), colour = 2 x ambient x texel (modulate2x, lighting off), alpha test 80,
// srcalpha / invsrcalpha blending, both faces, fog. Drawn instanced from a structured buffer of all tufts (GrassField.cs).
Shader "OpenVCO/Grass"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
        _Frames ("Frame columns, rows", Vector) = (4, 4, 0, 0)
        _Ambient ("Ambient (gamma)", Color) = (0.5, 0.5, 0.5, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest+60" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Tuft { float3 pos; float yaw; float halfWidth; float height; uint packed; };
            StructuredBuffer<Tuft> _Tufts;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float4 _Frames; float4 _Ambient;
            CBUFFER_END
            int _Base;
            // GrassField: xz = the lean point (camera target), w = 1 when set
            float4 _VcoGrassLean;
            // wind: x amplitude A = 0.4 sqrt(W), y spatial factor k = 1 / (5W + 1); phases 0..5
            float4 _VcoGrassWind, _VcoGrassPh0, _VcoGrassPh1;
            float3 _VcoGrassEye;
            // time-of-day tint for unbaked geometry (SceneEnvironment), as the actors
            float4 _VcoUnbakedTint; float _VcoTintSet;
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            V vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                V o = (V)0;
                Tuft t = _Tufts[_Base + iid];                float2 dxz = t.pos.xz - _VcoGrassEye.xz;
                float dist = length(dxz);
                uint count = (t.packed >> 13) & 31u, idx = (t.packed >> 8) & 31u, frame = t.packed & 255u;
                float lt = max(0.0, (dist - 20.0) * 0.0125);
                float f = pow(lt, 0.8) * 3.9999;
                uint lod = (uint)clamp(floor(f), 0.0, 3.0);
                float shrink = saturate(1.0 - (f - lod));
                if (dist >= 100.0 || idx >= (count >> lod)) { o.pos = float4(0, 0, -2, 1); return o; }
                float s = idx >= (count >> (lod + 1)) ? shrink : 1.0;
                float ht = t.height * s, hw = t.halfWidth;
                float3 p = t.pos;
                float r = _VcoGrassLean.w > 0.5 ? ht / (abs(p.x - _VcoGrassLean.x) + abs(p.z - _VcoGrassLean.z) + ht + 1e-5) : 0.0;
                float a = t.yaw + asin(saturate(r));
                float lean = r * ht;
                float ca = cos(a), sa = sin(a);
                float3 b0 = float3(p.x + ca * hw, p.y, p.z - sa * hw);
                float3 b1 = float3(p.x - ca * hw, p.y, p.z + sa * hw);
                // wind on the top edge (both phases sets as the client's AncGrass)
                float A = _VcoGrassWind.x, k = _VcoGrassWind.y;
                float wx = A * sin((0.2 * p.x * p.x + 0.4 * p.z * p.z) * k + _VcoGrassPh1.x) * sin(0.27 * p.x + 0.33 * p.z + sin(_VcoGrassPh0.z) + _VcoGrassPh0.x);
                float wz = A * sin((0.1 * p.x + 0.3 * p.z) * p.z * k + _VcoGrassPh1.y) * cos(0.3 * p.x + 0.2 * p.z + sin(_VcoGrassPh0.w) + _VcoGrassPh0.y);
                float3 top = float3(lean * sa + wx, ht, lean * ca + wz);
                // triangles B0-B1-T1, B0-T1-T0
                uint c = vid % 6u;
                bool isTop = c == 2u || c == 4u || c == 5u;
                bool right = c == 1u || c == 2u || c == 4u;
                float3 w = (right ? b1 : b0) + (isTop ? top : 0);
                float cols = max(_Frames.x, 1.0), rows = max(_Frames.y, 1.0);
                float fc = (float)(frame & ((uint)cols - 1u)), fr = (float)((frame / (uint)rows) & ((uint)rows - 1u));
                float u = (fc + (right ? 1.0 : 0.0)) / cols;
                float vD3D = (fr + (isTop ? 0.0 : 1.0)) / rows;
                o.uv = float2(u, 1.0 - vD3D);
                o.pos = TransformWorldToHClip(w);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                // mip bias: the far mips of an alpha-tested atlas lose their blades (alpha coverage), the 2004 card kept them
                half4 t = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, -1.5);
                clip(t.a - 80.0 / 255.0);
                float3 amb = _Ambient.rgb * (_VcoTintSet > 0.5 ? _VcoUnbakedTint.rgb : float3(1, 1, 1));
                float3 c = SRGBToLinear(saturate(LinearToSRGB(t.rgb) * 2.0 * amb));
                c = MixFog(c, i.fog);
                return half4(c, t.a);
            }
            ENDHLSL
        }
    }
}
