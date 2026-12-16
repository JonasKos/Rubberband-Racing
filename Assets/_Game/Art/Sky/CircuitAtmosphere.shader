Shader "Hidden/RubberbandRacing/CircuitAtmosphere"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

        float4 _Optics; // integration buffer dimensions, sample count, dive fade
        TEXTURE2D_X(_Sunlight);
        struct Ray
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 direction : TEXCOORD1;
            float3 sun : TEXCOORD2;
        };

        Ray Vert(uint id : SV_VertexID)
        {
            Ray o;
            o.pos = GetFullScreenTriangleVertexPosition(id);
            o.uv = GetFullScreenTriangleTexCoord(id);
            float3 view = mul(UNITY_MATRIX_I_P, ComputeClipSpacePosition(o.uv, .5)).xyz;
            o.direction = mul((float3x3)UNITY_MATRIX_I_V, view / -view.z);
            o.sun = 0;
            return o;
        }

        float EyeDepth(float2 uv)
        {
            return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
        }
        ENDHLSL

        Pass
        {
            Name "Single scattering"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment March
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "CloudField.hlsl"
            float3 _CloudField; // scale, drift speed, coverage

            // Intersect the sun ray with a world-anchored version of the sky's
            // cloud base. Keep only the broad forms for the soft penumbra.
            float CloudShadow(float3 pointWS)
            {
                const float ceiling = 185;
                float3 sun = _MainLightPosition.xyz;
                float2 q = pointWS.xz + sun.xz * ((ceiling - pointWS.y) / max(.15,sun.y));
                float2 uv = q * (_CloudField.x / ceiling) + CloudDrift(_CloudField.y);
                float2 warp = float2(Noise(uv * .5 + 3.1), Noise(uv * .5 + 9.7));
                float cover = Fbm(uv + (warp - .5)) + _CloudField.z;
                return smoothstep(.89, 1.09, cover) * (1 - smoothstep(110, ceiling, pointWS.y));
            }

            float4 March(Ray i) : SV_Target
            {
                float depth = EyeDepth(i.uv);
                float distance = min(155, depth * length(i.direction));
                float3 direction = normalize(i.direction);
                // Stratified points, fixed in screen space so shadows don't boil at rest.
                float offset = InterleavedGradientNoise(i.pos.xy, 0);
                float dt = distance / _Optics.z;
                float t = dt * offset;
                float sum = 0;
                [loop] for (int k = 0; k < (int)_Optics.z; k++, t += dt)
                {
                    float3 p = _WorldSpaceCameraPos + direction * t;
                    float3 coord = TransformWorldToShadowCoord(p).xyz;
                    float visibility = MainLightRealtimeShadow(float4(coord,1));
                    // Concentrate the scattering in the first 60 m, where the tree and
                    // grandstand shadows cut through it. Keep the distant ridges distinct.
                    sum += saturate((visibility - .22) * 1.282) * exp2(-t * .022);
                }
                float shade = 0;
                if (depth < 1450)
                    shade = CloudShadow(_WorldSpaceCameraPos + depth * i.direction) * (1 - smoothstep(530,1450,depth));
                return float4(sum * dt * .016, min(1450, depth), shade, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Bilateral resolve and optics"
            Blend One SrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex LensVert
            #pragma fragment Composite

            Ray LensVert(uint id : SV_VertexID)
            {
                Ray o = Vert(id);
                // The whole entrance pupil sees the same sun. Integrate its visible disc
                // on the three triangle vertices, including partial cover by leaves/clouds.
                float3 sun = TransformWorldToViewDir(_MainLightPosition.xyz, false);
                if (sun.z >= -.24) return o;
                float2 centre = ComputeNormalizedDeviceCoordinates(sun, UNITY_MATRIX_P);
                float2 radius = abs(float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11)) * (.019 / -sun.z);
                float2 edge = min(centre, 1 - centre) / radius;
                float mask = smoothstep(-.7, 1.5, min(edge.x, edge.y));
                if (mask <= 0) return o;

                float visible = 0;
                float2 v = float2(1,0);
                [unroll] for (int k = 0; k < 24; ++k)
                {
                    float2 p = saturate(centre + v * radius * sqrt((k + .5) / 24.0));
                    float depth = LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, p, 0).r, _ZBufferParams);
                    float brightness = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_LinearClamp, p, 0).g;
                    visible += step(_ProjectionParams.z * .94, depth) * smoothstep(.85, 1, brightness);
                    v = mul(float2x2(-.737369, -.67549, .67549, -.737369), v);
                }
                o.sun = float3(centre, mask * visible / 24);
                return o;
            }

            // Joint bilateral reconstruction. Reject light from the sky behind a dark
            // silhouette, even for geometry narrower than one sample of the light buffer.
            float2 Resolve(float2 uv, float depth)
            {
                float2 pixel = uv * _Optics.xy - .5;
                float2 base = floor(pixel);
                float2 f = pixel - base;
                float3 sum = 0;
                [unroll] for (int y = 0; y < 2; y++)
                [unroll] for (int x = 0; x < 2; x++)
                {
                    float2 q = (base + float2(x,y) + .5) / _Optics.xy;
                    float3 tap = SAMPLE_TEXTURE2D_X_LOD(_Sunlight, sampler_PointClamp, q, 0).rgb;
                    float2 weight = 1 - abs(float2(x,y) - f);
                    float delta = abs(min(depth,1450) - tap.y) / (1 + min(depth,1450));
                    sum += float3(tap.xz,1) * weight.x * weight.y * exp2(-delta * 13);
                }
                return sum.xy / max(.045, sum.z);
            }

            float3 Lens(float2 uv, float3 sun)
            {
                float2 aspect = float2(_ScaledScreenParams.x / _ScaledScreenParams.y, 1);
                float2 pos = (uv - .5) * aspect;
                float2 axis = (sun.xy - .5) * aspect;
                float2 d = pos - axis;
                float r = length(d);
                float streak = exp2(-abs(d.y) * 370 - abs(d.x) * 4.8);
                // Six blade diffraction and the broader scatter of the front element.
                float3 rays = abs(float3(d.y, .866*d.x + .5*d.y, .866*d.x - .5*d.y));
                float blades = exp2(-min(rays.x, min(rays.y, rays.z)) * 168 - r * 11);
                float3 c = float3(1,.54,.19) * (1.10 * blades + .95 * streak + .19 * exp2(-r * 8));
                // Two internal reflections on the optical axis with slight colour separation.
                float halo = length(pos + axis * .68);
                float ghost = length(pos + axis * .42);
                c += float3(1,.36,.12) * (.056 * exp2(-abs(halo-.077)*165) + .023 * saturate(1 - halo*12));
                c += float3(.18,.83,1) * (.031 * (1 - smoothstep(.036,.041,ghost)) + .017 * exp2(-abs(halo-.085)*210));
                return c * sun.z;
            }

            half4 Composite(Ray i) : SV_Target
            {
                float depth = EyeDepth(i.uv);
                float2 field = Resolve(i.uv, depth);
                float shade = field.y;
                float light = field.x * (1 - .62 * shade);
                float cosTheta = saturate(dot(normalize(i.direction), _MainLightPosition.xyz));
                float phase = pow(cosTheta, 8);
                float sunward = pow(cosTheta, 48);
                float3 scatter = float3(.019,.025,.037) + float3(1,.48,.16) * (.18 * phase + .36 * sunward);
                // The sky already carries an inscattering term in its own shader.
                float3 color = light * scatter * (1 - .78 * smoothstep(155, 700, depth));
                if (i.sun.z > 0) color += Lens(i.uv, i.sun);
                float extinction = .055 * (1 - exp2(-depth * .016)) + .41 * shade;
                color += float3(.004, .011, .024) * shade;
                return half4(color * _Optics.w, 1 - extinction * _Optics.w);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Trace circuit lighting"
            HLSLPROGRAM
            #pragma only_renderers d3d11
            #pragma require inlineraytracing
            #pragma use_dxc
            #pragma vertex Vert
            #pragma fragment TraceLighting
            #define RBR_TRACE_LIGHTING
            #include "TraceLighting.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Filter circuit lighting"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment FilterLighting
            #include "TraceLighting.hlsl"
            ENDHLSL
        }
    }
}
