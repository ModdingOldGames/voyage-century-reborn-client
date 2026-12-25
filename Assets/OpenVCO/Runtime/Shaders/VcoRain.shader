// Falling rain and its splashes round the camera (World/Sky/CityWeatherFx.cs). One mesh each, placed here in the vertex
// shader: every drop falls through a box that travels with the camera, and none is drawn below the top surface of its place
// (roof, awning, street), so arcades, gates and porches stay dry.
Shader "OpenVCO/Rain"
{
    Properties
    {
        _Splash ("0 falling drops, 1 splashes", Float) = 0
        _Deck ("1 the storm at sea before the ship (WeatherFx)", Float) = 0
        _DeckColor ("drops, strength", Vector) = (0, 0, 0, 0)
        _DeckFall ("fallen, share", Vector) = (0, 0, 0, 0)
        _DeckWay ("way, sea", Vector) = (0, -1, 0, 0)
        _DeckMiddle ("middle", Vector) = (0, 0, 0, 0)
        _DeckHull ("half beam, half length, height, seconds", Vector) = (0, 0, 0, 0)
        _DeckShipX ("ship to world, row x", Vector) = (1, 0, 0, 0)
        _DeckShipY ("ship to world, row y", Vector) = (0, 1, 0, 0)
        _DeckShipZ ("ship to world, row z", Vector) = (0, 0, 1, 0)
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "VcoRain.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Splash, _Deck;
                float4 _DeckColor;  // rgb the drops, a their strength
                float4 _DeckFall;   // metres fallen and drifted, wrapped by the box (xyz); w share of the drops that fall
                float4 _DeckWay;    // the way they fall (xyz, length 1); w height of the sea
                float4 _DeckMiddle; // middle of their box (xyz)
                float4 _DeckHull;   // own ship: half its beam, half its length, how high splashes are looked for; w seconds
                float4 _DeckShipX, _DeckShipY, _DeckShipZ; // own ship to world, by rows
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

            // ---- the storm at sea: drops between the camera and the ship. Those of WeatherFx fall 25 m and more before the
            // sea camera, which is behind the ship. The depth buffer knows the ship and its sails, not the sea (drawn later), so
            // a drop shows where the ship stands close behind it and the rain over the sea stays as it is.
            static const float3 DeckBox = float3(40, 32, 40); // as WeatherFx.DeckBox

            float2 DeckPoint(float3 world, out float eye) // where on the screen, 0..1; eye = metres before the camera
            {
                float4 c = TransformWorldToHClip(world);
                eye = -TransformWorldToView(world).z;
                float2 uv = c.xy / max(c.w, 1e-4) * 0.5 + 0.5;
                #if UNITY_UV_STARTS_AT_TOP
                if (_ProjectionParams.x < 0) uv.y = 1.0 - uv.y;
                #endif
                return uv;
            }

            float DeckScene(float2 uv) { return LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r, _ZBufferParams); }

            bool OffScreen(float2 uv) { return any(uv < 0.001) || any(uv > 0.999); }

            // something of the ship hides that point from the camera
            bool DeckHidden(float3 world, float slack)
            {
                float eye;
                float2 uv = DeckPoint(world, eye);
                return !OffScreen(uv) && eye > DeckScene(uv) + slack;
            }

            V DeckDrop(A i)
            {
                if (i.pos.z >= _DeckFall.w) return Gone();
                float3 p = _DeckMiddle.xyz + (frac(i.rnd.xyz + (_DeckFall.xyz - _DeckMiddle.xyz) / DeckBox) - 0.5) * DeckBox;
                float eye;
                float2 uv = DeckPoint(p, eye);
                if (eye < 3.0 || p.y < _DeckWay.w || any(uv < -0.05) || any(uv > 1.05)) return Gone();
                float3 way = _DeckWay.xyz;
                // seen from above, a drop in the dry (under a deck, a stern gallery) has the ship over it
                for (int k = 1; k <= 3; k++) if (DeckHidden(p - way * k, 0.25)) return Gone();
                float len = lerp(0.28, 0.45, i.rnd.w);
                float w = max(0.008, Pixel(p) * 0.55); // as thin as those over the sea and as bright
                float3 side = normalize(cross(way, p - _WorldSpaceCameraPos) + 1e-5);
                V o;
                o.pos = TransformWorldToHClip(p - way * len * i.pos.y + side * (w * i.pos.x));
                o.uv = float3(i.pos.xy, 0);
                o.alpha = _DeckColor.a * smoothstep(3.0, 7.0, eye);
                return o;
            }

            float3 OnShip(float3 p) { float4 q = float4(p, 1); return float3(dot(_DeckShipX, q), dot(_DeckShipY, q), dot(_DeckShipZ, q)); }

            V DeckSplash(A i)
            {
                if (i.pos.z >= _DeckFall.w) return Gone();
                float at = _DeckHull.w * (3.0 + i.rnd.w) + i.rnd.z;
                float life = frac(at), turn = fmod(floor(at), 97.0);
                float2 r = VcoRainHash(i.rnd.xy * 311.0 + turn * 1.7).xy * 2.0 - 1.0;
                // down from above the hull to the first surface: a deck, or the roof over it
                float3 foot = 0;
                float high = _DeckHull.z, low = 0.0;
                bool hit = false;
                for (int k = 0; k <= 20; k++)
                {
                    float y = _DeckHull.z * (1.0 - k / 20.0);
                    if (DeckHidden(OnShip(float3(r.x * _DeckHull.x, y, r.y * _DeckHull.y)), 0.02)) { low = y; hit = true; break; }
                    high = y;
                }
                if (!hit || high >= _DeckHull.z) return Gone();
                for (int j = 0; j < 5; j++)
                {
                    float y = 0.5 * (high + low);
                    foot = OnShip(float3(r.x * _DeckHull.x, y, r.y * _DeckHull.y));
                    if (DeckHidden(foot, 0.02)) low = y; else high = y;
                }
                float eye, e1, e2;
                float2 uv = DeckPoint(foot, eye);
                // the line went behind a sail or a mast instead of meeting a surface
                if (OffScreen(uv) || eye > 70.0 || abs(eye - DeckScene(uv)) > 0.25) return Gone();
                // level ground only: a hand to the side the surface is as high
                float3 a = foot + 0.2 * float3(_DeckShipX.x, _DeckShipY.x, _DeckShipZ.x), b = foot + 0.2 * float3(_DeckShipX.z, _DeckShipY.z, _DeckShipZ.z);
                float2 ua = DeckPoint(a, e1), ub = DeckPoint(b, e2);
                if (abs(e1 - DeckScene(ua)) > 0.12 || abs(e2 - DeckScene(ub)) > 0.12) return Gone();
                float3 to = _WorldSpaceCameraPos - foot;
                float3 side = normalize(float3(to.z, 0, -to.x) + 1e-5);
                float size = lerp(0.07, 0.13, i.rnd.w);
                V o;
                o.pos = TransformWorldToHClip(foot + side * (size * i.pos.x) + float3(0, 0.03 + size * 1.2 * i.pos.y, 0));
                o.uv = float3(i.pos.xy, life);
                o.alpha = _DeckColor.a * saturate(size * 0.6 / Pixel(foot)) * smoothstep(70.0, 50.0, eye);
                return o;
            }

            // 1 where the ship stands close behind the drop, 0 before the sea and far things: there WeatherFx's own drops fall
            float DeckBehind(float4 pos)
            {
                float2 uv = pos.xy / _ScaledScreenParams.xy;
                float raw = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r;
                float eye = LinearEyeDepth(raw, _ZBufferParams);
                if (eye > 110.0) return 0.0;
                #if !UNITY_REVERSED_Z
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 world = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                return smoothstep(110.0, 65.0, eye) * smoothstep(0.3, 1.5, world.y - _DeckWay.w); // the hull under water is sea
            }

            V vert(A i)
            {
                if (_Deck > 0.5)
                {
                    if (_Splash > 0.5) return DeckSplash(i);
                    return DeckDrop(i);
                }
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
                else if (_Deck > 0.5) a = (1.0 - 0.4 * i.uv.x * i.uv.x) * smoothstep(0.0, 0.15, i.uv.y) * (1.0 - 0.45 * i.uv.y);
                else a = (1.0 - i.uv.x * i.uv.x) * smoothstep(0.0, 0.25, i.uv.y) * (1.0 - 0.75 * i.uv.y);
                if (_Deck > 0.5) return half4(_DeckColor.rgb, saturate(a * i.alpha) * (_Splash > 0.5 ? 1.0 : DeckBehind(i.pos)));
                return half4(_VcoRainColor.rgb, saturate(a * i.alpha));
            }
            ENDHLSL
        }
    }
}
