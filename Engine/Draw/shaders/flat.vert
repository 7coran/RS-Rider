#version 460
#extension GL_GOOGLE_include_directive : require
#include "flat.glsl"
layout(location = 0) out vec2 at;           // from the middle of the shape, turned with it
layout(location = 1) flat out uint which;
void main()
{
    Flat s = said.shapes.v[gl_InstanceIndex];
    vec2 c = vec2[](vec2(-1, -1), vec2(1, -1), vec2(-1, 1), vec2(-1, 1), vec2(1, -1), vec2(1, 1))[gl_VertexIndex];
    uint kind = s.kind & 127;
    // round and turned shapes need a pixel more for their soft edge, shadows as far as they reach
    vec2 half_ = s.box.zw;
    if (kind == SHADOW) half_ += abs(s.edges.xy) + s.edges.z + s.blur * 1.5 + 1;
    else if (kind != LETTER && (s.round != vec4(0) || s.turn.y != 0 || s.lean.x != 0 || kind == ARC)) half_ += 1;
    at = c * half_;
    which = gl_InstanceIndex;
    vec2 stood = vec2(at.x - at.y * s.lean.x, at.y);
    vec2 p = s.box.xy + vec2(stood.x * s.turn.x - stood.y * s.turn.y, stood.x * s.turn.y + stood.y * s.turn.x);
    gl_Position = vec4(p / said.size * 2 - 1, 0, 1);
}
