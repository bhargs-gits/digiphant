// Pencil drawing on white paper, for the End of the World.
//
// Two ways to use it:
//   Fill (Extrude 0, Ink Only 0): a surface shaded with screen-space pencil hatching (darker away
//       from the light), on a fill colour.
//   Ink  (Extrude 1, Ink Only 1): an outline hull. The mesh is a copy of the surface with reversed
//       triangles; each vertex is pushed out along its normal by uv.x, so only the rim shows,
//       as a pencil line. Lines break up where the drawing is fading.
//
// Vertex colour alpha is "how much has been drawn": 1 = fully drawn, 0 = blank paper. Vertex
// colour RGB tints the fill (paper scraps, floor tiles); white leaves it as it is.
// Flutter: vertices with uv.y > 0 bob and sway gently; uv.y is their phase, so a quad whose
// corners share it moves as one piece (drifting paper scraps).
// The lines "boil" (redraw slightly differently a few times a second), like hand-drawn animation.
// Uses the scene fog, so things fade into the white with distance when the fog is white.
// Trail (WorldTrailDissolve): where _Trail is on, the places the elephant has walked past break
// into squares that turn to blank, pencil-edged paper and then vanish (driven by global values).
Shader "ABA/Circus/Sketch"
{
    Properties
    {
        _Paper ("Paper", Color) = (1, 1, 1, 1)
        _Fill ("Fill", Color) = (0.9, 0.9, 0.89, 1)
        _Ink ("Pencil", Color) = (0.3, 0.3, 0.32, 1)

        [Header(Hatching)]
        _Hatch ("Hatching From Light", Range(0, 2)) = 1
        _HatchBias ("Hatching Everywhere", Range(0, 1)) = 0
        _HatchInk ("Hatching Darkness", Range(0, 1)) = 0.7
        _HatchSpacing ("Hatch Spacing (pixels)", Range(2, 20)) = 6
        _LightDir ("Light Direction", Vector) = (-0.5, 0.75, -0.45, 0)
        _Grain ("Paper Grain", Range(0, 0.2)) = 0.03

        [Header(Outline hull)]
        _Extrude ("Extrude (outline hull)", Range(0, 1)) = 0
        _InkOnly ("Ink Only (outline hull)", Range(0, 1)) = 0
        _Jitter ("Line Wobble", Range(0, 1.5)) = 0.7
        _Break ("Break Up When Fading", Range(0, 1.5)) = 0.9
        _Gaps ("Gaps", Range(0, 0.6)) = 0.12
        _BreakScale ("Gap Scale", Range(0.1, 10)) = 2.2

        _Fog ("Scene Fog", Range(0, 1)) = 1
        _Flutter ("Flutter (units)", Range(0, 1)) = 0

        [Header(Animation)]
        _Boil ("Redraws Per Second", Range(0, 24)) = 6

        [Header(Dissolving behind the elephant)]
        _Trail ("Dissolve Behind The Elephant (set by WorldTrailDissolve)", Range(0, 1)) = 0

        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Paper, _Fill, _Ink;
            half _Hatch, _HatchBias, _HatchInk, _Grain;
            float _HatchSpacing;
            float4 _LightDir;
            float _Extrude, _InkOnly, _Jitter, _Break, _Gaps, _BreakScale, _Boil, _Fog, _Flutter;
            float _Trail;
        CBUFFER_END

        // Set globally by WorldTrailDissolve (all zero, so off, until it runs).
        TEXTURE2D(_TrailMap); SAMPLER(sampler_TrailMap);   // per spot: r = when the elephant passed, g = how strongly
        float4x4 _TrailWorldToCourse;
        float4 _TrailMapRect;   // course x, z of the map's corner; 1 / its width, 1 / its depth
        float4 _TrailParams;    // now, delay, 1 / duration, square size (0 = off)
        float4 _TrailLook;      // paper band, floor height (course), how much higher squares go first, pencil width

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            half4  color      : COLOR;
            float2 uv         : TEXCOORD0;
        };

        float Hash31(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.yzx + 33.33);
            return frac((p.x + p.y) * p.z);
        }

        float ValueNoise(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1, 0, 0)), f.x),
                             lerp(Hash31(i + float3(0, 1, 0)), Hash31(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash31(i + float3(0, 0, 1)), Hash31(i + float3(1, 0, 1)), f.x),
                             lerp(Hash31(i + float3(0, 1, 1)), Hash31(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        float BoilFrame() { return _Boil > 0 ? floor(_Time.y * _Boil) : 0; }

        // The outline hull: pushed out along the normal by uv.x, wobbling a little each redraw.
        float3 SketchPosition(float3 positionOS, float3 normalOS, float2 uv)
        {
            if (_Flutter > 0 && uv.y > 0)
            {
                float t = _Time.y, phase = uv.y * 6.2831853;
                positionOS += float3(sin(t * 0.53 + phase * 2.0) * 0.5, sin(t * 1.1 + phase), cos(t * 0.71 + phase * 3.0) * 0.5) * _Flutter;
            }
            if (_Extrude <= 0) return positionOS;
            float wobble = ValueNoise(positionOS * 2.3 + BoilFrame() * 17.13) - 0.5;
            return positionOS + normalOS * uv.x * _Extrude * max(0.2, 1.0 + wobble * _Jitter * 2.0);
        }

        // Pencil lines skip in places, more so where the drawing fades out.
        void ClipInk(float3 positionWS, half drawn)
        {
            if (_InkOnly < 0.5) return;
            float n = ValueNoise(positionWS * _BreakScale + BoilFrame() * 3.1);
            clip(n - _Gaps - (1.0 - drawn) * _Break);
            clip(drawn - 0.02);
        }

        // Behind the elephant: squares (cubes, in course space) go in a random order, upper ones a
        // little sooner; each is blank paper with a pencilled edge for a moment, then is gone.
        // Clips the gone ones; returns x = 1 on a paper square, y = its pencil edge.
        float2 TrailDissolve(float3 positionWS, float3 normalWS)
        {
            if (_Trail <= 0 || _TrailParams.w <= 0) return 0;
            float size = _TrailParams.w;
            float3 cp = mul(_TrailWorldToCourse, float4(positionWS, 1.0)).xyz;
            float3 cell = floor(cp / size);
            float2 uv = ((cell.xz + 0.5) * size - _TrailMapRect.xy) * _TrailMapRect.zw;
            if (any(uv < 0.0) || any(uv > 1.0)) return 0;
            float2 touch = SAMPLE_TEXTURE2D_LOD(_TrailMap, sampler_TrailMap, uv, 0).rg;
            float d = touch.y * saturate((_TrailParams.x - touch.x - _TrailParams.y) * _TrailParams.z);
            if (d <= 0) return 0;
            float high = saturate((cp.y - _TrailLook.y) / 14.0);
            float order = Hash31(cell * 1.618 + 17.0) * (1.0 - _TrailLook.z * high);
            float band = _TrailLook.x * saturate(d * 8.0);
            clip(order - d);
            if (_InkOnly > 0.5) { clip(order - d - band); return 0; }   // outlines go with the colour
            if (order >= d + band) return 0;
            // Pencil round the square, in the two directions along the surface.
            float3 f = abs(frac(cp / size) - 0.5);
            float3 n = abs(normalWS);
            float2 e = n.y >= max(n.x, n.z) ? f.xz : (n.x >= n.z ? f.yz : f.xy);
            float m = (0.5 - max(e.x, e.y)) * size;
            float aa = max(fwidth(m), 1e-4);
            return float2(1.0, 1.0 - smoothstep(_TrailLook.w - aa, _TrailLook.w + aa, m));
        }
        ENDHLSL

        Pass
        {
            Name "Sketch"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   drawn      : TEXCOORD2;
                half   fog        : TEXCOORD3;
                half3  tint       : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = SketchPosition(input.positionOS.xyz, input.normalOS, input.uv);
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.drawn = input.color.a;
                output.tint = input.color.rgb;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // A pencil line every `spacing` pixels across v, about a pixel and a half wide.
            half HatchLine(float v, float spacing)
            {
                float d = abs(frac(v / spacing) - 0.5) * spacing;
                return 1.0 - smoothstep(0.35, 1.1, d);
            }

            half4 Frag(Varyings input, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                ClipInk(input.positionWS, input.drawn);
                float2 trail = TrailDissolve(input.positionWS, input.normalWS);
                float frame = BoilFrame();
                half3 fill = _Fill.rgb * input.tint;
                half3 c;
                if (_InkOnly > 0.5)
                {
                    half pressure = 0.75 + 0.25 * ValueNoise(input.positionWS * 4.0 + frame);
                    c = lerp(fill, _Ink.rgb, pressure);
                }
                else
                {
                    float3 n = normalize(input.normalWS) * (frontFace ? 1.0 : -1.0);
                    float lit = dot(n, normalize(_LightDir.xyz));
                    half shade = saturate((0.55 - lit) * _Hatch + _HatchBias);
                    float2 px = input.positionCS.xy + (float2(Hash31(float3(frame, 1, 2)), Hash31(float3(frame, 5, 7))) - 0.5) * 3.0;
                    half ink = HatchLine(px.x + px.y, _HatchSpacing) * step(0.2, shade);
                    ink = max(ink, HatchLine(px.x - px.y * 0.8, _HatchSpacing * 1.1) * step(0.5, shade));
                    ink = max(ink, HatchLine(px.y + px.x * 0.25, _HatchSpacing * 0.9) * step(0.78, shade));
                    // Strokes start and stop instead of running forever.
                    ink *= smoothstep(0.25, 0.55, ValueNoise(float3(px * 0.025, frame * 0.37)));
                    c = lerp(fill, _Ink.rgb, ink * _HatchInk);
                    c *= 1.0 - _Grain * ValueNoise(input.positionWS * 9.0);
                }
                c = lerp(_Paper.rgb, c, saturate(input.drawn));
                if (trail.x > 0) c = lerp(_Paper.rgb, _Ink.rgb, trail.y * 0.8);
                c = lerp(c, MixFog(c, input.fog), _Fog);
                return half4(c, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half   drawn      : TEXCOORD1;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionWS = TransformObjectToWorld(SketchPosition(input.positionOS.xyz, input.normalOS, input.uv));
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.drawn = input.color.a;
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                ClipInk(input.positionWS, input.drawn);
                TrailDissolve(input.positionWS, float3(0, 1, 0));
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   drawn      : TEXCOORD2;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionWS = TransformObjectToWorld(SketchPosition(input.positionOS.xyz, input.normalOS, input.uv));
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.drawn = input.color.a;
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input, bool frontFace : SV_IsFrontFace) : SV_Target
            {
                ClipInk(input.positionWS, input.drawn);
                TrailDissolve(input.positionWS, input.normalWS);
                float3 n = normalize(input.normalWS);
                return half4(frontFace ? n : -n, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
