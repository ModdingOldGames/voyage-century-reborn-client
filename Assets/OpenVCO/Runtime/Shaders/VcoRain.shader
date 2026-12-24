// Falling rain and its splashes round the camera (World/Sky/CityWeatherFx.cs). One mesh each, placed here in the vertex
// shader: every drop falls through a box that travels with the camera, and none is drawn below the top surface of its place
// (roof, awning, street), so arcades, gates and porches stay dry.
Shader "OpenVCO/Rain"
{
    Properties { _Splash ("0 falling drops, 1 splashes", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+60" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "VcoRain.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Splash;
            CBUFFER_END
            float4 _VcoRainColor;   // rgb the light on the drops, a their strength
            float4 _VcoRainFall;    // metres the rain has fallen and drifted so deep (xyz)
            float4 _VcoRainSpeed;   // metres a second now (xyz), w share of the drops that fall
            float4 _VcoRainSea;     // x height of the sea, y 1 = there is one
            struct A { float4 pos : POSITION; float4 rnd : TEXCOORD0; }; // pos.x -1..1 across, pos.y 0..1 along, pos.z 0..1 number
            struct V { float4 pos : SV_POSITION; float3 uv : TEXCOORD0; float alpha : TEXCOORD1; };

            V Gone() { V o; o.pos = float4(0, 0, -2, 1); o.uv = 0; o.alpha = 0; return o; }

            float Pixel(float3 world) // metres one pixel covers there
            {
                return distance(world, _WorldSpaceCameraPos) * 2.0 / max(abs(UNITY_MATRIX_P._m11) * _ScreenParams.y, 1.0);
            }

            float Ground(float2 xz)
            {
                float2 p = (xz - _VcoRoofRect.xy) * 2.0 - 0.5;
                int2 c = (int2)floor(p);
                float2 f = p - floor(p);
                float4 h = float4(VcoRoofCell(c), VcoRoofCell(c + int2(1, 0)), VcoRoofCell(c + int2(0, 1)), VcoRoofCell(c + int2(1, 1)));
                float lo = min(min(h.x, h.y), min(h.z, h.w)), hi = max(max(h.x, h.y), max(h.z, h.w));
                return hi - lo < 0.5 ? lerp(lerp(h.x, h.y, f.x), lerp(h.z, h.w, f.x), f.y) : VcoRoofTop(xz);
            }

            V Drop(A i)
            {
                float deep = step(0.62, frac(i.pos.z * 7.31 + i.rnd.w));
                float3 box = lerp(float3(17, 13, 17), float3(46, 24, 46), deep);
                float3 cam = _WorldSpaceCameraPos;
                float3 fallen = _VcoRainFall.xyz * float3(1, 0.88 + 0.24 * i.rnd.w, 1);
                float3 at = frac(i.rnd.xyz + (fallen - cam) / box) - 0.5;
                float3 p = cam + at * box;
                float floorY = max(VcoRoofTop(p.xz), _VcoRainSea.y > 0.5 ? _VcoRainSea.x : -1000.0);
                if (p.y < floorY) return Gone();
                float3 dir = normalize(_VcoRainSpeed.xyz);
                float len = lerp(0.28, 0.62, _VcoRainState.x) * lerp(0.8, 1.3, i.rnd.w) * lerp(1.0, 1.7, deep);
                float3 side = normalize(cross(dir, p - cam) + 1e-5);
                float wide = lerp(0.003, 0.005, _VcoRainState.x) * lerp(1.0, 1.8, deep), px = Pixel(p) * 0.65;
                float w = max(wide, px);
                float3 world = p - dir * len * i.pos.y + side * (w * i.pos.x);
                V o;
                o.pos = TransformWorldToHClip(world);
                o.uv = float3(i.pos.xy, 0);
                float d = length(at.xz) * box.x, near = distance(p, cam);
                o.alpha = _VcoRainColor.a * sqrt(wide / w) * saturate((near - 1.2) / 3.5) * saturate((0.5 * box.x - d) / (0.16 * box.x)) * lerp(1.0, 0.75, deep);
                return o;
            }

            V Splash(A i)
            {
                float at = _VcoRainState.w * (2.6 + i.rnd.w) + i.rnd.z;
                float life = frac(at), turn = fmod(floor(at), 97.0);
                float2 cam = _WorldSpaceCameraPos.xz;
                const float box = 26.0;
                float2 r = frac(VcoRainHash(i.rnd.xy * 311.0 + turn * 1.7).xy - cam / box) - 0.5;
                float3 p = float3(cam.x + r.x * box, 0, cam.y + r.y * box);
                p.y = Ground(p.xz);
                if (_VcoRainSea.y > 0.5) p.y = max(p.y, _VcoRainSea.x);
                if (p.y < -500.0) return Gone();
                float3 to = _WorldSpaceCameraPos - p;
                float3 side = normalize(float3(to.z, 0, -to.x) + 1e-5);
                float size = lerp(0.05, 0.10, i.rnd.w) * lerp(0.75, 1.2, _VcoRainState.x);
                float3 world = p + side * (size * i.pos.x) + float3(0, 0.012 + size * 1.2 * i.pos.y, 0);
                V o;
                o.pos = TransformWorldToHClip(world);
                o.uv = float3(i.pos.xy, life);
                o.alpha = _VcoRainColor.a * 1.05 * saturate(size * 0.5 / Pixel(p)) * saturate((0.5 * box - length(r) * box) / 3.0);
                return o;
            }

            V vert(A i)
            {
                if (i.pos.z >= _VcoRainSpeed.w) return Gone();
                if (_Splash > 0.5) return Splash(i);
                return Drop(i);
            }

            half4 frag(V i) : SV_Target
            {
                float a;
                if (_Splash > 0.5)
                {
                    // three small beads thrown up and apart, and the flat foot of the splash
                    float t = i.uv.z, h = 4.0 * t * (1.0 - t) * 0.75;
                    float2 p = float2(i.uv.x, i.uv.y);
                    float r = 0.10 * (1.0 - 0.5 * t);
                    float b = min(length(p - float2(0.75 * t, h)), min(length(p - float2(-0.75 * t, h * 0.8)), length(p - float2(0.12 * t, h * 1.2))));
                    a = smoothstep(r, r * 0.35, b) + smoothstep(0.12, 0.0, i.uv.y) * smoothstep(t + 0.15, t, abs(i.uv.x)) * 0.6 * (1.0 - t);
                    a *= 1.0 - t * t;
                }
                else a = (1.0 - i.uv.x * i.uv.x) * smoothstep(0.0, 0.25, i.uv.y) * (1.0 - 0.75 * i.uv.y);
                return half4(_VcoRainColor.rgb, saturate(a * i.alpha));
            }
            ENDHLSL
        }
    }
}
