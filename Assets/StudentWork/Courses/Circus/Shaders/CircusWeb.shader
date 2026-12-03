// Spider silk for the nasty tunnels (TunnelWebs, CircusWebBarriers), built by WebWeaver.
// Two kinds of geometry in one mesh:
//   strands  thin ribbons turned to face the camera in the vertex shader. Never thinner than about a
//            pixel (thinner ones fade instead), so distant threads don't shimmer.
//   sheets   gauze stretched between threads: flat triangles, streaky and holed.
// Vertex data: normal = the strand's direction; uv0 = (along 0..1, side -1/+1) or the sheet's uv;
// uv1 = (width, kind 0 strand / 1 sheet, random 0..1, unused); uv2 = where it shrinks to when torn
// (the wall it hangs from); colour = tint and opacity.
// _Tear (0..1, per renderer via a MaterialPropertyBlock) pulls everything back to its anchor and
// lets it sag there: what's left of a torn web. Colour darkens with distance (_Falloff) and picks up
// a cold light near _GlowPos (xyz, radius in w: the tunnel's far end).
Shader "ABA/Circus/Web"
{
    Properties
    {
        _Color ("Silk", Color) = (0.62, 0.58, 0.54, 1)
        _DeepColor ("Far Silk", Color) = (0.05, 0.045, 0.05, 1)
        _Falloff ("Darkening Distance", Float) = 9
        _Opacity ("Opacity", Range(0, 2)) = 1
        _Sheen ("Sheen", Range(0, 2)) = 0.7
        _Sway ("Sway", Range(0, 0.3)) = 0.05
        _Tear ("Tear", Range(0, 1)) = 0
        _GlowPos ("Glow Position (xyz) and Radius (w)", Vector) = (0, 0, 0, 0)
        [HDR] _GlowColor ("Glow Colour", Color) = (0.45, 0.6, 0.95, 1)
        _NearFade ("Fade Inside (distance from camera)", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Web"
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
                half4 _Color, _DeepColor, _GlowColor;
                float4 _GlowPos;
                float _Falloff, _Opacity, _Sheen, _Sway, _Tear, _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 data       : TEXCOORD1;
                float3 anchor     : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4  color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 shade      : TEXCOORD1;   // sheet flag, random, light, fog factor
            };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float width = input.data.x, sheet = input.data.y, random = input.data.z;
                float3 p = input.positionOS.xyz;

                // Slow breathing sway, strongest mid-strand (sheets move with their threads).
                float along = sheet > .5 ? .5 : input.uv.x;
                float swing = sin(along * PI) * _Sway;
                p += float3(sin(_Time.y * (.7 + random) + random * 40.0), sin(_Time.y * (.5 + random * .8) + random * 17.0) * .6,
                            cos(_Time.y * (.6 + random * .7) + random * 23.0)) * swing;

                // Torn: shrink back to the anchor (staggered), then hang down a little from it.
                float k = saturate(_Tear * 1.4 - random * .4);
                float ease = 1.0 - pow(1.0 - k, 3.0);
                float3 rest = input.anchor + (p - input.anchor) * .22;
                rest.y -= .35 * length(p - input.anchor) * .15 + .1;
                p = lerp(p, rest, ease);

                float3 positionWS = TransformObjectToWorld(p);
                float3 toCamera = GetCameraPositionWS() - positionWS;
                float distance = length(toCamera);
                float3 view = toCamera / max(distance, 1e-4);
                float light = 1.0;
                half alpha = input.color.a * _Opacity;

                if (sheet < .5)
                {
                    float3 tangent = normalize(TransformObjectToWorldDir(input.normalOS));
                    float3 side = cross(tangent, view);
                    float sideLength = length(side);
                    side = sideLength > 1e-4 ? side / sideLength : float3(0, 1, 0);
                    // About one pixel at this distance; thinner strands are drawn at a pixel and fade.
                    float pixel = 2.0 * distance / (UNITY_MATRIX_P[1][1] * _ScreenParams.y);
                    float drawn = max(width, pixel * 1.1);
                    alpha *= max(saturate(width / drawn), .1);
                    positionWS += side * input.uv.y * drawn * .5;
                    // Threads across the view catch the light; ones pointing at the camera don't.
                    light = lerp(.55, 1.0 + _Sheen, pow(sideLength, 3.0));
                }
                else
                {
                    light = .8;
                }
                // Torn gauze is gone; threads thin out as they shrink.
                alpha *= lerp(1.0, sheet > .5 ? 0.0 : .55, ease);
                alpha *= saturate((distance - .35) / _NearFade);

                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = half4(input.color.rgb, alpha);
                output.uv = input.uv;
                float depthShade = exp(-distance / _Falloff);
                float glow = _GlowPos.w > 0 ? saturate(1.0 - length(positionWS - _GlowPos.xyz) / _GlowPos.w) : 0;
                output.shade = float4(sheet, random, 0, ComputeFogFactor(output.positionCS.z));
                output.color.rgb = lerp(_DeepColor.rgb, input.color.rgb * _Color.rgb * light, depthShade) + _GlowColor.rgb * glow * glow;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half alpha = input.color.a;
                if (input.shade.x > .5)
                {
                    // Gauze: streaks along the threads, broken into holes.
                    float2 uv = input.uv;
                    float streaks = Noise(float2(uv.x * 3.0 + input.shade.y * 13.0, uv.y * 38.0));
                    float clumps = Noise(uv * 5.0 + input.shade.y * 7.0);
                    float holes = smoothstep(.32, .62, Noise(uv * 9.0 + 3.7 + input.shade.y * 5.0) * .6 + clumps * .4);
                    alpha *= saturate(streaks * 1.3 - .15) * holes;
                }
                half3 colour = MixFog(input.color.rgb, input.shade.w);
                return half4(colour, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
