#include "looks/points.glsl"
// what the light on a pixel was put together from; around: bounced light that arrives here, sun: how much of the sun reaches it (0 in shadow)
struct LookLit { vec3 albedo, normal, face, eye, at, around; float rough, metal, open, sun, z; uint kind, role; };
#define LOOK_LIGHT
#include "looks/worn.glsl"
#include "looks/frontier.glsl"
#include "looks/colony.glsl"
#include "looks/heroic.glsl"
#include "looks/canvas.glsl"
#include "looks/titan.glsl"
#include "looks/temple.glsl"
#include "looks/facet.glsl"
#include "looks/lowpoly.glsl"
void LookLight(LookLit q, inout vec3 colour)
{
    if (LOOK == 1) Worn_Light(q, colour);
    if (LOOK == 2) Frontier_Light(q, colour);
    if (LOOK == 3) Colony_Light(q, colour);
    if (LOOK == 4) Heroic_Light(q, colour);
    if (LOOK == 5) Canvas_Light(q, colour);
    if (LOOK == 6) Titan_Light(q, colour);
    if (LOOK == 7) Temple_Light(q, colour);
    if (LOOK == 8) Facet_Light(q, colour);
    if (LOOK == 9) Lowpoly_Light(q, colour);
}
void LookSky(vec3 way, inout vec3 colour)
{
    if (LOOK == 1) Worn_Sky(way, colour);
    if (LOOK == 2) Frontier_Sky(way, colour);
    if (LOOK == 3) Colony_Sky(way, colour);
    if (LOOK == 4) Heroic_Sky(way, colour);
    if (LOOK == 5) Canvas_Sky(way, colour);
    if (LOOK == 6) Titan_Sky(way, colour);
    if (LOOK == 7) Temple_Sky(way, colour);
    if (LOOK == 8) Facet_Sky(way, colour);
    if (LOOK == 9) Lowpoly_Sky(way, colour);
}
