// Everything the shaders share: the scene as plain arrays in the card's memory, reached by address, and the maths of the cameras.
// Based on ../CityRenderer; the C# structs in Scene.cs and Renderer.cs must match field by field.
#extension GL_EXT_buffer_reference : require
#extension GL_EXT_buffer_reference2 : require
#extension GL_EXT_buffer_reference_uvec2 : require
#extension GL_EXT_scalar_block_layout : require
#extension GL_EXT_shader_explicit_arithmetic_types_int8 : require
#extension GL_EXT_nonuniform_qualifier : require

const uint NONE = 0xffffffffu;
const uint SIMPLE = 0xfffffffeu;     // Group.inSun of a building's simple shape: the sun's maps take the level the camera takes
const uint CHUNK = 64;              // clusters looked at by one work group
const uint NO_SHADOW = 1, ONLY_SHADOW = 2, OWN_VIEW = 4, HOLES = 8, MIRRORED = 16, LEANS = 32, SWAYS = 64, STIRS = 128, STAYS = 256, GRASS = 512;     // Object.flags; STAYS: drawn even between the eye and who it looks at; GRASS: no clusters of its own (grass.glsl); OWN_VIEW: hands and weapons, drawn squeezed towards the eye (FirstPerson/Draw)
const uint LAMP_WORDS = 8;          // of 32 lamps each, a tile
const uint MAPS = 4;                // the sun's, Renderer.Maps: two near the camera with everything in them, two far ones with what stands still
const uint PIECE = 29;              // in the list of a kept map, the bits of a cluster's number from here on are the piece it is drawn in
const uint LOOKS = 2 + 2 * MAPS;    // 0 and 1 are the two looks of the camera, then the sun's maps, then what moves in them when the rest is kept
const uint TILE = 16;               // pixels across a square that shares a list of lamps

struct Vertex { vec3 at; uint normal; vec2 uv; };
struct Cluster { vec3 centre; float radius; vec3 axis; float cutoff; uint vertices, triangles, counts, bones; };     // bones: up to four that move it, a byte each, 255 for none; NONE when there are more
struct Bounds { vec4 sphere; uint group, levels; };      // levels: a bit for each level of detail the object belongs to
struct Object { vec4 x, y, z; uint clusters, clusterCount, triangles, triangleCount, material, bones, flags, body; };       // body: its place in f.moving, or NONE
struct Group { vec3 centre; float size; float cuts[8]; uint inSun[2]; };        // inSun: the one level to use in each sun map, or NONE
struct Material { vec4 colour; uint kind, map, facing, extra; float smoothness; uint pad0, pad1, pad2, glowMap, pad3, pad4, pad5; };     // extra: baked light, or masks
const uint MADE_FOLIAGE = 25;       // Material.kind of leaves (made.glsl)
const uint LEAFY = 1, PLANT = 2, EVERGREEN = 3, IVY = 4;       // Material.pad3: what grows, for the seasons (Scene.Turns)
const uint SHEET = 512;             // of a material's pad1: seen from both sides; bits 16 to 23: the least solid a pixel of its colour map may be, 0 when all count
struct Skin { u8vec4 bones, weights; };
struct Bone { vec4 x, y, z; };
struct BodyBone { vec3 offset; uint parent; vec3 x, y, z, made; };        // Sapien.Motion.CardBone, for people.comp
struct Job { uint object, first, count; };
struct View { vec3 eye; float near; vec3 right; float fx; vec3 up; float fy; vec3 ahead; float time; };
struct Cascade { vec4 x, y, z, sphere; float push, shrink, perMetre, pad; };      // sphere: what it covers; push and shrink: metres of bias
struct Region { vec4 box; vec2 turn, pad; };         // a piece of a sun map: its edges on the endless map, and what to take off to land on the real one
struct Lamp { vec3 at; float range; vec3 colour; float closest; };       // closest: no brighter than at this distance, squared; below nothing it is the number of a lamp that never moves (LampShades.cs)
float ClosestOf(Lamp l) { return l.closest < 0 ? 0.7 : l.closest; }
struct Corner { u8vec4 what; uint halfSlab; };     // a building's vertex besides Vertex: number of its stone, kind, which way a board lies; half the size of a floor slab
struct Paint { uint colours, shapes, flags; float size, shine, bump, weather, colourful, tone, worn; };       // how a building's material is made up: building.glsl
struct AirBox { vec3 lo; float cell; vec3 perMetre; float pad; };
struct Quad { vec4 box, uv, colour; };          // box: pixels, left top right bottom, or a line's ends when uv.x < -1.5

