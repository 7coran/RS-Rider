#ifdef LOOK_SURFACE
void Colony_Surface(LookPoint q, inout LookPaint k) { }
#endif
#ifdef LOOK_LIGHT
void Colony_Light(LookLit q, inout vec3 colour) { }
void Colony_Sky(vec3 way, inout vec3 colour) { }
#endif
#ifdef LOOK_FINISH
vec3 Colony_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Colony_Print(ivec2 p, vec3 c) { return c; }
#endif
