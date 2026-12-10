Shader "Atlantis/Character Selection/Water"
{
    Properties
    {
        _Abyss("Abyss", Color) = (0.03, 0.07, 0.12, 1)
        _Scattering("Scattering", Color) = (0.09, 0.39, 0.48, 1)
        _Rays("Ray tint", Color) = (0.53, 0.90, 0.83, 1)
        _Seed("Seed", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Background" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 screen : TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
            half4 _Abyss, _Scattering, _Rays;
            float _Seed;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.screen = ComputeScreenPos(output.positionCS);
                return output;
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float key = dot(cell, float2(127.1, 311.7));
                float4 hashes = frac(sin(key + float4(0, 127.1, 311.7, 438.8)) * 43758.5453);
                return lerp(lerp(hashes.x, hashes.y, f.x), lerp(hashes.z, hashes.w, f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.screen.xy / input.screen.w;
                float clock = _Time.y;
                float depth = smoothstep(0.05, 0.98, uv.y);
                float2 crown = float2(lerp(0.46, 0.57, _Seed), 0.95);
                float glow = exp2(-4.3 * dot(uv - crown, uv - crown));
                float plume = Noise(uv * float2(11, 5) + float2(_Seed * 14, clock * 0.039)) * 0.60
                            + Noise(uv * float2(23, 13) - clock * 0.023) * 0.40;
                half3 color = lerp(_Abyss.rgb, _Scattering.rgb,
                    saturate(depth * 0.27 + glow * (0.26 + plume * 0.38)));
                float rayX = (uv.x - crown.x - 0.11 * uv.y) / (1.30 - uv.y * 0.82);
                float angle = rayX * 45.0 + _Seed * 5.0;
                float voltage = sin(angle * 1.31 + clock * 0.54) * 0.59
                    + sin(angle * 0.57 - clock * 0.31) * 0.30 + sin(angle * 2.15) * 0.15;
                float beams = pow(saturate((voltage + 0.22) * 0.94), 2.8);
                color += _Rays.rgb * (depth * 0.012 + beams * pow(depth, 1.65) * glow * 0.17);
                float surface = smoothstep(0.83, 1.00, uv.y) * glow;
                float lace = sin(uv.x * 151.0 + sin(uv.x * 59.0 + clock * 0.71) * 2.5 - uv.y * 205.0);
                color += surface * pow(saturate(0.47 + 0.53 * lace), 4.0) * _Rays.rgb * 0.038;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
