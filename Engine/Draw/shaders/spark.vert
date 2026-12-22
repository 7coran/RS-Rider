#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
// StreetCrowd.Spark: a flat strip round the line from tip to tail as the camera sees it, half a width longer at both ends.
layout(location = 0) out vec2 place;                 // in half widths: along from the tip, and aside
layout(location = 1) out flat vec4 colour;
layout(location = 2) out flat vec3 shape;           // the line's length in half widths, softness, half width
void main()
{
    Spark s = f.sparks.v[f.order.v[gl_InstanceIndex]];
    vec2 c = vec2[](vec2(0, -1), vec2(1, -1), vec2(0, 1), vec2(0, 1), vec2(1, -1), vec2(1, 1))[gl_VertexIndex];
    vec3 a = ToView(f.now, s.at), b = ToView(f.now, s.at + s.tail);
    vec2 way = b.xy / max(b.z, 0.05) - a.xy / max(a.z, 0.05);
    float far = length(b - a);
    vec2 along = far > 0 && dot(way, way) > 1e-12 ? normalize(way) : vec2(1, 0), side = vec2(-along.y, along.x);
    vec3 p = mix(a, b, c.x) + vec3(along * ((c.x * 2 - 1) * s.size) + side * (c.y * s.size), 0);
    place = vec2(c.x * far / s.size + (c.x * 2 - 1), c.y);
    colour = s.colour; shape = vec3(far / s.size, s.soft, s.size);
    gl_Position = vec4(p.x * f.now.fx, -p.y * f.now.fy, f.now.near, p.z);
}
