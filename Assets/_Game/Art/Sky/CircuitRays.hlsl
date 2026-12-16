#ifndef RBR_CIRCUIT_RAYS
#define RBR_CIRCUIT_RAYS

RaytracingAccelerationStructure _RbrReflectionScene;
StructuredBuffer<uint2> _RbrRaySurfaces;

float3 RayUnpack(uint value)
{
    return float3(value & 255, (value >> 8) & 255, (value >> 16) & 255) / 255.0;
}

// Stop at the first opaque blocker. The sun disk samples and secondary hit
// lighting share the same occluders, including cars and off-camera foliage.
float SunVisible(float3 origin, float3 direction)
{
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = .002;
    ray.TMax = 250;
    RayQuery<RAY_FLAG_FORCE_OPAQUE | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH |
             RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> q;
    q.TraceRayInline(_RbrReflectionScene, RAY_FLAG_NONE, 0xff, ray);
    while (q.Proceed()) {}
    return q.CommittedStatus() == COMMITTED_NOTHING ? 1.0 : 0.0;
}

// Returns diffuse radiance at the closest hit. The index encoding is shared
// with CircuitRayTracing.SurfaceTable. A zero distance indicates the sky.
float3 TraceRadiance(float3 origin, float3 direction, float range, uint mask, out float t)
{
    RayDesc ray;
    ray.Origin = origin;
    ray.Direction = direction;
    ray.TMin = .004;
    ray.TMax = range;
    RayQuery<RAY_FLAG_FORCE_OPAQUE | RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> q;
    q.TraceRayInline(_RbrReflectionScene, RAY_FLAG_NONE, mask, ray);
    while (q.Proceed()) {}
    t = 0;
    if (q.CommittedStatus() != COMMITTED_TRIANGLE_HIT) return 0;

    t = q.CommittedRayT();
    uint id = q.CommittedInstanceID();
    float3 n = float3(0,1,0);
    float3 albedo;
    if (id >= 0xc00000)
    {
        albedo = float3(.085, .19, .037);
        n = normalize(n - direction * .65);
    }
    else
    {
        uint index = id >= 0x800000 ? id & 0x7fffff : id + q.CommittedPrimitiveIndex();
        uint2 data = _RbrRaySurfaces[index];
        albedo = RayUnpack(data.x);
        if (data.y != 0)
            n = normalize(mul(RayUnpack(data.y) * 2 - 1, (float3x3)q.CommittedWorldToObject3x4()));
    }
    if (dot(n, direction) > 0) n = -n;
    float3 light = _MainLightPosition.xyz;
    float cosine = saturate(dot(n, light));
    float sunlight = 0;
    if (cosine > 0)
        sunlight = cosine * SunVisible(origin + direction * t + n * .009, light);
    float3 ambient = lerp(float3(.082,.096,.125), float3(.29,.39,.57), saturate(.5 + .5 * n.y));
    return albedo * (ambient + _MainLightColor.rgb * sunlight * INV_PI);
}

#endif