layout(buffer_reference, scalar) readonly buffer Vertices { Vertex v[]; };
layout(buffer_reference, scalar) readonly buffer Skins { Skin v[]; };
layout(buffer_reference, scalar) readonly buffer Bones { Bone v[]; };
layout(buffer_reference, scalar) readonly buffer Clusters { Cluster v[]; };
layout(buffer_reference, scalar) readonly buffer ClusterVertices { uint v[]; };
layout(buffer_reference, scalar) readonly buffer LocalTriangles { uint v[]; };
layout(buffer_reference, scalar) readonly buffer Triangles { uvec3 v[]; };
layout(buffer_reference, scalar) readonly buffer AllBounds { Bounds v[]; };
layout(buffer_reference, scalar) readonly buffer Objects { Object v[]; };
layout(buffer_reference, scalar) readonly buffer Groups { Group v[]; };
layout(buffer_reference, scalar) readonly buffer Materials { Material v[]; };
layout(buffer_reference, scalar) readonly buffer Lamps { Lamp v[]; };
layout(buffer_reference, scalar) readonly buffer Quads { Quad v[]; };
layout(buffer_reference, scalar) buffer Jobs { Job v[]; };
layout(buffer_reference, scalar) buffer Pairs { uvec2 v[]; };
layout(buffer_reference, scalar) buffer Uints { uint v[]; };
struct Spark { vec3 at; float size; vec3 tail; float soft; vec4 colour; };       // StreetCrowd.Spark
struct Moving { uint a, b; float t; uint c, d; float u, fade; uint bones; vec4 x, y, z, sphere; uint flags, pad0, pad1, pad2; uint e, g; float v; uint over; };      // the moment of its clips, and where it stands
layout(buffer_reference, scalar) readonly buffer Sparks { Spark v[]; };
const uint MOST_CASTS = 16384, MOST_SPARKS = 32768, DEPTHS = 2048;       // Effects.cs, Renderer.MaxSparks
struct Cast { vec3 at; uint start; vec3 to; float last, floor; uint layer, first, body, seed; float size, turn, reach; };
struct Layer
{
    vec4 from, mid, to; vec3 spot; float ring; vec3 scatter; float climb; vec3 way; float burst, outward, turnFrom, turnTo, life, vary, bornOver, wait, fall, drag, spin;
    float sizeFrom, sizeTo, stretch, soft, speed; uint count, flags;
};
layout(buffer_reference, scalar) readonly buffer Casts { Cast v[]; };
layout(buffer_reference, scalar) readonly buffer Layers { Layer v[]; };
layout(buffer_reference, scalar) buffer Fx { uint count, painted; float share; uint pad; uvec4 draw; uvec3 run; uint steps[DEPTHS], starts[DEPTHS + 1]; };
layout(buffer_reference, scalar) readonly buffer Floats { float v[]; };
layout(buffer_reference, scalar) readonly buffer Rests { vec3 v[]; };
layout(buffer_reference, scalar) readonly buffer MovingBodies { Moving v[]; };
layout(buffer_reference, scalar) buffer Counts
{
    // written while culling, one for each look
    uint jobs[LOOKS], hard[LOOKS], laterObjects, laterClusters, triangles, overflow, asked;        // asked: the fullest list, in thousandths of its room
    // what the next steps run on, written by args.comp
    uvec3 runJobs[LOOKS], runMesh[LOOKS], runLaterObjects, runLaterClusters;
    uvec4 draw[LOOKS];
    // the same for clusters that may have holes (holes.mesh)
    uint holes[LOOKS]; uvec3 runHoles[LOOKS]; uvec4 drawHoles[LOOKS];
};

