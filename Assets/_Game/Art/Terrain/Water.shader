// The park's lakes (M6m). Opaque alpine water: the sky comes from _RbrSkyCube (CircuitLook), a dark band at the horizon
// stands in for the woods around the lake, and the sun glints off wind ripples (drifting layers of tiling noise). Vertex colour
// r = nearness to the shore, which tints the shallows. Like the trackside dressing, it fades in from the plain lawn
// at the dive's swap (_RbrDressFade, _RbrDressFadeLawn).
Shader "RubberbandRacing/Water"
{
    Properties
    {
        _DeepColor ("Deep water", Color) = (0.045, 0.32, 0.435, 1)
        _ShallowColor ("Shallows", Color) = (0.21, 0.69, 0.64, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _RippleStrength ("Ripple strength", Range(0, 1)) = 0.1
        _RippleScale ("Ripple wavelength (m)", Float) = 3.2
        _RippleSpeed ("Ripple speed", Float) = 0.7
        _TreeLineColor ("Reflected tree line (linear)", Color) = (0.02, 0.035, 0.022, 1)
        [NoScaleOffset] _NoiseTex ("Ripple noise (tiling)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor, _ShallowColor, _TreeLineColor;
            float _Smoothness, _RippleStrength, _RippleScale, _RippleSpeed;
        CBUFFER_END
        float _RbrDressFade;
        half4 _RbrDressFadeLawn;
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        TEXTURECUBE(_RbrSkyCube); SAMPLER(sampler_RbrSkyCube);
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

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half shore : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.shore = i.color.r;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Height of the wind ripples: two layers of the tiling noise drifting different ways, plus a long swell.
            float RippleHeight(float2 xz, float t)
            {
                float L = _RippleScale;
                float a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / (L * 9.0) + t * float2(0.010, 0.006)).r;
                float b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / (L * 4.1) + t * float2(-0.007, 0.012) + 0.37).r;
                float c = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz / (L * 1.9) + t * float2(0.015, -0.011) + 0.71).r;
                return a * L * 0.9 + b * L * 0.45 + c * L * 0.18;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half fade = saturate(_RbrDressFade);
                float2 xz = i.positionWS.xz;
                float t = _TimeParameters.x * _RippleSpeed;
                float e = _RippleScale * 0.25;
                float h0 = RippleHeight(xz, t);
                float2 g = float2(RippleHeight(xz + float2(e, 0), t) - h0, RippleHeight(xz + float2(0, e), t) - h0) / e;
                g *= _RippleStrength * fade;
                float3 n = normalize(float3(-g.x, 1.0, -g.y));
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);

                // Shelves of turquoise water follow each generated bank. Use the swell
                // already sampled for the normals to break up the contour and vary depth.
                float swell = h0 / _RippleScale - .76;
                float shelf = saturate(i.shore + .17 * swell);
                half3 water = lerp(_DeepColor.rgb, _ShallowColor.rgb, smoothstep(.04,.99,shelf));
                water *= 1 + .27 * swell;
                half3 albedo = lerp(_RbrDressFadeLawn.rgb, water, fade);
                half smooth = lerp(0.08, _Smoothness - 0.12 * i.shore, fade);

                // Sun and other lights: URP's BRDF and glints off the ripples.
                BRDFData brdf;
                half alpha = 1;
                InitializeBRDFData(albedo, 0, half3(0, 0, 0), smooth, alpha, brdf);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1, 1, 1, 1));
                half3 c = LightingPhysicallyBased(brdf, sun, n, v);
            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;  // the Forward+ light loop reads these two
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    c += LightingPhysicallyBased(brdf, l, n, v);
                LIGHT_LOOP_END
            #endif
                c += albedo * SampleSH(n);
                // A narrow broken line of pale ripples just inside the bank.
                float crest = abs(shelf - .923 + .018 * sin(t * 2.8 + swell * 11));
                float edge = 1 - smoothstep(.003, .017 + fwidth(crest), crest);
                c += fade * edge * smoothstep(-.13,.21,swell) * half3(.24,.38,.30);

                // Reflection: the bare sky (CircuitLook renders it into _RbrSkyCube; the reflection probe stands at the
                // start, among stands, arches and tree lines, nothing like what surrounds a lake), and at the horizon a
                // dark band, since the park's lakes are ringed by woods and hills.
                float3 r = reflect(-v, n);
                float3 rs = normalize(float3(r.x, max(r.y, 0.03), r.z));
                half mip = PerceptualRoughnessToMipmapLevel(PerceptualSmoothnessToPerceptualRoughness(smooth));
                half3 sky = SAMPLE_TEXTURECUBE_LOD(_RbrSkyCube, sampler_RbrSkyCube, rs, mip).rgb;
                half3 trees = _TreeLineColor.rgb * (SampleSH(float3(0, 1, 0)) + sun.color * 0.35);
                half3 env = lerp(trees, sky, smoothstep(0.0, 0.07, r.y));
                half nv = saturate(dot(n, v));
                half fresnel = 0.02 + 0.98 * pow(1 - nv, 5);
                c = c * (1 - fresnel * fade) + env * (fresnel * fade);

                c = MixFog(c, i.fog);
                return half4(c, 1);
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
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes i) { Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); return o; }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = float3(0, 1, 0);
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
}
