// The circuit's sky (plan M6e): a clean, bright arcade-stadium sky. A vertical gradient from a deep zenith to a pale
// horizon haze, a sun disc with a soft glow, and a layer of soft fair-weather clouds (fbm on a plane above the camera,
// lit from the sun side). The horizon colour is the scene's fog colour, so the fogged ground meets the sky seamlessly.
// Below the horizon it fades to a muted ground colour (only seen in reflections; the ground covers it on screen).
Shader "RubberbandRacing/StylisedSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.16, 0.42, 0.86, 1)
        _SkyColor ("Upper sky", Color) = (0.36, 0.62, 0.95, 1)
        _GroundColor ("Below horizon", Color) = (0.30, 0.38, 0.30, 1)
        _HorizonWidth ("Horizon haze height", Range(0.01, 0.5)) = 0.12
        _SunColor ("Sun", Color) = (1, 0.96, 0.86, 1)
        _SunDirection ("Direction to the sun (set by CircuitLook)", Vector) = (0.3, 0.7, 0.4, 0)
        _SunSize ("Sun disc size", Range(0.0005, 0.02)) = 0.0035
        _SunGlow ("Sun glow", Range(0, 2)) = 0.55
        _SunIntensity ("Sun disc intensity (HDR, for bloom)", Range(1, 30)) = 12
        _CloudColor ("Cloud lit", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud shade", Color) = (0.70, 0.76, 0.86, 1)
        _CloudCover ("Cloud cover", Range(0, 1)) = 0.42
        _CloudSoftness ("Cloud softness", Range(0.01, 0.5)) = 0.16
        _CloudScale ("Cloud scale", Float) = 1.3
        _CloudSpeed ("Cloud drift", Float) = 0.004
        _CloudOpacity ("Cloud opacity", Range(0, 1)) = 0.9
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor, _SkyColor, _GroundColor, _SunColor, _CloudColor, _CloudShade;
                float4 _SunDirection;
                float _HorizonWidth, _SunSize, _SunGlow, _SunIntensity;
                float _CloudCover, _CloudSoftness, _CloudScale, _CloudSpeed, _CloudOpacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0, a = 0.5;
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                for (int k = 0; k < 5; k++)
                {
                    v += a * Noise(p);
                    p = mul(rot, p) * 2.03 + 17.1;
                    a *= 0.5;
                }
                return v;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sun = normalize(_SunDirection.xyz);
                half3 horizon = unity_FogColor.rgb;

                // Gradient: haze at the horizon → upper sky → zenith.
                float up = saturate(d.y);
                half3 col = lerp(horizon, _SkyColor.rgb, saturate(up / _HorizonWidth));
                col = lerp(col, _ZenithColor.rgb, smoothstep(0.25, 1.0, up));
                // Below the horizon: a muted ground, hazed close to the horizon line.
                float down = saturate(-d.y);
                col = lerp(col, lerp(horizon, _GroundColor.rgb, saturate(down * 6.0)), step(d.y, 0.0));

                // Sun glow (also warms the haze around it) and the disc.
                float cosSun = dot(d, sun);
                float glow = pow(saturate(cosSun), 24.0) * 0.6 + pow(saturate(cosSun), 400.0) * 1.4;
                col += _SunColor.rgb * glow * _SunGlow;

                // Clouds (M6m): heaped cumulus, ray-marched through a slab above the camera. A 2D coverage field
                // (domain-warped fbm) gives each cloud a footprint; inside it the cloud rises from a flat base to a
                // rounded top (taller where the field is denser). Light: one step towards the sun through the same
                // shape (shaded undersides and sides away from the sun), an ambient term rising with height, and a
                // silver lining on thin parts near the sun. Far clouds sink into the horizon haze.
                if (d.y > 0.0)
                {
                    const int Steps = 28;
                    const float Base = 1.0, Top = 1.9;
                    float t0 = Base / (d.y + 0.015), t1 = Top / (d.y + 0.015);
                    t1 = min(t1, t0 + 3.2);
                    float dt = (t1 - t0) / Steps;
                    float2 drift = _Time.y * _CloudSpeed * float2(1.0, 0.35);
                    float trans = 1.0;
                    half3 acc = 0;
                    float lo = 1.0 - _CloudCover;
                    float3 sunStep = sun * 0.22;
                    // Interleaved gradient noise: hides the step slices without visible grain.
                    float jitter = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                    for (int k = 0; k < Steps; k++)
                    {
                        float3 q = d * (t0 + (k + jitter) * dt);
                        float h = saturate((q.y - Base) / (Top - Base));
                        float2 uv = q.xz * _CloudScale + drift;
                        float2 warp = float2(Noise(uv * 0.5 + 3.1), Noise(uv * 0.5 + 9.7));
                        float n = Fbm(uv + (warp - 0.5) * 1.2);
                        float dens = saturate((n - lo - h * h * 0.32) / _CloudSoftness);
                        if (dens > 0.001)
                        {
                            float3 qs = q + sunStep;
                            float hs = saturate((qs.y - Base) / (Top - Base));
                            float2 uvs = qs.xz * _CloudScale + drift;
                            float ns = Fbm(uvs + (warp - 0.5) * 1.2);
                            float ds = saturate((ns - lo - hs * hs * 0.32) / _CloudSoftness);
                            float lit = exp(-ds * 3.0);
                            half3 c = lerp(_CloudShade.rgb, _CloudColor.rgb, saturate(lit * 0.55 + h * 0.6));
                            c += _SunColor.rgb * pow(saturate(cosSun), 5.0) * (1.0 - dens) * 0.8;
                            c += _SunColor.rgb * 0.06;
                            float a = 1.0 - exp(-dens * dt * 14.0);
                            acc += trans * a * c;
                            trans *= 1.0 - a;
                            if (trans < 0.02) break;
                        }
                    }
                    float cover = (1.0 - trans) * _CloudOpacity;
                    half3 cloud = acc / max(1.0 - trans, 1e-3);
                    float far = 1.0 - smoothstep(0.0, 0.30, d.y);
                    cloud = lerp(cloud, horizon * 1.04, far * 0.6);
                    cover *= smoothstep(0.0, 0.04, d.y);
                    col = lerp(col, cloud, cover);
                    float disc = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, cosSun);
                    col += _SunColor.rgb * disc * _SunIntensity * (1.0 - cover);
                }
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
