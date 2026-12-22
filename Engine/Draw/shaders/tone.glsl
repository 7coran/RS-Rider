vec3 Tone(vec3 c)       // URP's Neutral curve, then sRGB
{
    const float A = 0.2, B = 0.29, C = 0.24, D = 0.272, E = 0.02, F = 0.3, WHITE = 5.3;
    #define CURVE(x) (((x) * (A * (x) + C * B) + D * E) / ((x) * (A * (x) + B) + D * F) - E / F)
    float scale = 1 / CURVE(WHITE);
    c = clamp(CURVE(max(c, vec3(0)) * scale) * scale, 0, 1);
    return mix(12.92 * c, 1.055 * pow(c, vec3(1 / 2.4)) - 0.055, step(0.0031308, c));
}
