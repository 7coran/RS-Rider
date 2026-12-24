// The bounced light that was worked out ahead (Light/Settled.cs, which has the same maths): spots over the ground, each with the light from all around it and the side it comes from.
const bool AHEAD = (KINDS & 2048) != 0;
const int C_AHEAD = 5;        // from here four pictures an hour: the light, and for red, green and blue the way it comes from
const int C_LAMPS = 16;       // how far each lamp that never moves gets, a square of directions each (LampShades.cs)
// how much of such a lamp's light reaches a place, with an edge as wide as a direction
float LampGets(uint which, vec3 at, vec3 lamp)
{
    if (g.lampsFar <= 0) return 1;
    vec3 d = at - lamp; float far = length(d); ivec2 size = textureSize(cloud[C_LAMPS], 0).xy; vec2 q = (Octa(d / far) * 0.5 + 0.5) * vec2(size) - 0.5, u = fract(q); ivec2 c = ivec2(floor(q)); vec4 to;
    for (int k = 0; k < 4; k++) to[k] = texelFetch(cloud[C_LAMPS], ivec3(clamp(c + ivec2(k & 1, k >> 1), ivec2(0), size - 1), which), 0).r;
    vec4 lit = step(vec4(far * 0.99 - 0.05), to * g.lampsFar); return mix(mix(lit.x, lit.y, u.x), mix(lit.z, lit.w, u.x), u.y);
}
vec3 aheadAll = vec3(0), aheadR = vec3(0), aheadG = vec3(0), aheadB = vec3(0);

/// Looks up what is known at a place. n lifts it off its own wall, so that it doesn't take what is known behind that.
void AheadAt(vec3 at, vec3 n)
{
    at += n * (g.aheadBox.z * 0.7);
    vec2 size = g.aheadSize.xz, over = vec2(1);
    Folded(at, over);
    vec2 flat_ = (at.xz - g.aheadBox.xy) / g.aheadBox.z;
    float low = 0.35, h = max(at.y - textureLod(cloud[C_GROUND], vec3((flat_ + 0.5) / size, 0.5), 0).r + g.aheadSize.w, 0) / g.aheadBox.w, t = (sqrt(low * low + 4 * (1 - low) * h) - low) / (2 * (1 - low));
    vec3 q = (vec3(flat_.x, t * (g.aheadSize.y - 1), flat_.y) + 0.5) / g.aheadSize.xyz; int k = C_AHEAD + int(g.aheadHour) * 4;
    aheadAll = textureLod(cloud[nonuniformEXT(k)], q, 0).rgb; aheadR = textureLod(cloud[nonuniformEXT(k + 1)], q, 0).xyz; aheadG = textureLod(cloud[nonuniformEXT(k + 2)], q, 0).xyz; aheadB = textureLod(cloud[nonuniformEXT(k + 3)], q, 0).xyz;
    if (g.aheadPart < 1)
    {
    // while one hour becomes the next
    int o = C_AHEAD + int(g.aheadWas) * 4; float t_ = g.aheadPart;
    aheadAll = mix(textureLod(cloud[nonuniformEXT(o)], q, 0).rgb, aheadAll, t_); aheadR = mix(textureLod(cloud[nonuniformEXT(o + 1)], q, 0).xyz, aheadR, t_); aheadG = mix(textureLod(cloud[nonuniformEXT(o + 2)], q, 0).xyz, aheadG, t_); aheadB = mix(textureLod(cloud[nonuniformEXT(o + 3)], q, 0).xyz, aheadB, t_);
    }
    aheadR.xz *= over; aheadG.xz *= over; aheadB.xz *= over;
}
// never below nothing, and close to the truth for light from one side (Geomerics)
float AheadFalls(float all_, vec3 way, vec3 n)
{
    float r = min(length(way), 0.99), q = 0.5 * (1 + (r > 1e-3 ? dot(way, n) / length(way) : 0)), p = 1 + 2 * r, a_ = (1 - r) / (1 + r);
    return all_ * (a_ + (1 - a_) * (p + 1) * pow(max(q, 0), p));
}
/// The light falling on a surface that faces n, over pi.
vec3 Ahead(vec3 n) { return vec3(AheadFalls(aheadAll.r, aheadR, n), AheadFalls(aheadAll.g, aheadG, n), AheadFalls(aheadAll.b, aheadB, n)); }
