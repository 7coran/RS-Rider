// Shared by the finer lighting (Light/Fine.cs): its own pictures, the scene for rays, the light probes, and what a ray sees.
// NO_RAYS: every program is also made without a single ray in it (NAME.still.comp), for cards that know none and wherever the bounced light was worked out ahead
#ifndef NO_RAYS
#extension GL_EXT_ray_query : require
#endif
#extension GL_EXT_texture_shadow_lod : require
#extension GL_EXT_shader_image_load_formatted : enable
#include "common.glsl"
#include "made.glsl"

const uint GRIDS = 4; const ivec3 GRID = ivec3(24, 12, 24);        // probes in each grid; every grid has twice the spacing of the one before
const int LIT = 8, FAR = 16;            // texels across one probe's square: light from every side, and how far things are
const uint FOG_X = 96, FOG_Y = 54, FOG_Z = 48;       // Fine.FogX..
const float PI = 3.14159265;
const uint M_PLAIN = 0, M_STONE = 1, M_POLISHED = 2, M_CLOTHED = 3, M_BARE = 4, M_CARVED = 5, M_PAINTED = 6, M_MASONRY = 7, M_WINDOW = 8, M_FLAME = 14, M_GLASS = 15;        // flame: a lantern's panes
// 16 and up: made.glsl; the order is MadeKinds in Scene.Packs.cs
const uint K_METAL = 18, K_CLOTH = 20, K_SKIN = 22, K_HAIR = 23, K_GLASS = 24, K_FOLIAGE = 25, K_FELT = 26, K_GROUND = 27, K_WATER = 28, K_GEM = 29;
const uint SOLID = 1, GLASS = 2, BODY_ = 8;        // what a ray can meet

layout(buffer_reference, scalar) buffer Vec4s { vec4 v[]; };
layout(buffer_reference, scalar) buffer Exposure { float now, seen; vec3 sky, white, made; };       // sky: its average; white: what the eye makes of the light's colour; made: the average the clouds' picture in the making is lit by
layout(set = 1, binding = 0, scalar) buffer Fine
{
    View now, before;                   // without the shift that smooths edges
    vec2 shift, shiftBefore;            // in the clip's units
    uint frame, fresh, rays, first;     // rays a probe; first: the probe the round starts at this frame
    uint count, options, gather, most;  // probes this frame; options: OPT_ bits; rays a pixel of the gather; the longest memory in frames
    ivec4 corner[GRIDS], cornerBefore[GRIDS];
    vec4 spacing;
    vec4 glassX[2], glassY[2];          // the picture of coloured sun: where on it a place falls
    vec3 skyTint; float sunSize; vec3 nightGlow; float fogThick; vec3 fogColour; float fogHeight; vec4 mist;       // Mood.Mist, .MistHigh, .Beams

    float bloom, exposure, exposeLow, exposeHigh; float glassGlow, glassSun, fogFar, floorShine;
    vec3 tint; float contrast; vec3 shadowTint; float saturation;
    vec3 sunWay; float haze; vec3 sunPower; float stars; vec3 moonWay; float adapt; vec3 moonPower; uint steady; vec2 wind, shadeAt; float clouds, wet; uint sureSun, steadyFrom; uvec2 whole;       // before the air takes its share; steady: the first so many lamps always burn, and those after steadyFrom
    Vec4s probeRays, probeStates; Exposure expose; Uints rayParts; uvec2 bodies;
    vec4 glassNextX[2], glassNextY[2];   // the pictures of coloured sun that are in the making (S_GLASS_NEXT)
    vec4 beyond;                        // the level goes on beyond its edges, turned over again and again: how wide one turn is, how steep the first, second and third rise
    vec4 aheadBox, aheadSize; uint aheadHour, aheadWas; float aheadPart, dark;        // the light worked out ahead: x and z of its first spot, metres between two, how high it goes; how many spots, how far the lowest lie under the ground
    // the clouds' pictures, worked out over seconds for one moment and then carried along by the wind: the two that show (which, how far the wind has gone since, how much stronger the sun is now) and how much of the second;
    vec2 cloudGone[2]; vec3 cloudLit[2]; uint cloudShows[2]; float cloudPart;
    // the moment the next is made for: how far the wind had come, its clock, the lamp in the sky, how many clouds; and how far the wind is now
    vec2 cloudAt; float cloudTime, cloudMany; vec3 cloudWay, cloudPower; vec2 windNow;
    vec3 season; float white, lampsFar;           // how far what grows has turned to spring, autumn and winter; how much snow lies; how far the lamps that never move reach, 0 where nobody worked out what stands in their way
} g;
// what the scene can show (Scene.Surfaces): 16 the style street, 32 finished buildings, 64 things from the bake, 128 the player's own hands, 256 the nave's stone; the rest is left out of every program.
// 2048: bounced light comes from what was worked out ahead (ahead.glsl), not from probes and rays.
// 1024: surface.comp and light.comp may send rays (rain, a sure sun); without it they hold no ray at all, which leaves the card room for more pixels side by side
layout(constant_id = 0) const uint KINDS = 0;
// what a measured run leaves out to see what it costs: Fine.Parts
const bool WITHOUT_SOFT = (KINDS & 1u << 20) != 0, WITHOUT_RIVER = (KINDS & 1u << 21) != 0, WITHOUT_BONES = (KINDS & 1u << 22) != 0, WITHOUT_RIDES = (KINDS & 1u << 23) != 0, WITHOUT_SHORE = (KINDS & 1u << 24) != 0, WITHOUT_GRASS = (KINDS & 1u << 26) != 0;
const uint LOOK = KINDS >> 16 & 15;         // the look on trial (shaders/looks), 0: none
const uint OPT_GATHER = 1, OPT_MIRROR = 2, OPT_FOG = 4, OPT_GLASS = 8, OPT_SMOOTH = 16, OPT_CHEAPER = 128, OPT_BODIES = 256;
#ifndef NO_RAYS
layout(set = 1, binding = 1) uniform accelerationStructureEXT world_;
#endif
layout(set = 1, binding = 2) uniform writeonly image2D paper[50];
layout(set = 1, binding = 3) uniform sampler2D sheet[50];
layout(set = 1, binding = 4) uniform writeonly image3D cloudOut[4];
layout(set = 1, binding = 5) uniform sampler3D cloud[21];

