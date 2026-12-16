#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

#if defined(RBR_TRACE_LIGHTING)
#include "CircuitRays.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float3 TangentOf(float3 n)
{
    return normalize(cross(abs(n.y) < .96 ? float3(0,1,0) : float3(1,0,0), n));
}

// RGB stores the change to the ambient irradiance. Alpha stores occlusion
// of the sun, separate from the diffuse bounce and the specular response.
float4 TraceLighting(Ray i) : SV_Target
{
    float raw = SampleSceneDepth(i.uv);
    float depth = LinearEyeDepth(raw, _ZBufferParams);
    float3 n = SampleSceneNormals(i.uv);
    if (depth > 180 || dot(n,n) < .2) return 0;
    n = normalize(n);
    float3 p = ComputeWorldSpacePosition(i.uv, raw, UNITY_MATRIX_I_VP);
    float3 origin = p + n * (.004 + .00012 * depth);
    float noise = InterleavedGradientNoise(i.pos.xy, 0);
    float angle = TWO_PI * noise;
    float2 cs = float2(cos(angle), sin(angle));
    float3 light = _MainLightPosition.xyz;
    float blocked = 0;
    if (dot(light,n) > 0)
    {
        float3 u = TangentOf(light);
        float3 v = cross(light, u);
        // A finite solar disk produces firm contact and a widening penumbra.
        float3 offset = (u * cs.x + v * cs.y) * .0046;
        blocked = 1 - .5 * (SunVisible(origin, normalize(light + offset)) +
                            SunVisible(origin, normalize(light - offset)));
    }

    float3 bounce = 0;
    if (depth < 72)
    {
        float3 u = TangentOf(n);
        float3 v = cross(n, u);
        float3 sky = max(SampleSH(n), 0);
        float phase = frac(noise * 11.417);
        // Stratified, cosine-weighted hemisphere. A hit replaces its share of
        // the sky with reflected sunlight. A miss leaves the sky term intact.
        [loop] for (int k = 0; k < 4; k++)
        {
            float r2 = (k + phase) * .25;
            float3 direction = sqrt(1 - r2) * n + sqrt(r2) * (u * cs.x + v * cs.y);
            float t;
            float3 lit = TraceRadiance(origin, direction, 18, 0xff, t);
            if (t > 0) bounce += (lit - sky) * (1 - smoothstep(8, 18, t));
            cs = float2(-.737369 * cs.x - .67549 * cs.y, .67549 * cs.x - .737369 * cs.y);
        }
        bounce *= .25 * (1 - smoothstep(45, 72, depth));
    }
    return float4(bounce, blocked);
}
#else
TEXTURE2D_X(_RbrNoisyLighting);
float _RbrFilterStride;

// Edge-aware à trous filter. Keep the sun edge tight on the second pass
// while gathering a wider neighbourhood for the lower-frequency bounce.
float4 FilterLighting(Ray i) : SV_Target
{
    float z = EyeDepth(i.uv);
    if (z > 180) return 0;
    float3 n = SampleSceneNormals(i.uv);
    float4 centre = SAMPLE_TEXTURE2D_X_LOD(_RbrNoisyLighting, sampler_PointClamp, i.uv, 0);
    float4 sum = centre * 4;
    float2 total = 4;
    float2 stepUV = _RbrFilterStride / _ScaledScreenParams.xy;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        if (x == 0 && y == 0) continue;
        float2 uv = i.uv + float2(x,y) * stepUV;
        float4 neighbour = SAMPLE_TEXTURE2D_X_LOD(_RbrNoisyLighting, sampler_PointClamp, uv, 0);
        float align = saturate(dot(n, SampleSceneNormals(uv)));
        float dz = abs(EyeDepth(uv) - z);
        float w = (x == 0 || y == 0 ? 2 : 1) * Pow4(align) * exp2(-dz / (.02 + .009 * z * _RbrFilterStride));
        float sun = w * (_RbrFilterStride < 2 ? 1 : saturate(1 - abs(centre.a - neighbour.a) * 2));
        sum += neighbour * float4(w,w,w,sun);
        total += float2(w,sun);
    }
    return sum / total.xxxy;
}
#endif
