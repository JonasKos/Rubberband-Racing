// The stadium park's ground (plan M6g). Vertex colours carry the terrain zones from GroundBuilder:
// r = mown stadium lawn (near the road), g = outer grass (far away). Everything else is computed in world space:
// a fine tiling grass texture + normal, large and medium colour variation, and mowing stripes on the lawn.
// The global _RbrGroundDetail (set by TrackWorld.SetDetailFade) fades all of that out to the plain lawn colour,
// which is what the dive's grass disc shows before the swap.
Shader "RubberbandRacing/Ground"
{
    Properties
    {
        _LawnColor ("Lawn colour", Color) = (0.30, 0.52, 0.20, 1)
        _OuterColor ("Outer grass colour", Color) = (0.36, 0.50, 0.21, 1)
        [NoScaleOffset] _GrassTex ("Grass albedo (tiling)", 2D) = "white" {}
        [NoScaleOffset][Normal] _GrassNormal ("Grass normal (tiling)", 2D) = "bump" {}
        _GrassTiling ("Grass tile size (m)", Float) = 5
        _NormalStrength ("Normal strength", Range(0, 2)) = 0.6
        _GrassTexMean ("Grass texture mean (linear)", Vector) = (1, 1, 1, 1)
        [NoScaleOffset] _NoiseTex ("Variation noise (tiling)", 2D) = "gray" {}
        _LawnVariation ("Lawn variation", Range(0, 1)) = 0.10
        _OuterVariation ("Outer variation", Range(0, 1)) = 0.28
        _DryTint ("Dry patch tint", Color) = (1.18, 1.06, 0.62, 1)
        _StripeWidth ("Mowing stripe width (m)", Float) = 11
        _StripeAngle ("Mowing stripe angle (rad)", Float) = 0.35
        _StripeStrength ("Mowing stripe strength", Range(0, 0.5)) = 0.09
        _Smoothness ("Smoothness", Range(0, 1)) = 0.08
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Sky/RidgeLight.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _LawnColor, _OuterColor, _DryTint;
            float4 _GrassTexMean;
            float _GrassTiling, _NormalStrength, _LawnVariation, _OuterVariation;
            float _StripeWidth, _StripeAngle, _StripeStrength, _Smoothness;
        CBUFFER_END
        float _RbrGroundDetail;

        TEXTURE2D(_GrassTex); SAMPLER(sampler_GrassTex);
        TEXTURE2D(_GrassNormal); SAMPLER(sampler_GrassNormal);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 zones : COLOR;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.zones = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float detail = saturate(_RbrGroundDetail);
                float2 xz = i.positionWS.xz;
                half lawn = i.zones.r, outer = i.zones.g;

                // Base colour by zone, with large patches (stronger and drier in the outer grass).
                half3 base = lerp(_LawnColor.rgb, _OuterColor.rgb, outer);
                half n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / 430.0).r;
                half n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / 97.0 + 0.37).r;
                half v = (n1 - 0.5h) * 1.4h + (n2 - 0.5h) * 0.6h;
                half amount = lerp(_LawnVariation, _OuterVariation, outer) * detail;
                base *= 1.0h + v * amount;
                base = lerp(base, base * _DryTint.rgb, saturate(v * 1.6h) * outer * 0.6h * detail);
                // Forest floor under the woods (M6m): darker, browner and patchy (leaf litter, shade, undergrowth).
                half woods = i.zones.b * detail;
                half litter = saturate(n2 * 1.8h - 0.3h);
                base = lerp(base, base * lerp(half3(0.30h, 0.34h, 0.24h), half3(0.58h, 0.44h, 0.28h), litter), saturate(woods * 1.3h) * 0.95h);

                // Mowing stripes on the lawn, anti-aliased and faded out where they get thinner than a few pixels.
                float2 dir = float2(cos(_StripeAngle), sin(_StripeAngle));
                float s = dot(xz, dir) * 2.3 / _StripeWidth + (n2-.5)*.23;
                float w = fwidth(s);
                float tri = abs(frac(s * 0.5) * 2.0 - 1.0);
                float stripe = (smoothstep(0.5 - w, 0.5 + w, tri) * 2.0 - 1.0) * saturate(1.0 - w * 3.0);
                base *= 1.0h + 1.44h * _StripeStrength * stripe * lawn * detail;

                // Fine grass texture (planar, world space), normalised to its mean as the detail fades.
                float2 uv = xz / _GrassTiling + float2(n2, n1) * 1.08;
                half3 tex = SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, uv).rgb;
                // Cross the grain at a different scale without aligning the two grids.
                float2 biasUV = float2(1.86 * uv.x + 1.21 * uv.y, -1.21 * uv.x + 1.86 * uv.y);
                half3 tex2 = SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, biasUV + float2(.37,.61)).rgb;
                tex = lerp(tex, tex2, .32h + .19h * n2);
                half clover = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / 15.0).r;
                half3 grass = lerp(half3(.62,.87,1.07),half3(1.26,1.19,.77),smoothstep(.27,.74,clover));
                tex = lerp(tex, _GrassTexMean.rgb, lawn*.28h);
                tex *= lerp(half3(1,1,1),grass,lawn);
                tex = lerp(_GrassTexMean.rgb, tex, detail);

                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_GrassNormal, sampler_GrassNormal, uv), _NormalStrength * detail * .65h);
                float3 N = normalize(i.normalWS);
                float3 T = normalize(float3(1, 0, 0) - N * N.x);
                float3 B = cross(T, N);
                float3 nWS = normalize(T * nTS.x + B * nTS.y + N * nTS.z);

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = nWS;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(nWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surf = (SurfaceData)0;
                surf.albedo = base * tex;
                surf.smoothness = _Smoothness;
                surf.occlusion = 1;
                surf.alpha = 1;
                surf.normalTS = half3(0, 0, 1);

                half4 c = CircuitPBR(input, surf);
                // Broad, sunlit swaths across the slopes, with cooler hollows between.
                half opening = smoothstep(.29, .62, .72 * n1 + .28 * n2);
                half3 meadow = lerp(half3(.79, 1.03, 1.24), half3(1.44, 1.53, .91), opening);
                c.rgb *= lerp(1, meadow, detail);
                float dist = distance(_WorldSpaceCameraPos, i.positionWS);
                c.rgb = lerp(c.rgb, ValleyLight(c.rgb, dist, input.viewDirectionWS), detail);
                c.rgb = DistantHill(MixFog(c.rgb, i.fog), dist, detail * outer);
                c.a = 1;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i) { Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); return o; }
            half frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
            #else
                return half4(n, 0.0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