const int C_GROUND = 4;             // among the pictures `cloud`: how high the ground lies; the highest thing over it and what tree stands near, packed (TopOf, TreeOf); metres to the edge of the nearest road and to its middle (UseAhead)
vec4 TopOf(vec4 packed_) { return floor(packed_) / 32 - 128; }
vec2 TreeOf(float packed_) { uint k = uint(fract(packed_) * 2048 + 0.5); return vec2(k >> 6, k & 63u) / vec2(31, 63); }        // how near, and which colour
const int C_MIST = 15;             // where mist gathers: how high it lies there, and how much of it (Fine.Mists)
// beyond an edge: the place it is a copy of, in metres from that edge inwards; way: whether it is turned over; up: how far it has risen
float Fold(float out_, inout float way, inout float up)
{
    vec3 d = clamp(out_ - vec3(0, 1, 2) * g.beyond.x, 0, g.beyond.x); up += dot(d, g.beyond.yzw);
    float t = mod(out_, g.beyond.x * 2); if (t < g.beyond.x) { way = -way; return t; } return 2 * g.beyond.x - t;
}
void Folded(inout vec3 at, inout vec2 over)
{
    if (g.beyond.x <= 0) return;
    vec2 lo = g.aheadBox.xy, hi = lo + (g.aheadSize.xz - 1) * g.aheadBox.z; float up = 0;
    if (at.x < lo.x) at.x = lo.x + Fold(lo.x - at.x, over.x, up); else if (at.x > hi.x) at.x = hi.x - Fold(at.x - hi.x, over.x, up);
    if (at.z < lo.y) at.z = lo.y + Fold(lo.y - at.z, over.y, up); else if (at.z > hi.y) at.z = hi.y - Fold(at.z - hi.y, over.y, up);
    at.y -= up;
}
const int C_SHORE = 13, C_BED = 14;  // twice as fine: how far the bank is and how high the water stands; what lies under it and how deep (UseAhead)
// folds a place back into the level on the way; what it returns is where to look in both pictures
vec3 OnShore(inout vec3 at) { vec2 over = vec2(1); Folded(at, over); return vec3(((at.xz - g.aheadBox.xy) * 2 / g.aheadBox.z + 0.5) / (g.aheadSize.xz * 2 - 1), 0.5); }
// how much of the sky's rain reaches a place: nothing under a roof, with a soft edge half a metre wide
float Rained(vec3 at)
{
    if (g.aheadBox.z <= 0) return 1;
    vec2 over = vec2(1); Folded(at, over); vec2 q = (at.xz - g.aheadBox.xy) / g.aheadBox.z, u = fract(q); vec4 top;
    for (int k = 0; k < 4; k++) top[k] = texelFetch(cloud[C_GROUND], ivec3(clamp(ivec2(floor(q)) + ivec2(k & 1, k >> 1), ivec2(0), ivec2(g.aheadSize.xz) - 1), 0), 0).g;
    vec4 dry = smoothstep(vec4(0.35), vec4(0.9), TopOf(top) - at.y); return 1 - mix(mix(dry.x, dry.y, u.x), mix(dry.z, dry.w, u.x), u.y);
}
layout(set = 1, binding = 6) uniform sampler2DArray sunDepth;

