// The race car (plan M6j): body, wings, driver, wheels and decals, all generated meshes (CarModelMeshes) sharing this
// one material. Per-car values come from a MaterialPropertyBlock (CarModel).
//   vertex colour rgb = albedo (linear; multiplied by the livery colours below), a = smoothness
//   uv0 = the car's decal texture (number roundel, plain number, name); plain parts sample a transparent corner
//   uv1 = x: primary livery weight, y: accent weight, z: metallic,
//         w: kind (0 plain, 1 brake disc, 2 rear light, 3 decal, 4 body livery, 5 helmet livery, 6 speed display, 7 tyre, 8 carbon)
//   Kinds 4 and 5 are painted per pixel from the object-space position (crisp stripes and edges that vertex colours
//   would smear): see BodyLivery / HelmetLivery, which mirror the zones in CarModelMeshes.
//   albedo = vertex rgb × lerp(1, _PrimaryColor, x) × lerp(1, _AccentColor, y), then the decal over it.
//   Decal quads (kind 3) are cut out where the decal texture is transparent.
Shader "RubberbandRacing/CarPaint"
{
    Properties
    {
        _DecalMap ("Decals", 2D) = "black" {}
        _PrimaryColor ("Primary (band colour)", Color) = (0.85, 0.12, 0.08, 1)
        _AccentColor ("Accent", Color) = (0.95, 0.95, 0.95, 1)
        [HDR] _DiscGlow ("Hot brake disc", Color) = (6, 1.4, 0.25, 1)
        [HDR] _LightGlow ("Rear light", Color) = (8, 0.25, 0.15, 1)
        _BrakeHeat ("Brake heat 0..1", Range(0, 1)) = 0
        _BrakeLight ("Brake light 0..1", Range(0, 1)) = 0
        _SpeedKph ("Road speed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _DecalMap_ST;
            half4 _PrimaryColor;
            half4 _AccentColor;
            half4 _DiscGlow;
            half4 _LightGlow;
            half _BrakeHeat;
            half _BrakeLight;
            float _SpeedKph;
        CBUFFER_END
        TEXTURE2D(_DecalMap); SAMPLER(sampler_DecalMap);

        // Decal quads are cut out where their texture is transparent (in every pass, so their shadows and depth match).
        bool IsDecal(float kind) { return abs(kind - 3) < 0.5; }
        void ClipDecal(float2 uv, float kind)
        {
            if (IsDecal(kind)) clip(SAMPLE_TEXTURE2D(_DecalMap, sampler_DecalMap, uv).a - 0.5);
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            // Reflection probes (Forward+ samples them from the probe atlas: without these variants the surface reflects nothing).
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fog
            // M6m: a clear coat over the paint (a second, sharper specular and reflection layer, like real car paint).
            #define _CLEARCOAT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 paint : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                float4 paint : TEXCOORD3;
                half fog : TEXCOORD4;
                float3 positionOS : TEXCOORD5;
                float3 normalOS : TEXCOORD6;
            };

            // Anti-aliased step: 0 below edge, 1 above, blended over one pixel.
            half AAStep(float edge, float v) { return saturate((v - edge) / max(fwidth(v), 1e-5) + 0.5); }
            // Anti-aliased line of half width hw around c; fades out once it is thinner than a pixel (no shimmer far away).
            half AALine(float v, float c, float hw)
            {
                float fw = max(fwidth(v), 1e-5);
                return saturate((hw - abs(v - c)) / fw + 0.5) * saturate(hw * 2 / fw);
            }

            // The seven segments are ordered clockwise from the top, then the centre bar.
            // Use object space so both mesh LODs keep the same display without another atlas.
            half SpeedBoard(float3 pos)
            {
                static const uint mask[10] = {63,6,91,79,102,109,125,7,127,111};
                float2 uv = float2(pos.x / 0.151 + 1.5, (pos.y - 0.728) / 0.166);
                float place = uv.x < 1 ? 100 : (uv.x < 2 ? 10 : 1);
                uint bits = mask[(uint)(clamp(_SpeedKph, 0, 999) / place) % 10];
                float2 p = float2(frac(uv.x) - 0.5, uv.y);
                uint h = abs(p.y) < 0.21 ? 64 : (p.y > 0 ? 1 : 8);
                uint v = p.x > 0 ? (p.y > 0 ? 2 : 4) : (p.y > 0 ? 32 : 16);
                float2 aa = max(fwidth(uv), 0.001);
                float2 dh = float2(abs(p.x), min(abs(p.y), abs(abs(p.y) - 0.413))) - float2(0.279, 0.063);
                float2 dv = abs(abs(p) - float2(0.282, 0.208)) - float2(0.07, 0.171);
                float2 bar = saturate(0.5 - dh / aa), post = saturate(0.5 - dv / aa);
                return max((bits & h) ? bar.x * bar.y : 0, (bits & v) ? post.x * post.y : 0)
                    * (1 - smoothstep(0.45, 0.56, abs(uv.y))) * step(abs(uv.x - 1.5), 1.5);
            }

            static const half3 CarbonLin = half3(0.014, 0.014, 0.017);
            static const half3 BlackLin = half3(0.0002, 0.0002, 0.0003);

            // Tub and sidepods: two-tone primary (darker below the waist), an accent stripe along the top and an accent
            // nose tip, a dark cockpit opening, airbox intake and underside.
            void BodyLivery(float3 p, float3 n, out half3 albedo, out half smooth, out half metal)
            {
                half shade = 1 - AAStep(0.24, p.y);
                half3 paint = _PrimaryColor.rgb * lerp(1.0, 0.36, shade);
                // Twin side stripes sweep forward over the sidepods. A thin carbon keyline
                // separates the centre stripe from pale liveries in overhead sun.
                float x = abs(p.x);
                half top = AAStep(0.55, n.y);
                half stripe = (1 - AAStep(0.051, x)) * top;
                paint = lerp(paint, CarbonLin, AALine(x, 0.066, 0.015) * top);
                float sweep = x - p.z * 0.18;
                half pod = AAStep(0.28, x) * (1 - AAStep(1.06, p.z)) * top;
                // Taper the colour into a chequered flash along the engine cover.
                float2 tile = float2(x * 17, (p.z - .58 * x) * 13);
                half checks = frac((floor(tile.x) + floor(tile.y)) * .5) * 2;
                half flash = AAStep(.125, x) * (1 - AAStep(.283, x)) * AAStep(-1.95, p.z)
                           * (1 - AAStep(-.4, p.z)) * AAStep(.41, p.y);
                paint *= 1 - .54 * checks * flash * (1 - smoothstep(.28, 1, length(fwidth(tile))));
                stripe = max(stripe, AALine(sweep, 0.496, 0.039) * pod);
                paint = lerp(paint, CarbonLin, AALine(sweep, 0.57, 0.026) * pod);
                half accent = max(stripe, AAStep(2.78, p.z));
                albedo = lerp(paint, _AccentColor.rgb, accent);
                // M6m: an accent pinstripe on the two-tone split along the sides, and panel seams (nose cone joint,
                // engine cover edges, sidepod hatch) so the body reads as built from parts.
                half sides = 1 - AAStep(0.7, abs(n.y));
                albedo = lerp(albedo, _AccentColor.rgb, AALine(p.y, 0.262, 0.011) * sides);
                half seam = AALine(p.z, 2.15, 0.0035)
                    + AALine(abs(p.x), 0.205, 0.0035) * AAStep(0.45, n.y) * (1 - AAStep(-0.35, p.z)) * AAStep(-2.0, p.z)
                    + AALine(p.z, -0.62, 0.0035) * AAStep(0.40, abs(p.x)) * AAStep(0.25, p.y);
                albedo *= 1 - 0.75 * saturate(seam);
                half inner = 1 - AAStep(0.36, abs(p.x));
                half cockpit = AAStep(0.08, p.z) * (1 - AAStep(0.86, p.z)) * AAStep(0.47, p.y) * inner;
                half intake = AAStep(-0.3, p.z) * (1 - AAStep(0.08, p.z)) * AAStep(0.7, p.y) * AAStep(0.35, n.z) * inner;
                half under = 1 - AAStep(-0.5, n.y);
                half black = max(cockpit, intake);
                albedo = lerp(albedo, CarbonLin, under);
                albedo = lerp(albedo, BlackLin, black);
                smooth = lerp(0.9, 0.35, max(black, under * 0.5));
                metal = 0.23 * (1 - max(black, under));
            }

            // Helmet: accent shell, a primary stripe over the top, a dark mirrored visor, a carbon collar.
            void HelmetLivery(float3 p, float3 n, out half3 albedo, out half smooth, out half metal)
            {
                half stripe = (1 - AAStep(.035, abs(p.x)) + AALine(abs(p.x),.052,.004)) * AAStep(.25,n.y);
                albedo = lerp(_AccentColor.rgb, _PrimaryColor.rgb, stripe);
                float visorY = p.y - .019 * saturate(abs(p.x) / .13);
                half visor = AAStep(.31, p.z) * AALine(visorY,.793,.049);
                half glass = AAStep(.317, p.z) * AALine(visorY,.793,.041);
                half3 reflection = lerp(half3(.003,.009,.043), half3(.022,.32,.48),smoothstep(.795,.84,visorY));
                reflection += half3(.24,.59,.75) * AALine(visorY,.819,.0035);
                half collar = 1 - AAStep(0.70, p.y);
                albedo = lerp(albedo, lerp(BlackLin, reflection, glass), visor);
                albedo = lerp(albedo, CarbonLin, collar);
                smooth = lerp(0.92, 0.98, visor);
                metal = visor * 0.4;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _DecalMap);
                o.color = i.color;
                o.paint = i.paint;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.positionOS = i.positionOS.xyz;
                o.normalOS = i.normalOS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float kind = i.paint.w;
                half4 decal = SAMPLE_TEXTURE2D(_DecalMap, sampler_DecalMap, i.uv);
                if (IsDecal(kind)) clip(decal.a - 0.5);

                float3 n = normalize(i.normalWS);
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

                half3 albedo = i.color.rgb
                    * lerp(half3(1, 1, 1), _PrimaryColor.rgb, saturate(i.paint.x))
                    * lerp(half3(1, 1, 1), _AccentColor.rgb, saturate(i.paint.y));
                half smooth = i.color.a, metal = saturate(i.paint.z);
                if (kind > 3.5 && kind < 5.5)
                {
                    float3 nOS = normalize(i.normalOS);
                    if (kind < 4.5) BodyLivery(i.positionOS, nOS, albedo, smooth, metal);
                    else HelmetLivery(i.positionOS, nOS, albedo, smooth, metal);
                }
                albedo = lerp(albedo, decal.rgb, decal.a);
                // Vent holes and a polished wear ring on the brake rotor.
                if (abs(kind - 1) < .5)
                {
                    float2 p = i.positionOS.yz;
                    float r = length(p);
                    float angle = atan2(p.y,p.x) * (20.0 / 6.2831853);
                    float2 hole = float2(frac(angle + .5) - .5, (r - .143) * 22);
                    float close = 1 - smoothstep(.004,.015,fwidth(r));
                    albedo *= 1 + .62 * AALine(r,.157,.006) - .88 * close * (1 - smoothstep(.007,.033,dot(hole,hole)));
                }
                if (abs(kind - 7) < 0.5)
                {
                    float3 p = i.positionOS;
                    float r = length(p.yz);
                    half wall = smoothstep(0.43, 0.85, abs(i.normalOS.x));
                    half band = wall * saturate(AALine(r, 0.272, 0.009) + AALine(r, 0.293, 0.0025));
                    half grooves = (1 - wall) * saturate(AALine(abs(p.x), 0.038, 0.005) + AALine(abs(p.x), 0.105, 0.005));
                    albedo *= 1 - 0.88 * grooves;
                    smooth += (1 - wall) * .015 - grooves * .26;
                    albedo = lerp(albedo, _PrimaryColor.rgb * 0.84 + 0.05, band);
                }
                if (abs(kind - 8) < 0.5)
                {
                    float2 weave = (i.positionOS.xy + i.positionOS.z * float2(1,-1)) * 320;
                    float detail = 1 - smoothstep(1, 3.1416, length(fwidth(weave)));
                    half thread = sin(weave.x + weave.y) * sin(weave.x - weave.y) * detail;
                    albedo *= 1 + 0.4 * thread;
                    smooth += thread * 0.09;
                }
                // Race numbers are printed vinyl. Glossy sky reflections used to erase the ink.
                if (IsDecal(kind)) smooth = 0.39;

                SurfaceData surf = (SurfaceData)0;
                surf.albedo = albedo;
                surf.metallic = metal;
                surf.smoothness = smooth;
                surf.occlusion = 1;
                surf.alpha = 1;
                surf.normalTS = half3(0, 0, 1);
                // Clear coat on the painted body and wings (livery or band colour), not on tyres, carbon or decals' cut-outs.
                half painted = saturate(max(saturate(i.paint.x), step(3.5, kind) * step(kind, 4.5))) * step(0.35, smooth);
                surf.clearCoatMask = painted;
                surf.clearCoatSmoothness = 0.92;
                half disc = saturate(1 - abs(kind - 1)), light = saturate(1 - abs(kind - 2));
                half glow = saturate(_BrakeHeat * 1.5 - 0.1);
                half lens = 1;
                if (light > .5 && abs(i.positionOS.x) > .26)
                {
                    float dy = abs(i.positionOS.y - .718);
                    lens = .48 + AALine(dy,.016,.0065) + .35 * AALine(dy,.029,.002);
                }
                surf.emission = _DiscGlow.rgb * (disc * glow) + _LightGlow.rgb * (light * lens * (0.3 + 0.7 * saturate(_BrakeLight)));
                if (abs(kind - 6) < 0.5 && i.normalOS.z < -0.8)
                    surf.emission = half3(1.5, 2.15, 2.4) * SpeedBoard(i.positionOS);

                half4 c = CircuitPBR(input, surf);
                // Keep each driver's band colour in the clear coat under a bright sky.
                half3 tint = _PrimaryColor.rgb / max(.15, max(_PrimaryColor.r, max(_PrimaryColor.g, _PrimaryColor.b)));
                c.rgb *= lerp(1, .54 + .46 * tint, painted * (1 - smoothstep(.60, .86, min(albedo.r, min(albedo.g, albedo.b)))));
                // Glints along the curved shoulders, a faint cool sky edge on tyre rubber.
                half rim = pow(1 - saturate(dot(n, input.viewDirectionWS)), 3);
                half skyFacing = smoothstep(-.3, .55, n.y);
                half warm = saturate(dot(n, _MainLightPosition.xyz) * .7 + .3);
                half3 edge = lerp(half3(.26,.57,1), half3(1.9,1.03,.43), warm);
                c.rgb += edge * rim * skyFacing * (.56 * painted + .105 * step(6.5,kind));
                if (abs(kind - 5) < .5) c.rgb += albedo * (.63 * metal);
                c.rgb = MixFog(c.rgb, i.fog);
                c.a = 1;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Car ray reflections"
            Tags { "LightMode" = "CircuitCarReflection" }
            ZTest LEqual ZWrite Off Cull Back
            Offset -0.05, -4
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma only_renderers d3d11
            #pragma require inlineraytracing
            #pragma use_dxc
            #pragma vertex CarVertex
            #pragma fragment CarReflection
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "../Sky/ReflectionHit.hlsl"
            TEXTURECUBE(_RbrSkyCube); SAMPLER(sampler_RbrSkyCube);

            struct CarSample
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half finish : TEXCOORD2;
            };

            CarSample CarVertex(float4 p : POSITION, float3 n : NORMAL, half4 color : COLOR, float4 paint : TEXCOORD1)
            {
                CarSample o;
                o.positionWS = TransformObjectToWorld(p.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(n);
                // The body, helmet, painted wings and polished metal take the
                // sharp reflection. Leave printed numbers and rubber readable.
                float kind = paint.w;
                half livery = step(3.5,kind) * step(kind,5.5);
                half gloss = max(max(paint.x, paint.y), paint.z) * smoothstep(.48, .88, color.a);
                o.finish = max(livery, gloss * (1 - step(.5, kind)));
                return o;
            }

            half4 CarReflection(CarSample i) : SV_Target
            {
                float3 view = _WorldSpaceCameraPos - i.positionWS;
                float fade = i.finish * (1 - smoothstep(38, 85, length(view)));
                if (fade <= .001) return 0;
                view = normalize(view);
                float3 n = normalize(i.normalWS);
                float3 ray = reflect(-view, n);
                float3 color = min(2.2, SAMPLE_TEXTURECUBE_LOD(_RbrSkyCube, sampler_RbrSkyCube, ray, 1.2).rgb);
                float4 hit = TraceWorld(i.positionWS + .005 * n, ray, 0xff, color);
                if (hit.w > 0) color = lerp(color, SampleSceneColor(hit.xy), hit.w);
                float grazing = 1 - saturate(dot(n, view));
                float fresnel = .085 + .69 * Pow4(grazing);
                float weight = fresnel * fade;
                return half4(min(color, 3.5) * weight, weight);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 paint : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float kind : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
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
                o.kind = i.paint.w;
                return o;
            }
            // Decals lie on the body: they never need their own shadow.
            half4 frag(Varyings i) : SV_Target { clip(IsDecal(i.kind) ? -1 : 1); return 0; }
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
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 paint : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float kind : TEXCOORD1; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.kind = i.paint.w;
                return o;
            }
            half frag(Varyings i) : SV_Target { ClipDecal(i.uv, i.kind); return i.positionCS.z; }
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 paint : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; float kind : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                o.kind = i.paint.w;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                ClipDecal(i.uv, i.kind);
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
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
    FallBack Off
}
