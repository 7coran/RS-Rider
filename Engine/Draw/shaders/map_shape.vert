#version 460
#extension GL_GOOGLE_include_directive : require
#include "map.glsl"
layout(location = 0) flat out vec4 c;
// Each corner of a line is pushed out to a width in metres, held between two widths in pixels.
void main()
{
    Corner k = Corners(said.list).v[gl_VertexIndex];
    float wide = clamp(k.metres * said.ppm, k.least * said.ui, max(k.least, k.most) * said.ui) * 0.5;
    gl_Position = place((k.at - said.middle) * said.ppm + k.out_ * wide);
    c = ink(k.rgba);
    if (k.from > 0) c.a *= clamp((said.ppm / said.ui / k.from - 0.8) / 0.4, 0, 1);
    c.rgb *= c.a;
}
