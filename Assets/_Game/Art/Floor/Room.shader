// The child's bedroom (plan M6k): floor, rug, walls, furniture, toys and the hand, all generated meshes.
//   vertex colour rgb = albedo (linear), a = smoothness; uv0 = _BaseMap (untextured parts sample its white corner)
//   _DetailMap: a fine tiling multiplier in world XZ (the rug's weave, the wood's grain), _DetailScale = repeats per metre
// The dive's material morph (globals, set by ScaleSwapTransition):
//   _RbrMorph = xyz: where the grass starts (floor level), w: radius (m, band scale; ≤ 0 = off)
//   _RbrMorphGrass = the stadium lawn's colour (TrackArt.grass), so the floor turns into the lawn seen after the swap.
// _MorphSurface 1 (floor, rug): the surface turns into grass where the front has passed. 0 (walls, furniture, toys,
// the hand): the geometry flattens into the floor as the front passes and turns grass-coloured, facing up.
Shader "RubberbandRacing/Room"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _DetailMap ("Detail (multiplier around 0.5)", 2D) = "grey" {}
        _DetailScale ("Detail repeats per metre", Float) = 150
        _DetailStrength ("Detail strength", Range(0, 2)) = 0
        [NoScaleOffset] _FloorShade ("Toy contact", 2D) = "white" {}
        [HideInInspector] _RoomRect ("Room mapping", Vector) = (0,0,0,0)
        _MorphSurface ("Morph: 1 = surface becomes grass, 0 = flattens", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _RoomRect;
            half4 _BaseColor;
            float _DetailScale;
            half _DetailStrength;
            half _MorphSurface;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
        TEXTURE2D(_FloorShade); SAMPLER(sampler_FloorShade);

        float4 _RbrMorph;
        half4 _RbrMorphGrass;

        float MorphHash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float MorphNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = MorphHash(i), b = MorphHash(i + float2(1, 0)), c = MorphHash(i + float2(0, 1)), d = MorphHash(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // How far the grass has taken this point (0 = untouched, 1 = grass). The edge is irregular, and its shape
        // scales with the radius, so it reads as one patch spreading out.
        float MorphAmount(float3 positionWS)
        {
            float r = _RbrMorph.w;
            if (r <= 0.0) return 0.0;
            float2 d = positionWS.xz - _RbrMorph.xz;
            float dist = length(d);
            float2 u = d / r;
            float n = MorphNoise(normalize(d + 1e-6) * 2.6 + 7.0) * 0.7 + MorphNoise(u * 7.0 + 3.0) * 0.3;
            float edge = r * (1.0 + 0.22 * (n - 0.5));
            return saturate((edge - dist) / (0.06 * r + 1e-4));
        }

        // Props flatten into the floor where the grass has passed (a little below it, so the lawn covers them).
        float3 MorphFlatten(float3 positionWS)
        {
            if (_MorphSurface > 0.5) return positionWS;
            float k = MorphAmount(positionWS);
            positionWS.y = lerp(positionWS.y, _RbrMorph.y - 0.006, k);
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                half fog : TEXCOORD3;
                float morph : TEXCOORD4;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                o.morph = MorphAmount(ws);
                o.positionWS = MorphFlatten(ws);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Surfaces morph per pixel (a crisp front); flattened props use their vertex's amount.
                float k = _MorphSurface > 0.5 ? MorphAmount(i.positionWS) : i.morph;
                float3 n = normalize(lerp(normalize(i.normalWS), float3(0, 1, 0), k));
                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                half3 albedo = i.color.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half detail = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.positionWS.xz * _DetailScale).r;
                albedo *= 1.0 + (detail * 2.0 - 1.0) * _DetailStrength;

                SurfaceData surf = (SurfaceData)0;
                surf.albedo = lerp(albedo, _RbrMorphGrass.rgb, k);
                surf.smoothness = lerp(i.color.a, 0.08, k);
                surf.occlusion = 1;
                surf.alpha = 1;
                surf.normalTS = half3(0, 0, 1);

                half4 c = UniversalFragmentPBR(input, surf);
                // Warm bounce on the weave around the pool of window light. Cool the far
                // corners, and give the spreading grass a brief, irregular edge of gold.
                float3 local = TransformWorldToObject(i.positionWS);
                float2 offset = (local.xz - float2(-0.6, 0.23)) * float2(0.84, 1.24);
                half light = exp2(-dot(offset, offset));
                half floorMask = (1 - k) * _MorphSurface;
                c.rgb *= lerp(1, lerp(half3(.86,.89,1), half3(1.14,1.04,.96), light), floorMask);
                c.rgb += floorMask * light * half3(.067,.035,.007);
                if (_RoomRect.z > 0)
                {
                    float2 uv = (local.xz - _RoomRect.xy) * _RoomRect.zw;
                    half shade = SAMPLE_TEXTURE2D(_FloorShade, sampler_FloorShade, uv).r;
                    float2 wall = min(uv, 1 - uv);
                    shade *= lerp(.51, 1, smoothstep(0, .075, min(wall.x, wall.y)));
                    c.rgb *= lerp(1, shade, floorMask);
                }
                half edge = saturate(1 - abs(k * 2 - 1));
                c.rgb += _MorphSurface * edge * edge * half3(1.4,.72,.13);
                c.rgb = MixFog(c.rgb, i.fog);
                c.a = 1;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            // Both faces: the walls are single quads facing in and the ceiling faces down, but the sun comes from outside.
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = MorphFlatten(TransformObjectToWorld(i.positionOS.xyz));
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 dir = normalize(_LightPosition - ws);
            #else
                float3 dir = _LightDirection;
            #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(ws, nws, dir));
            #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return 0; }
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(MorphFlatten(TransformObjectToWorld(i.positionOS.xyz)));
                return o;
            }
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(MorphFlatten(TransformObjectToWorld(i.positionOS.xyz)));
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
