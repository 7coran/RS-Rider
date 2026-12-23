#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
#include "grass.glsl"
// grass.mesh without mesh shaders: every piece padded to the 80 triangles of the stones.
layout(location = 0) flat out uint payload;
void main()
{
    uint n = b + gl_InstanceIndex, t = gl_VertexIndex / 3, k = gl_VertexIndex % 3, piece = f.visible.v[n].y, what = piece >> 28, first = piece >> 20 & 255u; ivec2 patch_ = GrassPatch(piece);
    payload = n << 7 | t; gl_Position = vec4(0, 0, 0, 1);
    if (what == 2) { gl_Position = ToClip(f.now, PebbleCorner(PebbleOf(patch_, first * GRASS_STONES + t / 10), PebbleTriangle(t % 10)[k])); return; }
    bool bent = what == 0; uint blades = bent ? GRASS_NEAR : GRASS_FAR, each = bent ? 3 : 1; if (t >= blades * each) return;
    float up; gl_Position = ToClip(f.now, BladeCorner(BladeOf(patch_, first * blades + t / each), BladeTriangle(bent, t % each)[k], f.now.time, up));
}
