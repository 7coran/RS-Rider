#version 460
#extension GL_EXT_mesh_shader : require
layout(location = 0) perprimitiveEXT flat in uint payload;
layout(location = 0) out uint id;
void main() { id = payload; }
