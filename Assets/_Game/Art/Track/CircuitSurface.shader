// The longitudinal UVs come from TrackMeshBuilder, in road widths, even through a bridge.
// Use them for a continuous brushed surface and anti-aliased expansion joints.
Shader "RubberbandRacing/CircuitSurface"
{
    Properties
    {
        [MainTexture] _BaseMap("Aggregate", 2D) = "white" {}
        [MainColor] _BaseColor("Slab tint", Color) = (0.64, 0.64, 0.66, 1)
        _BumpMap("Aggregate normal", 2D) = "bump" {}
        _BumpScale("Relief", Float) = 0.6
        _Smoothness("Base finish", Range(0,1)) = 0.38
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Smoothness, _BumpScale;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURECUBE(_RbrSkyCube); SAMPLER(sampler_RbrSkyCube);
        float _RbrGroundDetail;

        struct Input
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float2 uv : TEXCOORD0;
        };
        struct Interpolators
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float fog : TEXCOORD3;
        };
        Interpolators vert(Input i)
        {
            Interpolators o;
            o.positionWS = TransformObjectToWorld(i.p);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(i.n);
            o.uv = i.uv;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"

            // Thin features fade into their area average instead of flickering at grazing angles.
            float Pin(float coord, float width)
            {
                float footprint = max(fwidth(coord), 0.00001);
                return saturate((width - abs(frac(coord + 0.5) - 0.5)) / footprint + 0.5)
                    * saturate(2 * width / footprint);
            }
            half4 frag(Interpolators i) : SV_Target
            {
                float2 uv = i.uv;
                float fade = saturate(_RbrGroundDetail);
                float2 baseUV = TRANSFORM_TEX(uv, _BaseMap);
                half3 aggregate = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV).rgb;
                half grain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv * float2(19, 1.25)).r;
                half3 relief = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, baseUV * 2.2));
                // Derive a road-aligned tangent from the UV gradient. No additional vertex stream.
                float3 tangent = ddx(i.positionWS) * ddy(uv.y) - ddy(i.positionWS) * ddx(uv.y);
                tangent = SafeNormalize(tangent);
                float3 n = normalize(i.normalWS);
                float3 across = tangent * relief.x + cross(tangent, n) * relief.y;
                n = normalize(n + across * (_BumpScale * 0.36 * fade));
                float edge = min(uv.x, 1 - uv.x);
                float joint = Pin(uv.y * 1.5, 0.00105);
                float bevel = Pin(uv.y * 1.5 + 0.0023, 0.0008);
                float border = 1 - smoothstep(0.090, 0.125, edge);
                // Fine staggered traction dimples, strongest at the car's feet.
                float2 cells = uv * 305;
                float2 stud = frac(float2(cells.x + 0.5 * floor(cells.y), cells.y)) - 0.5;
                float contact = (1 - smoothstep(0.12, 0.27, length(stud)))
                              * (1 - smoothstep(0.22, 0.80, max(fwidth(cells.x), fwidth(cells.y))));
                float finish = smoothstep(0.085, 0.29, edge);
                half3 clay = lerp(half3(0.689,0.689,0.689), aggregate, 0.31);
                half3 color = _BaseColor.rgb * clay * half3(0.98,1.01,1.035);
                // Blue graphite aggregate with directional polishing from the tyres.
                // The inset shoulder rule and ticks give a speed reference.
                float striation = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv * float2(7.4, .15)).r - .69;
                float rail = Pin(edge - .109, .0018);
                float ticks = Pin(edge - .096, .007) * Pin(uv.y * 2.0 + edge * 2.1, .088);
                color *= lerp(1, half3(.34,.414,.49) * (1 + striation * .66), fade);
                color += fade * (.17 * rail + .27 * ticks);
                color *= 1.0 + fade * ((grain - 0.69) * 0.40 - joint * 0.46 + bevel * 0.17
                                      - border * 0.16 - contact * 0.13);
                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = 1;

                SurfaceData surf = (SurfaceData)0;
                surf.albedo = color;
                surf.normalTS = half3(0,0,1);
                surf.smoothness = saturate(_Smoothness + fade * (0.135 + finish * 0.12 + .38 * striation +
                    (grain - 0.69) * 0.46 - 0.22 * joint - 0.15 * contact));
                surf.occlusion = 1;
                surf.alpha = 1;
                half3 rgb = CircuitPBR(input, surf).rgb;
                // Preserve the road markings through the bright solar reflection.
                half peak = max(rgb.r, max(rgb.g, rgb.b));
                rgb *= rcp(1 + .92 * max(peak - .44, 0));
                // A cool clear sealer catches the shape of the sky beyond the grid's probe.
                float3 view = input.viewDirectionWS;
                half fresnel = pow(1 - saturate(dot(view, n)), 3);
                float3 refDir = reflect(-view, n);
                half3 sky = SAMPLE_TEXTURECUBE_LOD(_RbrSkyCube, sampler_RbrSkyCube, refDir, 2.7).rgb;
                rgb += min(sky, 1.4) * fresnel * fade * (.11 + striation * .35) * (.4 + .6 * finish);
                // The bedroom ribbon and the flattened circuit have different light probes and
                // shadow casters. Give them the same unlit finish at the frame of the scale swap.
                rgb = lerp(_BaseColor.rgb * 0.79, rgb, smoothstep(0.0, 0.65, fade));
                return half4(MixFog(rgb, i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Road clear coat"
            Tags { "LightMode"="CircuitReflection" }
            ZTest Equal ZWrite Off
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment Coat
            #include "RoadReflection.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Ray traced road clear coat"
            Tags { "LightMode"="CircuitRayReflection" }
            // DXC and the opaque pass can round jittered clip depth differently.
            // Allow a small subpixel bias without writing depth over road markings.
            ZTest LEqual ZWrite Off
            Offset -0.05, -4
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma only_renderers d3d11
            #pragma require inlineraytracing
            #pragma use_dxc
            #pragma vertex vert
            #pragma fragment Coat
            #define RBR_RAY_REFLECTIONS
            #include "RoadReflection.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
