Shader "RubberbandRacing/VergeContact"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off
            Offset -1, -1
            Blend DstColor Zero
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes
            {
                float3 p : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half2 uv : TEXCOORD0;
                half2 sun : TEXCOORD1;
                half strength : TEXCOORD2;
            };
            Varyings Vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = TransformObjectToWorld(i.p);
                Varyings o;
                o.pos = TransformWorldToHClip(p);
                o.uv = i.uv;
                o.sun = TransformWorldToObjectDir(_MainLightPosition.xyz).xz;
                o.strength = 1 - smoothstep(8,20,length(_WorldSpaceCameraPos-p));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half2 p = i.uv + .22h*i.sun;
                half core = saturate(1-dot(i.uv,i.uv));
                half cast = saturate(1-dot(p,p)*1.55h);
                half dim = (.39h*cast*cast + .21h*core*core) * i.strength;
                return half4(1-half3(1,.95,.82)*dim,1);
            }
            ENDHLSL
        }
    }
}
