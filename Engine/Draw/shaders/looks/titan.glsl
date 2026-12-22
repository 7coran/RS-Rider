#ifdef LOOK_SURFACE
void Titan_Surface(LookPoint q, inout LookPaint k) { }
#endif
#ifdef LOOK_LIGHT
void Titan_Light(LookLit q, inout vec3 colour) { }
void Titan_Sky(vec3 way, inout vec3 colour) { }
#endif
#ifdef LOOK_FINISH
vec3 Titan_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Titan_Print(ivec2 p, vec3 c) { return c; }
#endif
