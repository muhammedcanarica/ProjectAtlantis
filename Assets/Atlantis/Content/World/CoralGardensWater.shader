Shader "Atlantis/Coral Gardens Water"
{
    Properties
    {
        [NoScaleOffset] _WaveNormal("Wave Normal", 2D) = "gray" {}
        _AirTint("Surface Tint From Above", Color) = (0.22, 0.68, 0.70, 0.44)
        [HDR] _WaterTint("Snell Window Tint", Color) = (1.2, 2.1, 1.9, 0.48)
        [HideInInspector] _SurfaceScroll("Wave Scroll", Vector) = (0, 0, 0, 0)
        [HideInInspector] _AtmosphereFog("Fog Color", Color) = (0.67, 0.82, 0.90, 1)
        [HideInInspector] _AtmosphereRange("Fog Density and Far Clip", Vector) = (0.023, 220, 0, 0)
        [HideInInspector] _WaterBlend("Water Blend", Range(0, 1)) = 0
        [HideInInspector] _AirHorizon("Air Horizon", Color) = (0.67, 0.82, 0.90, 1)
        [HideInInspector] _Zenith("Zenith", Color) = (0.20, 0.47, 0.72, 1)
        [HideInInspector] _SunDirection("Sun Direction and Strength", Vector) = (0, 1, 0, 0)
        [HideInInspector] _WaveA("Wave A", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WaveB("Wave B", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WaveC("Wave C", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WavePhase("Wave Phase", Vector) = (0, 0, 0, 0)
        [HideInInspector] _AbyssFog("Abyss Fog", Vector) = (0, 0, 0, 0)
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_WaveNormal);
            SAMPLER(sampler_WaveNormal);

            CBUFFER_START(UnityPerMaterial)
                float4 _AirTint;
                float4 _WaterTint;
                float4 _SurfaceScroll;
                float4 _AtmosphereFog;
                float4 _AtmosphereRange;
                float4 _AirHorizon;
                float4 _Zenith;
                float4 _SunDirection;
                float4 _WaveA;
                float4 _WaveB;
                float4 _WaveC;
                float4 _WavePhase;
                float4 _AbyssFog;
                float _WaterBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 slopes : TEXCOORD1;
            };

            void AddWave(float2 position, float4 wave, float phase,
                inout float height, inout float2 slopes)
            {
                float sine, cosine;
                sincos(wave.z * dot(position, wave.xy) - phase, sine, cosine);
                height += wave.w * sine;
                slopes += wave.xy * (wave.z * wave.w * cosine);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.slopes = 0.0;
                if (_AbyssFog.w > 0.5)
                {
                    output.positionCS = TransformWorldToHClip(output.positionWS);
                    return output;
                }
                float2 local = output.positionWS.xz - GetCameraPositionWS().xz;
                float radius = max(abs(local.x), abs(local.y));
                // End before the dense-grid edge even at the maximum snap offset.
                float edge = saturate((radius - 42.0) / 20.0);
                float weight = 1.0 - edge * edge * (3.0 - 2.0 * edge);
                float height = 0.0;
                float2 slopes = 0.0;
                AddWave(output.positionWS.xz, _WaveA, _WavePhase.x, height, slopes);
                AddWave(output.positionWS.xz, _WaveB, _WavePhase.y, height, slopes);
                AddWave(output.positionWS.xz, _WaveC, _WavePhase.z, height, slopes);
                float2 radialSlope = abs(local.x) > abs(local.y) ? float2(sign(local.x), 0.0) : float2(0.0, sign(local.y));
                output.slopes = weight * slopes - height * radialSlope * (6.0 * edge * (1.0 - edge) / 20.0);
                output.positionWS.y += height * weight;
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half3 SkyColor(float3 direction)
            {
                float sun = saturate(dot(direction, _SunDirection.xyz));
                return lerp(_AirHorizon.rgb, _Zenith.rgb, smoothstep(0.0, 0.86, direction.y))
                    + half3(1.0, 0.83, 0.55) * _SunDirection.w * (0.30 * pow(sun, 16.0) + 2.0 * pow(sun, 350.0));
            }

            float AbyssOpacity(float2 screenUV, float rawDepth)
            {
                #if !UNITY_REVERSED_Z
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif
                float3 scenePosition = ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
                return _AbyssFog.z * (1.0 - exp(-_AbyssFog.y * max(0.0, _AbyssFog.x - scenePosition.y)));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                UNITY_BRANCH
                if (_AbyssFog.w > 0.5)
                    return half4(_AtmosphereFog.rgb, AbyssOpacity(screenUV, SampleSceneDepth(screenUV)));

                float3 toCamera = GetCameraPositionWS() - input.positionWS;
                float distanceToSurface = length(toCamera);
                float3 view = toCamera / max(distanceToSurface, 0.0001);
                float2 uv = input.positionWS.xz;
                float2 fine = SAMPLE_TEXTURE2D(_WaveNormal, sampler_WaveNormal, uv / 4.0 + _SurfaceScroll.xy).rg * 2.0 - 1.0;
                float2 crossWave = SAMPLE_TEXTURE2D(_WaveNormal, sampler_WaveNormal, uv.yx / 1.7 - _SurfaceScroll.yx).gr * 2.0 - 1.0;
                float2 ripple = (fine * 0.24 + crossWave * 0.14) * (1.0 - smoothstep(30.0, 100.0, distanceToSurface));
                float3 normal = normalize(float3(ripple.x - input.slopes.x, 1.0, ripple.y - input.slopes.y));
                float3 reflected = reflect(-view, normal);

                // Snell's law gives a 48.6 degree window around the moving surface normal.
                float incidence = -dot(normal, view);
                float edgeSoftness = lerp(0.050, 0.013, smoothstep(3.0, 25.0, distanceToSurface));
                float window = smoothstep(0.663 - edgeSoftness, 0.663 + edgeSoftness, incidence);
                float3 tangent = 1.333 * (-view - incidence * normal);
                float3 refracted = SafeNormalize(tangent + normal * sqrt(saturate(1.0 - dot(tangent, tangent))));
                half3 windowColor = SkyColor(refracted) * half3(0.78, 0.98, 1.0) * saturate(_WaterTint.rgb * 0.8);
                float3 reflectionNormal = normalize(normal + float3(ripple.x, 0, ripple.y) * 0.65);
                float3 waterReflection = reflect(-view, reflectionNormal);
                float reflectionVariation = dot(ripple, float2(0.85, 0.5));
                half3 reflectedWater = _AtmosphereFog.rgb *
                    (0.24 + 0.34 * saturate(-waterReflection.y) + 0.50 * reflectionVariation);
                half3 underwaterColor = lerp(reflectedWater, windowColor, window);

                float fogVisibility = exp(-_AtmosphereRange.x * distanceToSurface);
                float farClip = max(1.0, _AtmosphereRange.y);
                float distanceFade = 1.0 - smoothstep(0.60 * farClip, 0.95 * farClip, distanceToSurface);
                float fogWeight = fogVisibility * distanceFade;
                float fresnel = pow(1.0 - saturate(dot(view, normal)), 4.0);
                half3 airComposite = 0;
                UNITY_BRANCH
                if (_WaterBlend < 1.0)
                {
                    float2 offset = TransformWorldToViewDir(normal - float3(0.0, 1.0, 0.0), false).xy;
                    // Finish fading the UV shift before the surface starts revealing the framebuffer.
                    float strength = _WaterBlend > 0.0 ? 0.0 : smoothstep(0.50, 1.4, _AtmosphereRange.z);
                    strength *= 1.0 - smoothstep(0.42 * farClip, 0.60 * farClip, distanceToSurface);
                    float2 refractedUV = saturate(screenUV + offset * (0.036 * strength) * (1.0 - fresnel));
                    float rawDepth = SampleSceneDepth(screenUV);
                    float refractedRawDepth = SampleSceneDepth(refractedUV);
                    float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float shiftedDepth = LinearEyeDepth(refractedRawDepth, _ZBufferParams);
                    float waterDepth = -TransformWorldToView(input.positionWS).z;
                    if (shiftedDepth <= waterDepth || abs(shiftedDepth - eyeDepth) > max(0.20, eyeDepth * 0.02))
                    {
                        refractedUV = screenUV;
                        refractedRawDepth = rawDepth;
                    }
                    half3 scene = SampleSceneColor(refractedUV);
                    scene = lerp(scene, _AtmosphereFog.rgb, AbyssOpacity(refractedUV, refractedRawDepth));
                    half3 transmission = lerp(scene * half3(0.51, 0.85, 0.88), _AirTint.rgb * 0.63, 0.48);
                    float glint = pow(saturate(dot(normal, SafeNormalize(view + _SunDirection.xyz))), 120.0);
                    half3 airColor = lerp(transmission, SkyColor(reflected), fresnel)
                        + glint * _SunDirection.w * half3(1.4, 1.16, 0.82);
                    float airOpacity = lerp(saturate(_AirTint.a + 0.16), 0.99, fresnel);
                    airComposite = lerp(scene, lerp(_AtmosphereFog.rgb, airColor, fogWeight), airOpacity);
                }
                float windowOpacity = saturate(0.74 + 0.46 * _WaterTint.a);
                float airCoverage = 1.0 - _WaterBlend;
                float underwaterCoverage = _WaterBlend * lerp(0.86, windowOpacity, window) * sqrt(fogVisibility);
                float coverage = airCoverage + underwaterCoverage;
                half3 foggedUnderwater = lerp(_AtmosphereFog.rgb, underwaterColor, fogWeight);
                half3 composite = (airComposite * airCoverage + foggedUnderwater * underwaterCoverage) / max(coverage, 0.0001);
                return half4(composite, coverage * distanceFade);
            }
            ENDHLSL
        }
    }
}
