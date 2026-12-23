#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
// Clusters as plain triangles, every one padded to 124 of them so that one draw covers the whole list. a: which look.
layout(constant_id = 1) const uint SUN = 0;
layout(location = 0) flat out uint payload;
void main()
{
    uvec2 pair = f.visible.v[gl_InstanceIndex];
    Cluster k = f.clusters.v[pair.y];
    uint t = gl_VertexIndex / 3;
    payload = uint(gl_InstanceIndex) << 7 | t;
    gl_Position = vec4(0, 0, 0, 1);
    if (t >= k.counts >> 8) return;
    uint corner = gl_VertexIndex % 3; if ((f.objects.v[pair.x].flags & MIRRORED) != 0) corner = (3 - corner) % 3;
    uint vertex = f.triangles.v[k.triangles + t][corner];
    gl_Position = SUN != 0 ? ToSun(f.cascades[a - 2], f.objects.v[pair.x], vertex) : ToClip(f.now, pair.x, vertex);
}
