#include "fine.glsl"
#include "ahead.glsl"
#include "corners.glsl"
#include "looks/light.glsl"
// Puts all light together for each pixel: sun, lamps, bounced light, mirrors, windows and the air in between.
#ifdef EACH          // lighteach.comp: every pixel asks for itself, to measure what the calm places save
layout(local_size_x = 8, local_size_y = 8) in;
#else
layout(local_size_x = 16, local_size_y = 16) in;
#endif
layout(set = 0, binding = 11, rgba16f) uniform writeonly image2D light;

// the sun's edge of shadow, softer the farther away the thing that throws it (Fernando 2005)
float SunLight(vec3 at, vec3 n, vec3 face, ivec2 p)
{
    uint k = MAPS;
    for (uint i = 0; i < MAPS; i++) { vec3 d = at - f.cascades[i].sphere.xyz; if (dot(d, d) < f.cascades[i].sphere.w * 0.98) { k = i; break; } }
    if (k == MAPS) return 1;
    Cascade s = f.cascades[k];
    float size = float(textureSize(sunMap, 0).x), texel = 2 / (size * s.perMetre), metres = 1 / length(s.z.xyz);
    float side = 1 - max(dot(face, f.sun), 0);
    vec3 c = Move(s.x, s.y, s.z, at + face * texel * (0.7 + 1.8 * side));
    vec2 uv = c.xy * 0.5 + 0.5;
    if (WITHOUT_SOFT)
    {
        // ten looks for what stands in the way, each frame turned anew, as it was before
        float turn = Even(p, g.frame) * 2 * PI, widest = max(min(g.sunSize * 12, 0.6) * s.perMetre * 0.5, 2 / size), sum = 0, all_ = 0;
        for (int i = 0; i < 10; i++)
        {
            float r = sqrt((float(i) + 0.5) / 10), t = turn + float(i) * 2.39996323, d = textureLod(sunDepth, vec3(uv + vec2(cos(t), sin(t)) * r * widest, k), 0).x;
            if (d < c.z - 0.02 / metres) { sum += d; all_++; }
        }
        if (all_ == 0) return 1;
        float gap = (c.z - sum / all_) * metres, wide = clamp(gap * g.sunSize * s.perMetre * 0.5, 1.1 / size, widest), lit = 0;
        for (int j = 0; j < 12; j++)
        {
            if (j == 7 && all_ == 10 && lit == 0) return 0;
            int i = j * 5 % 12; float r = sqrt((float(i) + 0.5) / 12), t = turn + 1 + float(i) * 2.39996323;
            lit += textureLod(sunMap, vec4(uv + vec2(cos(t), sin(t)) * r * wide, k, c.z - wide * r * 0.6 / s.perMetre / metres * side), 0);
        }
        return lit / 12;
    }
    // each frame turns the looks on by the golden share and moves them in and out: any few frames together cover the edge evenly
    float turn = fract(Even(p, 0) + float(g.frame & 1023) * 0.61803399) * 2 * PI, off = fract(Even(p.yx + 47, 0) + float(g.frame & 1023) * 0.75487767), widest = min(g.sunSize * 12, 0.6) * s.perMetre * 0.5, sum = 0, all_ = 0;
    widest = max(widest, 2 / size);
    // five looks at four texels each, for what stands in the way
    for (int i = 0; i < 5; i++)
    {
        float r = sqrt((float(i) + 0.5) / 5), t = turn + float(i) * 2.39996323;
        vec4 d = textureGather(sunDepth, vec3(uv + vec2(cos(t), sin(t)) * r * widest, k), 0), on = vec4(lessThan(d, vec4(c.z - 0.02 / metres)));
        sum += dot(d, on); all_ += dot(on, vec4(1));
    }
    if (all_ == 0) return 1;
    float gap = (c.z - sum / all_) * metres, wide = clamp(gap * g.sunSize * s.perMetre * 0.5, 1.1 / size, widest), lit = 0;
    for (int j = 0; j < 12; j++)
    {
        if (j == 4 && all_ == 20 && lit == 0) return 0;        // deep in the shade: twenty texels and four looks found nothing but what throws it
        int i = j * 5 % 12;
        float r = sqrt((float(i) + off) / 12), t = turn + 1 + float(i) * 2.39996323;
        lit += textureLod(sunMap, vec4(uv + vec2(cos(t), sin(t)) * r * wide, k, c.z - wide * r * 0.6 / s.perMetre / metres * side), 0);
    }
    return lit / 12;
}