layout(buffer_reference, scalar) readonly buffer CornerList { Corner v[]; };
layout(buffer_reference, scalar) readonly buffer Paints { Paint v[]; };
// a finished building with light baked into its air (Cathedral.cs): from the world to its axes, the two boxes of air, and the hour
layout(buffer_reference, scalar) readonly buffer Building
{
    CornerList corners; Paints paints;
    vec4 x, y, z; AirBox air[2];
    vec3 day; uint clouds; vec3 glow; float pad0; vec3 skyUp; float pad1; vec3 skySide; float pad2; vec3 skyDown; float pad3;
};

// what grows where: Grass.cs. For each spot its height and the colour of what grows there, then for each quarter of the cell behind it how much grass and how many stones
layout(buffer_reference, scalar) readonly buffer GrassMap { vec2 lo; float cell, low, step_; ivec2 size; float many, near_, end, stonesEnd, pad; uvec2 v[]; };

#include "look.glsl"
layout(buffer_reference, scalar) readonly buffer Frame
{
    Vertices vertices; Skins skins; Bones bones; Clusters clusters; ClusterVertices clusterVertices; LocalTriangles localTriangles; Triangles triangles;
    AllBounds bounds; Objects objects; Groups groups; Materials materials; Lamps lamps; Quads quads;
    Jobs jobs; Pairs visible; Uints laterObjects; Pairs laterClusters; Uints tiles; Counts counts;
    Sparks sparks; Floats poses; Rests rest; MovingBodies moving;
    View now, before;
    Cascade cascades[MAPS];
    vec3 sun; float lodBias; vec3 sunColour; uint skinned; vec3 fill; uint lampCount; vec3 fillColour; float aoStrength; vec3 ambient; float aoRadius; vec3 clear; uint showMode;    // skinned: first vertex that has bones
    uvec2 size; uint objectCount, room, jobRoom, occlusion, fullDetail, hzbLevels, backfaces, shadowLevels, halfCorners, boneCount; float shadowFade, shadowFadeOver, shadowLift;
    uint keepSun, still; uint regionCount[2 * MAPS]; Region regions[16 * MAPS];       // eight for each of the sun's looks
    uint even; Bones bonesBefore; MovingBodies movingBefore; uint firstBody, firstBodyGroup, bodyObjects, plainBodies;     // bodies as they were in the last frame, for anything that needs to know how a pixel moved
    Casts casts; Layers layers; Fx fx; Uints order; uint castFirst, castCount, castNow; float fxBudget; Uints colours; Building building; Uints shade; uint shadeOn; float shadeSoft; Uints lampCells; vec3 lampLo; uint arena, seenEvery; float lampsEnd;       // effects.comp and sparksort.comp
    Uints seen;                  // for each material, how fine a picture it could use: PictureStream.cs
    Uints farLamps;              // LevelLamps.Far: the light of all lamps on a map, for what lies beyond lampsEnd, metres; 0 there is none
    float farPower, blow;       // blow: how hard the wind moves what grows, 0 to 1
    
    vec3 kept; float keep, bare, white;       // somebody who must be seen: leaves and twigs between them and the eye are left out, this many metres round the line; 0: nobody. bare: how far the trees have dropped their leaves, 0 to 1 (Fallen); white: how much snow lies
    Objects objectsBefore;       // from f.still on: what moves without being a body, as it stood a frame ago
    GrassMap grass;
    uvec2 what; Look look;       // Trials/Style only: four bytes a vertex, and light, sky, fog
};

layout(push_constant, scalar) uniform Push { Frame f; uint a, b; };

