#version 460
layout(location = 0) flat in vec4 c;
layout(location = 1) in vec2 uv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D icons;
void main() { o = texture(icons, uv) * c; }