// the pictures; Fine.cs has the same list
const int S_ALBEDO = 0, S_FACING = 1, S_MATTER = 2, S_MOTION = 3, S_GI_Y = 4 /* 2 */, S_GI_C = 6 /* 2 */, S_GI_NEW_Y = 8, S_GI_NEW_C = 9, S_GI_TMP_Y = 10, S_GI_TMP_C = 11, S_MIRROR = 12 /* 2 */, S_MIRROR_NEW = 14, S_MIRROR_TMP = 15,
    S_WHERE = 16 /* 2 */, S_LIT = 18, S_SMOOTH = 19 /* 2 */, S_PROBE_LIT = 21, S_PROBE_FAR = 22, S_GLASS = 23 /* 2 */, S_DOWN = 25 /* 6 */, S_UP = 32 /* 5 */, S_THROUGH = 38, S_ABOUT = 39, S_SKY = 40, S_CLOUD = 41, S_SHADE = 42, S_GLASS_NEXT = 43 /* 2 */, S_UNDER = 45, S_CLOUD_2 = 47 /* 2 */;
const int C_FOG = 0 /* 2 */, C_SUM = 2, C_NOISE = 3; const float SHADE_M = 2048;       // metres the clouds' shadow covers

// ---- numbers

uint Hash(uint x) { uint s = x * 747796405u + 2891336453u, w = ((s >> ((s >> 28) + 4)) ^ s) * 277803737u; return (w >> 22) ^ w; }
float Unit(inout uint s) { s = Hash(s); return float(s >> 8) / 16777216.0; }
// noise that is even across neighbours and over frames
float Even(ivec2 p, uint i) { vec2 q = vec2(p) + 5.588238 * float(i & 63); return fract(52.9829189 * fract(dot(q, vec2(0.06711056, 0.00583715)))); }
vec2 Even2(ivec2 p, uint i) { return fract(vec2(Even(p, i), Even(p.yx + 47, i)) + float(i >> 6) * vec2(0.75487767, 0.56984029)); }
float Lum(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }
vec3 ToYcc(vec3 c) { return vec3(dot(c, vec3(0.25, 0.5, 0.25)), c.r - c.b, dot(c, vec3(-0.5, 1, -0.5))); }
vec3 FromYcc(vec3 c) { float t = c.x - c.z * 0.5, g_ = c.z * 0.5 + c.x; return vec3(t + c.y * 0.5, g_, t - c.y * 0.5); }
void Frame3(vec3 n, out vec3 a, out vec3 b) { float s = n.z >= 0 ? 1 : -1, k = -1 / (s + n.z), m = n.x * n.y * k; a = vec3(1 + s * n.x * n.x * k, s * m, -s * n.x); b = vec3(m, s + n.y * n.y * k, -n.y); }
vec3 Cosine(vec3 n, vec2 u) { vec3 a, b; Frame3(n, a, b); float r = sqrt(u.x), t = 2 * PI * u.y; return normalize(a * (r * cos(t)) + b * (r * sin(t)) + n * sqrt(max(1 - u.x, 1e-4))); }
vec2 Octa(vec3 n) { n /= abs(n.x) + abs(n.y) + abs(n.z); vec2 s = vec2(n.x >= 0 ? 1 : -1, n.y >= 0 ? 1 : -1); return n.z >= 0 ? n.xy : (1 - abs(n.yx)) * s; }
vec3 UnOcta(vec2 e) { vec3 v = vec3(e, 1 - abs(e.x) - abs(e.y)); float t = max(-v.z, 0); v.xy += vec2(v.x >= 0 ? -t : t, v.y >= 0 ? -t : t); return normalize(v); }

