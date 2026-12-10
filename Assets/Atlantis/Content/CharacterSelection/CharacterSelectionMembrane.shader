Shader "Atlantis/Character Selection/Membrane"
{
    Properties
    {
        _Tint("Reflected water", Color) = (0.55, 0.79, 0.95, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Cull Back ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; half3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = p.positionCS;
                output.positionWS = p.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half Glint(half3 n, half3 center, half2 ellipse)
            {
                half3 delta = n - center;
                half2 rotated = half2(dot(delta, half3(0.72, -0.69, 0)),
                                     dot(delta, half3(0.69, 0.72, 0))) * ellipse;
                return exp2(-dot(rotated, rotated) - delta.z * delta.z * 11.0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 n = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = 1.0 - saturate(dot(n, view));
                half rim = fresnel * fresnel * fresnel * fresnel;
                half farRim = rim * rim;
                half primary = Glint(n, half3(0.53, 0.74, 0.41), half2(15.0, 6.6));
                half secondary = Glint(n, half3(0.30, 0.90, 0.28), half2(18.0, 15.0));
                half edge = (rim * 0.07 + farRim * 0.49) * (0.54 + 0.46 * saturate(n.y + 0.26));
                half opacity = 0.009 + edge + primary * 0.63 + secondary * 0.51;
                half3 color = lerp(_Tint.rgb * 0.66, _Tint.rgb * 1.38, farRim);
                color = lerp(color, half3(1.15, 1.53, 1.64), saturate(primary * 1.3 + secondary));
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
}
