#include "looks/points.glsl"
// at: where on the thing itself, in its own axes; round: the corners' own normal, before any map; wide: how many metres a pixel covers here;
// facts: the corners' colours, which are not paint in a look: x tone (0.5 is even), y open (0 in a corner), z edge (1 on an outer edge), w free
struct LookPoint { uint role, kind; vec3 at, world, round, face, eye; mat3 turn; vec4 facts; vec2 uv; float wide; };
struct LookPaint { vec3 albedo, normal; float rough, metal, open; };
#define LOOK_SURFACE
#include "looks/worn.glsl"
#include "looks/frontier.glsl"
#include "looks/colony.glsl"
#include "looks/heroic.glsl"
#include "looks/canvas.glsl"
#include "looks/titan.glsl"
#include "looks/temple.glsl"
#include "looks/facet.glsl"
#include "looks/lowpoly.glsl"
void LookSurface(LookPoint q, inout LookPaint k)
{
    if (LOOK == 1) Worn_Surface(q, k);
    if (LOOK == 2) Frontier_Surface(q, k);
    if (LOOK == 3) Colony_Surface(q, k);
    if (LOOK == 4) Heroic_Surface(q, k);
    if (LOOK == 5) Canvas_Surface(q, k);
    if (LOOK == 6) Titan_Surface(q, k);
    if (LOOK == 7) Temple_Surface(q, k);
    if (LOOK == 8) Facet_Surface(q, k);
    if (LOOK == 9) Lowpoly_Surface(q, k);
}