vec2 SheetSize() { return vec2(f.size); }
vec3 RayOf(View v, vec2 uv) { vec2 s = uv * 2 - 1; return v.ahead + v.right * (s.x / v.fx) - v.up * (s.y / v.fy); }
// the ray a drawn pixel really had this frame
vec3 PixelRay(vec2 uv) { return RayOf(g.now, uv - g.shift * 0.5); }
vec2 Seen(View v, vec3 at, out float z) { vec3 p = ToView(v, at); z = p.z; return vec2(p.x * v.fx, -p.y * v.fy) / p.z * 0.5 + 0.5; }
float FarAt(ivec2 p) { return f.now.near / max(texelFetch(hardDepth, p, 0).x, 1e-7); }

// ---- the style street of Trials/Style: its own materials and sky (Draw/shaders/townpaint.glsl); other scenes have no Frame.what

#define WHICH KINDS
#include "townpaint.glsl"
bool Styled() { return (KINDS & 16) != 0 && f.what != uvec2(0); }
// the light of its sky, smoother than its picture
vec3 TownDome(vec3 d) { return d.y < 0 ? f.look.down.rgb : mix(mix(f.look.side.rgb, f.look.low.rgb, 0.15), f.look.up.rgb, sqrt(d.y)) * 1.7; }

// ---- the sky and the windows

vec3 BareSky(vec3 d)
{
    if (Styled()) return TownDome(d);
    float up = asin(clamp(d.y, -1, 1)) / (PI / 2), e = sign(up) * sqrt(abs(up));
    float u = fract(atan(d.x, d.z) / (2 * PI) + 0.5);
    const float W = 256;            // joined where the picture's ends meet
    return textureLod(sheet[S_SKY], vec2(clamp(u, 0.5 / W, 1 - 0.5 / W), e * 0.5 + 0.5), 0).rgb;
}
// the half of the sky above, laid out flat with little stretching
vec2 Dome(vec3 d) { vec2 e = d.xz / (abs(d.x) + abs(d.z) + max(d.y, 0)); return vec2(e.x + e.y, e.x - e.y) * 0.5 + 0.5; }
vec3 UnDome(vec2 u) { u = u * 2 - 1; vec2 e = vec2(u.x + u.y, u.x - u.y) * 0.5; return normalize(vec3(e.x, 1 - abs(e.x) - abs(e.y), e.y)); }
int CloudSheet(uint i) { return i == 0 ? S_CLOUD : S_CLOUD_2 + int(i) - 1; }
vec4 Clouds(vec3 d)
{
    if (g.clouds <= 0 || d.y <= 0) return vec4(0, 0, 0, 1);
    // where the wind has carried them since, as if all were 1800 m up
    vec2 a = g.cloudGone[0] * (d.y / 1800), b_ = g.cloudGone[1] * (d.y / 1800);
    vec4 c = textureLod(sheet[CloudSheet(g.cloudShows[0])], Dome(normalize(d + vec3(a.x, 0, a.y))), 0), e = textureLod(sheet[CloudSheet(g.cloudShows[1])], Dome(normalize(d + vec3(b_.x, 0, b_.y))), 0);
    c.rgb *= g.cloudLit[0]; e.rgb *= g.cloudLit[1]; c = mix(c, e, g.cloudPart);
    // far ones sink into the air: Settle.cs has the same
    float up = d.y * 6360000, air = exp((up - sqrt(up * up + 2000.0 * 12720000)) / 26000);
    return vec4(c.rgb * air, mix(1, c.a, air));
}
vec3 Sky(vec3 d) { vec4 c = Clouds(d); return BareSky(d) * c.a + c.rgb; }
// what the eye sees besides: the sun's and the moon's face, and stars
vec3 SkyFaces(vec3 d)
{
    vec3 c = vec3(0);
    if (d.y < -0.01) return c;
    vec3 air = textureLod(sheet[S_THROUGH], vec2(0.5 + 0.5 * sqrt(max(d.y, 0)), 0), 0).rgb;
    c += g.sunPower * air * 400 * smoothstep(0.999985, 0.999992, dot(d, g.sunWay));
    float m = dot(d, g.moonWay);
    if (m > 0.99985)
    {
        // a round face with grey seas
        vec3 x = normalize(cross(vec3(0, 1, 0), g.moonWay)), y = cross(g.moonWay, x); vec2 q = vec2(dot(d, x), dot(d, y)) / 0.0165;
        float r = dot(q, q); vec2 s = q * 2.3 + 5;
        float seas = 0.75 + 0.25 * sin(s.x * 1.7 + sin(s.y * 2.3)) * sin(s.y * 1.9 + sin(s.x * 1.3));
        c += g.moonPower * air * 9 * seas * smoothstep(1.0, 0.94, r);
    }
    if (g.stars > 0)
    {
        vec3 k = d * 190, i = floor(k); uint h = Hash(uint(int(i.x) + 512) + Hash(uint(int(i.y) + 512) + Hash(uint(int(i.z) + 512))));
        vec3 at = (vec3(h & 255, h >> 8 & 255, h >> 16 & 255) / 255 * 0.6 + 0.2) - fract(k);
        if ((h >> 24) < 14) c += air * g.stars * (0.2 + float(h & 63) / 40) * exp(-dot(at, at) * 60) * mix(vec3(1, 0.8, 0.6), vec3(0.7, 0.85, 1), float(h >> 8 & 255) / 255);
    }
    return c * Clouds(d).a;
}
// stained glass from the inside, d going out through it: it spreads the sky's light, and glows where the sun is behind
vec3 Window(vec3 colour, vec3 d)
{
    float s = max(dot(d, f.sun), 0);
    return colour * (g.expose.sky * g.glassGlow + f.sunColour * (g.glassSun * (0.25 + pow(s, 4))));
}
vec3 GlassColour(vec3 c) { return c * 1.15; }

