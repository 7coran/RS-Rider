// The bounced light that was worked out ahead (Light/Settled.cs, which has the same maths): spots over the ground, each with the light from all around it and the side it comes from.
const bool AHEAD = (KINDS & 2048) != 0;
const int C_GROUND = 4, C_AHEAD = 5;        // then four pictures an hour: the light, and for red, green and blue the way it comes from
vec3 aheadAll = vec3(0), aheadR = vec3(0), aheadG = vec3(0), aheadB = vec3(0);

// beyond an edge: the place it is a copy of, in metres from that edge inwards; way: whether it is turned over; up: how far it has risen
float Fold(float out_, inout float way, inout float up)
{
    vec3 d = clamp(out_ - vec3(0, 1, 2) * g.beyond.x, 0, g.beyond.x); up += dot(d, g.beyond.yzw);
    float t = mod(out_, g.beyond.x * 2); if (t < g.beyond.x) { way = -way; return t; } return 2 * g.beyond.x - t;
}
/// Looks up what is known at a place. n lifts it off its own wall, so that it doesn't take what is known behind that.
void AheadAt(vec3 at, vec3 n)
{
    at += n * (g.aheadBox.z * 0.7);
    vec2 size = g.aheadSize.xz, over = vec2(1);
    if (g.beyond.x > 0)
    {
        vec2 lo = g.aheadBox.xy, hi = lo + (size - 1) * g.aheadBox.z; float up = 0;
        for (int i = 0; i < 2; i++) { int k = i * 2; if (at[k] < lo[i]) at[k] = lo[i] + Fold(lo[i] - at[k], over[i], up); else if (at[k] > hi[i]) at[k] = hi[i] - Fold(at[k] - hi[i], over[i], up); }
        at.y -= up;
    }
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
