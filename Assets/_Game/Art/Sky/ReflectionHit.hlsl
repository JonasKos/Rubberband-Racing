#include "CircuitRays.hlsl"

// Keep the traced surface for off-screen hits. Recover its detailed shaded
// colour (decals, signs, lights) when the camera can also see that surface.
float4 TraceWorld(float3 origin, float3 direction, uint mask, inout float3 color)
{
    float t;
    float3 radiance = TraceRadiance(origin, direction, 130, mask, t);
    if (t <= 0) return 0;
    float coverage = 1 - smoothstep(78, 130, t);
    color = lerp(color, radiance, coverage);

    float4 clip = TransformWorldToHClip(origin + direction * t);
    if (clip.w <= .1) return 0;
    float2 uv = ComputeScreenPos(clip).xy / clip.w;
    float2 edges = min(uv, 1 - uv);
    float weight = smoothstep(0, .025, min(edges.x, edges.y));
    float depth = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r;
    float difference = abs(LinearEyeDepth(depth, _ZBufferParams) - clip.w);
    weight *= 1 - smoothstep(.08 + .005 * t, .32 + .025 * t, difference);
    return float4(uv, t, coverage * weight);
}
