#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_nonuniform_qualifier : require
#include "common.glsl"
#include "holes.glsl"
// Both sides throw a shadow.
layout(location = 0) in vec2 uv;
layout(location = 1) flat in uint material;
void main() { if (Hole(material, uv, true)) discard; }
