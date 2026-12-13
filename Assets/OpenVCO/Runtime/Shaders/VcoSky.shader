// Sky box from the client's TEXTURES/WEATHER/SKIES/<n>/sky_side (4 stacked side panels) and sky_up, tinted by the
// hourly weather SkyColor and faded into the fog colour at the horizon; _BaseMap2 / _Blend cross-fade into the next hour's picture.
Shader "OpenVCO/Sky"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseMap2 ("Next hour's texture", 2D) = "white" {}
        _Blend ("Share of the next hour", Range(0, 1)) = 0
        _Tint ("Tint", Color) = (1,1,1,1)
        _FogColor ("Horizon fog", Color) = (0.8,0.85,0.9,1)
        _HorizonFade ("Horizon fade", Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-100" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BaseMap2);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float4 _Tint; float4 _FogColor; float _HorizonFade; float _Blend;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float h : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                #if UNITY_REVERSED_Z
                    o.pos.z = o.pos.w * 1e-6;
                #else
                    o.pos.z = o.pos.w * (1 - 1e-6);
                #endif
                o.uv = i.uv;
                o.h = i.pos.y;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                // the hourly 0.70 sky pictures cross-fade over the hour (SkyDome.Apply) instead of swapping at the half hour
                c = lerp(c, SAMPLE_TEXTURE2D(_BaseMap2, sampler_BaseMap, i.uv).rgb, _Blend);
                c *= _Tint.rgb;
                float f = saturate(i.h / max(_HorizonFade, 1e-3));
                c = lerp(_FogColor.rgb, c, f);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
