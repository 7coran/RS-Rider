#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
layout(location = 0) in vec2 uv;
layout(location = 1) in vec4 colour;
layout(location = 0) out vec4 c;
// uv.x: 0 to 1 a letter; -1 plain; -2 a line, soft at its sides; 3 to 4 a round glow
void main()
{
    c = colour;
    if (uv.x > 2.5) { vec2 d = (uv - vec2(3, 0)) * 2 - 1; float r = max(1 - dot(d, d), 0); c.a *= r * r; }
    else if (uv.x >= 0) c.a *= textureLod(letters, uv, 0).r;
    else if (uv.x < -1.5) c.a *= 1 - abs(uv.y * 2 - 1);
}