layout(set = 0, binding = 0) uniform sampler2D maps[4096];
layout(set = 0, binding = 1) uniform usampler2D hardIds;
layout(set = 0, binding = 2) uniform sampler2D hardDepth;
layout(set = 0, binding = 3) uniform sampler2D farthest;
layout(set = 0, binding = 6) uniform sampler2DArrayShadow sunMap;
layout(set = 0, binding = 7) uniform sampler2D corners;             // soft corner shading
layout(set = 0, binding = 9) uniform sampler2D letters;

// row vectors of a 3 by 4 matrix
vec3 Move(vec4 x, vec4 y, vec4 z, vec3 p) { vec4 q = vec4(p, 1); return vec3(dot(x, q), dot(y, q), dot(z, q)); }
// what is turned over as in a mirror has its facings the other way round
float Hand(Object o) { return (o.flags & MIRRORED) != 0 ? -1 : 1; }
vec3 Turn(vec4 x, vec4 y, vec4 z, vec3 d) { return vec3(dot(x.xyz, d), dot(y.xyz, d), dot(z.xyz, d)); }

void Skinned(Object o, uint vertex, inout vec3 at, inout vec3 normal)
{
    if (o.bones == NONE) return;
    Skin s = f.skins.v[vertex - f.skinned];
    vec4 x = vec4(0), y = vec4(0), z = vec4(0);
    for (int i = 0; i < 4; i++)
    {
        if (s.weights[i] == uint8_t(0)) continue;
        float w = float(s.weights[i]) / 255.0;
        Bone b = f.bones.v[o.bones + uint(s.bones[i])];
        x += b.x * w; y += b.y * w; z += b.z * w;
    }
    at = Move(x, y, z, at);
    normal = Turn(x, y, z, normal);
}

vec3 Unpack(uint n)
{
    vec2 e = unpackSnorm2x16(n);
    vec3 v = vec3(e, 1 - abs(e.x) - abs(e.y));
    float t = max(-v.z, 0);
    v.xy += vec2(v.x >= 0 ? -t : t, v.y >= 0 ? -t : t);
    return normalize(v);
}

// a vertex in the world
vec3 World(Object o, uint vertex)
{
    vec3 p = f.vertices.v[vertex].at, n = vec3(0);
    Skinned(o, vertex, p, n);
    return Move(o.x, o.y, o.z, p);
}

// what grows moves in the wind: gusts go over the land, a tree sways slowly and its leaves flutter. The same place always moves the same way, so what hangs together stays together.
// Only what is drawn with holes does (holes.vert), and only for the camera: its shadow stands still.
bool Blows(Object o) { return (o.flags & (SWAYS | STIRS)) != 0 && f.blow > 0; }
vec3 Blown(Object o, vec3 p, float time)
{
    float far = ((o.flags & SWAYS) != 0 ? 0.075 : 0.022) * f.blow * (0.55 + 0.45 * sin(dot(p.xz, vec2(0.11, 0.06)) - time * 0.8));
    float sway = 0.3 + sin(time * 1.7 + dot(p, vec3(0.5, 0.3, 0.4))), flutter = sin(time * 5.1 + dot(p, vec3(3.1, 2.3, 2.7)));
    return p + far * (vec3(0.9, 0, 0.4) * sway + vec3(-0.12, 0.2, 0.28) * flutter);
}

// Winter: whether this piece of a tree lies on the ground by now. Every tree has its own time and loses its leaves bit by bit; a few keep some brown ones. Low plants only stand thinner.
// mark: what Growing.Marks wrote on the cluster: 8 bits when the tree turns, 8 bits which colour, 16 bits the piece itself
bool Fallen(uint grows, uint mark)
{
    float tree = float(mark & 255u) / 255, piece = float(mark >> 16) / 65535;
    if (grows == LEAFY) return f.bare > 0.08 + 0.52 * tree + 0.34 * piece + (tree > 0.86 && piece > 0.8 ? 1 : 0);
    return grows == PLANT && f.bare * 0.45 > piece;
}

