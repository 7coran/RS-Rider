#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_ARB_shader_viewport_layer_array : require
#include "common.glsl"
// keep.mesh without mesh shaders.
void main()
{
    uvec2 pair = f.visible.v[First(a) + gl_InstanceIndex];
    uint piece = pair.y >> PIECE;
    Cluster k = f.clusters.v[pair.y & (1u << PIECE) - 1];
    uint t = gl_VertexIndex / 3;
    gl_ViewportIndex = int(piece);
    gl_Position = vec4(0, 0, 0, 1);
    if (t >= k.counts >> 8) return;
    vec4 p = ToSun(f.cascades[MapOf(a)], f.objects.v[pair.x], f.triangles.v[k.triangles + t][gl_VertexIndex % 3]);
    gl_Position = vec4(p.xy - f.regions[(a - 2) * 8 + piece].turn, p.zw);
}
