Shader "Atlantis/Coral Gardens Sun Ray"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Ray Profile", 2D) = "white" {}
        [MainColor] _BaseColor("Ray Tint", Color) = (0.35, 0.75, 0.65, 0.10)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            // Screen blending fills the remaining headroom below white without adding HDR energy.
            Blend One OneMinusSrcColor, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.eyeDepth = -TransformWorldToView(positionWS).z;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float geometryFade = smoothstep(0.18, 2.2, sceneDepth - input.eyeDepth);
                float endFade = smoothstep(0.0, 0.22, input.uv.y) * smoothstep(0.0, 0.12, 1.0 - input.uv.y);
                half profileAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a;
                half strength = profileAlpha * geometryFade * endFade * min(saturate(_BaseColor.a), 0.10);
                return half4(saturate(_BaseColor.rgb) * strength, 0.0);
            }
            ENDHLSL
        }
    }
}
