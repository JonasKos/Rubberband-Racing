// Trackside dressing (plan M6i): barriers, signs, grandstands with their crowd, light towers, flags and arches, all
// generated meshes sharing this one material.
//   vertex colour rgb = albedo (linear), a = smoothness
//   uv0 = the dressing atlas (StadiumAtlas; untextured parts sample its white tile)
//   uv1 = x: animation phase, y: hop height, z: flag wave (+) or cheering arms (-),
//         w: emission (+), face (-1 or -2) or jersey design (-3 through -8).
//         Faces and shirts use uv0 for local coordinates.
//   (emission = _GlowColor × atlas texel × w, so a lamp texture glows only where it is bright)
// Globals: _RbrDressFade (0 = looks like the plain lawn / road under it, for the dive's swap; 1 = its own colours),
// _RbrDressFadeLawn / _RbrDressFadeRoad (those colours), _RbrCrowdExcite (0 calm .. 1 cheering).
Shader "RubberbandRacing/Dressing"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _GlowColor ("Emission colour", Color) = (1, 1, 1, 1)
        _FadeToRoad ("Fades in from the road colour (arches over the road)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _GlowColor;
            half _FadeToRoad;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        float _RbrCrowdExcite;

        float3 DressDisplace(float3 positionOS, inout float3 normalOS, float4 anim)
        {
            float t = _Time.y;
            float ph = anim.x * 6.2831853;
            // The observation wheel is built in the XY plane about its axle. The
            // cabins orbit by their suspension point only, keeping their floors level.
            if (anim.x < -2.5)
            {
                float s, c;
                sincos(t * .083, s, c);
                float2x2 turn = float2x2(c, -s, s, c);
                if (anim.x < -3.5)
                    positionOS.xy += mul(turn, anim.yz) - anim.yz;
                else
                {
                    positionOS.xy = mul(turn, positionOS.xy);
                    normalOS.xy = mul(turn, normalOS.xy);
                }
                return positionOS;
            }
            if (anim.x < 0)
            {
                // All vertices on a balloon move together, slowly drifting in the prevailing wind.
                return positionOS + float3(16.0 * sin(t * 0.057 + ph), 5.0 * sin(t * 0.16 + ph), 8.0 * cos(t * 0.07 + ph));
            }
            // Spectators lean with the action. Negative weights wave hands and scarves
            // together, positive weights belong to the flags flying above the stand.
            float cheer = saturate(_RbrCrowdExcite);
            float hop = abs(sin(t * (2.1 + anim.x * 1.75) + ph));
            positionOS.y += anim.y * hop * (0.19 + 0.81 * cheer);
            positionOS.xz += anim.y * float2(0.3, 0.21) * sin(t * 1.61 + ph);
            if (anim.z < 0)
            {
                float wave = sin(t * (3.5 + 2.1 * anim.x) + ph);
                positionOS.xyz -= anim.z * float3(wave * 0.11, wave * (0.038 + 0.055 * cheer), cos(t * 3 + ph) * 0.064);
                return positionOS;
            }
            // Flags ripple along their length.
            positionOS += normalOS * (sin(t * 5.5 + ph - anim.z * 4.5) * anim.z * 0.28);
            return positionOS;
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Sky/CircuitLighting.hlsl"
            #include "../Sky/RidgeLight.hlsl"

            float _RbrDressFade;
            half4 _RbrDressFadeLawn, _RbrDressFadeRoad;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 anim : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                half glow : TEXCOORD3;
                half fog : TEXCOORD4;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(DressDisplace(i.positionOS.xyz, i.normalOS, i.anim));
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.color = i.color;
                o.glow = i.anim.w;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half fade = saturate(_RbrDressFade);
                // Squashed flat in the dive, its walls would keep sideways normals and light differently from the
                // ground around them: faded out, everything faces up like the lawn.
                float3 n = normalize(lerp(float3(0, 1, 0), normalize(i.normalWS), fade));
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

                half3 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                if (i.glow < -2.5)
                {
                    float style = round(-i.glow - 3);
                    float x = i.uv.x, y = i.uv.y;
                    float u = abs(x);
                    // Rounded ribbed neckline, narrow shoulder inserts and three team shirt designs.
                    float collar = 1 - smoothstep(.029, .046, abs(y - .914 - x*x*.29));
                    float shoulder = smoothstep(.67, .75, u) * smoothstep(.57, .81, y);
                    float bands = 1 - smoothstep(.052, .073, abs(y - .61));
                    float stripe = 1 - smoothstep(.047, .072, abs(abs(x + .314) - .116));
                    float ink = style == 1 ? stripe : style == 2 ? bands :
                                style == 3 ? smoothstep(.41, .49, abs(frac(y * 6) - .5)) * .55 :
                                style == 4 ? max(bands, shoulder) : style == 5 ? shoulder : 0;
                    ink = max(ink * smoothstep(.16, .22, y), collar);
                    half3 trim = dot(i.color.rgb, half3(.21,.72,.07)) > .41 ? half3(.04,.062,.107) : half3(.91,.88,.77);
                    // The shirt colours already carry a baked shadow at the waist.
                    i.color.rgb = lerp(i.color.rgb, trim, ink * .85);
                    float2 crest = float2(x - .295, (y - .715) * 3.2);
                    float badge = 1 - smoothstep(.09, .135, length(crest));
                    i.color.rgb = lerp(i.color.rgb, trim, badge);
                    tex = 1 - .16 * smoothstep(.68, .99, u);
                }
                else if (i.glow < 0)
                {
                    float x = abs(i.uv.x), y = i.uv.y;
                    float2 eye = float2(x - .313, (y - .555) * 1.68);
                    float2 mouth = float2(x, (y - .362 - .84 * x * x) * 6.0);
                    half socket = 1 - smoothstep(.082,.14,length(eye));
                    half smile = 1 - smoothstep(.13,.218,length(mouth));
                    half shades = smoothstep(1.55,1.9,-i.glow) * max(
                        1 - smoothstep(.20,.25,length(eye * float2(1,1.63))),
                        1 - smoothstep(.021,.048,abs(eye.y - .028)));
                    half front = smoothstep(.17, .83, -i.glow);
                    half cheeks = 1 - smoothstep(.045,.22,length(float2(x - .46, (y - .435) * 3.1)));
                    half3 face = i.color.rgb * (1 - cheeks * half3(.02,.42,.38));
                    face = lerp(face,half3(.082,.015,.018),smile);
                    face = lerp(face,half3(.012,.01,.021),socket);
                    face = lerp(face,half3(.01,.026,.062) + .135 * smoothstep(.025,.12,eye.y),shades);
                    half glint = 1 - smoothstep(.024,.053,length(eye - float2(-.025,.048)));
                    face += glint * .61 * (1 - .73 * shades);
                    i.color.rgb = lerp(i.color.rgb,face,front);
                    tex = 1;
                }
                half3 albedo = i.color.rgb * tex * _BaseColor.rgb;
                half3 under = lerp(_RbrDressFadeLawn.rgb, _RbrDressFadeRoad.rgb, _FadeToRoad);
                SurfaceData surf = (SurfaceData)0;
                surf.albedo = lerp(under, albedo, fade);
                surf.smoothness = lerp(0.08, i.color.a, fade);  // the lawn's smoothness when faded
                surf.occlusion = 1;
                surf.alpha = 1;
                surf.normalTS = half3(0, 0, 1);
                surf.emission = _GlowColor.rgb * tex * (max(0, i.glow) * fade);

                half4 c = CircuitPBR(input, surf);
                c.rgb = lerp(c.rgb, ValleyLight(c.rgb, distance(_WorldSpaceCameraPos, i.positionWS), input.viewDirectionWS), fade);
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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 anim : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(DressDisplace(i.positionOS.xyz, i.normalOS, i.anim));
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 anim : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(DressDisplace(i.positionOS.xyz, i.normalOS, i.anim));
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 anim : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(DressDisplace(i.positionOS.xyz, i.normalOS, i.anim));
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
