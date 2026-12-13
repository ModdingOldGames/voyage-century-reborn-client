// Weapon swing trails (World/BladeTrails): the 0.70 client's DLL/Techniques/Effects/blade.sha - srcalpha / one blending
// (done in gamma space, VcoGammaAdd.hlsl),
// colour = texture x diffuse, alpha = diffuse alpha only (the texture's alpha is not used), no z write, no culling,
// clamped texture coordinates.
Shader "OpenVCO/BladeTrail"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "VcoGammaAdd.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_linear_clamp);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.col = i.col; o.uv = i.uv; o.fog = ComputeFogFactor(o.pos.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_linear_clamp, i.uv).rgb * i.col.rgb;
                // srcalpha / one in gamma space (VcoGammaAdd.hlsl); fog fades it out towards black
                t = VcoGammaAdd(t, i.col.a, i.pos);
                t = MixFogColor(t, half3(0, 0, 0), i.fog);
                return half4(t, 1);
            }
            ENDHLSL
        }
    }
}