vec3 Round(vec3 at, vec3 n, vec3 v) { if (!AHEAD) return Probes(at, n, v); AheadAt(at, v); return Ahead(n); }

void Together(ivec2 p, float z, vec3 face, out vec4 y, out vec2 c, out vec4 m)
{
    // from half size: the four neighbours that lie on the same surface
    int odd = int(g.frame & 1);
    ivec2 half_ = ivec2(f.size + 1) / 2;
    vec2 q = (vec2(p) + 0.5) * 0.5 - 0.5, base = floor(q), t = q - base;
    vec3 at = PixelRay((vec2(p) + 0.5) / vec2(f.size)) * z;
    y = vec4(0); c = vec2(0); m = vec4(0); float all_ = 0;
    for (int i = 0; i < 4; i++)
    {
        ivec2 o = ivec2(i & 1, i >> 1), s = clamp(ivec2(base) + o, ivec2(0), half_ - 1);
        vec4 there = texelFetch(sheet[S_WHERE + odd], s, 0);
        if (there.w <= 0) continue;
        vec3 d = RayOf(g.now, (vec2(s) + 0.5) / vec2(half_)) * there.x - at;
        float w = (mix(1 - t.x, t.x, float(o.x)) * mix(1 - t.y, t.y, float(o.y)) + 0.01) * (exp(-abs(dot(d, face)) / (0.004 * z + 0.01)) * pow(max(dot(face, UnOcta(there.yz)), 0), 8) + 1e-5);
        y += w * texelFetch(sheet[S_GI_TMP_Y], s, 0); c += w * texelFetch(sheet[S_GI_TMP_C], s, 0).xy; m += w * texelFetch(sheet[S_MIRROR_TMP], s, 0); all_ += w;
    }
    if (all_ > 0) { y /= all_; c /= all_; m /= all_; }
}

// what glows by itself; a picture that says where is looked up again, as the surfaces' sheets have no room for it
vec3 GlowOf(uint id, vec2 uvp)
{
    uvec2 pair = f.visible.v[id >> 7];
    Object o = f.objects.v[pair.x];
    Material m = f.materials.v[o.material];
    vec3 glow = MadeGlow(m.pad2);
    if (m.glowMap == NONE) return glow;
    bool dark = (m.pad1 & MADE_DARK) != 0; if (dark && g.dark <= 0) return vec3(0);
    uvec3 t = f.triangles.v[f.clusters.v[pair.y].triangles + (id & 127u)];
    vec3 at[3], n; vec2 uv[3];
    for (int i = 0; i < 3; i++)
    {
        Vertex v = f.vertices.v[t[i]];
        at[i] = v.at; n = Unpack(v.normal); uv[i] = v.uv;
        Skinned(o, t[i], at[i], n);
        at[i] = Move(o.x, o.y, o.z, at[i]) - g.now.eye;
    }
    mat3 across = mat3(cross(at[1], at[2]), cross(at[2], at[0]), cross(at[0], at[1]));
    vec2 one = 1 / vec2(f.size);
    vec3 w = PixelRay(uvp) * across, wx = PixelRay(uvp + vec2(one.x, 0)) * across, wy = PixelRay(uvp + vec2(0, one.y)) * across;
    w /= w.x + w.y + w.z; wx /= wx.x + wx.y + wx.z; wy /= wy.x + wy.y + wy.z;
    mat3x2 uvs = mat3x2(uv[0], uv[1], uv[2]);
    vec2 u = uvs * w;
    vec3 c = textureGrad(maps[nonuniformEXT(PictureOf(m.glowMap))], u, uvs * wx - u, uvs * wy - u).rgb;
    if (dark)
    {
        if ((m.pad1 & MADE_DARK_BRIGHTEST) != 0) c *= smoothstep(0.35, 0.75, c.r) * smoothstep(0.02, 0.10, c.r - c.b);
        else { float l = Lum(c); c = vec3(l * l * 2); }        // glass of any colour, with a warm room behind it
        // a flame is never quite still: every four metres another one
        vec3 cell = floor((at[0] + g.now.eye) / 4); float t_ = g.now.time * 1.7 + dot(cell, vec3(12.9, 7.1, 31.7));
        c *= g.dark * (0.93 + 0.07 * sin(t_ * 3.1) * sin(t_ * 5.3 + 1));
    }
    return glow * c;
}

