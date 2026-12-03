// Squares peeling off the elephant in the End of the World (ElephantDissolve's particles).
// A flat square in the particle's colour (skin grey or paper white) with a pencilled edge,
// two-sided, fading with the particle's alpha, fogged so far flakes melt into the white.
Shader "ABA/Circus/Elephant Flake"
{
    Properties
    {
        _Pencil ("Pencil", Color) = (0.22, 0.22, 0.24, 1)
        _Edge ("Pencil edge width (of the square)", Range(0, 0.3)) = 0.1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Flake"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Pencil;
                half _Edge;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 d = min(input.uv, 1.0 - input.uv);
                float m = min(d.x, d.y);
                float aa = fwidth(m);
                half edge = 1.0 - smoothstep(_Edge - aa, _Edge + aa, m);
                half3 c = lerp(input.color.rgb, _Pencil.rgb, edge * 0.85);
                c = MixFog(c, input.fog);
                return half4(c, input.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
