Shader "Atlantis/Coral Gardens Sky"
{
    Properties
    {
        _Zenith("Zenith Color", Color) = (0.20, 0.47, 0.72, 1)
        [HideInInspector] _AtmosphereFog("Horizon Color", Color) = (0.67, 0.82, 0.90, 1)
        [HideInInspector] _SkyAirWeight("Air Weight", Range(0, 1)) = 1
        [HideInInspector] _SunDirection("Sun Direction and Strength", Vector) = (0, 1, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Pass
        {
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith;
                float4 _AtmosphereFog;
                float4 _SunDirection;
                float _SkyAirWeight;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                #if UNITY_REVERSED_Z
                    output.positionCS.z = 0.0;
                #else
                    output.positionCS.z = output.positionCS.w;
                #endif
                output.direction = positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float weight = smoothstep(0.0, 0.86, direction.y);
                float sun = saturate(dot(direction, _SunDirection.xyz));
                half3 color = lerp(_AtmosphereFog.rgb, _Zenith.rgb, weight)
                    + half3(1.0, 0.83, 0.55) * _SunDirection.w * (0.30 * pow(sun, 16.0) + 2.0 * pow(sun, 350.0));
                return half4(lerp(_AtmosphereFog.rgb, color, _SkyAirWeight), 1.0);
            }
            ENDHLSL
        }
    }
}