// ---- what water mirrors: whatever of it stands in the picture, taken from the frame before; the sky where nothing is met
vec3 OnWater(vec3 at, vec3 r, ivec2 p)
{
    r = normalize(vec3(r.x, max(r.y, 0.02), r.z)); vec3 sky = Sky(r), dark = min(sky, Ahead(r) * 0.6); if (g.fresh != 0) return sky;
    float t = 0.2 + 0.036 * Even(p, g.frame), was = 0, hid = 0;       // hid: how much of the way lay behind something, whose far side the picture doesn't show, like a bridge from below
    for (int i = 0; i < 34; i++, was = t, t *= 1.18)
    {
        float z; vec2 uv = Seen(g.now, at + r * t, z) + g.shift * 0.5; if (z < f.now.near || any(lessThan(uv, vec2(0))) || any(greaterThan(uv, vec2(1)))) break;
        float behind = z - FarAt(ivec2(uv * vec2(f.size))); if (behind < 0) continue; if (behind > (t - was) * 1.2 + 0.4) { if (t < 12) hid += 0.2; continue; }
        // between the last two places: closer by halves
        float a = was, b_ = t; for (int k = 0; k < 4; k++) { float m = (a + b_) * 0.5; uv = Seen(g.now, at + r * m, z) + g.shift * 0.5; if (z > FarAt(ivec2(uv * vec2(f.size)))) b_ = m; else a = m; }
        vec2 old = Seen(g.before, at + r * b_, z), edge = min(old, 1 - old); float sure = clamp(min(edge.x, edge.y) * 12, 0, 1);
        return sure > 0 ? mix(mix(sky, dark, min(hid, 1)), textureLod(sheet[S_SMOOTH + int(g.frame & 1 ^ 1)], old, 0).rgb, sure) : sky;
    }
    return mix(sky, dark, min(hid, 1));
}

// How much sun the short grass and the pebbles leave each other and the ground: they are not in the sun's maps, so five looks into the picture, two hands' breadth towards the sun. Only near the camera, where a blade is wide enough to be seen
float BladeSun(vec3 at, float far, float noise)
{
    float left = 1, wide = 0.006 + 0.0012 * far;
    for (int i = 0; i < 5; i++)
    {
        float k = (float(i) + noise + 0.1) / 5, z; vec2 uv = Seen(g.now, at + vec3(0, wide, 0) + f.sun * (0.36 * k * k + wide), z) + g.shift * 0.5; if (any(lessThan(uv, vec2(0))) || any(greaterThan(uv, vec2(1)))) break;
        float over = z - FarAt(ivec2(uv * vec2(f.size))); if (over > wide && over < 0.10 + 0.2 * k) { left = mix(0.35, 0.8, k * k); break; }
    }
    return mix(left, 1, smoothstep(9, 16, far));
}

// ---- calm places: four pixels in a square that show one flat thing ask the sun and the light worked out ahead once, a different one of them in every frame. What is asked is lined up first,
// so that the card's lanes work side by side and none waits for its neighbours (after Hable's shading of visibility buffers in lists)
const uint NOTHING = 0, CALM = 1, ROUGH_ = 2;
#ifndef EACH
shared vec4 seenAt[256]; shared uint asked, listed_[256], state[256], sunOf[256]; shared uvec4 aheadOf[256]; shared uvec2 aheadToo[256];
uint Spot(uvec2 at) { return at.y * 16 + at.x; }
void List(uint which) { listed_[atomicAdd(asked, 1)] = which; }

