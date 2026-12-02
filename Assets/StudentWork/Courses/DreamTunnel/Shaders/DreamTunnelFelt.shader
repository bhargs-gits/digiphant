// Stylised, self-lit felt/dyed-paper layers for the Dream Tunnel.
// Hue comes from distance to the camera (near: cobalt/teal, then violet/lavender, then a
// magenta glow at the vanishing point), so the look holds wherever the elephant is.
// Vertex colours carry data written by DreamTunnel.cs, not final colour:
//   R = dye mix (0 cobalt/violet .. 1 teal/lavender), G = shade (0 crease .. 1 torn lip),
//   B = per-layer brightness variation, A = 1 for layers, 0 for the backing wall.
Shader "ABA/DreamTunnelFelt"
{
    Properties
    {
        [Header(Palette)]
        _Crease ("Crease (deep shadow)", Color) = (0.03, 0.04, 0.14, 1)
        _Cobalt ("Near: cobalt", Color) = (0.14, 0.26, 0.66, 1)
        _Teal ("Near: teal", Color) = (0.13, 0.5, 0.7, 1)
        _Violet ("Middle: violet", Color) = (0.4, 0.3, 0.8, 1)
        _Lavender ("Middle: lavender", Color) = (0.66, 0.5, 0.92, 1)
        _Far ("Far: magenta glow", Color) = (0.98, 0.52, 0.92, 1)
        [Header(Distance from camera)]
        _NearDistance ("Near ends at", Float) = 7
        _MidDistance ("Middle peaks at", Float) = 17
        _FarDistance ("Glow peaks at", Float) = 30
        _NearDarkening ("Darken layers right at the lens", Range(0, 1)) = 0.45
        [Header(Glow)]
        _GlowColor ("Glow Colour", Color) = (1, 0.42, 0.88, 1)
        _GlowStrength ("Glow Strength", Range(0, 4)) = 0.9
        [Header(Surface)]
        _Exposure ("Exposure", Range(0, 3)) = 1
        _GrainScale ("Felt Grain Scale", Float) = 24
        _GrainStrength ("Felt Grain Strength", Range(0, 0.5)) = 0.16
        _BlotchScale ("Dye Blotch Scale", Float) = 0.9
        _BlotchStrength ("Dye Blotch Strength", Range(0, 1)) = 0.45
        _SpeckleStrength ("Speckle Strength", Range(0, 1)) = 0.35
        _EdgeLight ("Torn Edge Highlight", Range(0, 1)) = 0.3
        _Fray ("Fibre Fray at Edges", Range(0, 0.3)) = 0.1
        [Header(Contact shadow under the elephant)]
        _ContactStrength ("Contact Shadow Strength", Range(0, 1)) = 0.6
        [HideInInspector] _ContactShadow ("Contact Shadow (set by script)", Vector) = (0, 0, 0, 0)
        [Header(Motion)]
        _Breath ("Breathing Amount", Range(0, 0.2)) = 0.035
        _BreathSpeed ("Breathing Speed", Range(0, 3)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Crease, _Cobalt, _Teal, _Violet, _Lavender, _Far, _GlowColor;
            float _NearDistance, _MidDistance, _FarDistance;
            half _NearDarkening, _GlowStrength, _Exposure;
            float _GrainScale, _BlotchScale;
            half _GrainStrength, _BlotchStrength, _SpeckleStrength, _EdgeLight, _Fray, _ContactStrength;
            float _Breath, _BreathSpeed;
            // Set by DreamTunnel.cs: xyz = elephant position (world), w = shadow radius (0 = off).
            float4 _ContactShadow;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            half4  color      : COLOR;
            float2 uv         : TEXCOORD0;
        };

        float3 Breathe(float3 positionOS, float3 normalOS, float2 uv, half layer)
        {
            float phase = _Time.y * _BreathSpeed + positionOS.z * 0.9 + uv.x * 12.566371;
            return positionOS + normalOS * (sin(phase) * _Breath * (0.4 + 0.6 * uv.y) * layer);
        }

        float Hash13(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        float ValueNoise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float nx00 = lerp(Hash13(i), Hash13(i + float3(1, 0, 0)), f.x);
            float nx10 = lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), f.x);
            float nx01 = lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), f.x);
            float nx11 = lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), f.x);
            return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
        }

        // Ragged, fibrous edge on the torn lip of each layer (uv.y = 1 at the lip).
        void ClipFray(float2 uv, float3 positionOS, half layer)
        {
            float fibres = ValueNoise(float3(uv.x * 900.0, positionOS.z * 3.0, 0.5)) * 0.7
                         + ValueNoise(float3(uv.x * 160.0, positionOS.z, 4.2)) * 0.3;
            clip((1.0 - _Fray * fibres * layer) - uv.y + 0.0001);
        }
        ENDHLSL

        Pass
        {
            Name "DreamTunnelFelt"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half4  color      : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = Breathe(input.positionOS.xyz, input.normalOS, input.uv, input.color.a);
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.positionOS = input.positionOS.xyz;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                ClipFray(input.uv, input.positionOS, input.color.a);
                float3 p = input.positionOS;
                float dist = distance(input.positionWS, _WorldSpaceCameraPos);
                float tMid = smoothstep(_NearDistance, _MidDistance, dist);
                float tFar = smoothstep(_MidDistance, _FarDistance, dist);

                float blotch = ValueNoise(p * _BlotchScale) * 0.65 + ValueNoise(p * _BlotchScale * 2.3 + 7.1) * 0.35;
                half dye = saturate(input.color.r + (blotch - 0.5) * 0.6);
                half3 nearC = lerp(_Cobalt.rgb, _Teal.rgb, dye);
                half3 midC = lerp(_Violet.rgb, _Lavender.rgb, dye);
                half3 baseC = lerp(nearC, midC, tMid);
                baseC = lerp(baseC, _Far.rgb, tFar * (0.45 + 0.55 * dye));
                baseC *= 0.85 + 0.3 * input.color.b;

                half shade = input.color.g;
                half3 c = lerp(_Crease.rgb, baseC, lerp(0.18, 1.05, shade));

                // Watercolour-like dye pooling.
                c *= lerp(1.0, 0.6 + 0.8 * blotch, _BlotchStrength);
                // Felt grain.
                float grain = ValueNoise(p * _GrainScale) * 0.6 + ValueNoise(p * _GrainScale * 2.7 + 3.3) * 0.4;
                c *= 1.0 + (grain - 0.5) * 2.0 * _GrainStrength;
                // Sparse bright fibres.
                float speckle = step(0.992, Hash13(floor(p * 55.0)));
                c += speckle * _SpeckleStrength * (c + 0.04);
                // Torn edges catch the light.
                c += smoothstep(0.75, 1.0, input.uv.y) * _EdgeLight * c;
                // Self-lit glow deep in the tunnel.
                c += tFar * shade * _GlowColor.rgb * _GlowStrength * (0.6 + 0.4 * blotch);
                // Layers right in front of the lens fall into shadow (vignette).
                c *= lerp(1.0 - _NearDarkening, 1.0, smoothstep(1.5, _NearDistance, dist));
                // Soft contact shadow under the elephant.
                if (_ContactShadow.w > 0)
                {
                    float d = distance(input.positionWS.xz, _ContactShadow.xz);
                    float low = 1.0 - smoothstep(0.3, 1.2, input.positionWS.y - _ContactShadow.y);
                    c *= 1.0 - _ContactStrength * low * (1.0 - smoothstep(0.0, _ContactShadow.w, d));
                }
                return half4(c * _Exposure, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                half   layer      : TEXCOORD2;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(Breathe(input.positionOS.xyz, input.normalOS, input.uv, input.color.a));
                output.positionOS = input.positionOS.xyz;
                output.uv = input.uv;
                output.layer = input.color.a;
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                ClipFray(input.uv, input.positionOS, input.layer);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half   layer      : TEXCOORD3;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionCS = TransformObjectToHClip(Breathe(input.positionOS.xyz, input.normalOS, input.uv, input.color.a));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                output.uv = input.uv;
                output.layer = input.color.a;
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                ClipFray(input.uv, input.positionOS, input.layer);
                float3 n = normalize(input.normalWS);
                return half4(frontFace ? n : -n, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
