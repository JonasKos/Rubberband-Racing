#ifndef RBR_RIDGE_LIGHT_INCLUDED
#define RBR_RIDGE_LIGHT_INCLUDED

// Common slate and shadow colours across the sky ridges, distant terrain and eroded forms.
half3 RidgeSlate(half light)
{
    return lerp(half3(.12, .23, .36), half3(.50, .63, .77), light);
}

half3 RidgeForest(half fleck)
{
    return half3(.12, .21, .295) + fleck * .075;
}

// At the far side of the park the hills take on the same blue as the sky's nearest
// ridge. The atmospheric layer thickens towards the next valley.
half3 RidgeAir(half3 rock, float distanceWS)
{
    float air = .15 + .79 * smoothstep(1950, 5900, distanceWS);
    return lerp(rock, unity_FogColor.rgb, air);
}

half3 DistantHill(half3 fogged, float dist, half detail)
{
    half weight = smoothstep(1510, 2890, dist) * .81 * detail;
    half3 ground = RidgeForest(.28) * .87;
    return lerp(fogged, RidgeAir(ground, dist), weight);
}

#endif
