Shader "RubberbandRacing/Runoff"
{
    Properties
    {
        [MainColor] _BaseColor ("Sand", Color) = (.93,.86,.72,1)
        [MainTexture] _BaseMap ("Aggregate", 2D) = "white" {}
        [Normal] _BumpMap ("Grit", 2D) = "bump" {}
        _BumpScale ("Relief", Float) = 1
        _NoiseTex ("Wear", 2D) = "gray" {}
        _Smoothness ("Smoothness", Range(0,1)) = .08
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"
            #include "../Sky/RidgeLight.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Smoothness, _BumpScale;
            CBUFFER_END
            float _RbrGroundDetail;
            struct Attributes
            {
                float3 p : POSITION;
                float3 n : NORMAL;
                float2 uv : TEXCOORD0;
                float4 widths : COLOR;
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 ws : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 bank : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(i.p);
                o.pos = TransformWorldToHClip(o.ws);
                o.normal = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv;
                o.bank = i.widths.rg;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float detail = saturate(_RbrGroundDetail);
                float2 uv = i.uv;
                float drift = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,uv*.064).r-.5;
                float wear = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,uv*.316).r-.5;
                half3 coarse = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                float2 fineUV = float2(5.1*uv.x+3.8*uv.y,5.1*uv.y-3.8*uv.x);
                half3 fine = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,fineUV).rgb;

                // Parallel grooming passes follow the road, including across the loop seam.
                // The rake leaves a small berm between passes and breaks up near the kerb.
                float lat = i.bank.x;
                float lane = lat + .31*drift + .055*wear + .043*sin(2.7*lat);
                float rake = lane * 4.35;
                float joint = abs(frac(lane*.435+.5)-.5);
                float berm = (1-smoothstep(.018,.095,joint))*(1-smoothstep(.12,.52,fwidth(lane)));
                float edge = min(lat,i.bank.y);
                float clean = smoothstep(.0,.88,edge) * saturate(.88+wear*1.25+drift*.46);
                float resolved = clean * (1-smoothstep(.12,.55,fwidth(rake)));
                float height = cos(rake*6.2831853);
                float ridge = height * resolved;
                float valley = 1 - smoothstep(.02,1.2,edge);
                half3 hue = lerp(half3(.85,.72,.63), half3(1.14,1.17,1.26), saturate(.55+drift*1.7+wear*.68));
                half3 aggregate = lerp(fine,coarse,saturate(.15+wear+.23*valley));
                aggregate = lerp(aggregate,half3(.53,.445,.322),.25);
                aggregate *= hue * (1.04 + .21*ridge + .14*berm*clean - .25*valley);
                half3 albedo = _BaseColor.rgb * lerp(coarse,aggregate,detail);

                // Differentiate the across-track coordinate in the tangent plane so
                // sunlight strikes the same side of a ridge through banked corners.
                float3 n = normalize(i.normal);
                float3 a = cross(ddy(i.ws),n), b = cross(n,ddx(i.ws));
                float3 across = SafeNormalize((a*ddx(lat)+b*ddy(lat))*sign(dot(ddx(i.ws),a)));
                half3 grit = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,fineUV));
                n = normalize(n + detail * (.49*resolved*sin(rake*6.2831853)*across +
                    float3(grit.x,0,grit.y)*.56*_BumpScale));

                InputData input = (InputData)0;
                input.positionWS = i.ws;
                input.positionCS = i.pos;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.ws);
                input.shadowCoord = TransformWorldToShadowCoord(i.ws);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos);
                input.shadowMask = half4(1,1,1,1);
                SurfaceData surf = (SurfaceData)0;
                surf.albedo = albedo;
                surf.smoothness = _Smoothness;
                surf.alpha = 1;
                surf.occlusion = 1;
                surf.normalTS = half3(0,0,1);
                half3 rgb = CircuitPBR(input,surf).rgb;
                rgb = lerp(rgb,ValleyLight(rgb,distance(i.ws,_WorldSpaceCameraPos),input.viewDirectionWS),detail);
                return half4(MixFog(rgb,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
