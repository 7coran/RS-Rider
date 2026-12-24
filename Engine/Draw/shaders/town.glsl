// The style street in the plain way of lighting; its materials are in townpaint.glsl.
#define WHICH LIGHTS
#include "townpaint.glsl"
#define L f.look

vec3 TownFog(vec3 c, vec3 world)
{
    float far = max(distance(world, f.now.eye) - L.fogStart, 0);
    return mix(L.fog.rgb, c, exp(-L.fog.a * far * (0.35 + 0.65 * exp(-max(world.y, 0) * 0.055))));       // thinner over the roofs
}

vec3 TownAround(vec3 n) { return n.y > 0 ? mix(L.side.rgb, L.up.rgb, n.y) : mix(L.side.rgb, L.down.rgb, -n.y); }

// what a figure gets on top, so that it stands out from the house fronts behind it: more of the sky, and a narrow bright edge, from 2 m on and in full from 22 m
vec3 TownApart(vec3 diffuse, vec3 n, vec3 eye, float far)
{
    float side = 1 - clamp(dot(n, eye), 0, 1);
    return (diffuse * 0.8 + side * side * side * (0.35 + 0.65 * clamp(n.y * 0.6 + 0.55, 0, 1)) * 0.9) * L.up.rgb * clamp(far * 0.05 - 0.1, 0, 1);
}

// the street itself, as a mirror sees it: houses up to a third of the way, sky above
vec3 TownMirror(vec3 d, float rough)
{
    float m = rough * (1.7 - 0.7 * rough) * 5, soft = 0.04 + 0.16 * m, h = d.y, t = clamp((h - 0.4 + soft) / (0.12 + 2 * soft), 0, 1);
    return mix(L.down.rgb * 0.7, mix(L.low.rgb, L.top.rgb, clamp(h, 0, 1)), t * t * (3 - 2 * t));
}

vec3 TownColour(ivec2 p, Object o, Material m, Dab s, uint near, uint words, float ao)
{
    Paintwork w = TownPaint(o, m, s);
    vec3 n = w.normal, colour = w.colour, glow = w.glow;
    float open = w.open, rough = w.rough, metal = w.metal, through = w.through;
    Surface q;
    q.diffuse = colour * (0.96 * (1 - metal)); q.spec = mix(vec3(0.04), colour, metal); q.rough = max(rough * rough, 0.002); q.r2 = q.rough * q.rough;
    float edge = 1 - clamp(dot(n, s.eye), 0, 1), shut = mix(0.25, 1, open) * ao; edge *= edge; edge *= edge;
    vec3 around = TownAround(n);
    vec3 c = (q.diffuse * around + TownMirror(reflect(-s.eye, n), rough) * mix(q.spec, vec3(clamp(1 - rough + 1 - 0.96 * (1 - metal), 0, 1)), edge) / (q.r2 + 1)) * shut;
    float back = clamp(-dot(n, f.sun), 0, 1) * through;
    if (dot(n, f.sun) > 0 || back > 0)
    {
        vec3 d = s.world - f.now.eye;
        float lit = mix(Shadow(s.world, s.face), 1, clamp((dot(d, d) - f.shadowFade) / f.shadowFadeOver, 0, 1));
        c += f.sunColour * lit * (Direct(q, n, s.eye, f.sun) + colour * back);
    }
    vec3 lamps = vec3(0); uint here = LampsNear(s.world);
    for (uint k = 0; k < words; k++)
        for (uint bits = f.tiles.v[near + k] & f.lampCells.v[here + k]; bits != 0; bits &= bits - 1)
        {
            Lamp a = f.lamps.v[k * 32 + findLSB(bits)];
            vec3 d = a.at - s.world; float d2 = dot(d, d);
            lamps += a.colour * Fade(d2, a.range, ClosestOf(a)) * Direct(q, n, s.eye, d * inversesqrt(d2));
        }
    return TownFog(c + lamps * mix(1, ao, 0.5) + glow, s.world);
}
#undef L
