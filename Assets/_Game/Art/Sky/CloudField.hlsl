// Shared by the sky volume and its soft projection over the valley.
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

float2 CloudDrift(float speed)
{
    return _Time.y * speed * float2(1, .35);
}
