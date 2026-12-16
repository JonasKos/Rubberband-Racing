#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

float PoolHash(float2 cell)
{
    float3 p = frac(cell.xyx * float3(.1031,.1030,.0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float PoolNoise(float2 p)
{
    float2 q = floor(p);
    float2 u = smoothstep(0, 1, frac(p));
    return lerp(lerp(PoolHash(q), PoolHash(q + float2(1,0)), u.x),
                lerp(PoolHash(q + float2(0,1)), PoolHash(q + 1), u.x), u.y);
}

#if defined(RBR_RAY_REFLECTIONS)
#include "../Sky/ReflectionHit.hlsl"
#else
// Project a sample on the reflected ray. Interpolate homogeneous coordinates, so
// the depth test follows the perspective of the chase camera even at wide FOV.
float Difference(float3 raySample, out float2 uv)
{
    uv = raySample.xy / max(raySample.z, .001);
    float raw = SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r;
    return raySample.z - LinearEyeDepth(raw, _ZBufferParams);
}

// xy = opaque hit, z = distance travelled, w = confidence. Begin with short
// steps for wheel contacts, expanding the search out to the next gantry.
float4 TraceCoat(float2 uv, float eye, float3 ray)
{
    float4 clip = mul(UNITY_MATRIX_VP, float4(ray,0));
    #if UNITY_UV_STARTS_AT_TOP
        clip.y = -clip.y;
    #endif
    float3 start = float3(uv * eye, eye);
    float3 stepCS = float3((clip.xy + clip.w) * .5, clip.w);
    float lo = .035;
    float t = .119;
    float2 hit;
    [loop] for (int j = 0; j < 22; j++)
    {
        float3 p = start + t * stepCS;
        float diff = Difference(p, hit);
        if (any(abs(hit - .5) > .5) || p.z < .15) break;
        if (diff >= 0)
        {
            // Refine the first crossing, then reject foreground discontinuities.
            float hi = t;
            [unroll] for (int k = 0; k < 5; k++)
            {
                float mid = (lo + hi) * .5;
                if (Difference(start + mid * stepCS, hit) < 0) lo = mid;
                else hi = mid;
            }
            diff = Difference(start + hi * stepCS, hit);
            float2 edges = min(hit, 1 - hit);
            float weight = smoothstep(0, .045, min(edges.x, edges.y));
            weight *= 1 - smoothstep(.15 + hi * .016, .67 + hi * .055, diff);
            weight *= smoothstep(.065, .22, hi) * (1 - smoothstep(64, 130, hi));
            return float4(hit, hi, weight);
        }
        lo = t;
        t = t * 1.34 + .068;
    }
    return 0;
}

#endif

half4 Coat(Interpolators i) : SV_Target
{
    float eye = -TransformWorldToView(i.positionWS).z;
    float fade = smoothstep(.4, 1, _RbrGroundDetail) * (1 - smoothstep(52, 110, eye));
    if (fade <= 0) return 0;

    float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    float3 normal = normalize(i.normalWS);
    float grazing = 1 - saturate(dot(view,normal));

    // A shallow film resting in depressions. Large shapes are anchored in world
    // metres, the finer streaks follow the rolling direction around each bend.
    float2 ground = i.positionWS.xz;
    float pool = PoolNoise(ground * .36) * .54 + PoolNoise(ground * .91) * .28
               + PoolNoise(ground * 2.8) * .12 + PoolNoise(ground * 8.3) * .06;
    float2 wear = i.uv * float2(81, 2.7);
    float brush = PoolNoise(wear) - .5;
    float2 relief = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv * 5.1)).xy;
    float grain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * float2(19,1.25)).r - .69;
    float wet = smoothstep(.467, .588, pool + .106 * brush + .22 * grain);
    wet = lerp(.34, wet, 1 - smoothstep(24,62,eye));

    // Break up silhouettes where the coat thins. Perturb before tracing so
    // even the edges of reflections pick up the grain of the pavement.
    float rough = lerp(.015, .002, wet) * (1 - smoothstep(20, 65, eye));
    float grit = PoolNoise(ground * float2(14, 20)) - .5;
    float2 slope = rough * (relief * 2.6 + float2(grit, grain * 2.8 + brush * .36));
    float3 reflection = reflect(-view, normalize(normal + float3(slope.x,0,slope.y)));
    float3 color = min(1.4, SAMPLE_TEXTURECUBE_LOD(_RbrSkyCube, sampler_RbrSkyCube, reflection, 2.3).rgb);
    #if defined(RBR_RAY_REFLECTIONS)
        float4 hit = TraceWorld(i.positionWS + normal * .012, reflection, 1, color);
    #else
        float4 hit = TraceCoat(GetNormalizedScreenSpaceUV(i.positionCS), eye, reflection);
    #endif
    if (hit.w > 0)
    {
        float spread = lerp(.009, .0015, wet) * saturate(hit.z / 2);
        float2 centre = hit.xy + spread * (relief * 2 + float2(brush * .43, grain * 3));
        float2 dy = float2(0,spread);
        float3 scene = SampleSceneColor(centre) * .46;
        scene += (SampleSceneColor(centre + dy) + SampleSceneColor(centre - dy)) * .27;
        color = lerp(color, min(2.1,scene), hit.w);
    }
    float fresnel = grazing * grazing;
    float weight = (.056 + .135 * fresnel) + wet * (.131 + .32 * fresnel);
    weight *= saturate(.93 + brush * .28 + grain * .72);
    return half4(color * weight * fade, (.26 + .18 * wet + .70 * weight) * fade);
}
