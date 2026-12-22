#version 460
#extension GL_GOOGLE_include_directive : require
#include "map.glsl"
layout(location = 0) flat out vec4 c;
layout(location = 1) out vec2 uv;
const float ROW = 8, ROWS = 6;      // of the sheet Art/MapIcons
void main()
{
    Mark m = Marks(said.list).v[gl_InstanceIndex];
    vec2 k = vec2[](vec2(-1, -1), vec2(1, -1), vec2(-1, 1), vec2(-1, 1), vec2(1, -1), vec2(1, 1))[gl_VertexIndex];
    float scale = said.ppm / said.ui, s = sin(m.turn), o = cos(m.turn);
    vec2 px = floor((m.at - said.middle) * said.ppm + 0.5) + vec2(k.x * o + k.y * s, k.y * o - k.x * s) * m.size * 0.5 * said.ui;
    gl_Position = scale < m.from || (m.until > 0 && scale >= m.until) ? vec4(2, 2, 0, 1) : place(px);
    c = ink(m.rgba);
    c.rgb *= c.a;
    uv = (vec2(m.icon % 8, m.icon / 8) + 0.5 + k * vec2(0.5, -0.5)) / vec2(ROW, ROWS);
}
