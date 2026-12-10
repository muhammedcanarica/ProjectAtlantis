Shader "Atlantis/Character Selection/Composite"
{
    Properties
    {
        [HideInInspector] _MainTex("UI texture", 2D) = "white" {}
        _LeftTex("Explorer", 2D) = "black" {}
        _RightTex("Reef keeper", 2D) = "black" {}
        [HideInInspector] _Aspect("Aspect", Float) = 1.77778
        [HideInInspector] _Slant("Slant", Float) = 0.28
        [HideInInspector] _Span("Span", Float) = 0.685
        [HideInInspector] _SideFade("Side fade", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Clock("Clock", Float) = 0
        [HideInInspector] _Dive("Dive", Float) = 0
        [HideInInspector] _Landing("Landing", Float) = 0
        [HideInInspector] _OnlyWater("Transition only", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            TEXTURE2D(_LeftTex); SAMPLER(sampler_LeftTex);
            TEXTURE2D(_RightTex); SAMPLER(sampler_RightTex);
            CBUFFER_START(UnityPerMaterial)
            float _Clock, _Aspect, _Span, _Slant, _Dive, _Landing, _OnlyWater;
            float4 _SideFade;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float waterline = uv.y + 0.035 * sin(uv.x * 9.0 + _Clock * 2.0);
                float crest = 1.20 - 1.46 * _Dive;
                half water = smoothstep(crest - 0.08, crest + 0.14, waterline);
                half foam = exp2(-abs(waterline - crest) * 31.0) * sin(_Dive * PI);
                half3 deepWater = half3(0.004, 0.025, 0.044);
                half3 surfaceGlow = half3(0.15, 0.42, 0.48);
                if (_OnlyWater > 0.5)
                    return half4(deepWater + surfaceGlow * foam * 0.65, saturate(water + foam * 0.15));

                float ripple = sin(uv.y * 22.0 + _Clock * 0.85) * 0.00065;
                float signedEdge = uv.x - (0.5 + _Slant * (uv.y - 0.5) + ripple);
                float edge = abs(signedEdge) * _Aspect;
                float side = smoothstep(-0.0008, 0.0008, signedEdge);
                float offset = 1.0 - _Span;
                half3 a = SAMPLE_TEXTURE2D(_LeftTex, sampler_LeftTex, float2(saturate(uv.x / _Span), uv.y)).rgb;
                half3 b = SAMPLE_TEXTURE2D(_RightTex, sampler_RightTex, float2(saturate((uv.x - offset) / _Span), uv.y)).rgb;
                a *= 1.0 - _SideFade.x * 0.31;
                b *= 1.0 - _SideFade.y * 0.31;
                half3 color = lerp(a, b, side);
                float2 center = (uv - 0.5) * float2(1.1, 1.0);
                half vignette = 1.0 - smoothstep(0.20, 0.73, length(center)) * 0.35;
                half header = 1.0 - smoothstep(0.80, 1.015, uv.y) * 0.50;
                half footer = lerp(0.24, 1.0, smoothstep(0.025, 0.28, uv.y));
                color *= vignette * header * footer;

                half shimmer = 0.75 + 0.25 * sin(uv.y * 14.0 - _Clock * 0.9);
                half taper = 0.46 + 0.54 * sin(uv.y * PI);
                half3 gleam = lerp(half3(0.28, 0.78, 0.78), half3(0.72, 0.38, 0.82), uv.y);
                color += gleam * taper * shimmer * (0.53 * exp2(-edge * 980.0) + 0.078 * exp2(-edge * 106.0));

                half3 abyss = lerp(half3(0.006, 0.020, 0.035), half3(0.021, 0.052, 0.071),
                    1.0 - smoothstep(0.0, 0.78, length(center)));
                color = lerp(color, abyss, _Landing);

                color = lerp(color, deepWater, water);
                color += surfaceGlow * foam * 0.40;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
