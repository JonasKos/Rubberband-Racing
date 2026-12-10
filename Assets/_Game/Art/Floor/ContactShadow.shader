// A soft contact shadow under the rubber band (plan M6k): a flat strip on the rug, darkening what is under it.
//   vertex colour a = strength (fades as the band lifts off), uv0.x = 0..1 across the strip (soft edges)
Shader "RubberbandRacing/ContactShadow"
{
    Properties
    {
        _Darkness ("Darkness at full strength", Range(0, 1)) = 0.55
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Darkness;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float x = abs(i.uv.x * 2.0 - 1.0);
                half a = i.color.a * (1.0 - smoothstep(0.0, 1.0, x)) * _Darkness;
                return half4((1.0 - a).xxx, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
