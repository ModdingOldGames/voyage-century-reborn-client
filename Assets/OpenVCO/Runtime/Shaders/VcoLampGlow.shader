// The glow of lit town lamps (World/Town/TownLampLights): one quad a lamp, turned to the camera in the vertex shader. The quad
// ignores the depth test; instead the vertex shader looks up the depth buffer at a dozen points round the lamp and dims the
// whole glow by the share that is covered. So a halo never floats in front of the wall that hides its lamp, is never cut by
// the wall behind it, and fades instead of flickering behind leaves.
Shader "OpenVCO/LampGlow"
{
    Properties { _Weather ("haze, strength", Vector) = (0, 1, 0, 0) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+40" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Weather;
            CBUFFER_END
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 corner : TEXCOORD0; float4 size : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; float3 col : COLOR; float2 uv : TEXCOORD0; nointerpolation float2 core : TEXCOORD1; };

            static const float2 Taps[12] =
            {
                float2(0, 0), float2(.5, 0), float2(-.5, 0), float2(0, .5), float2(0, -.5),
                float2(.7, .7), float2(-.7, .7), float2(.7, -.7), float2(-.7, -.7), float2(1, 0), float2(-1, 0), float2(0, 1)
            };

            V vert(A i)
            {
                V o = (V)0;
                o.pos = float4(2, 2, 2, 1); // off the screen
                float3 world = TransformObjectToWorld(i.pos.xyz);
                float3 view = TransformWorldToView(world);
                float dist = -view.z;
                if (i.col.a <= 0 || dist < .3) return o;

                float4 clip = TransformWViewToHClip(view);
                float2 pixel = 2.0 / _ScreenParams.xy;                       // of the clip range
                float2 perMetre = float2(UNITY_MATRIX_P._m00, abs(UNITY_MATRIX_P._m11)) / dist;
                float2 centre = clip.xy / clip.w;
                float2 reach = max(i.size.y * .8 * perMetre, pixel * 2.5);
                float seen = 0;
                for (int k = 0; k < 12; k++)
                {
                    float2 ndc = clamp(centre + Taps[k] * reach, -.999, .999);
                    float2 uv = ndc * .5 + .5;
                    #if UNITY_UV_STARTS_AT_TOP
                    if (_ProjectionParams.x < 0) uv.y = 1 - uv.y;
                    #endif
                    float eye = LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r, _ZBufferParams);
                    seen += step(dist - .7 - dist * .01, eye);               // the lamp's own glass and frame do not count
                }
                seen = smoothstep(.05, .75, seen / 12);
                if (seen <= 0) return o;

                float haze = _Weather.x;
                float t = _Time.y, s = i.size.w;
                float flame = 1 + i.size.z * (sin(t * 11.3 + s) * .5 + sin(t * 17.9 + s * 2.3) * .3 + sin(t * 5.1 + s * 3.7) * .4) * saturate(30 / dist);
                float halo = i.size.x * (1 + .7 * haze);
                // far away the glass stays a point of a few pixels, so it does not crawl or sparkle
                float2 radius = max(halo * perMetre, pixel * 5);
                o.pos = float4((centre + i.corner * radius) * clip.w, clip.zw);
                #if UNITY_REVERSED_Z
                o.pos.z = max(o.pos.z, 1e-5 * clip.w);
                #endif
                o.uv = i.corner;
                o.core = float2(max(i.size.y / halo, .16 * saturate(dist / 60)), haze);
                float fog = saturate(ComputeFogFactor(clip.z));
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                fog = saturate(ComputeFogIntensity(fog));
                #else
                fog = 1;
                #endif
                float away = saturate((260 - dist) / 120);
                o.col = i.col.rgb * (i.col.a * seen * flame * _Weather.y * fog * away * saturate((dist - .3) / 1.2));
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float d = length(i.uv);
                clip(1 - d);
                float haze = i.core.y, core = i.core.x;
                float glass = 1 - smoothstep(core * .35, core * 1.15, d);
                float air = 1 - d;
                float glow = air * air * (.16 + .1 * haze) + pow(air, 5) * .4;
                return half4(i.col * (glow + glass * lerp(.75, .4, haze)) + glass * dot(i.col, .333) * .25, 0);
            }
            ENDHLSL
        }
    }
}
