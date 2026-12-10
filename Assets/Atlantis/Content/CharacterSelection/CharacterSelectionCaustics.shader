Shader "Atlantis/Character Selection/Caustics"
{
    Properties
    {
        _Stone("Stone", Color) = (0.08, 0.16, 0.23, 1)
        _Light("Caustic tint", Color) = (0.16, 0.64, 0.65, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry-10" }
        Pass
        {
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float viewDepth : TEXCOORD2;
            };
            CBUFFER_START(UnityPerMaterial)
            half4 _Stone, _Light;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs vertex = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vertex.positionCS;
                output.positionWS = vertex.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDepth = -vertex.positionVS.z;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz * 6.0;
                float t = _Time.y * 0.44;
                float2 wave = float2(sin(p.y * 1.11 + t), cos(p.x - t * 0.73));
                float n1 = cos(p.x + wave.x * 1.35 + t);
                float n2 = sin(p.y * 0.95 + wave.y * 1.71 - t);
                float ridges = exp2(-abs(n1 + n2) * 8.5);
                float grain = sin(dot(p, float2(4.37, 3.09)) + sin(p.y * 2.89))
                            * sin(dot(p, float2(2.41, -5.07)));
                float ledge = saturate(input.normalWS.y);
                half3 color = _Stone.rgb * (0.63 + 0.29 * ledge + grain * 0.032);
                color += _Light.rgb * ridges * ledge * (0.075 + 0.047 * sin(t + p.y));
                half opacity = 1.0 - smoothstep(6.15, 13.30, input.viewDepth + grain * 0.39);
                clip(opacity - 0.002);
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
}
