// Billboard particles for the client's particles.ini techniques: particles_fire = additive, particles = alpha blend,
// particles_inv = inverse colour (darkens what is behind, used for black smoke).
Shader "OpenVCO/Particle"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
        _Inverse ("Inverse colour", Float) = 0
        _LumAlpha ("Alpha from luminance (textures without alpha)", Float) = 0
        _BaseColor ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "VcoGammaAdd.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; float _SrcBlend, _DstBlend, _Inverse, _LumAlpha; float4 _BaseColor;
            CBUFFER_END
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.col = i.col; o.uv = i.uv * (_BaseMap_ST.xy == 0 ? 1 : _BaseMap_ST.xy) + _BaseMap_ST.zw; o.fog = ComputeFogFactor(o.pos.z); return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                // Particles_Inv: colour = texture x diffuse alpha (blenddiffusealpha against a black tfactor), dst x (1 - colour)
                if (_Inverse > 0.5) return half4(t.rgb * i.col.a * _BaseColor.a, 1);
                if (_LumAlpha > 0.5) t.a *= saturate(max(t.r, max(t.g, t.b)) * 1.5);
                t *= i.col * _BaseColor;
                // additive (particles_fire, effect models): the original's gamma-space add (VcoGammaAdd.hlsl)
                if (_DstBlend < 1.5) { t.rgb = VcoGammaAdd(t.rgb, t.a, i.pos); t.rgb = MixFogColor(t.rgb, half3(0,0,0), i.fog); return half4(t.rgb, 1); }
                t.rgb = MixFog(t.rgb, i.fog);
                return t;
            }
            ENDHLSL
        }
    }
}
