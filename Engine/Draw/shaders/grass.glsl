// Short grass and small stones near the camera (Grass.cs), worked out from their numbers alone: grass.mesh and grass.vert draw them, surface.comp works the same corners out again for the pixels that show them.
// A piece in the list of clusters: x the grass's object, y which patch of the ground (10 bits each way), which piece of it (8 bits) and what (2 bits: bent blades, straight ones, stones).
const float GRASS_PATCH = 2; const uint GRASS_NEAR = 12, GRASS_FAR = 21, GRASS_STONES = 8;

uint GrassHash(uint x) { uint s = x * 747796405u + 2891336453u, w = ((s >> ((s >> 28) + 4)) ^ s) * 277803737u; return (w >> 22) ^ w; }
float GrassUnit(uint h, uint byte_) { return float(h >> byte_ * 8 & 255u) / 255.0; }

struct GrassSpot { float height; vec2 slope; vec3 tint; uint grows; };
// the ground at a place, between four spots of the map; beyond its edges it is turned over
GrassSpot GrassAt(vec2 p)
{
    GrassMap m = f.grass; vec2 q = (p - m.lo) / m.cell, last = vec2(m.size - 1), way = vec2(q.x < 0 || q.x > last.x ? -1 : 1, q.y < 0 || q.y > last.y ? -1 : 1);
    q = last - abs(last - abs(q)); ivec2 c = ivec2(clamp(floor(q), vec2(0), last - 1)); vec2 t = q - vec2(c);
    uvec2 k[4]; float h[4]; vec3 tint = vec3(0);
    for (int i = 0; i < 4; i++)
    {
        k[i] = m.v[(c.y + (i >> 1)) * m.size.x + c.x + (i & 1)]; h[i] = m.low + m.step_ * float(k[i].x & 65535u); uint b = k[i].x >> 16;
        tint += vec3(b >> 11, b >> 5 & 63u, b & 31u) / vec3(31, 63, 31) * ((i & 1) == 0 ? 1 - t.x : t.x) * (i < 2 ? 1 - t.y : t.y);
    }
    GrassSpot s; s.height = mix(mix(h[0], h[1], t.x), mix(h[2], h[3], t.x), t.y); s.slope = way * vec2(mix(h[1] - h[0], h[3] - h[2], t.y), mix(h[2] - h[0], h[3] - h[1], t.x)) / m.cell;
    s.tint = pow(tint * 0.7, vec3(2.2)); s.grows = k[0].y >> 8 * (uint(t.x >= 0.5) + 2 * uint(t.y >= 0.5)) & 255u; return s;
}
// Blades of a patch that far off, the first so many of its numbers: Grass.Blades
float GrassMany(float far) { return f.grass.many * min(1, pow(f.grass.near_ / max(far, f.grass.near_), 1.2)) * clamp((f.grass.end - far) / (0.4 * f.grass.end), 0, 1); }
float GrassLumps(vec2 p)
{
    vec2 i = floor(p), u = fract(p); u = u * u * (3 - 2 * u); vec4 r;
    for (int k = 0; k < 4; k++) { ivec2 c = ivec2(i) + ivec2(k & 1, k >> 1) + 4096; r[k] = GrassUnit(GrassHash(uint(c.x) + GrassHash(uint(c.y))), 1); }
    return mix(mix(r.x, r.y, u.x), mix(r.z, r.w, u.x), u.y);
}
// Lawn.Sow: up to 12 how dense, 13 to 15 as dense and higher, beside roads
float GrassDense(uint grows) { return min(float(grows & 15u) / 12, 1); }
float GrassLush(uint grows) { return max(float(grows & 15u) - 12, 0) / 3; }
// how dense it stands round a place, without the steps of the quarter metres; none where the place isn't the ground itself but a floor over it
float GrassCover(vec3 at)
{
    GrassMap m = f.grass; vec2 q = 2 * (at.xz - m.lo) / m.cell, last = vec2(2 * (m.size - 1)); q = clamp(last - abs(last - abs(q)) - 0.5, vec2(0), last - 1.001); ivec2 c = ivec2(q); vec2 t = q - vec2(c); float all_ = 0;
    for (int i = 0; i < 4; i++)
    {
        ivec2 d = min(c + ivec2(i & 1, i >> 1), ivec2(last) - 1); uvec2 k = m.v[(d.y >> 1) * m.size.x + (d.x >> 1)]; if (abs(m.low + m.step_ * float(k.x & 65535u) - at.y) > 0.7) continue;
        all_ += GrassDense(k.y >> 8 * ((d.x & 1) + 2 * (d.y & 1)) & 255u) * ((i & 1) == 0 ? 1 - t.x : t.x) * (i < 2 ? 1 - t.y : t.y);
    }
    return all_;
}
ivec2 GrassPatch(uint piece) { return ivec2(piece & 1023u, piece >> 10 & 1023u) - 512; }

