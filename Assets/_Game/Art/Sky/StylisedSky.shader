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
        [NoScaleOffset] _MountainRelief ("Mountain relief", 2D) = "black" {}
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
            #include "RidgeLight.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor, _SkyColor, _GroundColor, _SunColor, _CloudColor, _CloudShade;
                float4 _SunDirection;
                float4 _RbrPeaks[5]; // bearing XZ, inverse angular span, elevation (ParkToys)
                float _HorizonWidth, _SunSize, _SunGlow, _SunIntensity;
                float _CloudCover, _CloudSoftness, _CloudScale, _CloudSpeed, _CloudOpacity;
            CBUFFER_END
            TEXTURE2D(_MountainRelief); SAMPLER(sampler_MountainRelief);

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            #include "CloudField.hlsl"

            // Each tile is an orthographic bake of the room mesh. RG holds the projected
            // normals, B the openness of the stone and A the silhouette. Select the closest
            // bearing without a longitude seam, including when rendering reflection probes.
            half4 Summit(float2 az, float up, float detail, float slope, float crags, float3 sun, inout float ridge)
            {
                int tile = 0;
                float facing = -1;
                [unroll] for (int j = 0; j < 5; j++)
                {
                    float alignment = dot(az, _RbrPeaks[j].xy);
                    if (alignment > facing) { facing = alignment; tile = j; }
                }
                float4 site = _RbrPeaks[tile];
                float2 right = float2(site.y, -site.x);
                float2 p = float2(dot(az, right), up - site.w);
                // Carry the slope into the relief. The bases and overhangs share the
                // surrounding rock instead of meeting the open sky at a hard edge.
                float shelf = (tile == 2 || tile == 3) ? .139 : .127;
                float flank = shelf - max(0, abs(p.x) - .054) * .66;
                if (facing > .985)
                    ridge = max(ridge, flank + .024 * (detail - .5) + .006 * crags);
                // Derive the mip footprint from the undistorted sky. Fine fissures stay
                // fixed to the slope as the camera rotates and the lens changes.
                float2 scale = float2(.2, 1) * site.z;
                float2 dx = float2(dot(ddx(az), right), ddx(up)) * scale;
                float2 dy = float2(dot(ddy(az), right), ddy(up)) * scale;
                if (facing < .987 || up < .03 || up > .205) return 0;
                float2 q = p * 112 + tile * 27.3;
                float gully = Fbm(float2(q.x + q.y * .39, q.y * .49) + slope * 1.37);
                float seam = Noise(q * 2.4 + gully * 2);
                float2 fracture = float2(gully, seam) - .5;
                float2 uv = .5 + site.z * (p + .0047 * fracture + .004 * (float2(detail, slope) - .5));
                uv.x = (clamp(uv.x, .015, .985) + tile) * .2;
                half4 map = SAMPLE_TEXTURE2D_GRAD(_MountainRelief, sampler_MountainRelief, uv, dx, dy);
                if (map.a <= .003) return 0;
                float3 data = saturate(map.rgb / map.a);
                float2 face = data.rg * 2 - 1;
                float3 n = normalize(float3(face + fracture * .41, sqrt(saturate(1 - dot(face, face))) + .015));
                float3 light = float3(dot(sun.xz, right), sun.y, -dot(sun.xz, site.xy));
                float direct = saturate(dot(n, light) * .49 + .38 - .24 * n.x);
                float exposure = saturate(data.b * 1.16);
                float grain = .17 * (detail - .5) + .37 * (gully - .5) + .10 * (seam - .5) + .15 * crags;
                float planes = saturate(.09 + .31 * direct + .29 * slope + .18 * n.y + grain);
                half3 cliff = RidgeSlate(planes) * lerp(.30, 1.02, exposure);
                // Snow catches on shelves. The vertical walls and recessed sockets stay bare.
                float ledge = up + .021 * n.y + .017 * grain + .013 * (gully - .5);
                float snow = smoothstep(.129, .157, ledge) * smoothstep(.28, .93, exposure);
                cliff = lerp(cliff, half3(.86, .92, .98), snow * (.49 + .18 * direct));
                float exposed = smoothstep(.033, .12, up + .029 * grain);
                float edge = smoothstep(.04, .97, map.a);
                float depth = (tile == 2 || tile == 3) ? .73 : 1;
                return half4(cliff, edge * lerp(.23, depth, exposed));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 sun = normalize(_SunDirection.xyz);
                half3 horizon = unity_FogColor.rgb;

                // Gradient: haze at the horizon → upper sky → zenith.
                float up = saturate(d.y);
                // A deeper blue in the strip above the treeline, where most of the chase view lives.
                half3 blue = _SkyColor.rgb * half3(.21, .84, 1.09);
                half3 col = lerp(horizon, blue, smoothstep(.055, _HorizonWidth * 1.54, up));
                col = lerp(col, _ZenithColor.rgb * half3(.42,.78,1), smoothstep(.24, .74, up));
                // Below the horizon: a muted ground, hazed close to the horizon line.
                float down = saturate(-d.y);
                col = lerp(col, _GroundColor.rgb, smoothstep(0.12, 0.48, down));

                // Sun glow (also warms the haze around it) and the disc.
                float cosSun = dot(d, sun);
                float solar = saturate(cosSun);
                float sunward = pow(solar, 4) * smoothstep(.025, .17, up);
                col = lerp(col, half3(1.08,.32,.072), sunward * .51);
                float glow = pow(solar, 26) * .42 + pow(solar, 248) * 1.06;
                col += half3(1,.32,.058) * glow * _SunGlow;

                // Clouds (M6m): heaped cumulus, ray-marched through a slab above the camera. A 2D coverage field
                // (domain-warped fbm) gives each cloud a footprint; inside it the cloud rises from a flat base to a
                // rounded top (taller where the field is denser). Light: one step towards the sun through the same
                // shape (shaded undersides and sides away from the sun), an ambient term rising with height, and a
                // silver lining on thin parts near the sun. Far clouds sink into the horizon haze.
                if (d.y > 0.0)
                {
                    const int Steps = 28;
                    const float Base = 1.0, Top = 1.9;
                    // Intersect the actual base. An offset denominator extrudes the billows
                    // below the cloud layer as vertical curtains at low viewing angles.
                    float t0 = Base / max(0.001, d.y), t1 = Top / max(0.001, d.y);
                    t1 = min(t1, t0 + 3.2);
                    float dt = (t1 - t0) / Steps;
                    float2 drift = CloudDrift(_CloudSpeed);
                    // Stretched ice clouds above the cumulus in the same prevailing wind.
                    float2 high = (d.xz / max(d.y,.08) + drift * .55) * float2(.94, 7.4);
                    float wisp = Fbm(high + Fbm(high * .17) * 2.2);
                    col += smoothstep(.52,.85,wisp) * smoothstep(.16,.38,up) * half3(.16,.14,.11);
                    float trans = 1.0;
                    half3 acc = 0;
                    float lo = 1.0 - _CloudCover;
                    // Towards the horizon the slab is seen edge-on and perspective stretches the field into
                    // horizontal strokes: there the billows fade and the edges soften.
                    float grazing = 1.0 - smoothstep(0.04, 0.22, d.y);
                    float billowAmp = 1.0 - grazing * 0.8;
                    float soft = _CloudSoftness * (1.16 + grazing * 1.9);
                    float3 sunStep = sun * 0.22;
                    // Interleaved gradient noise: hides the step slices without visible grain.
                    float jitter = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                    // Coarse steps through clear air; on the first hit, step back and march the cloud in
                    // fine steps. Near the horizon a coarse step is long and the cloud goes opaque within one or
                    // two of them, which showed the step slices as vertical streaks down the cloud sides.
                    float t = t0 + jitter * dt;
                    bool fine = false;
                    float tPrev = t0 - dt;
                    int clear = 0;
                    for (int k = 0; k < Steps + 16; k++)
                    {
                        if (t > t1) break;
                        float3 q = d * t;
                        float h = saturate((q.y - Base) / (Top - Base));
                        float2 uv = q.xz * _CloudScale + drift;
                        float2 warp = float2(Noise(uv * 0.5 + 3.1), Noise(uv * 0.5 + 9.7));
                        // The warp grows with height, so each cloud leans and twists rather than standing as a column.
                        float n = Fbm(uv + (warp - 0.5) * (1.0 + 1.1 * h));
                        // Erosion that slants and changes with height: without it the 2D field is extruded
                        // straight up and its fine detail runs down the cloud sides as vertical streaks.
                        float e = Noise(uv * 4.7 + float2(h * 2.2, -h * 2.1) + 5.3) - 0.5;
                        float bulge = (1.0 - h) * (1.0 - h);
                        float base = n - lo - h * h * 0.32 - e * (0.07 + 0.08 * bulge);
                        // Billows: near a cloud's surface, finer "cauliflower" puffs. Billowy noise (|2n-1|) has
                        // rounded bumps between sharp creases; eroding along the creases splits the surface into
                        // round heaps, more towards the top (the base stays flat). Slanted with height like the
                        // erosion so they don't run down the sides.
                        if (base > -0.12 && base < 0.18)
                        {
                            float2 ub = uv * 4.3 + float2(h * 4.6, -h * 3.7) + 11.3;
                            float b = abs(2.0 * Noise(ub) - 1.0) * 0.65 + abs(2.0 * Noise(ub * 2.3 + 4.1) - 1.0) * 0.35;
                            float fringe = Noise(ub * 5.3 + h * 11.0) * .68 + Noise(ub * 12.7 - h * 17.0) * .32;
                            base -= ((1.0 - b) * (.043 + .08 * h) + .052 * (fringe - .5)) * billowAmp;
                        }
                        float dens = saturate(base / soft) * smoothstep(0.0, 0.055, h);
                        if (!fine && dens > 0.001)
                        {
                            // Step back towards the last sample (never past it: that air is already counted).
                            fine = true; clear = 0;
                            float tb = max(t - dt * 0.95, tPrev + dt * 0.3);
                            if (tb < t - dt * 0.05) { t = tb; continue; }
                        }
                        tPrev = t;
                        // Back to coarse steps a little way out of a cloud, so the far ones still get the budget.
                        if (fine) { clear = dens > 0.001 ? 0 : clear + 1; if (clear >= 4) fine = false; }
                        float st = fine ? dt * 0.3 : dt;
                        if (dens > 0.001)
                        {
                            float3 qs = q + sunStep;
                            float hs = saturate((qs.y - Base) / (Top - Base));
                            float2 uvs = qs.xz * _CloudScale + drift;
                            float ns = Fbm(uvs + (warp - 0.5) * (1.0 + 1.1 * hs));
                            float ds = saturate((ns - lo - hs * hs * 0.32) / soft);
                            float lit = exp(-ds * 2.55);
                            float curl = Noise(uv * 9.4 + float2(h * 4, -h * 5)) - 0.5;
                            half3 baseTint = _CloudShade.rgb * half3(.68,.82,1.21);
                            half3 crest = _CloudColor.rgb * half3(2.3,1.68,1.03);
                            float light = saturate(lit * .68 + h * .82 + curl * .39 - .04);
                            half3 c = lerp(baseTint, crest, light * light);
                            // Sun-facing edges glow against the cooler core.
                            c += half3(1.0, .51, .19) * sunward * (.16 + (1.0 - dens) * 2.5);
                            c += half3(.11,.095,.10) * (1 - lit);
                            float a = 1.0 - exp(-dens * st * 17.5);
                            acc += trans * a * c;
                            trans *= 1.0 - a;
                            if (trans < 0.02) break;
                        }
                        t += st;
                    }
                    float cover = (1.0 - trans) * _CloudOpacity;
                    half3 cloud = acc / max(1.0 - trans, 1e-3);
                    float far = 1.0 - smoothstep(0.0, 0.30, d.y);
                    cloud = lerp(cloud, horizon * 1.09, far * 0.42);
                    cover *= smoothstep(.092, .22, d.y);
                    col = lerp(col, cloud, cover);
                    // Copper light at the cloud base around the sun, with headroom
                    // for diffraction and the bright core under the ACES shoulder.
                    col *= lerp(1, half3(.93,.78,.54), pow(solar, 9));
                    float disc = smoothstep(1.0 - _SunSize * .24, 1.0 - _SunSize * .215, cosSun);
                    col += _SunColor.rgb * disc * _SunIntensity * (1.0 - .90 * cover);
                }
                // A pair of distant ridgelines above the park. Sample around a circle so the
                // silhouette wraps in every direction, including the reflection cubemap.
                if (d.y > 0 && d.y < 0.31)
                {
                    // Bring the range above the canopy, preserving the toy relief and snow line.
                    up *= .79;
                    float2 az = normalize(d.xz);
                    // Each slope is sampled down its face as well as across the skyline.
                    // A 1D profile alone streaks the colour vertically towards the valley.
                    float2 ridgeUV = az * 6.5 + 12.7;
                    float ridge = 0.026 + 0.151 * Fbm(ridgeUV);
                    float nearRidge = 0.013 + 0.11 * Fbm(az * 8.7 - 5.3);
                    float valley = max(0, ridge - up);
                    // Elevation changes the sampling radius. A constant offset direction
                    // would stretch the rock into lines on the two sides aligned with it.
                    float2 tangent = float2(az.y, -az.x);
                    float2 slopeUV = ridgeUV * 3.4 + (az * 39 + tangent * 14) * valley;
                    float slope = Fbm(slopeUV + Noise(slopeUV * 3.7) * .21);
                    float detail = Fbm(az * (65 + 45 * up) + tangent * (up * 18));
                    // Wind-cut gullies split the snowy cap. Sample on a circle like the
                    // ridgeline itself so the facets meet across the cubemap edges.
                    float2 ledges = az * (118 + 88 * up) + tangent * (33 * up) + slope * 1.64;
                    float wall = Fbm(ledges + .67 * detail);
                    float vein = 1 - abs(2 * Noise(ledges * 2.12 + wall) - 1);
                    float crags = saturate(1.7 * wall + .45 * vein - .61) * 2 - 1;
                    float farRidge = ridge + .013 * (detail - .5) + .0022 * crags;
                    half4 relief = Summit(az, up, detail, slope, crags, sun, farRidge);
                    float snow = smoothstep(.116, .147, up + .022 * slope + .011 * (detail - .5) + .012 * crags);
                    half3 stone = RidgeSlate(saturate(slope + .16 * crags));
                    float face = saturate(.46 + (slope - .5) * 1.9 + crags * .26);
                    stone *= lerp(half3(.49,.66,.86),half3(1.26,1.06,.91),face);
                    stone = lerp(stone, lerp(half3(.51,.71,1.02), half3(1.76,1.33,.97), face), snow * .88);
                    float ridgeCover = 1 - smoothstep(farRidge - .001, farRidge + .001, up);
                    // Fade the lower edges into the pass. The upper outline can form the
                    // crest, and the darker ridge drawn below occludes its base.
                    float merge = smoothstep(.045, .113, up + .02 * crags);
                    stone = lerp(stone, relief.rgb, relief.a * (.50 + .50 * merge));
                    ridgeCover = max(ridgeCover, smoothstep(.025, .83, relief.a));
                    float haze = smoothstep(.004, .129, up) * .86;
                    half3 mist = lerp(horizon, half3(1.64,.91,.53), sunward * .68);
                    col = lerp(col, lerp(mist, stone, haze * (1 - .36 * sunward)), ridgeCover);
                    half3 woods = lerp(horizon, RidgeForest(detail), smoothstep(0, 0.1, up));
                    col = lerp(col, woods, 1 - smoothstep(nearRidge - 0.001, nearRidge + 0.001, up));
                }
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
