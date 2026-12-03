// Flat, unlit and fog-free: the exact colour of the night sky (the camera background), for
// backdrops that hide things from the garden without showing an edge against the sky.
// Has depth passes because URP's depth priming would otherwise drop it.
Shader "ABA/Circus/Night"
{
    Properties
    {
        _Color ("Color", Color) = (0.012, 0.018, 0.05, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
        CBUFFER_END
        float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
        ENDHLSL

        Pass
        {
            Name "Night"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag() : SV_Target { return half4(_Color.rgb, 1); }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag() : SV_Target { return half4(0, 0, 1, 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
