#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_nonuniform_qualifier : require
#extension GL_EXT_mesh_shader : require
#include "common.glsl"
#include "holes.glsl"
layout(location = 0) in vec2 uv;
layout(location = 1) flat in uint material;
layout(location = 2) perprimitiveEXT flat in uint payload;
layout(location = 0) out uint id;
void main() { if (Hole(material, uv, gl_FrontFacing)) discard; id = payload; }
