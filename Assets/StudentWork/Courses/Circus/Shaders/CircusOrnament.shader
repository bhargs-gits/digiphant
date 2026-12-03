// Christmas decorations on the garden's firs (see GardenMeshes.DecorateConifer): shiny
// coloured-metal baubles, glittering tinsel, twinkling fairy-light bulbs and gilded star toppers.
//   Vertex colour = base colour; its alpha = how much it glows.
//   UV0.x = shine (0 matte .. 1 mirror-like coloured metal), UV0.y = glitter (sparkling flecks).
//   UV1   = twinkle (x phase, y speed; speed 0 = steady).
// The night has little to reflect, so the shine reflects a painted surrounding instead: dark blue
// sky above, a thin band of warm lantern light, a coloured rim, and a crisp window glint on every
// ball plus one toward the moon. Glitter flecks flash as the camera moves past.
Shader "ABA/Circus/Ornament"
{
    Properties
    {
        _GlowStrength ("Glow Strength", Float) = 1.4
        _Reflection ("Reflection Strength", Float) = 1
        [HDR] _SkyColor ("Reflected Sky", Color) = (0.06, 0.08, 0.2, 1)
        [HDR] _HorizonColor ("Reflected Lantern Light", Color) = (1, 0.66, 0.36, 1)
        _GlintStrength ("Glint Strength", Float) = 2.2
        _GlitterDensity ("Glitter Density", Range(0, 0.3)) = 0.12
        _GlitterStrength ("Glitter Strength", Float) = 1.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _GlowStrength, _Reflection, _GlintStrength, _GlitterDensity, _GlitterStrength;
            half4 _SkyColor, _HorizonColor;
        CBUFFER_END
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
                float2 uv         : TEXCOORD0;
                float2 twinkle    : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float2 twinkle    : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                half4  color      : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.color = input.color;
                output.uv = input.uv;
                output.twinkle = input.twinkle;
                return output;
            }

            float Hash(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 N = normalize(input.normalWS);
                half3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half shine = input.uv.x, glitter = input.uv.y;
                half3 base = input.color.rgb;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(N);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                // Metal: the more it shines, the less it scatters light and the more it reflects, tinted by its colour.
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = base * (1.0 - 0.75 * shine);
                surface.alpha = 1;
                surface.specular = lerp(half3(0.06, 0.06, 0.06), base * 0.5, shine);
                surface.smoothness = lerp(0.3, 0.9, shine);
                surface.occlusion = 1;
                surface.normalTS = half3(0, 0, 1);
                half3 color = UniversalFragmentBlinnPhong(inputData, surface).rgb;

                // The painted surroundings it reflects: deep in the middle, brightening to a coloured
                // rim, a thin band of lantern light, and a crisp white window glint up and to the left
                // of every ball (fixed to the view, so each one always reads as glossy).
                half3 R = reflect(-V, N);
                half3 camRight = UNITY_MATRIX_V[0].xyz, camUp = UNITY_MATRIX_V[1].xyz;
                half facing = saturate(dot(N, V));
                half fresnel = pow(1.0 - facing, 3);
                half3 tint = lerp(half3(1, 1, 1), base, 0.9);
                half3 env = lerp(_SkyColor.rgb * 0.15, _SkyColor.rgb, saturate(R.y * 0.6 + 0.5));
                half horizon = pow(saturate(1.0 - abs(R.y + 0.25) * 6.0), 4);
                env += _HorizonColor.rgb * horizon * 0.35;
                half3 window = normalize(V + camUp * 0.6 - camRight * 0.4);
                half glint = pow(saturate(dot(N, window)), 220) * _GlintStrength + pow(saturate(dot(N, window)), 28) * 0.18;
                half3 second = normalize(V - camUp * 0.55 + camRight * 0.5);
                glint += pow(saturate(dot(N, second)), 90) * 0.35;
                Light mainLight = GetMainLight();
                half3 L = dot(mainLight.direction, mainLight.direction) > 0.5 ? mainLight.direction : normalize(half3(0.3, 0.7, 0.6));
                glint += pow(saturate(dot(R, L)), 300) * _GlintStrength * 0.6;
                half3 reflection = env * tint + glint * half3(1, 0.97, 0.9) + base * fresnel * 0.9 + tint * 0.05;
                color = lerp(color, color * 0.6, shine) + reflection * shine * _Reflection;

                // Glitter: tiny facets in the colour of the metal, flashing as you move past.
                float3 cell = floor(input.positionWS * 40.0);
                float h = Hash(cell);
                float3 facet = float3(Hash(cell + 17.1), Hash(cell + 31.7), Hash(cell + 53.3)) - 0.5;
                half flash = step(1.0 - _GlitterDensity, frac(h * 13.7 + dot(V, facet) * 2.3 + _Time.y * 0.12));
                color += flash * glitter * _GlitterStrength * (base * 0.9 + 0.25);

                // Glow, twinkling if it has a twinkle speed.
                half wave = 0.5 + 0.5 * sin(_Time.y * input.twinkle.y + input.twinkle.x);
                half twinkle = input.twinkle.y > 0 ? 0.3 + 0.7 * wave * wave : 1;
                color += base * input.color.a * _GlowStrength * twinkle;

                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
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

            struct Attributes { float4 positionOS : POSITION; };

            float4 Vert(Attributes input) : SV_POSITION { return TransformObjectToHClip(input.positionOS.xyz); }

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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target { return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
