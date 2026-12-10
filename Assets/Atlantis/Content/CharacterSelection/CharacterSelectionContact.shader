Shader "Atlantis/Character Selection/Contact"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Cull Off ZWrite Off Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv;
                half penumbra = exp2(-dot(p * float2(1, 0.91), p) * 4.4);
                p.x = abs(p.x) - 0.25;
                half contact = exp2(-dot(p * float2(1.02, 0.66), p) * 19.0);
                half edgeFade = 1 - smoothstep(0.66, 1.0, max(abs(input.uv.x), abs(input.uv.y)));
                return half4(0.007, 0.011, 0.021, (penumbra * 0.51 + contact * 0.18) * edgeFade);
            }
            ENDHLSL
        }
    }
}
