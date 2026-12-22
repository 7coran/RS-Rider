#ifdef LOOK_SURFACE
void Heroic_Surface(LookPoint q, inout LookPaint k) { }
#endif
#ifdef LOOK_LIGHT
void Heroic_Light(LookLit q, inout vec3 colour) { }
void Heroic_Sky(vec3 way, inout vec3 colour) { }
#endif
#ifdef LOOK_FINISH
vec3 Heroic_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Heroic_Print(ivec2 p, vec3 c) { return c; }
#endif
