#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_ARB_shader_viewport_layer_array : require
#include "common.glsl"
// holes.mesh without mesh shaders.
layout(constant_id = 1) const uint FOR = 0;
layout(location = 0) out vec2 uv;
layout(location = 1) flat out uint material;
layout(location = 2) flat out uint payload;
void main()
{
    uint n = Last(a) - gl_InstanceIndex, t = gl_VertexIndex / 3, piece = 0;
    uvec2 pair = f.visible.v[n];
    if (FOR == 2) { piece = pair.y >> PIECE; pair.y &= (1u << PIECE) - 1; }
    Object o = f.objects.v[pair.x];
    Cluster k = f.clusters.v[pair.y];
    gl_ViewportIndex = int(piece);
    gl_Position = vec4(0, 0, 0, 1);
    uv = vec2(0); material = o.material; payload = n << 7 | t;
    if (t >= k.counts >> 8) return;
    uint vertex = f.triangles.v[k.triangles + t][gl_VertexIndex % 3];
    vec4 p = FOR == 0 ? ToClip(f.now, World(o, vertex)) : ToSun(f.cascades[MapOf(a)], o, vertex);
    if (FOR == 2) p.xy -= f.regions[(a - 2) * 8 + piece].turn;
    gl_Position = p;
    uv = f.vertices.v[vertex].uv;
}