// ---- the sun

const float FULL = 1;
// lit or not at one spot of the sun's maps, 2 when outside them
float SunTap(vec3 at, vec3 n, float reach)
{
    for (uint i = 0; i < MAPS; i++)
    {
        vec3 d = at - f.cascades[i].sphere.xyz;
        if (dot(d, d) >= f.cascades[i].sphere.w * reach) continue;
        Cascade s = f.cascades[i];
        float texel = 2 / (float(textureSize(sunMap, 0).x) * s.perMetre);
        vec3 c = Move(s.x, s.y, s.z, at + n * texel * 1.5);
        return textureLod(sunMap, vec4(c.xy * 0.5 + 0.5, i, c.z), 0);
    }
    return 2;
}
vec3 GlassAt(vec3 at)
{
    if ((g.options & OPT_GLASS) == 0) return vec3(1);
    for (int i = 0; i < 2; i++)
    {
        vec2 p = vec2(dot(g.glassX[i], vec4(at, 1)), dot(g.glassY[i], vec4(at, 1)));
        if (any(greaterThan(abs(p), vec2(0.995)))) continue;
        vec4 c = textureLod(sheet[S_GLASS + i], p * 0.5 + 0.5, 0);
        return dot(at, -f.sun) > c.a ? c.rgb : vec3(1);
    }
    return vec3(1);
}
// what colours the sun on its way here: clouds, then stained glass
float Shade(vec3 at)
{
    if (g.clouds <= 0) return 1;
    vec2 p = (at.xz - f.sun.xz * (at.y / max(f.sun.y, 0.12)) + g.windNow) / SHADE_M;       // the map repeats, and lies among the clouds: the wind carries it along
    return textureLod(sheet[S_SHADE], p, 0).r;
}
vec3 Between(vec3 at) { return GlassAt(at) * Shade(at); }
float blockedAt = 0;
#ifndef NO_RAYS
rayQueryEXT q_;       // one for all rays: each one of its own costs a card room in every thread
bool Blocked(vec3 from, vec3 way, float most, uint kinds)
{
    rayQueryInitializeEXT(q_, world_, gl_RayFlagsTerminateOnFirstHitEXT | gl_RayFlagsOpaqueEXT, kinds, from, 0.0, way, most);
    while (rayQueryProceedEXT(q_)) { }
    if (rayQueryGetIntersectionTypeEXT(q_, true) == gl_RayQueryCommittedIntersectionNoneEXT) return false;
    blockedAt = rayQueryGetIntersectionTEXT(q_, true);
    return true;
}
#else
bool Blocked(vec3 from, vec3 way, float most, uint kinds) { return false; }
#endif