vec3 ToView(View v, vec3 world) { vec3 d = world - v.eye; return vec3(dot(d, v.right), dot(d, v.up), dot(d, v.ahead)); }
// depth runs from 1 at the near plane to 0 at infinity
vec4 ToClip(View v, vec3 world) { vec3 p = ToView(v, world); return vec4(p.x * v.fx, -p.y * v.fy, v.near, p.z); }
// the same for a vertex of an object. Two objects may have a face in the same place (walls that meet, a post shared by two seats): each stands a hair nearer
// by its number (or the one in the top of its flags, for what does not always get the same place: Scene.Turn), at most 0.4 mm at 10 m, so that the same one is always seen and not whichever came first in this frame
vec4 ToClip(View v, uint object, uint vertex)
{
    vec4 p = ToClip(v, World(f.objects.v[object], vertex));
    uint turn = f.objects.v[object].flags >> 26;
    p.z *= 1 + (turn != 0 ? turn : object & 63) * 6e-7;
    return p;
}
// a vertex in one of the sun's maps, moved a little away from the light and inwards so that a surface does not shade itself (URP's rule)
vec4 ToSun(Cascade s, Object o, uint vertex)
{
    vec3 p = f.vertices.v[vertex].at, n = Unpack(f.vertices.v[vertex].normal);
    Skinned(o, vertex, p, n);
    n = normalize(Turn(o.x, o.y, o.z, n));
    p = Move(o.x, o.y, o.z, p) - f.sun * s.push - n * (s.shrink * (1 - clamp(dot(f.sun, n), 0, 1)));
    return vec4(Move(s.x, s.y, s.z, p), 1);
}

uint MapOf(uint look) { return (look - 2) % MAPS; }
// which of the pieces a look at a sun map is drawn in this sphere touches: a bit each
uint Pieces(uint look, vec3 centre, float r)
{
    Cascade s = f.cascades[MapOf(look)];
    vec2 c = Move(s.x, s.y, s.z, centre).xy;
    r = r * s.perMetre + 0.01;
    uint bits = 0;
    for (uint i = 0; i < f.regionCount[look - 2]; i++) { vec4 e = f.regions[(look - 2) * 8 + i].box; if (all(greaterThan(c + r, e.xy)) && all(lessThan(c - r, e.zw))) bits |= 1u << i; }
    return bits;
}
bool OnScreen(View v, vec3 c, float r)
{
    return c.z > v.near - r && abs(c.x) * v.fx - c.z <= r * sqrt(v.fx * v.fx + 1) && abs(c.y) * v.fy - c.z <= r * sqrt(v.fy * v.fy + 1);
}
// shade.comp's tiles: SHADE each way for each of the two near maps, then every coarser level down to 4. They wrap round as the maps do.
const uint SHADE = 256;
uint ShadeAt(uint map, uint level, ivec2 p) { int side = int(SHADE >> level); p &= side - 1; return map * 87376 + (65536 - (65536 >> 2 * level)) / 3 * 4 + uint(p.y * side + p.x); }
// whether what this ball throws into a sun map can fall on something in the picture
bool ShadeSeen(uint map, vec3 centre, float r)
{
    Cascade s = f.cascades[map];
    vec3 c = Move(s.x, s.y, s.z, centre);
    r += f.shadeSoft;                       // how far aside a soft shadow looks
    float R = r * s.perMetre + 12 / float(textureSize(sunMap, 0).x), tiles = R * float(SHADE);
    int level = clamp(int(ceil(log2(max(tiles * 0.5, 1)))), 0, 6), side = int(SHADE) >> level;
    ivec2 lo = ivec2(floor(((c.xy - R) * 0.5 + 0.5) * float(SHADE))) >> level, hi = min(ivec2(floor(((c.xy + R) * 0.5 + 0.5) * float(SHADE))) >> level, lo + side - 1);
    uint near = floatBitsToUint(max(c.z - (r + 0.3) * length(s.z.xyz), 0));
    for (int y = lo.y; y <= hi.y; y++) for (int x = lo.x; x <= hi.x; x++) if (f.shade.v[ShadeAt(map, level, ivec2(x, y))] > near) return true;
    return false;
}
bool InSun(Cascade s, vec3 centre, float r)
{
    vec3 c = Move(s.x, s.y, s.z, centre);
    r *= s.perMetre;
    return all(lessThanEqual(abs(c.xy), vec2(1 + r))) && c.z <= 1 + r;
}

