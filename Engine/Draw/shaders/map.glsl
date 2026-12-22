// The map (M). Positions are metres on the ground; the view turns them into pixels here, so panning and zooming change three numbers and
// never a shape. Drawn by Draw/MapPainter.cs; colours come out multiplied by how much they cover.
#extension GL_EXT_buffer_reference : require
#extension GL_EXT_scalar_block_layout : require
#extension GL_EXT_shader_explicit_arithmetic_types_int64 : require
struct Corner { vec2 at, out_; float metres, least, most, from; uint rgba; };       // MapMesh.Corner
struct Mark { vec2 at; float size, turn, from, until; uint icon, rgba; };           // MapPainter.Mark
layout(buffer_reference, scalar) readonly buffer Corners { Corner v[]; };
layout(buffer_reference, scalar) readonly buffer Marks { Mark v[]; };
layout(push_constant, scalar) uniform Said { uint64_t list; vec2 middle; float ppm, ui; vec2 size; uint paper, edge; } said;
vec4 ink(uint rgba) { return unpackUnorm4x8(rgba).wzyx; }
// pixels from the middle of the view, north up
vec4 place(vec2 p) { return vec4(p.x / said.size.x * 2, -p.y / said.size.y * 2, 0, 1); }
