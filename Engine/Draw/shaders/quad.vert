#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
// Flat things on top: health, sights, words, streaks of light. a, b: the finished picture's size.
layout(location = 0) out vec2 uv;
layout(location = 1) out vec4 colour;
void main()
{
    Quad q = f.quads.v[gl_InstanceIndex];
    vec2 c = vec2[](vec2(0, 0), vec2(1, 0), vec2(0, 1), vec2(0, 1), vec2(1, 0), vec2(1, 1))[gl_VertexIndex];
    vec2 p = mix(q.box.xy, q.box.zw, c);
    uv = mix(q.uv.xy, q.uv.zw, c);
    if (q.uv.x < -1.5) { vec2 d = normalize(q.box.zw - q.box.xy + 1e-4), side = vec2(-d.y, d.x); p = mix(q.box.xy, q.box.zw, c.x) + side * (c.y - 0.5) * mix(q.uv.y, q.uv.z, c.x); uv = vec2(-2, c.y); }
    colour = q.colour;
    gl_Position = vec4(p / vec2(a, b) * 2 - 1, 0, 1);
}
