#ifndef RBR_CIRCUIT_LIGHTING
#define RBR_CIRCUIT_LIGHTING

TEXTURE2D_X(_RbrRayLighting);
float _RbrLightingEnabled;

half4 CircuitPBR(InputData input, SurfaceData surf)
{
    half4 rays = 0;
    float weight = 0;
    [branch] if (_RbrLightingEnabled > .5)
    {
        float depth = -TransformWorldToView(input.positionWS).z;
        weight = 1 - smoothstep(120, 180, depth);
        rays = LOAD_TEXTURE2D_X(_RbrRayLighting, uint2(input.positionCS.xy));
        // Preserve some sky fill in deep recesses under the chassis.
        input.bakedGI = max(.12 * input.bakedGI, input.bakedGI + rays.rgb);
    }

    half4 color = UniversalFragmentPBR(input, surf);
    [branch] if (weight > 0)
    {
        // Replace only the sun's shadow factor. Keep URP's indirect lighting,
        // additional lights, emission, clear coat and SSAO intact.
        BRDFData base;
        InitializeBRDFData(surf, base);
        BRDFData coat = CreateClearCoatBRDFData(surf, base);
        Light sun = GetMainLight(input, CalculateShadowMask(input), CreateAmbientOcclusionFactor(input, surf));
        half difference = (1 - .86 * rays.a) - sun.shadowAttenuation;
        sun.shadowAttenuation = 1;
        half3 direct = LightingPhysicallyBased(base, coat, sun, input.normalWS, input.viewDirectionWS,
            surf.clearCoatMask, false);
        color.rgb = max(0, color.rgb + direct * difference * weight);
    }
    return color;
}
#endif