// ---- what a ray meets

struct Hit { float t; vec3 at, n, albedo, glow; uint kind; bool back, dark; };        // dark: a window seen from outside
#ifndef NO_RAYS
bool Trace(vec3 from, vec3 way, float most, uint kinds, float level, out Hit h)
{
    rayQueryInitializeEXT(q_, world_, gl_RayFlagsOpaqueEXT, kinds, from, 0.0, way, most);
    while (rayQueryProceedEXT(q_)) { }
    h.t = most; h.kind = M_PLAIN; h.back = h.dark = false; h.n = -way; h.albedo = vec3(0); h.glow = vec3(0); h.at = from + way * most;
    if (rayQueryGetIntersectionTypeEXT(q_, true) == gl_RayQueryCommittedIntersectionNoneEXT) return false;
    uint met = rayQueryGetIntersectionInstanceCustomIndexEXT(q_, true);
    if ((met & 0x800000u) != 0)
    {
        // a block that stands for somebody's bone (raybodies.comp)
        h.t = rayQueryGetIntersectionTEXT(q_, true); h.at = from + way * h.t;
        mat4x3 back = rayQueryGetIntersectionWorldToObjectEXT(q_, true);
        vec3 c = back * vec4(h.at, 1);
        h.n = normalize(transpose(mat3(back)) * (c * c * c));
        if (dot(h.n, way) > 0) h.n = -h.n;
        h.albedo = vec3(met >> 14 & 127, met >> 7 & 127, met & 127) / 127; h.albedo *= h.albedo;
        return true;
    }
    Object o = f.objects.v[g.rayParts.v[rayQueryGetIntersectionInstanceCustomIndexEXT(q_, true) + rayQueryGetIntersectionGeometryIndexEXT(q_, true)]];
    uvec3 t = f.triangles.v[o.triangles + rayQueryGetIntersectionPrimitiveIndexEXT(q_, true)];
    vec2 b = rayQueryGetIntersectionBarycentricsEXT(q_, true);
    vec3 w = vec3(1 - b.x - b.y, b);
    Vertex v0 = f.vertices.v[t.x], v1 = f.vertices.v[t.y], v2 = f.vertices.v[t.z];
    vec2 uv = v0.uv * w.x + v1.uv * w.y + v2.uv * w.z;
    h.t = rayQueryGetIntersectionTEXT(q_, true);
    h.at = from + way * h.t;
    vec3 face = Turn(o.x, o.y, o.z, cross(v1.at - v0.at, v2.at - v0.at));
    h.n = normalize(Turn(o.x, o.y, o.z, Unpack(v0.normal) * w.x + Unpack(v1.normal) * w.y + Unpack(v2.normal) * w.z));
    if (dot(face, h.n) < 0) face = -face;
    h.back = dot(face, way) > 0;
    if (h.back) h.n = -h.n;
    Material m = f.materials.v[o.material];
    h.kind = m.pad0 == 1 ? M_GLASS : m.kind;
    h.dark = m.kind == M_WINDOW && h.back;
    if ((KINDS & 32) != 0 && m.kind == M_WINDOW && (f.building.paints.v[m.extra].flags & 16) != 0) h.kind = M_FLAME;
    h.albedo = m.colour.rgb;
    if ((KINDS & 16) != 0 && m.kind >= TOWN) { bool glows; h.albedo = TownFar(o, m, unpackUnorm4x8(Uints(f.what).v[t.x]), h.at, uv, level, glows); if (glows) h.kind = M_BARE; }
    // a finished building's picture holds facts about its stone, not colour: how open it is counts
    else if ((KINDS & 32) != 0 && m.kind == M_MASONRY) { if (m.map != NONE) h.albedo *= mix(0.6, 1, textureLod(maps[nonuniformEXT(PictureOf(m.map))], uv, level + 1).r); }
    else if (m.map != NONE) h.albedo *= textureLod(maps[nonuniformEXT(PictureOf(m.map))], uv, level).rgb;
    if ((KINDS & 64) != 0 && m.kind >= MADE && m.kind < TOWN)
    {
        h.glow = MadeGlow(m.pad2);
        if (m.glowMap != NONE) h.glow *= textureLod(maps[nonuniformEXT(PictureOf(m.glowMap))], uv, level).rgb;
        if ((m.pad1 & MADE_COLOURED) != 0) { vec3 c = vec3(0); for (int i = 0; i < 3; i++) { uint k = f.colours.v[t[i]]; c += w[i] * vec3(k & 255, k >> 8 & 255, k >> 16 & 255); } h.albedo *= c / 255; }
    }
    return true;
}
#else
bool Trace(vec3 from, vec3 way, float most, uint kinds, float level, out Hit h) { h.t = most; h.kind = M_PLAIN; h.back = h.dark = false; h.n = -way; h.albedo = h.glow = vec3(0); h.at = from + way * most; return false; }
#endif