// True when everything drawn into "farthest" with this camera stands in front of the whole sphere. c is in the camera's space.
bool Hidden(View v, vec3 c, float r)
{
    if (c.z - r <= v.near) return false;
    // the sphere's exact edges on screen (Mara and McGuire 2013)
    vec3 cr = c * r;
    float d2 = c.z * c.z - r * r, vx = sqrt(c.x * c.x + d2), vy = sqrt(c.y * c.y + d2);
    vec2 lo = vec2((vx * c.x - cr.z) / (vx * c.z + cr.x) * v.fx, -(vy * c.y + cr.z) / (vy * c.z - cr.y) * v.fy);
    vec2 hi = vec2((vx * c.x + cr.z) / (vx * c.z - cr.x) * v.fx, -(vy * c.y - cr.z) / (vy * c.z + cr.y) * v.fy);
    vec2 size = vec2(f.size);
    ivec2 a = ivec2(clamp((lo * 0.5 + 0.5) * size - 1, vec2(0), size - 1)), b = ivec2(clamp((hi * 0.5 + 0.5) * size + 1, vec2(0), size - 1));
    // level n's texel i covers pixels i<<(n+1) and on; take the level where the box touches at most 2 by 2
    int level = max(findMSB(uint(max(b.x - a.x, b.y - a.y))), 0);
    level = min(level, int(f.hzbLevels) - 1);
    a >>= level + 1; b >>= level + 1;
    float d = min(min(texelFetch(farthest, a, level).x, texelFetch(farthest, b, level).x), min(texelFetch(farthest, ivec2(a.x, b.y), level).x, texelFetch(farthest, ivec2(b.x, a.y), level).x));
    return v.near / (c.z - r) < d;
}

// where each look's list of clusters starts: both looks of the camera share the first half
uint First(uint look) { return look == 0 ? 0 : look == 1 ? f.counts.hard[0] : f.room / 4 * look; }
// what may have holes fills the same room from its end
uint Last(uint look) { return look == 0 ? f.room / 2 - 1 : look == 1 ? f.room / 2 - 1 - f.counts.holes[0] : f.room / 4 * (look + 1) - 1; }
uint Most(uint look) { return look < 2 ? f.room / 2 : f.room / 4; }
// the camera's second look has what the first left over
uint Left(uint look) { return Most(look) - (look == 1 ? f.counts.hard[0] + f.counts.holes[0] : 0); }

// lampgrid.comp: which lamps reach each cell of the world around the eye, a bit each, as many words a cell as this frame's lamps need
const ivec3 LAMP_CELLS = ivec3(64, 16, 64); const float LAMP_CELL = 4;
uint LampsOutside() { return uint(LAMP_CELLS.x * LAMP_CELLS.y * LAMP_CELLS.z) * ((f.lampCount + 31) / 32); }       // all that reach any place outside the cells
// where a spot's lamps start in f.lampCells
uint LampsNear(vec3 at)
{
    ivec3 c = ivec3(floor((at - f.lampLo) / LAMP_CELL));
    if (any(lessThan(c, ivec3(0))) || any(greaterThanEqual(c, LAMP_CELLS))) return LampsOutside();
    return uint((c.z * LAMP_CELLS.y + c.y) * LAMP_CELLS.x + c.x) * ((f.lampCount + 31) / 32);
}

