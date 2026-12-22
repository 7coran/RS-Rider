// What the interface is made of; the same as Flat in Interface/Flat.cs. Included by flat.vert and flat.frag.
#extension GL_EXT_buffer_reference : require
#extension GL_EXT_scalar_block_layout : require
#extension GL_EXT_nonuniform_qualifier : require
#extension GL_EXT_shader_explicit_arithmetic_types_int64 : require
struct Flat { vec4 box, uv, clip, round, edges; uvec4 ink; vec2 turn; uint kind; float blur; vec2 lean; };
layout(buffer_reference, scalar) readonly buffer Shapes { Flat v[]; };
layout(push_constant, scalar) uniform Said { Shapes shapes; vec2 size; } said;
const uint FILL = 0, EDGE = 1, BLEND = 2, GLOW = 3, SHADOW = 4, HOLLOW = 5, LETTER = 6, PICTURE = 7, TILES = 8, ARC = 9, DOWN = 128;
