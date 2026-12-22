#version 460
layout(location = 0) flat in uint payload;
layout(location = 0) out uint id;
void main() { id = payload; }