// The lamps too far off to be worked out one by one, from the map: how much light of theirs falls on this facing (over pi, like a lamp's). It comes up as the single ones fade.
vec3 FarLamps(vec3 at, vec3 n)
{
    vec3 d = at - f.now.eye; float far = f.lampsEnd <= 0 ? 0 : 1 - clamp((1 - dot(d, d) / (f.lampsEnd * f.lampsEnd)) * 4, 0, 1);
    if (far <= 0) return vec3(0);
    ivec2 size = ivec2(f.farLamps.v[0], f.farLamps.v[1]); vec2 lo = uintBitsToFloat(uvec2(f.farLamps.v[2], f.farLamps.v[3])), p = (at.xz - lo) / uintBitsToFloat(f.farLamps.v[4]) - 0.5, t = fract(p);
    ivec2 c = ivec2(floor(p));
    if (any(lessThan(c, ivec2(0))) || any(greaterThanEqual(c + 1, size))) return vec3(0);
    vec4 sum = vec4(0);
    for (int i = 0; i < 4; i++)
    {
        ivec2 o = ivec2(i & 1, i >> 1); uint k = 5 + uint((c.y + o.y) * size.x + c.x + o.x) * 2;
        vec4 q = vec4(unpackHalf2x16(f.farLamps.v[k]), unpackHalf2x16(f.farLamps.v[k + 1])); float w = mix(1 - t.x, t.x, float(o.x)) * mix(1 - t.y, t.y, float(o.y));
        sum += w * vec4(q.rgb, q.a * dot(q.rgb, vec3(1)));
    }
    float bright = dot(sum.rgb, vec3(1));
    if (bright <= 1e-5) return vec3(0);
    // above the lamps only what looks down is still lit, and less the higher it is
    float up = at.y - sum.a / bright, facing = mix(0.6 - 0.4 * n.y, 0.6 + 0.3 * n.y, smoothstep(2, -2, up));
    return sum.rgb * (f.farPower * far * facing * clamp(1 - up / 6, 0, 1) * clamp(1 + (up + 6) / 6, 0, 1));
}

// the ray through a pixel's middle, one metre deep
vec3 Ray(vec2 pixel) { vec2 s = (pixel + 0.5) / vec2(f.size) * 2 - 1; return f.now.ahead + f.now.right * (s.x / f.now.fx) - f.now.up * (s.y / f.now.fy); }

// ---- hands and weapons (OWN_VIEW): the numbers of FirstPerson/Draw/HandsView.cs
const float OWN_SHRINK = 0.4, OWN_FY = 1.9626105;           // squeezed towards the eye; 1 / tan(half their own field of view)

// From where one is drawn, seen from the eye, to where it truly is.
vec3 OwnTrue(View v, vec3 drawn)
{
    float side = v.fy / (OWN_FY * OWN_SHRINK);
    return v.right * (dot(drawn, v.right) * side) + v.up * (dot(drawn, v.up) * side) + v.ahead * (dot(drawn, v.ahead) / OWN_SHRINK);
}

// How much sun they leave each other: a walk through the picture, a hand's breadth towards the sun. place: true, from the eye.
float OwnSun(vec3 place, vec3 face, float noise)
{
    const int STEPS = 20;
    for (int i = 0; i < STEPS; i++)
    {
        float k = (float(i) + noise + 0.15) / STEPS, far = 0.24 * k * k + 0.002;
        vec3 p = place + face * 0.0012 + f.sun * far, v = vec3(dot(p, f.now.right), dot(p, f.now.up), dot(p, f.now.ahead));
        if (v.z < 0.05) break;
        vec2 s = vec2(v.x * OWN_FY * f.now.fx / f.now.fy, -v.y * OWN_FY) / v.z * 0.5 + 0.5;
        if (any(lessThan(s, vec2(0))) || any(greaterThanEqual(s, vec2(1)))) break;
        float z = f.now.near / max(texelFetch(hardDepth, ivec2(s * vec2(f.size)), 0).x, 1e-7) / OWN_SHRINK, over = v.z - z;
        if (over > 0.0012 + far * 0.02 && over < 0.045 + far * 0.25) return mix(0.35, 1.0, smoothstep(0.3, 1.0, k));      // never quite dark: glove and gun light each other, and one glove must not look like two
    }
    return 1;
}
