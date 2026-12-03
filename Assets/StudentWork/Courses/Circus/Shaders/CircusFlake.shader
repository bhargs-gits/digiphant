// Paper flakes coming off the End of the World as it dissolves (SketchDissolve's particles).
// A flat square of tinted paper (vertex colour) with a pencilled edge, two-sided, fading with
// vertex alpha, and fogged like everything else so far flakes melt into the white.
Shader "ABA/Circus/Flake"
{
    Properties
    {
        _Ink ("Pencil", Color) = (0.3, 0.3, 0.32, 1)
        _Edge ("Pencil Edge Width (of the square)", Range(0, 0.3)) = 0.09
        _EdgeInk ("Pencil Edge Darkness", Range(0, 1)) = 0.65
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
                half4 _Ink;
                half _Edge, _EdgeInk;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                half   fog        : TEXCOORD1;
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
                half edge = 1.0 - smoothstep(_Edge * 0.6, _Edge, min(d.x, d.y));
                half3 c = lerp(input.color.rgb, _Ink.rgb, edge * _EdgeInk);
                c = MixFog(c, input.fog);
                return half4(c, input.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
