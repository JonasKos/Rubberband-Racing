Shader "RubberbandRacing/Verge"
{
    Properties { _VergeRange ("Visibility distance", Float) = 52 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _VergeRange;
        CBUFFER_END
        struct Attributes
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 pos : SV_POSITION;
            float3 ws : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half4 color : COLOR;
            half fog : TEXCOORD2;
        };

        Varyings Vert(Attributes v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Varyings o;
            float3 p = TransformObjectToWorld(v.position);
            float2 centre = TransformObjectToWorld(float3(0,0,0)).xz;
            float phase = dot(centre, float2(12.7101,43.129));
            float variation = frac(sin(phase) * 127.51);
            float d = length(p-_WorldSpaceCameraPos) / _VergeRange;
            float fade = 1-smoothstep(.53,1,d);
            half3 albedo = v.color.rgb;
            if (v.uv.y >= 0)
            {
                if (v.uv.y > 0 && frac(sin(phase+v.uv.y*39.1)*57.37) > .245) fade = 0;
                float gust = sin(dot(p.xz,float2(.83,.43)) + _Time.y*2.08);
                float surge = sin(dot(p.xz,float2(2.6,-1.45)) - _Time.y*3.1);
                float sway = (.024 + .018*gust + .01*surge) * v.uv.x * v.uv.x;
                p.xz += float2(1,.41) * sway;
                float patch = .5 + .25*sin(p.x*1.8+p.z*.39) + .25*sin(p.z*3.17-p.x*1.6);
                fade *= .77 + .44*patch + .11*variation;
                if (v.uv.y == 0)
                    albedo *= lerp(half3(.56,.78,1.12),half3(1.25,1.11,.75),patch);
            }
            // Sink the tips into the surface before the CPU drops the patch.
            p.y += (fade-1) * (max(v.position.y,0)+.042);
            o.ws = p;
            o.pos = TransformWorldToHClip(p);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.color = half4(albedo,v.uv.y >= 0 ? v.uv.x : 0);
            o.fog = ComputeFogFactor(o.pos.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half3 n = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.ws);
                half through = pow(saturate(dot(-view,sun.direction)),4) * i.color.a;
                half diffuse = saturate(dot(n,sun.direction));
                half3 direct = sun.color * sun.shadowAttenuation *
                    (.3183h * diffuse + through * half3(.18,.16,.07));
                half3 rgb = i.color.rgb * (SampleSH(n) + direct);
                return half4(MixFog(rgb,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half Depth(Varyings i) : SV_Target { return i.pos.z; }
            ENDHLSL
        }
    }
}
