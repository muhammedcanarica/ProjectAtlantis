Shader "Atlantis/Character Selection/Scenery"
{
    Properties
    {
        _Haze("Haze", Color) = (0.02, 0.09, 0.14, 1)
        _Rim("Rim tint", Color) = (0.24, 0.58, 0.61, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                float distance : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
            half4 _Haze, _Rim;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 localPosition = input.positionOS.xyz;
                localPosition.x += input.uv.x * sin(localPosition.z * 3.3 + localPosition.x * 2.0 + _Time.y * 0.94) * 0.067;
                localPosition.z += input.uv.x * cos(localPosition.x * 2.9 + _Time.y * 0.83) * 0.023;
                VertexPositionInputs p = GetVertexPositionInputs(localPosition);
                output.positionCS = p.positionCS;
                output.positionWS = p.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.distance = -p.positionVS.z;
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 normal = normalize(input.normalWS) * IS_FRONT_VFACE(facing, 1.0, -1.0);
                half light = saturate(dot(normal, half3(-0.43, 0.78, 0.45)));
                half3 eye = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half grazing = 1.0 - saturate(dot(eye, normal));
                half pattern = sin(dot(input.positionWS, float3(41.2, 17.9, 28.0))) *
                               cos(dot(input.positionWS, float3(-23.8, 38.5, 12.3)));
                half grain = sin(dot(input.positionWS, float3(109.1, 79.3, 52.4)));
                half foot = smoothstep(-0.14, 0.42, input.positionWS.y);
                half caustic = exp2(-abs(sin(input.positionWS.x * 11.4 + sin(input.positionWS.z * 7 + _Time.y * 0.31))
                             + cos(input.positionWS.z * 11.7 - _Time.y * 0.26)) * 9.5);
                half3 color = input.color.rgb *
                             (0.27 + 0.51 * light + 0.14 * foot + pattern * 0.068 + grain * 0.034 + caustic * 0.08);
                color += grazing * grazing * _Rim.rgb * (0.09 + 0.19 * input.color.a) * (light * 0.64 + foot * 0.36);
                color += input.color.rgb * input.color.a;
                half fog = smoothstep(3.4, 12.8, input.distance);
                return half4(lerp(color, _Haze.rgb * (0.38 + 0.62 * foot), fog * 0.80), 1);
            }
            ENDHLSL
        }
    }
}
