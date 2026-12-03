// Soft additive glow on a quad (uv 0..1): pools of lantern light on the ground, stars, the moon.
// A solid disc out to Core (mottled like the moon if Mottle > 0), plus a halo that fades to the edge.
// Colour = Color x vertex colour (alpha scales it). Ignores fog, so the moon and stars stay bright.
Shader "ABA/Circus/Glow"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        _Core ("Solid Disc Radius", Range(0, 1)) = 0
        _Soft ("Disc Edge Softness", Range(0.001, 0.5)) = 0.03
        _Halo ("Halo", Range(0, 2)) = 1
        _HaloPower ("Halo Falloff", Range(0.5, 8)) = 2
        _Mottle ("Mottle (moon)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Core, _Soft, _Halo, _HaloPower, _Mottle;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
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
                float r = length(input.uv * 2.0 - 1.0);
                half core = _Core > 0 ? 1.0 - smoothstep(_Core - _Soft, _Core, r) : 0;
                half mottle = 1.0 - _Mottle * (0.55 * Noise(input.uv * 9.0) + 0.3 * Noise(input.uv * 23.0 + 3.1));
                half halo = pow(saturate(1.0 - r), _HaloPower) * _Halo * (1.0 - core);
                half3 c = _Color.rgb * input.color.rgb * (core * mottle + halo) * input.color.a;
                return half4(c, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