// ---- light probes: each keeps the light that reaches it from every side, and how far away things are

ivec3 Wrap3(ivec3 c) { return ivec3(((c % GRID) + GRID) % GRID); }
int ProbeIndex(int grid, ivec3 cell) { ivec3 c = Wrap3(cell); return grid * GRID.x * GRID.y * GRID.z + c.y * GRID.x * GRID.z + c.z * GRID.x + c.x; }
ivec2 ProbeSpot(int index) { return ivec2(index % (GRID.x * GRID.z), index / (GRID.x * GRID.z)); }
vec3 ProbePlace(int grid, ivec3 cell, int index) { return (vec3(cell) + 0.5) * g.spacing[grid] + g.probeStates.v[index].xyz; }

// light falling on a surface facing n, over pi
const float LEAK = 0.5;
float known, hidden, seen_;
float tri_(vec3 part, ivec3 o) { vec3 t = mix(1 - part, part, vec3(o)); return t.x * t.y * t.z; }
vec3 FromGrid(int grid, vec3 at, vec3 n, vec3 v)
{
    float gap = g.spacing[grid];
    vec3 lifted = at + (n * 0.25 + v * 0.35) * min(gap * 0.5, 0.75);
    vec3 q = lifted / gap - 0.5, base = floor(q), part = q - base;
    vec3 sum = vec3(0); float all_ = 0; hidden = seen_ = 0;
    vec2 litSize = vec2(GRID.x * GRID.z, GRID.y * GRIDS) * float(LIT), farSize = vec2(GRID.x * GRID.z, GRID.y * GRIDS) * float(FAR);
    vec2 face = (Octa(n) * 0.5 + 0.5) * float(LIT - 2) + 1;
    for (int i = 0; i < 8; i++)
    {
        ivec3 o = ivec3(i & 1, i >> 1 & 1, i >> 2), cell = ivec3(base) + o;
        int index = ProbeIndex(grid, cell);
        vec4 state = g.probeStates.v[index];
        if (state.w < 0.5) continue;
        vec3 probe = (vec3(cell) + 0.5) * gap + state.xyz, way = lifted - probe, to = normalize(probe - at);
        float d = length(way), w = dot(to, n) * 0.5 + 0.5;
        w = w * w + 0.05;
        vec2 spot = vec2(ProbeSpot(index));
        vec2 k = textureLod(sheet[S_PROBE_FAR], (spot * float(FAR) + (Octa(way / max(d, 1e-4)) * 0.5 + 0.5) * float(FAR - 2) + 1) / farSize, 0).xy;
        float before = w * tri_(part, o);
        if (d > k.x) { float spread = max(abs(k.y - k.x * k.x), 0.002 * gap * gap), e = d - k.x, c = spread / (spread + e * e); w *= max(c * c * c, 0.0); }
        hidden += before; seen_ += w * tri_(part, o);
        w = max(w, 1e-5);
        if (w < 0.2) w *= w * w / 0.04;
        vec3 tri = mix(1 - part, part, vec3(o));
        w *= tri.x * tri.y * tri.z + 1e-4;
        sum += w * textureLod(sheet[S_PROBE_LIT], (spot * float(LIT) + face) / litSize, 0).rgb;
        all_ += w;
    }
    // where a wall hides nearly every probe, what they know is from behind it
    known = hidden > 0 ? smoothstep(0.0, LEAK, seen_ / hidden) : 0;
    return all_ > 1e-9 ? sum / all_ * known : vec3(0);
}
vec3 Probes(vec3 at, vec3 n, vec3 v)
{
    for (int c = 0; c < int(GRIDS); c++)
    {
        vec3 lo = (vec3(g.corner[c].xyz) + 0.5) * g.spacing[c], hi = lo + vec3(GRID - 1) * g.spacing[c];
        vec3 inside = min(at - lo, hi - at) / g.spacing[c];
        float edge = min(inside.x, min(inside.y, inside.z));
        if (edge <= 0.5) continue;
        vec3 a = FromGrid(c, at, n, v);
        if (edge < 2 && c + 1 < int(GRIDS)) a = mix(FromGrid(c + 1, at, n, v), a, (edge - 0.5) / 1.5);
        return a;
    }
    return vec3(0);
}

