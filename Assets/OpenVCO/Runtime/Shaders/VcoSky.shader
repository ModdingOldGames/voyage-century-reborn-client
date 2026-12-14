// Sky box with the same blended sky panels used by water reflections.
Shader "OpenVCO/Sky"
{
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
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "VcoSkySampling.hlsl"
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 direction : TEXCOORD0; };
            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                #if UNITY_REVERSED_Z
                    o.pos.z = o.pos.w * 1e-6;
                #else
                    o.pos.z = o.pos.w * (1 - 1e-6);
                #endif
                o.direction = i.pos.xyz;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                return half4(VcoSampleSky(i.direction, -1.0), 1);
            }
            ENDHLSL
        }
    }
}
