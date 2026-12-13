// Unlit vertex-coloured geometry (ship rigging lines, cannonballs), with fog and the time-of-day tint.
Shader "OpenVCO/Line"
{
    Properties { _Color ("Color", Color) = (0.2,0.15,0.1,1) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
            CBUFFER_END
            float4 _VcoUnbakedTint; float _VcoTintSet;
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float fog : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.fog = ComputeFogFactor(o.pos.z); return o; }
            half4 frag(V i) : SV_Target
            {
                half3 c = _Color.rgb;
                if (_VcoTintSet > 0.5) c *= _VcoUnbakedTint.rgb;
                return half4(MixFog(c, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