// one lamp, picked by how much it gives, with a ray to it; x3 light arriving over pi
uint shadedBy = SOLID;       // what keeps a lamp's light from here
float lampFull = 0, lampBlocked = -1;       // of the last one asked: how bright without anything between, and how far off what is between stands (-1: nothing)
vec3 OneLamp(vec3 at, vec3 n, uint lamps, inout uint seed, out vec3 way)
{
    lampFull = 0; lampBlocked = -1;
    float sum = 0; vec3 got = vec3(0); way = n; float chosen = 0, pick = Unit(seed);
    uint near = LampsNear(at);
    for (uint k = 0; k * 32 < f.lampCount; k++) for (uint bits = f.lampCells.v[near + k]; bits != 0; bits &= bits - 1)
    {
        uint i = k * 32 + findLSB(bits);
        if (i >= lamps && i < g.steadyFrom) continue;      // these come and go
        Lamp a = f.lamps.v[i];
        vec3 d = a.at - at; float d2 = dot(d, d);
        if (d2 > a.range * a.range) continue;
        float q = d2 / (a.range * a.range); q = 1 - q * q;
        vec3 c = a.colour * (q * q / max(d2, max(ClosestOf(a), 0.01)) * max(dot(n, d) / sqrt(d2), 0));
        float w = Lum(c);
        if (w <= 0) continue;
        sum += w;
        if (pick * sum < w) { pick = pick * sum / w; got = c; way = d; chosen = w; } else pick = (pick * sum - w) / max(sum - w, 1e-9);
    }
    if (sum <= 0) return vec3(0);
    float far = length(way); way /= far;
    // a flame has a size: soft edges
    vec3 to = normalize(way * far + (vec3(Unit(seed), Unit(seed), Unit(seed)) - 0.5) * 0.18);
    lampFull = sum;
    if (Blocked(at + n * 0.01, to, far - 0.3, shadedBy)) { lampBlocked = blockedAt; return vec3(0); }        // not the lantern around it
    return got * (sum / chosen);
}

// the light that leaves what a ray met, towards where it came from
vec3 Leaves(Hit h, vec3 way, uint lamps, inout uint seed)
{
    if (h.dark && h.kind == M_GLASS) return h.albedo * 0.03 + 0.05 * Sky(reflect(way, h.n));
    if (h.kind == M_GLASS) return Window(GlassColour(h.albedo), way);
    if (h.kind == M_BARE || h.kind == M_FLAME) return h.albedo;
    vec3 sum = vec3(0), at = h.at + h.n * 0.02;
    float nl = dot(h.n, f.sun);
    if (nl > 0)
    {
        float lit = SunTap(at, h.n, 0.9);
        if (lit > 1.5) lit = Blocked(at, f.sun, 200, SOLID) ? 0 : 1;
        if (lit > 0) sum += f.sunColour * (nl * lit) * Between(at);
    }
    vec3 to;
    if (lamps > 0) sum += OneLamp(at, h.n, lamps, seed, to);
    sum += Probes(h.at, h.n, -way);
    return h.albedo * sum + h.glow;
}

// how rough a sheen is seen from the side (Karis' fit)
vec3 SheenSum(vec3 spec, float rough, float nv)
{
    vec4 r = rough * vec4(-1, -0.0275, -0.572, 0.022) + vec4(1, 0.0425, 1.04, -0.04);
    float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    vec2 ab = vec2(-1.04, 1.04) * a + r.zw;
    return spec * ab.x + ab.y;
}
float Sheen(float a2, float nh, float nv, float nl) { float d = (nh * a2 - nh) * nh + 1; float k = nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2); return a2 / (PI * d * d) * 0.5 / max(k, 1e-5); }
