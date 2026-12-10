Shader "Atlantis/Character Selection/Glints"
{
    Properties
    {
        [HDR] _Tint("Tint", Color) = (0.4, 0.9, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            CBUFFER_END
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                float glint = exp2(-abs(r - 0.71) * 25.0) * (0.27 + 0.54 * saturate(p.y + p.x));
                float haze = exp2(-r * r * 5.3) * 0.37;
                float falloff = 1.0 - smoothstep(0.81, 1.0, r);
                return half4(_Tint.rgb * input.color.rgb * (glint + haze) * falloff * input.color.a, 0);
            }
            ENDHLSL
        }
    }
}
