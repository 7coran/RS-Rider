#include "looks/points.glsl"
#define LOOK_FINISH
#include "looks/worn.glsl"
#include "looks/frontier.glsl"
#include "looks/colony.glsl"
#include "looks/heroic.glsl"
#include "looks/canvas.glsl"
#include "looks/titan.glsl"
#include "looks/temple.glsl"
#include "looks/facet.glsl"
#include "looks/lowpoly.glsl"
// before the film curve: c is light times exposure; whole is the picture it came from, not exposed yet
vec3 LookPicture(ivec2 p, vec3 c, sampler2D whole, float exposure)
{
    if (LOOK == 1) return Worn_Picture(p, c, whole, exposure);
    if (LOOK == 2) return Frontier_Picture(p, c, whole, exposure);
    if (LOOK == 3) return Colony_Picture(p, c, whole, exposure);
    if (LOOK == 4) return Heroic_Picture(p, c, whole, exposure);
    if (LOOK == 5) return Canvas_Picture(p, c, whole, exposure);
    if (LOOK == 6) return Titan_Picture(p, c, whole, exposure);
    if (LOOK == 7) return Temple_Picture(p, c, whole, exposure);
    if (LOOK == 8) return Facet_Picture(p, c, whole, exposure);
    if (LOOK == 9) return Lowpoly_Picture(p, c, whole, exposure);
    return c;
}
// after it: c is what the screen shows, 0 to 1
vec3 LookPrint(ivec2 p, vec3 c)
{
    if (LOOK == 1) return Worn_Print(p, c);
    if (LOOK == 2) return Frontier_Print(p, c);
    if (LOOK == 3) return Colony_Print(p, c);
    if (LOOK == 4) return Heroic_Print(p, c);
    if (LOOK == 5) return Canvas_Print(p, c);
    if (LOOK == 6) return Titan_Print(p, c);
    if (LOOK == 7) return Temple_Print(p, c);
    if (LOOK == 8) return Facet_Print(p, c);
    if (LOOK == 9) return Lowpoly_Print(p, c);
    return c;
}
