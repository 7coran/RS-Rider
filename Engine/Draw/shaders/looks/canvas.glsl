#ifdef LOOK_SURFACE
void Canvas_Surface(LookPoint q, inout LookPaint k) { }
#endif
#ifdef LOOK_LIGHT
void Canvas_Light(LookLit q, inout vec3 colour) { }
void Canvas_Sky(vec3 way, inout vec3 colour) { }
#endif
#ifdef LOOK_FINISH
vec3 Canvas_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Canvas_Print(ivec2 p, vec3 c) { return c; }
#endif
