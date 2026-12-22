#version 460
#extension GL_GOOGLE_include_directive : require
#include "map.glsl"
layout(location = 0) out vec4 c;
float hash(vec2 p) { p = fract(p * vec2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return fract((p.x + p.y) * p.x); }
float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p); f = f * f * (3 - 2 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + 1), f.x), f.y);
}
// Fibres that lie still on the ground, darker towards the edge of the view.
void main()
{
    vec2 p = (gl_FragCoord.xy - said.size * 0.5) * vec2(1, -1), g = p / said.ppm + said.middle, fine = p / said.ui + said.middle * 7, e = p / said.size;
    float n = noise(g * 0.05) * 0.5 + noise(g * 0.21) * 0.3 + noise(fine * vec2(0.9, 0.16)) * 0.12 + noise(fine * vec2(0.2, 1.1)) * 0.08;
    c = vec4(mix(ink(said.paper), ink(said.edge), clamp(dot(e, e) * 2.1 - 0.12, 0, 1)).rgb * (0.92 + 0.16 * n), 1);
}