#endif

// whether and how much the sun reaches a pixel; one place asks the sun's map for all of them: written out for each, the program would be four times as long
float SunAt(ivec2 p, bool forFour)
{
    vec4 matter = texelFetch(sheet[S_MATTER], p, 0), facing = texelFetch(sheet[S_FACING], p, 0); uint kind = uint(matter.z * 255 + 0.5);
    vec3 n = UnOcta(facing.xy), face = UnOcta(facing.zw), at = g.now.eye + PixelRay((vec2(p) + 0.5) / vec2(f.size)) * FarAt(p);
    bool own = (KINDS & 128) != 0 && matter.w > 0.5 && kind < TOWN, land = (KINDS & 64) != 0 && kind == K_GROUND; float nl = dot(n, f.sun), turned = land ? nl : dot(face, f.sun);
    bool faces = (nl > 0 || forFour) && turned > 0, leaf = (KINDS & 16) != 0 && kind == LEAVES && nl < 0;       // the four may have bumps that face away each by itself
    // whether the sun reaches the player is asked over their head
    return faces || leaf ? SunLight(own ? g.now.eye + vec3(0, 0.6, 0) : at, n, leaf && dot(face, f.sun) <= 0 ? -face : land ? n : face, p) : 0;
}

#ifndef EACH
void Ask(ivec2 corner, uint me)
{
    ivec2 p = corner + ivec2(me & 15, me >> 4);
    // what each pixel shows
    if (me == 0) asked = 0;
    bool there = all(lessThan(p, ivec2(f.size))) && texelFetch(hardIds, p, 0).x != NONE;
    if (there)
    {
        vec4 matter = texelFetch(sheet[S_MATTER], p, 0); vec2 facing = texelFetch(sheet[S_FACING], p, 0).zw; uint kind = uint(matter.z * 255 + 0.5);
        there = kind != M_BARE && kind != M_FLAME && kind != M_GLASS;
        // leaves and what hangs before the eye are never calm
        seenAt[me] = vec4(FarAt(p), facing, there ? (kind == K_FOLIAGE || kind >= TOWN || (KINDS & 128) != 0 && matter.w > 0.5 ? -1 : float(kind)) : -2);
    }
    else seenAt[me] = vec4(0, 0, 0, -2);
    barrier();
    uvec2 at = uvec2(me & 15, me >> 4), first = at & ~1u, turn = uvec2(g.frame & 1, (g.frame >> 1 ^ g.frame) & 1); uint lead = Spot(first + turn);
    vec4 a = seenAt[Spot(first)], b_ = seenAt[Spot(first + uvec2(1, 0))], c = seenAt[Spot(first + uvec2(0, 1))], d = seenAt[Spot(first + 1)];
    // one flat thing: it faces one way, and one over the distance runs straight across it
    vec4 near = 1 / max(vec4(a.x, b_.x, c.x, d.x), 1e-6);
    bool calm = a.w >= 0 && a.w == b_.w && a.w == c.w && a.w == d.w && max(max(distance(a.yz, b_.yz), distance(a.yz, c.yz)), distance(a.yz, d.yz)) < 0.02
        && abs(near.x + near.w - near.y - near.z) < 0.002 * near.x && max(max(abs(near.x - near.y), abs(near.x - near.z)), abs(near.x - near.w)) < 0.03 * near.x;
    state[me] = seenAt[me].w == -2 ? NOTHING : calm ? CALM : ROUGH_;
    if (state[me] == ROUGH_ || calm && me == lead) List(me);
    for (uint round_ = 0; round_ < 2; round_++)
    {
        barrier();
        if (me < asked)
        {
            uint which = listed_[me]; ivec2 q = corner + ivec2(which & 15, which >> 4);
            sunOf[which] = floatBitsToUint(SunAt(q, state[which] == CALM));
            if (AHEAD && round_ == 0)
            {
                AheadAt(g.now.eye + PixelRay((vec2(q) + 0.5) / vec2(f.size)) * FarAt(q), UnOcta(texelFetch(sheet[S_FACING], q, 0).zw));
                aheadOf[which] = uvec4(packHalf2x16(aheadAll.rg), packHalf2x16(vec2(aheadAll.b, aheadR.x)), packHalf2x16(aheadR.yz), packHalf2x16(aheadG.xy)); aheadToo[which] = uvec2(packHalf2x16(vec2(aheadG.z, aheadB.x)), packHalf2x16(aheadB.yz));
            }
        }
        barrier();
        if (round_ == 1) break;
        if (me == 0) asked = 0;
        barrier();
        // at the edge of a shadow each of the four asks for itself: where the one that asked is half lit, or the next four over in any direction see another sun (thin shadows slip between two that ask)
        if (state[me] == CALM && me != lead)
        {
            uint sun = sunOf[lead]; bool edge = sun != 0 && sun != floatBitsToUint(1.0);
            for (int k = 0; k < 9 && !edge; k++)
            {
                ivec2 to = ivec2(first) + ivec2(k % 3 - 1, k / 3 - 1) * 2; if (k == 4 || any(lessThan(to, ivec2(0))) || any(greaterThan(to, ivec2(14)))) continue;
                uint other = Spot(uvec2(to) + turn); edge = state[other] == CALM && sunOf[other] != sun;       // whoever asked first stays calm, so nobody writes here meanwhile
            }
            if (edge) { state[me] = ROUGH_; List(me); } else sunOf[me] = sun;
        }
    }
    if (AHEAD)
    {
        uint from = calm ? lead : me; uvec4 k = aheadOf[from]; uvec2 l = aheadToo[from]; vec2 q[6] = vec2[6](unpackHalf2x16(k.x), unpackHalf2x16(k.y), unpackHalf2x16(k.z), unpackHalf2x16(k.w), unpackHalf2x16(l.x), unpackHalf2x16(l.y));
        aheadAll = vec3(q[0], q[1].x); aheadR = vec3(q[1].y, q[2]); aheadG = vec3(q[3], q[4].x); aheadB = vec3(q[4].y, q[5]);
    }
}

