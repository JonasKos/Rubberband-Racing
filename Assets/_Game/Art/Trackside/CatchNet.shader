Shader "RubberbandRacing/CatchNet"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-30" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _RbrDressFade;
            struct Input { float3 p : POSITION; float2 uv : TEXCOORD0; float3 n : NORMAL; };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 world : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float fog : TEXCOORD3;
            };
            Varyings Vert(Input i)
            {
                Varyings o;
                o.world = TransformObjectToWorld(i.p);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Two strands per diamond. Limit each to its projected area below
                // one pixel and dissolve to the average before it starts to alias.
                float2 cell = float2(i.uv.x + i.uv.y, i.uv.x - i.uv.y) / .235;
                float2 q = frac(cell + .5) - .5;
                float2 footprint = max(.001, fwidth(cell));
                float2 coverage = saturate((.021 - abs(q)) / footprint + .5) * saturate(.042 / footprint);
                coverage = lerp(coverage, .042, smoothstep(.32,.92,footprint));
                float wire = coverage.x + coverage.y - coverage.x * coverage.y;
                float dist = length(i.world - _WorldSpaceCameraPos);
                float3 h = SafeNormalize(GetWorldSpaceNormalizeViewDir(i.world) + _MainLightPosition.xyz);
                float glint = pow(saturate(abs(dot(h, normalize(i.normal)))), 15);
                float bright = saturate(.48 + 12*(q.x*coverage.x - q.y*coverage.y));
                half3 metal = lerp(half3(.012,.024,.035), half3(.115,.159,.19), bright)
                            + half3(.64,.42,.2) * glint;
                return half4(MixFog(metal,i.fog), wire * .92 * _RbrDressFade * (1 - smoothstep(47,105,dist)));
            }
            ENDHLSL
        }
    }
}
