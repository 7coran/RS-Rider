#ifdef LOOK_SURFACE
void Lowpoly_Surface(LookPoint q, inout LookPaint k) { }
#endif
#ifdef LOOK_LIGHT
void Lowpoly_Light(LookLit q, inout vec3 colour) { }
void Lowpoly_Sky(vec3 way, inout vec3 colour) { }
#endif
#ifdef LOOK_FINISH
vec3 Lowpoly_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Lowpoly_Print(ivec2 p, vec3 c) { return c; }
#endif
