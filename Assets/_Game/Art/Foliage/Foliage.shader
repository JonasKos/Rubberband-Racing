// Stylised trees and bushes (plan M6h), drawn with GPU instancing by FoliageRenderer.
// Vertex colour rgb = albedo with baked ambient occlusion, a = wind-sway weight (0 at the trunk's foot).
// Each instance gets a small hue/brightness variation from a hash of its position, and sways in a gentle wind
// whose phase travels across the park. The same sway runs in the shadow and depth passes so they match.
Shader "RubberbandRacing/Foliage"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Variation ("Per-tree variation", Range(0, 0.5)) = 0.16
        _WindStrength ("Wind sway (m at the top)", Float) = 0.35
        _WindSpeed ("Wind speed", Float) = 1.1
        _WindScale ("Wind gust size (m)", Float) = 60
        _Smoothness ("Smoothness", Range(0, 1)) = 0.12
        _Translucency ("Back-light glow", Range(0, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Sky/RidgeLight.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Variation, _WindStrength, _WindSpeed, _WindScale, _Smoothness, _Translucency;
        CBUFFER_END

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float Hash31(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        // Smooth 3D value noise (leaf clusters, M6m).
        float Noise3(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash31(i), Hash31(i + float3(1, 0, 0)), f.x),
                             lerp(Hash31(i + float3(0, 1, 0)), Hash31(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash31(i + float3(0, 0, 1)), Hash31(i + float3(1, 0, 1)), f.x),
                             lerp(Hash31(i + float3(0, 1, 1)), Hash31(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // M6m: ragged leafy silhouettes. Near the crown's outline (where the surface turns away from the viewer)
        // the leaf-cluster noise cuts holes, so the edge reads as bunches of leaves instead of a smooth blob. The
        // same cut runs in every pass that writes depth (towards the camera; the shadow pass towards the sun).
        half LeafyOf(half4 color) { return saturate((color.g - color.r) * 17.0); }

        float LeafCluster(float3 local, float dist)
        {
            // Crossfade fixed frequencies so the leaves stay anchored as the car approaches.
            float coarse = Noise3(local * 1.12);
            if (dist >= 525) return coarse;
            float3 q = local * 3.0;
            float fine = Noise3(q) * .65 + Noise3(q * 2.3 + 5.1) * .35;
            return lerp(fine, coarse, smoothstep(170, 525, dist));
        }

        void LeafCut(float3 local, float3 normalWS, float3 toViewer, half leafy, float dist)
        {
            half detail = leafy * (1.0 - smoothstep(435.0, 1430.0, dist));
            if (detail <= 0.01) return;
            float facing = abs(dot(normalize(normalWS), toViewer));
            float rim = 1.0 - smoothstep(0.1, 0.75, facing);
            clip(LeafCluster(local, dist) - (0.285 + rim * 0.48) * detail);
        }

        // M6m round 8: leaf cards (uv.z = 1) are cut to the leaf-cluster texture; returns the leaf's shade. Other
        // surfaces get the silhouette cut above instead.
        TEXTURE2D(_RbrLeafCards); SAMPLER(sampler_RbrLeafCards);
        half CardOrLeafCut(float3 uv, float3 local, float3 normalWS, float3 toViewer, half leafy, float dist)
        {
            half shade = 1.0;
            if (uv.z > 0.5)
            {
                half4 t = SAMPLE_TEXTURE2D(_RbrLeafCards, sampler_RbrLeafCards, uv.xy);
                clip(t.a - 0.5);
                shade = t.r * 1.32;
            }
            else
                LeafCut(local, normalWS, toViewer, leafy, dist);
            return shade;
        }

        // Instance origin (world) and the swayed world position of a vertex.
        float3 FoliageWorld(float3 positionOS, half sway, out float3 origin)
        {
            origin = GetObjectToWorldMatrix()._m03_m13_m23;
            // Bend whole crowns differently per instance. The same warp in every pass
            // keeps wind, depth and shadows attached to the tree.
            float2 habit = float2(Hash21(origin.xz + 17.1), Hash21(origin.zx + 2.4)) - 0.5;
            float crown = smoothstep(2.5, 10.0, positionOS.y);
            positionOS.xz += crown * habit * (1.5 + positionOS.xz * 0.38);
            float3 ws = TransformObjectToWorld(positionOS);
            float t = _Time.y * _WindSpeed;
            float2 phase = origin.xz / _WindScale;
            float gust = sin(t + phase.x + phase.y * 0.7) * 0.7 + sin(t * 2.3 + phase.y * 1.7) * 0.3;
            float h = max(positionOS.y, 0.0);
            float scale = length(GetObjectToWorldMatrix()._m00_m10_m20);
            // Sway grows with height above the base (relative to a ~12 m tree).
            float amount = _WindStrength * sway * saturate(h / 12.0) * scale;
            ws.xz += float2(0.8, 0.6) * gust * amount;
            return ws;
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
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float3 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half3 color : COLOR;
                half fog : TEXCOORD2;
                float3 local : TEXCOORD3; // position relative to the tree's origin (leaf detail that sways with it)
                half leafy : TEXCOORD4;   // 1 on foliage, 0 on bark
                float3 uv : TEXCOORD5;    // leaf card uv, z = 1 on cards
            };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                float3 origin;
                o.positionWS = FoliageWorld(i.positionOS.xyz, i.color.a, origin);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                // Per-tree variation: brightness and a nudge between yellow-green and blue-green.
                float h1 = Hash21(origin.xz * 0.013), h2 = Hash21(origin.zx * 0.021 + 3.1);
                half3 c = i.color.rgb * _Tint.rgb * (1.0 + (h1 - 0.5) * 2.0 * _Variation);
                // Warm shift only (yellow-green ↔ deep green): a blue shift reads as teal under the blue sky light.
                c *= half3(1.0 + (h2 - 0.5) * _Variation, 1.0, 1.0 - h2 * _Variation);
                // M6m: some trees turn yellow-ochre and some deep green (the reference parks mix both).
                float h3 = Hash21(origin.xz * 0.0071 + 7.7);
                half green = LeafyOf(i.color);
                // An avenue can change colour as a group, with individual trees in between.
                float grove = 0.5 + 0.25 * (sin(origin.x * 0.023) + sin(origin.z * 0.041));
                half deciduous = 1 - smoothstep(.389, .448, i.color.b / max(.001, i.color.g));
                half amber = smoothstep(.665, .775, h3 * .7 + .3 * grove) * deciduous;
                half3 gold = c.g * lerp(half3(1.94, 1.43, .47), half3(2.58, .96, .27), h1);
                half3 spring = c * lerp(half3(.69, .83, 1.12), half3(1.18, 1.04, .78), h2);
                c = lerp(c, lerp(spring, gold, amber), green);
                c *= lerp(1.0, .69 + .51 * i.color.a, green);
                // M6m round 10: beyond the trees' shadow distance nothing shades the woods, so they read flat and bright:
                // darken each crown towards its foot (the sway weight rises with height in the crown) the way neighbouring
                // crowns shade each other, fading in with distance.
                float far = smoothstep(150.0, 600.0, distance(o.positionWS, _WorldSpaceCameraPos));
                half inCrown = saturate((i.color.a - 0.35) / 0.65);
                c *= lerp(1.0, lerp(0.6, 1.05, inCrown), far * green);
                o.color = c;
                o.local = o.positionWS - origin;
                o.leafy = green;
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                half cardShade = CardOrLeafCut(i.uv, i.local, n, normalize(toCam), i.leafy, length(toCam));
                // M6m: leaf clusters. Two octaves of 3D noise around the tree break the smooth clumps into
                // bunches: darker gaps, brighter tips, and normals tilted by the noise so the sun catches the
                // bunches. Fades out with distance (no shimmer far away).
                half3 albedo = i.color * cardShade;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                half detail = i.leafy * (1.0 - smoothstep(390.0, 1570.0, dist));
                if (detail > 0.01)
                {
                    float3 q = i.local * 4.75;
                    float leaf = LeafCluster(i.local, dist);
                    // Mip-filtered leaf clusters carry texture past the solid-crown LOD.
                    float2 branchUV = float2(i.local.x + i.local.z * 0.81, i.local.y - i.local.x * 0.27) * 0.43;
                    half4 leaves = SAMPLE_TEXTURE2D_GRAD(_RbrLeafCards, sampler_RbrLeafCards, frac(branchUV), ddx(branchUV), ddy(branchUV));
                    leaf += (leaves.r * leaves.a - 0.39) * 0.44;
                    albedo *= lerp(1.0, lerp(.62, 1.35, smoothstep(.23, .73, leaf)), detail);
                    float3 tilt = float3(.6, .9, -.45) * (leaf - .5);
                    if (dist < 525)
                    {
                        float3 fine = float3(Noise3(q + 11.3), Noise3(q + 23.9), Noise3(q + 37.1)) - .5;
                        tilt = lerp(fine, tilt, smoothstep(170, 525, dist));
                    }
                    n = normalize(n + tilt * 1.18 * detail);
                }
                else if (i.leafy < .01 && dist < 145)
                {
                    float3 bark = i.local * float3(16, 1.4, 16);
                    half streak = Noise3(bark + Noise3(i.local * 1.7));
                    albedo *= lerp(.56, 1.25, streak);
                }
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

                SurfaceData surf = (SurfaceData)0;
                surf.albedo = albedo;
                surf.smoothness = _Smoothness;
                surf.occlusion = 1;
                surf.alpha = 1;
                surf.normalTS = half3(0, 0, 1);

                half4 c = CircuitPBR(input, surf);
                // Soft back-light: leaves glow a little when the sun is behind them.
                Light sun = GetMainLight(input.shadowCoord);
                half back = saturate(dot(-input.viewDirectionWS, sun.direction));
                half through = saturate(dot(-n, sun.direction));
                half wrap = (back * back * .87 + through * .47) * i.leafy * _Translucency;
                c.rgb += albedo * sun.color * half3(1.14, 1.08, .66) * wrap * lerp(.33, 1, sun.shadowAttenuation);
                c.rgb = ValleyLight(c.rgb, dist, input.viewDirectionWS);
                c.rgb = DistantHill(MixFog(c.rgb, i.fog), dist, 1);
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float3 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 local : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half leafy : TEXCOORD3; float3 uv : TEXCOORD4; };
            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                float3 origin;
                float3 ws = FoliageWorld(i.positionOS.xyz, i.color.a, origin);
                float3 nws = TransformObjectToWorldNormal(i.normalOS);
                o.local = ws - origin; o.normalWS = nws; o.positionWS = ws; o.leafy = LeafyOf(i.color); o.uv = i.uv;
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 dir = normalize(_LightPosition - ws);
            #else
                float3 dir = _LightDirection;
            #endif
                // Leaf cards are thin double-sided planes whose normal is the crown's, not their own, so the usual
                // bias leaves them shadowing themselves in blotches: push their casters a little away from the light.
                if (i.uv.z > 0.5) ws -= dir * 0.35;
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(ws, nws, dir));
            #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                CardOrLeafCut(i.uv, i.local, i.normalWS, _LightDirection, i.leafy, distance(i.positionWS, _WorldSpaceCameraPos));
                return 0;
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float3 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 local : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half leafy : TEXCOORD3; float3 uv : TEXCOORD4; };
            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                float3 origin;
                float3 ws = FoliageWorld(i.positionOS.xyz, i.color.a, origin);
                o.positionCS = TransformWorldToHClip(ws);
                o.local = ws - origin; o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.positionWS = ws; o.leafy = LeafyOf(i.color); o.uv = i.uv;
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                CardOrLeafCut(i.uv, i.local, i.normalWS, normalize(toCam), i.leafy, length(toCam));
                return i.positionCS.z;
            }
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
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float3 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 local : TEXCOORD1; float3 positionWS : TEXCOORD2; half leafy : TEXCOORD3; float3 uv : TEXCOORD4; };
            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                float3 origin;
                float3 ws = FoliageWorld(i.positionOS.xyz, i.color.a, origin);
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.local = ws - origin; o.positionWS = ws; o.leafy = LeafyOf(i.color); o.uv = i.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                CardOrLeafCut(i.uv, i.local, n, normalize(toCam), i.leafy, length(toCam));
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