#endif

void main()
{
    ivec2 p = ivec2(gl_GlobalInvocationID.xy); uint me = gl_LocalInvocationIndex;
#ifndef EACH
    Ask(p - ivec2(me & 15, me >> 4), me); float sunHere = uintBitsToFloat(sunOf[me]);
#endif
    if (any(greaterThanEqual(p, ivec2(f.size)))) return;
    vec2 uvp = (vec2(p) + 0.5) / vec2(f.size);
    vec3 ray = PixelRay(uvp), way = normalize(ray), v = -way, colour; float shot = 0;       // how much of this light is of lamps that come and go
    float z = FarAt(p);
    vec4 matter = texelFetch(sheet[S_MATTER], p, 0);
    uint kind = uint(matter.z * 255 + 0.5);
    if (texelFetch(hardIds, p, 0).x == NONE) { colour = Styled() ? TownSky(way, 2 / (f.now.fy * float(f.size.y))) : Sky(way) + SkyFaces(way); z = 1e5; if (LOOK > 0) LookSky(way, colour); }
    else
    {
        vec4 a_ = texelFetch(sheet[S_ALBEDO], p, 0), facing = texelFetch(sheet[S_FACING], p, 0);
        vec3 albedo = a_.rgb * a_.rgb, n = UnOcta(facing.xy), face = UnOcta(facing.zw), at = g.now.eye + ray * z;
        float rough = matter.x, metal = matter.y, open = a_.a, a2 = max(pow(rough, 4), 0.0005);
        float nv = max(dot(n, v), 0.02);
        if (kind == M_BARE) colour = albedo;
        else if (kind == M_FLAME) colour = albedo * vec3(9, 5.2, 2.2);
        else if ((KINDS & 16) != 0 && kind >= TOWN && matter.w > 0) { float edge = 0.04 + 0.96 * pow(1 - nv, 5); colour = albedo * (matter.w * matter.w * SHINE) + edge * Round(at, reflect(-v, n), v) * 0.6; }
        else if (kind == M_GLASS)
        {
            // old glass: each pane leans its own way
            colour = Window(GlassColour(albedo), way);
            float edge = 0.04 + 0.96 * pow(1 - nv, 5);
            colour = colour * (1 - edge) + edge * Round(at, reflect(-v, n), v) * 0.6;
        }
        else
        {
            vec3 diffuse = albedo * (1 - metal), spec = mix(vec3(0.04), albedo, metal);
            float corner = Corners(p);
            // hands and weapons, of which more below
            bool own = (KINDS & 128) != 0 && matter.w > 0.5 && kind < TOWN;
            if (Styled() && !own) corner *= corner * corner;       // firmly, as painters do: sacks and wheels stand on the road
            open = min(open, corner);
            float under = (g.options & OPT_BODIES) != 0 && !own ? 1 - FromHalf(sheet[S_UNDER], p) : 1;      // what bodies keep off
            if (Styled() || AHEAD) under *= under;       // painters plant things more firmly than the sun does
            vec4 y = vec4(0); vec2 c = vec2(0); vec4 m = vec4(0); if (!AHEAD) Together(p, z, face, y, c, m);
#ifdef EACH
            if (AHEAD) AheadAt(at, face);
#endif
            // the light on this facing, from the light on the flat triangle and the side it mostly comes from
            vec3 lean = y.xyz - face * dot(face, y.xyz);
            float l = clamp(y.w + 8.0 / 3 * dot(lean, n), y.w * 0.15, y.w * 2.2);
            vec3 around = max(FromYcc(vec3(y.w, c)), vec3(0)); around *= under * l / max(y.w, 1e-6);
            if (AHEAD) around = Ahead(n) * under;
            // corners stay a little warm: light bounces in them too (Jimenez and others 2016)
            vec3 warm = max(vec3(open), ((open * (2.0404 * albedo - 0.3324) + (-4.7951 * albedo + 0.6417)) * open + (2.7552 * albedo + 0.6903)) * open);
            // what glows by itself
            vec3 thin = vec3(0); float fuzz = 0;
            if ((KINDS & 64) != 0 && kind >= MADE && kind < TOWN)
            {
                colour = GlowOf(texelFetch(hardIds, p, 0).x, uvp);
                if (kind == K_FOLIAGE) thin = albedo * vec3(0.9, 1.1, 0.5);           // sun through leaves
                if (kind == K_SKIN) thin = albedo * vec3(0.42, 0.10, 0.05);            // and a little through skin, red
                if (kind == K_CLOTH || kind == K_FELT) { fuzz = kind == K_FELT ? 0.6 : 0.3; spec *= 0.5; }
            }
            else colour = vec3(0);
            colour += diffuse * around * warm;

            vec3 r = reflect(-v, n), sheen = SheenSum(spec, rough, nv);
            // rough surfaces: the same gathered light, looked up the way they mirror
            float lr = clamp(y.w + 8.0 / 3 * dot(lean, r) * mix(1.6, 1, rough), y.w * 0.1, y.w * 3);
            vec3 soft = max(FromYcc(vec3(y.w, c)), vec3(0)) * (lr / max(y.w, 1e-6)); if (AHEAD) soft = Ahead(r);
            vec3 mirrored = mix(m.rgb, soft, (g.options & OPT_MIRROR) != 0 ? smoothstep(0.45, 0.58, rough) : 1.0);
            if (AHEAD && (KINDS & 64) != 0 && kind == K_WATER && !WITHOUT_RIVER && face.y > 0.7)
            {
                mirrored = OnWater(at, r, p);
                // small waves blur a bright cloud: as a mirror each ripple would show it whole or not at all, one white patch with a hard end
                if (!WITHOUT_SHORE) { vec3 most_ = 1.5 * soft; mirrored = mix(mirrored, min(mirrored, most_), 0.8) * (1 - 0.45 * g.dark); }
            }
            // rain: puddles mirror like the river, wet stone a little
            else if (AHEAD && g.wet > 0 && face.y > 0.8 && rough < 0.5) mirrored = mix(mirrored, OnWater(at, r, p), smoothstep(0.5, 0.1, rough));
            float shut = clamp(pow(nv + open, exp2(-16 * rough - 1)) - 1 + open, 0, 1);
            // hands and weapons: dark steel in a dark hall has to be readable and stand out from the floor, so what is around them counts for more, and is less tinted
            if (own)
            {
                mirrored = 1.8 * max(mirrored, 0.8 * soft); mirrored = mix(mirrored, vec3(dot(mirrored, vec3(0.2126, 0.7152, 0.0722))), 0.5);
                vec3 grey = vec3(dot(around, vec3(0.2126, 0.7152, 0.0722)));
                colour = 2.3 * diffuse * mix(around, grey, 0.5) * warm;
            }
            colour += sheen * mirrored * shut;

            if (fuzz > 0) colour += sqrt(albedo) * around * open * (fuzz * pow(1 - nv, 3));      // loose fibres catch light at the edges
            float nl = dot(n, f.sun);
            if ((KINDS & 64) != 0 && thin != vec3(0))
            {
                // light that comes in on one side and out on the other, softly past the edge of the shadow
                float wrap = kind == K_FOLIAGE ? clamp(-nl, 0, 1) * 0.6 + 0.25 * pow(max(dot(way, f.sun), 0), 4) : clamp((nl + 0.4) / 1.96, 0, 1) - max(nl, 0) * 0.5;
                if (wrap > 0) colour += f.sunColour * Between(at) * thin * wrap * SunLight(at + f.sun * (kind == K_FOLIAGE ? 0.05 : 0.02), f.sun, f.sun, p);
            }
            // The land has large triangles: under a low sun each would go dark by itself, in its own shadow. So it throws none (Stream.cs) and is lit as the rounded hill it stands for.
            bool land = (KINDS & 64) != 0 && kind == K_GROUND; float turned = land ? nl : dot(face, f.sun);
            bool faces = nl > 0 && turned > 0, leaf = (KINDS & 16) != 0 && kind == LEAVES && nl < 0;
#ifdef EACH
            float sun = faces || leaf ? SunAt(p, false) : 0;
#else
            float sun = faces || leaf ? sunHere : 0;
#endif
            if (faces)
            {
                float lit = own && sun > 0 ? sun * OwnSun(OwnTrue(f.now, ray * z), face, Even(p, g.frame)) : sun;
                lit *= smoothstep(0, land ? 0.2 : 0.1, turned);
                if (land && !WITHOUT_GRASS && lit > 0 && z < 16 && f.white < 0.5) lit *= BladeSun(at, z, Even(p, g.frame));
                if ((KINDS & 1024) != 0 && lit > 0 && !own && g.sureSun != 0 && Blocked(at + face * (0.01 + 0.001 * z), f.sun, 200, SOLID)) lit = 0;
                if (lit > 0)
                {
                    vec3 h = normalize(f.sun + v), fr = spec + (1 - spec) * pow(1 - max(dot(h, v), 0), 5);
                    float glint = Sheen(own ? max(a2, 0.06) : a2, max(dot(n, h), 0), nv, nl) * PI;
                    if ((KINDS & 64) != 0 && !WITHOUT_SHORE && kind == K_WATER) glint = glint / (1 + glint * 0.05);       // a crest is brushed on, not blinding: so glints thin out towards their edges instead of filling one white patch
                    colour += f.sunColour * Between(at) * (lit * nl) * (diffuse * (1 - fr) + fr * glint);
                }
            }
            if (leaf) colour += f.sunColour * albedo * (0.45 * -nl * sun);
            // a player finds their own character at a glance: light from the sky catches the outline
            if ((KINDS & 16) != 0 && kind == HERO) { float e = 1 - nv; colour += f.look.rim.rgb * (f.look.rim.a * 0.45 * e * e * e * clamp(n.y * 0.6 + 0.55, 0, 1) * open * (0.35 + min(Lum(albedo), 0.35))); }
            if (f.lampCount > 0)
            {
                // Their matte light came with the gathered light; here only their glint. But lamps that come and go, a shot or a blast, are wholly lit here,
                // for what is gathered remembers: they would come up late and stay behind as ghosts.
                vec3 flash = vec3(0), strongest = vec3(0); float most = 0;
                uint near = (uint(p.y) / TILE * ((f.size.x + TILE - 1) / TILE) + uint(p.x) / TILE) * LAMP_WORDS, here = LampsNear(at);
                float a3 = max(a2, 0.004);
                for (uint k = 0; k < (f.lampCount + 31) / 32; k++)
                    for (uint bits = f.tiles.v[near + k] & f.lampCells.v[here + k]; bits != 0; bits &= bits - 1)
                    {
                        uint which = k * 32 + findLSB(bits);
                        Lamp q = f.lamps.v[which];
                        vec3 d = q.at - at; float d2 = dot(d, d), fall = d2 / (q.range * q.range);
                        if (fall >= 1) continue;
                        vec3 to = d * inversesqrt(d2), h = normalize(to + v); float ln = dot(n, to);
                        if (ln <= 0) continue;
                        if (AHEAD && q.closest < 0) { float gets = LampGets(uint(-1 - q.closest), at + face * 0.04, q.at); if (gets <= 0) continue; ln *= gets; }
                        fall = 1 - fall * fall;
                        vec3 glint = q.colour * (fall * fall / max(d2, 0.05) * ln * open) * (spec + (1 - spec) * pow(1 - max(dot(h, v), 0), 5)) * Sheen(a3, max(dot(n, h), 0), nv, ln) * PI;
                        if (own) glint *= 2.5;       // a warm edge from the street's lamps: glove and gun belong in the same light
                        if (!AHEAD) if (which < g.steady || which >= g.steadyFrom) { colour += glint; continue; }
                        vec3 c = diffuse * q.colour * (fall * fall / max(d2, max(ClosestOf(q), 0.01)) * ln) + glint;
                        flash += c;
                        if (Lum(c) > most) { most = Lum(c); strongest = d; }
                    }
                // one ray, to the strongest of them, and only where it shows
                if (most > 0)
                {
                    float far = length(strongest);
                    uint in_ = f.objects.v[f.visible.v[texelFetch(hardIds, p, 0).x >> 7].x].body == NONE ? SOLID | BODY_ : SOLID;
                    if ((KINDS & 1024) != 0 && !own && far > 0.3 && most > 0.03 * Lum(colour) && Blocked(at + face * (0.012 + 0.0012 * z), strongest / far, far - 0.25, in_)) flash *= 1 - most / max(Lum(flash), 1e-6);
                    colour += flash; if (!AHEAD) shot = Lum(flash) / max(Lum(colour), 1e-6);
                }
            }
            if (LOOK > 0) LookLight(LookLit(albedo, n, face, v, at, around, rough, metal, open, sun, z, kind, f.materials.v[f.objects.v[f.visible.v[texelFetch(hardIds, p, 0).x >> 7].x].material].pad1 >> 24), colour);
        }
    }
    if (Styled()) colour += TownFires(g.now.eye, way, z * length(ray), g.now.time);
    if ((g.options & OPT_FOG) != 0)
    {
        float k = log(clamp(z, 0.3, g.fogFar) / 0.3) / log(g.fogFar / 0.3);
        vec2 j = (Even2(p, g.frame) - 0.5) / vec2(FOG_X, FOG_Y);
        vec4 air = textureLod(cloud[C_SUM], vec3(uvp + j, k - 0.5 / float(FOG_Z)), 0);
        if (Styled() && z > 9e4) air = mix(vec4(0, 0, 0, 1), air, 0.4);           // the sky's picture has its own haze
        colour = colour * air.a + air.rgb;
    }
    if (any(isnan(colour)) || any(isinf(colour))) colour = vec3(0);       // one such pixel would spread over the picture with the glow, and stay
    imageStore(light, p, vec4(min(colour, vec3(4000)), 1 - shot * 0.9));
}
