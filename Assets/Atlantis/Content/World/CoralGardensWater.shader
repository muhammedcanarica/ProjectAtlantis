Shader "Atlantis/Coral Gardens Water"
{
    Properties
    {
        [MainTexture] _BaseMap("Wave Texture", 2D) = "white" {}
        _AirTint("Surface Tint From Above", Color) = (0.22, 0.68, 0.70, 0.44)
        [HDR] _WaterTint("Snell Window Tint", Color) = (1.2, 2.1, 1.9, 0.48)
        [HideInInspector] _SurfaceScroll("Wave Scroll", Vector) = (0, 0, 0, 0)
        [HideInInspector] _AtmosphereFog("Fog Color", Color) = (0.67, 0.82, 0.90, 1)
        [HideInInspector] _AtmosphereRange("Fog Density and Far Clip", Vector) = (0.023, 140, 0, 0)
        [HideInInspector] _WaterBlend("Water Blend", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _AirTint;
                float4 _WaterTint;
                float4 _SurfaceScroll;
                float4 _AtmosphereFog;
                float4 _AtmosphereRange;
                float _WaterBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap) + _SurfaceScroll.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 toSurface = input.positionWS - GetCameraPositionWS();
                float distanceToSurface = length(toSurface);
                float up = toSurface.y / max(distanceToSurface, 0.0001);
                half wave = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).r;
                // The clear window ends near cos(48.6 degrees). The wave texture softens its edge.
                float window = smoothstep(0.58, 0.74, up + (wave - 0.95) * 0.45);
                half3 underwaterColor = lerp(_AtmosphereFog.rgb, _WaterTint.rgb * wave, window);
                float fresnel = pow(1.0 - saturate(-up + (wave - 0.95) * 0.25), 3.0);
                half3 reflectedSky = lerp(_AtmosphereFog.rgb, half3(0.44, 0.65, 0.80), 0.35);
                half3 airColor = lerp(_AirTint.rgb * wave, reflectedSky, fresnel);
                half3 surfaceColor = lerp(airColor, underwaterColor, _WaterBlend);
                float fogVisibility = exp(-_AtmosphereRange.x * distanceToSurface);
                float farClip = max(1.0, _AtmosphereRange.y);
                float distanceFade = 1.0 - smoothstep(0.60 * farClip, 0.95 * farClip, distanceToSurface);
                float airOpacity = lerp(max(_AirTint.a, 0.70), 0.98, fresnel);
                float opacity = lerp(airOpacity, _WaterTint.a * fogVisibility, _WaterBlend);
                return half4(lerp(_AtmosphereFog.rgb, surfaceColor, fogVisibility * distanceFade),
                    opacity * distanceFade);
            }
            ENDHLSL
        }
    }
}