struct Blade { vec3 root, side, lean; float tall, bent; GrassSpot spot; float tone; };
// tufts of seven that lean away from their middle. What the distance takes away grows down into the ground instead of vanishing, and what is left gets a little wider
Blade BladeOf(ivec2 patch_, uint id)
{
    uint tuft = GrassHash(uint(patch_.x + 4096) + GrassHash(uint(patch_.y + 4096) * 4096u + id / 7)), h = GrassHash(tuft + id * 7919u), h2 = GrassHash(h);
    float turn = 6.2831853 * (float(id % 7) + GrassUnit(h, 0)) / 7, off = 0.02 + 0.12 * GrassUnit(h, 1); vec2 out_ = vec2(cos(turn), sin(turn));
    vec2 p = f.grass.lo + (vec2(patch_) + vec2(float(tuft & 65535u), float(tuft >> 16)) / 65535.0) * GRASS_PATCH + out_ * off;
    Blade b; b.spot = GrassAt(p); float far = distance(p, f.now.eye.xz), many = GrassMany(far), grows = GrassDense(b.spot.grows), lumps = GrassLumps(p * 0.55);
    float keep = clamp((many - float(id)) / (many * 0.25 + 1), 0, 1) * (GrassUnit(h2, 0) < grows ? 1 : 0) * smoothstep(1.1, 0.7, length(b.spot.slope));
    b.tall = keep * (0.08 + 0.065 * GrassUnit(h, 2) + 0.10 * lumps * lumps) * (0.5 + 0.5 * grows) * (1 + 0.45 * GrassLush(b.spot.grows)) * (1 + 0.012 * far);
    b.tall *= smoothstep(0.5, 0.15, f.white);       // lying snow covers it
    b.root = vec3(p.x, b.spot.height - 0.015, p.y); float across = turn + 1.5707963 + (GrassUnit(h2, 1) - 0.5) * 1.6;
    b.side = vec3(cos(across), 0, sin(across)) * ((0.013 + 0.008 * GrassUnit(h, 3)) * (1 + 0.075 * far)); b.lean = vec3(out_.x, 0, out_.y) * (0.25 + 0.65 * GrassUnit(h2, 2)); b.tone = GrassUnit(h2, 3) * 0.6 + lumps * 0.4;
    // straight before its patch is drawn with straight ones (Grass.Bent), so that nobody sees the change
    b.bent = smoothstep(8.8, 6.5, far); return b;
}
// a corner of it. 0 and 1 at the ground, 2 and 3 in the middle, 4 the tip; up: how high on the blade
vec3 BladeCorner(Blade b, uint corner, float time, out float up)
{
    if (corner == 4) up = 1; else up = corner > 1 ? 0.55 : 0; float side = corner == 4 ? 0 : (corner & 1u) == 0 ? -1 : 1, over = mix(up, up * up, b.bent);
    vec3 p = b.root + vec3(b.lean.x * b.tall * over, b.tall * up, b.lean.z * b.tall * over) + b.side * side * (b.tall > 0 ? corner > 1 ? mix(0.45, 0.8, b.bent) : 1 : 0);
    // the wind: common.glsl's gusts, quicker
    float gust = f.blow * (0.55 + 0.45 * sin(dot(p.xz, vec2(0.11, 0.06)) - time * 0.8)) * (0.35 + 0.65 * sin(time * 2.3 + dot(p.xz, vec2(1.1, 0.7))) + 0.25 * sin(time * 6.1 + b.tone * 20));
    return p + vec3(0.9, -0.12, 0.4) * (gust * 0.32 * b.tall * over);
}
uvec3 BladeTriangle(bool bent, uint t) { return !bent ? uvec3(0, 1, 4) : t == 0 ? uvec3(0, 1, 2) : t == 1 ? uvec3(2, 1, 3) : uvec3(2, 3, 4); }

// where no grass is near the map has the colour of the bare ground instead (Lawn.cs): the ash of the Wilderness, whose stones are of its own kind and lie in drifts
bool Barren(GrassSpot s) { return s.tint.g < s.tint.r * 1.12; }
struct Pebble { vec3 at; float size; uint hash; GrassSpot spot; };
Pebble PebbleOf(ivec2 patch_, uint id)
{
    Pebble s; s.hash = GrassHash(uint(patch_.x + 4096) * 31u + GrassHash(uint(patch_.y + 4096) * 4096u + id + 777u)); uint h = GrassHash(s.hash);
    vec2 p = f.grass.lo + (vec2(patch_) + vec2(float(s.hash & 65535u), float(s.hash >> 16)) / 65535.0) * GRASS_PATCH; s.spot = GrassAt(p);
    float far = distance(p, f.now.eye.xz), r = GrassUnit(h, 1), often = float(s.spot.grows >> 4) / 15; if (Barren(s.spot)) often *= smoothstep(0.45, 0.8, GrassLumps(p * 0.22)); s.size = float(id) < often * 32 ? (0.02 + 0.075 * r * r * r) * smoothstep(1, 0.75, far / f.grass.stonesEnd) * smoothstep(0.5, 0.2, f.white) : 0;
    s.at = vec3(p.x, s.spot.height, p.y); return s;
}
// 0 to 3 round the foot, 4 to 7 round the top
vec3 PebbleCorner(Pebble s, uint corner)
{
    uint h = GrassHash(s.hash + corner * 131u); bool top = corner > 3, ash = Barren(s.spot); float a = 1.5707963 * (float(corner & 3u) + 0.7 * GrassUnit(h, 0)) + GrassUnit(s.hash, 2) * 6.28, r = s.size * (top ? 0.45 + 0.3 * GrassUnit(h, 1) : 0.8 + 0.45 * GrassUnit(h, 1));
    // the foot follows the slope and lies well under the ground, whose triangles are not quite where the map has them; in the ash they have half sunk
    vec2 off = vec2(cos(a), sin(a)) * r; if (ash && top) off *= 1.25;
    return s.at + vec3(off.x, dot(off, s.spot.slope) + s.size * ((top ? 0.4 + 0.35 * GrassUnit(h, 2) : -0.6) - (ash ? 0.18 : 0.04)), off.y);
}
uvec3 PebbleTriangle(uint t) { uint i = t >> 1 & 3u, j = i + 1 & 3u; return t == 8 ? uvec3(4, 5, 6) : t == 9 ? uvec3(4, 6, 7) : (t & 1u) == 0 ? uvec3(i, j, 4 + i) : uvec3(j, 4 + j, 4 + i); }
