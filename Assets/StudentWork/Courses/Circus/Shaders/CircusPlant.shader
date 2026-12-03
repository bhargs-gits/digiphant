// The garden's plants (see GardenFlora.cs): lit by the moon and the lanterns, coloured by vertex
// colour, glowing by vertex alpha (0 = not at all, 1 = fully), and swaying in a gentle breeze.
// UV1.x is how far the vertex is allowed to sway (0 at the roots), UV1.y a per-plant phase.
// Two-sided. Has depth passes because URP's depth priming would otherwise drop it.
Shader "ABA/Circus/Plant"
{
    Properties
    {
        _GlowStrength ("Glow Strength", Float) = 2.5
        _Sway ("Sway", Float) = 0.12
        _SwaySpeed ("Sway Speed", Float) = 1.1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.3
        _Translucency ("Translucency (light through petals)", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _GlowStrength, _Sway, _SwaySpeed, _Smoothness, _Translucency;
        CBUFFER_END

        // A soft, slowly turning breeze, plus a little flutter.
        float3 Sway(float3 positionWS, float2 sway)
        {
            float t = _Time.y * _SwaySpeed + sway.y;
            float w = sway.x * sway.x * _Sway;
            float2 gust = float2(sin(t + positionWS.x * 0.11), cos(t * 0.83 + positionWS.z * 0.09));
            gust += 0.3 * float2(sin(t * 2.7 + positionWS.z * 0.8), sin(t * 2.3 + positionWS.x * 0.7));
            positionWS.xz += gust * w;
            positionWS.y -= dot(gust, gust) * w * 0.15;
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float2 sway       : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
                half4  color      : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = Sway(TransformObjectToWorld(input.positionOS.xyz), input.sway);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 normal = normalize(input.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(normal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = input.color.rgb;
                surface.alpha = 1;
                surface.specular = half3(0.12, 0.12, 0.12);
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.normalTS = half3(0, 0, 1);
                surface.emission = input.color.rgb * input.color.a * _GlowStrength;

                half4 color = UniversalFragmentBlinnPhong(inputData, surface);
                // Thin petals and leaves let some light through: add the back-lit side, dimmed.
                inputData.normalWS = -normal;
                surface.emission = 0;
                color.rgb += UniversalFragmentBlinnPhong(inputData, surface).rgb * _Translucency;
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float4 positionOS : POSITION; float2 sway : TEXCOORD1; };

            float4 Vert(Attributes input) : SV_POSITION
            {
                return TransformWorldToHClip(Sway(TransformObjectToWorld(input.positionOS.xyz), input.sway));
            }

            half Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 sway : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(input.positionOS.xyz), input.sway));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
