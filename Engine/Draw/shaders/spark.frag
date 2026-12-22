#version 460
#extension GL_GOOGLE_include_directive : require
#include "common.glsl"
layout(location = 0) in vec2 place;
layout(location = 1) in flat vec4 colour;
layout(location = 2) in flat vec3 shape;
layout(location = 0) out vec4 c;
void main()
{
    float on = clamp(place.x, 0, shape.x), k = clamp((1 - length(vec2(place.x - on, place.y))) / shape.y, 0, 1);
    c = colour * (k * k * (3 - 2 * k) * (shape.x > 0 ? 1 - on / shape.x : 1));
    // softly into what it touches instead of a hard cut
    if (shape.z > 0.1) c *= clamp((f.now.near / max(texelFetch(hardDepth, ivec2(gl_FragCoord.xy), 0).x, 1e-7) - 1 / gl_FragCoord.w) / shape.z, 0, 1);
    // what only shines covers a trace too: smoothing over frames knows by that where something shone (steady.comp)
    c.a = max(c.a, 0.06 * clamp(max(c.r, max(c.g, c.b)) * 4, 0, 1));
}
