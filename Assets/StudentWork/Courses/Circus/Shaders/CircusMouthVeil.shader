// A white paper disc over a tunnel mouth (quad, uv 0..1), so the end of the tunnel reads as plain
// white light. _Reveal (0..1, set per renderer by MouthVeil) opens it from the middle outward with
// a soft, slightly ragged edge: 0 = solid white disc, 1 = gone. Unlit and unfogged, like the paper.
Shader "ABA/Circus/Mouth Veil"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Reveal ("Reveal", Range(0, 1)) = 0
        _Soft ("Edge Softness", Range(0.01, 1)) = 0.45
        _Rag ("Edge Raggedness", Range(0, 0.5)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Veil"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Reveal, _Soft, _Rag;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 d = input.uv * 2.0 - 1.0;
                float r = length(d);
                clip(1.0 - r);
                // Torn-paper wobble on the opening's edge, so it isn't a perfect iris.
                float angle = atan2(d.y, d.x);
                float rag = (Noise(float2(angle * 2.5, 0.0)) + 0.5 * Noise(float2(angle * 7.0, 3.7)) - 0.75) * _Rag;
                // The opening's edge travels from the middle (reveal 0) to past the rim (reveal 1).
                float edge = lerp(-_Rag, 1.0 + _Soft + _Rag, _Reveal);
                half alpha = smoothstep(edge - _Soft, edge, r + rag);
                return half4(_Color.rgb, _Color.a * alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
