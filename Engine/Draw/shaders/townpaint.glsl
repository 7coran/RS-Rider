// The style street's materials and sky (Docs/Trials/pc/scene), for both ways of lighting: town.glsl and Light/shaders.
// A vertex also carries: open sky at the corner, surface, a number per part, sway (Frame.what). Surfaces 0 to 11 are painted tiles, one map each.
const uint TOWN = 64, BODY = 65, LEAVES = 66, HERO = 67;       // HERO: the player's own body, in what the finer lighting keeps for a pixel
const float SHINE = 16;        // the brightest that a window or a flame is kept
#define L f.look
// which style is fixed when the programs are made (Scene.Surfaces, bits 12 and 13; WHICH is what the program calls them): the paint of the other two is left out
const uint STYLE = WHICH >> 12 & 3;
#define RGB8(r, g, b) vec3(r / 255.0, g / 255.0, b / 255.0)
vec3 Lin(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), greaterThan(c, vec3(0.04045))); }
float Hash1(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
// of whole numbers: neighbours reach a shared corner by different sums, and must still agree on it to the last bit
float Hash3(vec3 c)
{
    uvec3 q = uvec3(ivec3(round(c))) * uvec3(0x9E3779B1u, 0x85EBCA77u, 0xC2B2AE3Du);
    uint h = q.x ^ q.y ^ q.z;
    h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
    h = (h ^ (h >> 12)) * 0x297A2D39u;
    return float((h ^ (h >> 15)) >> 8) / 16777216.0;
}
float Noise(vec2 p)
{
    vec2 c = floor(p), t = p - c;
    t = t * t * (3 - 2 * t);
    return mix(mix(Hash3(c.xyx), Hash3((c + vec2(1, 0)).xyx), t.x), mix(Hash3((c + vec2(0, 1)).xyx), Hash3((c + 1).xyx), t.x), t.y);
}

vec3 TownSky(vec3 d, float pixel)
{
    vec3 s = L.disc.xyz, c = mix(L.low.rgb, L.top.rgb, pow(clamp(d.y * 2.6, 0, 1), 0.7)), side = normalize(cross(vec3(0, 1, 0), s)), up = cross(s, side);
    float far = acos(clamp(dot(d, s), -1, 1)) / L.disc.w, turn = atan(dot(d, up), dot(d, side)), edge = pixel / L.disc.w + 1e-3;
    vec3 q = d * 90;
    c += step(0.9965, Hash3(floor(q))) * clamp(1 - 3.2 * length(fract(q) - 0.5), 0, 1) * clamp(d.y * 6, 0, 1) * L.stars * 1.2;
    if (L.eclipse > 0.5)
    {
        float ray = 0.4 * cos(turn * 5 + 1) + 0.5 * cos(turn * 9 + 4) + 0.5 * cos(turn * 17 + 2.3) + 0.35 * cos(turn * 31 + 5.1), past = max(far - 1, 0);
        c += L.rays.rgb * (1.1 * exp(-past / (0.6 + 0.46 * clamp(ray + 0.3, 0, 2))) + exp(-past * 6.2) + 0.28 * exp(-far / 5.9));
        c += mix(L.rays.rgb, vec3(1), 0.5) * (2.2 * exp(-past * 26) + 1.2 * exp(-past * 9) * clamp(0.4 + 0.6 * sin(turn * 3 + 1.2), 0, 1));
        c = mix(vec3(0.0018, 0.0024, 0.008), c, smoothstep(1 - edge, 1 + edge, far));
    }
    else
    {
        vec2 q2 = vec2(dot(d, side), dot(d, up)) / L.disc.w;
        float seas = smoothstep(0.42, 0.62, Noise(q2 * 1.9 + 4.2) * 0.65 + Noise(q2 * 5.1 + 1.7) * 0.35), limb = sqrt(clamp(1 - far * far, 0, 1));
        vec3 face = L.stars > 0 ? L.rays.rgb * (0.40 + 0.35 * limb) * (1 - 0.38 * seas) : L.rays.rgb * 1.5;
        c = mix(face, c, smoothstep(1 - edge, 1 + edge, far)) + L.rays.rgb * (0.10 * exp(-far / 1.6) + 0.05 * exp(-far / 6));
    }
    if (L.cloud.a > 0)
    {
        vec2 p = d.xz / (abs(d.y) + 0.22) * vec2(1.1, 1.7) + 7;
        float n = Noise(p) * 0.5 + Noise(p * 2.1 + 3) * 0.27 + Noise(p * 4.3 + 9) * 0.15 + Noise(p * 8.7 + 1) * 0.08, disc = 1 - smoothstep(1, 1.6, far);
        c = mix(c, (L.cloud.rgb + L.rays.rgb * 0.05 * exp(-far / 4)) * (STYLE == 2 ? 0.55 + 0.9 * smoothstep(0.35, 0.75, n) : 0.5 + n), smoothstep(0.62 - 0.4 * L.cloud.a, (STYLE == 2 ? 0.70 : 0.85) - 0.3 * L.cloud.a, n) * smoothstep(0.05, 0.4, d.y) * (1 - disc) * min(1, L.cloud.a * 1.4));
    }
    return c;
}

const float Metres[12] = { 3.72, 3.2, 2.08, 4.0, 2.0, 2.0, 2.4, 2.4, 2.4, 2.4, 3.8, 2.88 };
const vec2 Stray[12] = { vec2(0.10, 0), vec2(0.10, 0), vec2(0.20, 0), vec2(0.5, 0), vec2(0.08, 0.12), vec2(0.25, 0.25), vec2(0.12, 0.45), vec2(0.15, 0), vec2(0.2, 0), vec2(0.1, 0), vec2(0, 0), vec2(0, 0) };
const vec3 PlainColour[12] = {
    RGB8(46, 44, 46), RGB8(40, 52, 56), RGB8(72, 62, 50), RGB8(74, 78, 44),
    RGB8(62, 58, 92), RGB8(46, 62, 120), RGB8(82, 70, 98), RGB8(64, 104, 116),
    RGB8(92, 88, 98), RGB8(64, 132, 160), RGB8(142, 110, 72), RGB8(118, 150, 52) };
const vec3 Cloths[15] = {
    RGB8(112, 20, 18), RGB8(74, 62, 50), RGB8(96, 16, 18), RGB8(84, 22, 22), RGB8(54, 44, 44),
    RGB8(98, 46, 138), RGB8(150, 142, 190), RGB8(40, 66, 140), RGB8(150, 58, 116), RGB8(54, 116, 140),
    RGB8(196, 48, 36), RGB8(236, 206, 146), RGB8(46, 96, 172), RGB8(226, 158, 44), RGB8(70, 142, 74) };
const vec3 Golds[3] = { RGB8(150, 112, 58), RGB8(196, 200, 226), RGB8(236, 178, 66) };
const vec3 Fires[6] = { RGB8(255, 170, 82), RGB8(206, 74, 24), RGB8(255, 176, 214), RGB8(150, 62, 206), RGB8(255, 214, 128), RGB8(240, 128, 44) };
const vec3 Panes[3] = { RGB8(34, 38, 42), RGB8(46, 48, 96), RGB8(62, 92, 122) };
const vec3 Paved[3] = { RGB8(54, 52, 53), RGB8(74, 72, 90), RGB8(150, 140, 142) }, Moss[3] = { RGB8(58, 62, 38), RGB8(58, 92, 112), RGB8(108, 132, 52) }, Dirt[3] = { vec3(0.42, 0.40, 0.38), vec3(0.56, 0.50, 0.72), vec3(0.74, 0.70, 0.80) };

// a spot on a triangle: where, how that changes to the next pixel across and down, and the same for the picture (v runs up)
struct Dab { vec3 world, normal, face, eye, px, py; vec2 uv, ux, uy; vec3 what; };

vec4 Tile(uint map, vec2 uv, vec2 ux, vec2 uy) { return textureGrad(maps[nonuniformEXT(map)], vec2(uv.x, -uv.y), vec2(ux.x, -ux.y), vec2(uy.x, -uy.y)); }

vec3 Lean(vec3 n, Dab s, vec2 lean, float much)
{
    vec3 a = cross(s.py, n), b = cross(n, s.px);
    float way = dot(a, s.px) < 0 ? -1 : 1;
    vec3 t = a * s.ux.x + b * s.uy.x, u = a * s.ux.y + b * s.uy.y;
    return normalize(n + (t * (lean.x * inversesqrt(max(dot(t, t), 1e-20))) + u * (lean.y * inversesqrt(max(dot(u, u), 1e-20)))) * (much * way));
}

// one window's light: a third of the rooms are dim, and no two burn quite the same colour
vec3 WindowLight(vec2 home, float piece, float room)
{
    float a = Hash1(vec2(piece * 57, Hash1(home))), b = Hash1(vec2(piece * 91 + 3, Hash1(home + 2.1)));
    bool lamp = piece > 0.999, mine = L.own.x > 0;
    if (lamp ? L.lit < 0.3 : a > L.lit * (mine ? 0.7 : 1)) return vec3(0);        // 1: a street lamp, never dark at night
    vec3 c = mix(Lin(Fires[STYLE * 2 + 1]) * 0.5, Lin(Fires[STYLE * 2]), room * room);
    c = mix(c, c * (STYLE == 1 ? vec3(0.75, 0.9, 1.25) : vec3(1.05, 1.02, 1.3)), smoothstep(0.6, 1, b));
    // a hearth burns red, a candle low, a good lamp nearly white
    if (mine && !lamp) return c * mix(vec3(1.25, 0.62, 0.34), vec3(0.92, 1.12, 1.5), smoothstep(0.1, 0.9, Hash1(home + piece * 13))) * (room * L.glow * (b < 0.5 ? 0.14 + 0.5 * b : 0.35 + 0.75 * b));
    return c * (room * L.glow * (b < 0.35 ? 0.35 + b : 0.75 + 0.5 * b));
}

const float Worn[12] = { 0.62, 0.66, 0.60, 0.80, 0.58, 0.55, 0.50, 0.34, 0.42, 0.30, 0.42, 0.40 };       // how rough the raised, worn part of each surface is where materials are real
struct Paintwork { vec3 colour, normal, glow; float rough, metal, through, open; };
Paintwork TownPaint(Object o, Material m, Dab s)
{
    uint style = STYLE;
    vec3 n = s.normal, colour, glow = vec3(0);
    float open = s.what.x, piece = s.what.z, rough = 0.8, metal = 0, through = 0;
    if (m.kind == TOWN)
    {
        uint kind = uint(s.what.y * 255 + 0.5);
        vec2 home = floor(vec2(o.x.w, o.z.w) * 4 + 0.5);
        float house = Hash1(home), house2 = Hash1(home + 7.3);
        bool flat_ = abs(n.y) > 0.7;
        vec2 along = flat_ ? s.world.xz : vec2(s.world.x + s.world.z, s.world.y), ax = flat_ ? s.px.xz : vec2(s.px.x + s.px.z, s.px.y), ay = flat_ ? s.py.xz : vec2(s.py.x + s.py.z, s.py.y);
        vec3 wide = Tile(m.extra, along / 9, ax / 9, ay / 9).rgb, mild = textureLod(maps[nonuniformEXT(m.extra)], along / 9, 4.5).rgb;
        float low = flat_ ? 0 : clamp(1 - (s.world.y - 0.1 + (wide.y - 0.5) * 1.6) / 1.7, 0, 1);
        if (kind < 12)
        {
            float size = Metres[kind];
            bool mine = L.own.x > 0;        // a variant of a style
            if (mine) size = (kind == 11 ? L.own.x : size) * (kind < 3 || kind > 9 || kind == 7 || kind == 8 ? L.own.w : 1);
            vec2 uv = s.uv / size + (kind == 5 || kind == 6 ? 0 : house);
            colour = Tile(m.map + kind, uv, s.ux / size, s.uy / size).rgb;
            vec4 shape = Tile(m.facing + kind, uv, s.ux / size, s.uy / size);
            rough = shape.a;
            n = Lean(n, s, shape.rg * 2 - 1, style == 2 ? (0.7 + 0.3 * L.own.y) * (mine && kind == 4 ? 0.35 : 1) : kind == 11 ? 0.6 : 1);
            if (L.own.y > 0)
            {
                // where the light is real, less of it is painted on; what stands out is worn smooth, joints stay rough
                vec3 soft = textureLod(maps[nonuniformEXT(m.map + kind)], vec2(uv.x, -uv.y), 6).rgb;
                colour *= mix(1, clamp(dot(soft, vec3(1)) / max(dot(colour, vec3(1)), 1e-3), 0.55, 1.6), 0.42 * L.own.y);
                rough = mix(rough, Worn[kind] + 0.35 * (1 - smoothstep(0.35, 0.8, shape.b)), L.own.y);
            }
            vec2 stray = Stray[kind];
            colour *= 1 + (house - 0.5) * stray.x + (piece - 0.5) * stray.y;
            if (kind == 3) colour *= style == 0 ? mix(vec3(0.95, 0.86, 0.74), vec3(0.78, 0.86, 0.92), house2) : style == 1 ? mix(vec3(0.84, 0.82, 1.08), vec3(1.08, 0.84, 0.98), house2) : house2 < 0.5 ? mix(vec3(1.02, 0.94, 0.78), vec3(1.06, 0.80, 0.62), house2 * 2) : mix(vec3(0.84, 0.95, 0.94), vec3(1.06, 1, 0.9), house2 * 2 - 1);
            colour *= 1 + (wide.x - 0.5) * (style == 2 ? 0.30 : 0.55);
            // carved stone and beams keep the paint's brushwork but lose its veins, which ran across every shape; worn edges are lighter
            if (style == 2 && kind == 4) colour = mine ? mix(colour, Lin(RGB8(186, 184, 180)) * (0.62 + 0.28 * shape.b + 0.35 * (mild.y - 0.5) + 0.3 * wide.x), 0.92) : mix(colour, Lin(RGB8(214, 192, 158)) * (0.55 + 0.6 * shape.b), 0.78);
            if (style == 2 && (kind == 5 || kind == 6)) colour = mix(colour, Lin(mix(mix(RGB8(92, 58, 40), RGB8(140, 92, 54), house2), RGB8(172, 124, 76), piece * piece)) * (0.45 + 0.8 * shape.b), 0.62);
            if (style != 2 && (kind == 5 || kind == 6)) colour = mix(colour, Lin(style == 0 ? mix(RGB8(56, 44, 35), RGB8(88, 71, 56), piece) : mix(RGB8(74, 60, 88), RGB8(118, 96, 122), piece)) * (0.5 + 0.7 * shape.b), 0.55);        // calmer grain
            if (kind == 4 || kind == 5) colour *= 1 + 0.35 * smoothstep(0.8, 1, open);
            if (kind < 7)
            {
                vec2 k = vec2(0.45, 0.035);
                float streak = abs(n.y) > 0.6 ? 0 : smoothstep(0.54, 0.76, Tile(m.extra, along * k, ax * k, ay * k).g);
                bool wood = kind == 5 || kind == 6;
                colour *= mix(vec3(1), mix(Dirt[style], vec3(0.40, 0.38, 0.40), L.own.z), clamp(streak * (wood ? 0.3 : mine && kind == 4 ? 0.3 : 0.6) * (1 + L.own.z) + low * (style == 2 ? 0.45 + 0.4 * L.own.z : 0.75), 0, 1));
                float foot = clamp(1 - (s.world.y - 0.12) / 0.7, 0, 1) * clamp((s.world.y - 0.15) * 12, 0, 1);         // moss keeps to the foot of a wall and to corners
                if (!wood && !(mine && kind == 4 && s.world.y > 1.2)) colour = mix(colour, Lin(Moss[style]) * (0.6 + shape.b), (mine ? smoothstep(0.88, 1.12, foot * 0.34 + (wide.z - 0.5) * 1.5 + 0.40 + (1 - shape.b) * 0.22 + (1 - open) * 0.2) * smoothstep(0, 0.25, foot) * 0.6       // in tufts, joints first
                    : smoothstep(0.66, 0.98, foot * 0.42 + wide.z * 0.62 + mild.x * 0.18 + (1 - open) * 0.2) * 0.55));
            }
            else if (kind > 9)
            {
                // a street is never one floor: stretches mended with larger slabs, dirt trodden in between, tracks of wheels
                vec2 q = s.world.xz, qx = s.px.xz, qy = s.py.xz;
                vec4 broad = Tile(m.extra, q / 23, qx / 23, qy / 23);
                bool road = s.world.y < 0.09;
                colour = mix(colour, Lin(Paved[style]) * (0.45 + 0.75 * shape.b), L.calm);
                colour *= 0.72 + 0.56 * broad.y;
                float bend = (broad.z - 0.5) * 1.6, track = 0;
                if (road)
                {
                    bool side_ = q.y > -1.9;            // the side street runs the other way
                    float across = side_ ? q.x + 4.5 : q.y + 9.1, lane = abs(abs(across + bend) - 2.4);
                    track = smoothstep(0.42, 0.12, abs(lane - 0.75)) * (0.4 + 0.8 * mild.x);
                }
                float dirt = clamp(smoothstep(0.50, 0.85, mild.x * 0.7 + broad.z * 0.5) * (style == 2 ? 0.5 : 0.9) + track * (style == 2 ? 0.35 : 0.55) + (1 - open) * 0.9, 0, 1) * (1.15 - 0.75 * shape.b);
                vec3 soil = Lin(PlainColour[style * 4 + 2]) * (0.45 + 0.4 * wide.y);
                colour = mix(colour, soil, clamp(dirt, 0, 1) * 0.8);
                rough = mix(rough, 0.95, clamp(dirt, 0, 1) * 0.7);
                float pool = L.wet * smoothstep(0.47, 0.62, mild.y * 0.62 + broad.x * 0.36 + track * 0.12 - shape.b * 0.22 + 0.06) * float(road);
                float damp = L.wet * 0.45;
                colour *= 1 - 0.5 * max(pool, damp);
                rough = mix(rough * (1 - 0.18 * damp), L.own.x > 0 ? 0.13 : 0.05, pool);
                n = normalize(mix(n, vec3(0, 1, 0), pool * 0.97));
                // what is smaller than a pixel counts as roughness, or every stone's edge glitters far off
                float small = clamp((log2(max(length(s.ux), length(s.uy)) / size * 1024) - 1) / 4, 0, 1);
                rough = max(rough, mix(0, mix(0.75, 0.25, pool), small));
                n = normalize(mix(n, s.normal, small * 0.6));
                float under = 1;
                for (int i = 0; i < 6 && L.feet[18 + i].x > 0; i++)
                {
                    // four at a time; hardly any pixel has a foot near it
                    vec4 x = s.world.x - L.feet[i], y = s.world.y - L.feet[6 + i], z = s.world.z - L.feet[12 + i], w = L.feet[18 + i] * L.feet[18 + i], r = x * x + z * z;
                    vec4 by = vec4(lessThan(r, 6 * w)) * vec4(lessThan(abs(y), vec4(0.4)));
                    if (by == vec4(0)) continue;
                    by = 1 - 0.8 * by * exp(r / max(w, vec4(1e-6)) * -0.9);
                    under *= by.x * by.y * by.z * by.w;
                }
                colour *= under; open *= under;
            }
        }
        else if (kind == 13)
        {
            vec2 q0 = s.uv / 0.17, q = vec2(q0.x + q0.y * 0.62, q0.x - q0.y * 0.62), cell = floor(q), e = abs(q - round(q));
            float soft = max((abs(s.ux.x) + abs(s.uy.x) + abs(s.ux.y) + abs(s.uy.y)) / 0.17, 1e-3), lead = mix(1 - smoothstep(0.05, 0.05 + soft, min(e.x, e.y)), 0.22, clamp(soft * 1.6 - 0.4, 0, 1));
            float pane = Hash1(cell + piece * 31), room = clamp(0.45 + 0.6 * mild.y + 0.25 * sin(s.uv.x * 2.1 + piece * 40) * sin(s.uv.y * 1.3 + piece * 17) + (pane - 0.5) * 0.25, 0, 1) * mix(0.55, 1, open);
            colour = mix(Lin(Panes[style]) * (0.6 + 0.8 * pane), vec3(0.006), lead);
            glow = WindowLight(home, piece, room) * (1 - lead);
            rough = mix(mix(0.12 + 0.1 * pane, 0.03 + 0.05 * pane, L.own.y), 0.6, lead);
            n = normalize(n + (pane - 0.5) * 0.06);
        }
        else if (kind == 18)
        {
            float core = clamp(dot(n, s.eye), 0, 1);        // a flame is white-hot in the middle and burns deep and thin at its edge
            colour = vec3(0); rough = 1;
            glow = mix(Lin(Fires[style * 2 + 1]) * 0.8, mix(Lin(Fires[style * 2]), vec3(1), 0.15) * 4, core * core * core) * L.glow;
            if (L.own.x > 0)
            {
                // the glass of a lantern: a flame stands inside it, where its light is placed (Scene.Street), and the panes round it only catch its warmth
                vec4 home_ = s.world.y < o.y.w ? vec4(0, -0.20, 0, 1) : vec4(0, 0.08, -0.55, 1);
                vec3 to = vec3(dot(o.x, home_), dot(o.y, home_), dot(o.z, home_)) - s.world, off = to - s.eye * dot(to, s.eye);
                off.y *= off.y < 0 ? 0.45 : 0.9;
                float far = length(off) / max(length(vec3(o.x.y, o.y.y, o.z.y)), 1e-3);
                // white only at its heart, then gold, then red; the glass is smoky, brightest beside the flame, darker towards its frame and in streaks
                float smoke = 0.6 + 0.5 * Noise(vec2(s.world.x + s.world.z, s.world.y * 0.35) * 46), high = clamp(off.y * -9 + 0.5, 0, 1);
                glow = Lin(Fires[5]) * smoke * (0.035 + 0.62 * exp(-far * 21)) + Lin(Fires[5]) * 1.6 * smoothstep(0.046, 0.030, far) + Lin(Fires[4]) * mix(3.2, 1.4, high) * smoothstep(0.034, 0.016, far) + vec3(2.2, 1.9, 1.4) * smoothstep(0.017, 0.004, far);
                glow *= L.glow;
                colour = Lin(RGB8(120, 96, 62)); rough = 0.15;
            }
        }
        else if (kind == 20)
        {
            // apples, loaves, cabbages: a colour of its own for each, a paler side, spots
            float k = Hash1(vec2(piece * 31, house)), spots = Noise(s.uv * 90) * 0.6 + Noise(s.uv * 260) * 0.4;
            vec3 a = k < 0.4 ? RGB8(150, 34, 24) : k < 0.6 ? RGB8(176, 122, 44) : k < 0.8 ? RGB8(96, 122, 40) : RGB8(150, 92, 48);
            colour = Lin(a) * (0.55 + 0.75 * spots) * mix(vec3(1), vec3(1.35, 1.25, 0.8), smoothstep(0.35, 0.8, Hash1(vec2(piece, 3)) * 0.5 + 0.5 * n.y));
            if (style == 0) colour = mix(colour, vec3(dot(colour, vec3(0.3, 0.6, 0.1))), 0.35) * 0.8; else if (style == 1) colour *= vec3(0.85, 0.85, 1.15);
            rough = 0.42; through = 0.1;
        }
        else if (kind == 21)
        {
            vec2 q = s.world.yz, cell = floor(q / 0.55); float lead = smoothstep(0.40, 0.5, max(abs(fract(q.x / 0.55) - 0.5), abs(fract(q.y / 0.55) - 0.5)));
            float k = Hash1(cell), much = 0.35 + 0.9 * Noise(q * 0.18 + 5);
            glow = mix(Lin(Fires[style * 2 + 1]), mix(Lin(Fires[style * 2]), Lin(style == 1 ? RGB8(120, 160, 255) : RGB8(170, 60, 60)), step(0.72, k)), 0.4 + 0.6 * k) * (much * L.lit * L.glow * 0.55 * (1 - 0.8 * lead));
            colour = vec3(0.01); rough = 0.3;
        }
        else if (kind == 19) { colour = Lin(Golds[style]) * (0.6 + 0.7 * wide.y); metal = mix(0.35, 1, L.own.y); rough = mix(0.45, 0.3, L.own.y); }
        else if (kind == 14)
        {
            colour = Lin(Cloths[int(piece * 4.99) + style * 5]);
            colour = mix(colour, Lin(Cloths[style * 5 + 1]), smoothstep(0.47, 0.53, abs(fract(s.uv.x / 0.62) - 0.5) * 2) * step(0.35, fract(piece * 7.7)));
            vec2 thread = abs(fract(s.uv / 0.012) - 0.5);
            colour *= (0.72 + 0.5 * wide.y) * (1 - clamp(1 - (abs(s.ux.x) + abs(s.uy.x)) / 0.006, 0, 1) * 0.35 * (thread.x + thread.y - 0.25));
            rough = 0.92; through = 0.45;
        }
        else
        {
            uint slot = kind == 12 ? 0 : kind == 15 ? 1 : kind == 16 ? 2 : 3;
            colour = Lin(PlainColour[style * 4 + slot]) * (0.65 + 0.7 * wide.y) * (slot == 3 ? 0.6 + 0.8 * piece : 1);
            if (slot == 0)
            {
                float rust = smoothstep(0.5, 0.7, wide.y);
                metal = style == 2 ? 0.45 + 0.4 * L.own.y : 0.75; rough = 0.42 + rust * 0.3;
                if (style == 0) { colour = mix(colour, Lin(RGB8(58, 37, 27)), rust * 0.45); metal *= 1 - 0.6 * rust; }
                colour += smoothstep(0.86, 1, open) * 0.03;
            }
            else if (slot == 1) { rough = 0.06; n = normalize(n + vec3(wide.y - 0.5, 0, wide.x - 0.5) * 0.2); }
            else if (slot == 3) { through = 0.5; rough = 0.7; }
        }
    }
    if (m.kind == TOWN && L.own.z > 0 && dot(glow, vec3(1)) == 0) colour = mix(colour, vec3(dot(colour, vec3(0.3, 0.6, 0.1))), 0.28 * L.own.z) * (1 - 0.38 * L.own.z);         // a city that burns coal
    if (m.kind != TOWN)
    {
        colour = Tile(m.map, s.uv, s.ux, s.uy).rgb;
        rough = 0.75;
        if (m.kind != LEAVES && s.what.y > 0.002)
        {
            // townspeople: the red cloth of one is another's green, blue or ochre; skin and hair stay
            float top = max(colour.r, max(colour.g, colour.b)), sat = (top - min(colour.r, min(colour.g, colour.b))) / max(top, 1e-4), k = Hash1(floor(vec2(o.x.w, o.z.w) * 4 + 0.5) + 1.7);
            vec3 cloth = k < 0.3 ? vec3(0.30, 0.42, 0.16) : k < 0.55 ? vec3(0.20, 0.32, 0.50) : k < 0.8 ? vec3(0.62, 0.42, 0.16) : vec3(0.80, 0.18, 0.14);
            colour = mix(colour, cloth * top * 1.1, smoothstep(0.74, 0.86, sat) * step(colour.g, colour.r) * smoothstep(0.42, 0.30, colour.g / max(colour.r, 1e-4)));
        }
        if (m.kind == LEAVES) { colour *= L.dye.rgb * (0.45 + 0.9 * piece) * (0.35 + 0.75 * open * open) * mix(vec3(1), vec3(1.25, 1.05, 0.6), step(0.8, fract(piece * 7.3)) * 0.6); through = 0.35; rough = 0.6; }
        else
        {
            if (m.facing != NONE) n = Lean(n, s, Tile(m.facing, s.uv, s.ux, s.uy).rg * 2 - 1, style == 2 ? 0.6 : 1);
            if (m.extra != NONE) { vec2 k = Tile(m.extra, s.uv, s.ux, s.uy).rg; metal = k.x * (L.own.x > 0 ? 1 : 0.72); rough = k.y; if (m.facing == NONE) n = normalize(n + vec3(0, 0.9 * metal, 0)); }         // a bare blade catches the sky
            if (m.facing != NONE) colour = mix(colour, Lin(RGB8(186, 190, 214)) * dot(colour, vec3(0.35, 0.45, 0.2)) * 2.2, L.pad1) * L.pad0;
            // a player has to find their character at a glance: light from the sky catches the outline
            float edge = 1 - clamp(dot(n, s.eye), 0, 1), hero = L.own.x > 0 ? (m.facing != NONE ? 0.3 : 1.0) : m.facing != NONE ? 1 : 0.55;         // and an enemy down the street
            if (L.own.x > 0 && m.facing == NONE) { edge = pow(edge, 1.4); colour *= 1.4; }          // no enemy down the street is a dark hole
            glow = L.rim.rgb * (L.rim.a * hero * edge * edge * edge * clamp(n.y * 0.6 + 0.55, 0, 1) * open * (0.35 + min(colour, vec3(0.35))));
        }
    }
    return Paintwork(colour * mix(vec3(1), L.corner.rgb, (1 - open) * L.corner.a) * L.gain, n, glow, rough, metal, through, open);
}

// the same surface as a ray of bounced light sees it: its middle colour, or what a window or a flame gives off
vec3 TownFar(Object o, Material m, vec4 what, vec3 at, vec2 uv, float level, out bool glows)
{
    glows = false;
    if (m.kind != TOWN) return textureLod(maps[nonuniformEXT(m.map)], vec2(uv.x, -uv.y), level).rgb * (m.kind == LEAVES ? L.dye.rgb * (0.6 + 0.9 * what.z) : vec3(1)) * L.gain;
    uint kind = uint(what.y * 255 + 0.5);
    if (kind < 12)
    {
        vec3 c = textureLod(maps[nonuniformEXT(m.map + kind)], vec2(uv.x, -uv.y) / Metres[kind], level + 2).rgb;
        return (kind > 9 ? mix(c, Lin(Paved[STYLE]) * 0.85, L.calm) : c) * L.gain;
    }
    if (kind == 13)
    {
        glows = true;
        return WindowLight(floor(vec2(o.x.w, o.z.w) * 4 + 0.5), what.z, 0.55) * 0.8 + vec3(0.002);
    }
    if (kind == 21) { glows = true; return Lin(Fires[STYLE * 2]) * L.lit * 0.3; }
    if (kind == 20) return vec3(0.12, 0.06, 0.03);
    if (kind == 18) { glows = true; return Lin(Fires[STYLE * 2]) * L.glow * 3; }
    return kind == 14 ? Lin(Cloths[int(what.z * 4.99) + STYLE * 5]) : kind == 19 ? Lin(Golds[STYLE]) : Lin(PlainColour[STYLE * 4 + (kind == 12 ? 0 : kind == 15 ? 1 : kind == 16 ? 2 : 3)]);
}

// the colour of the air by itself, warmer or brighter towards the sun, moon or eclipse
vec3 TownHaze(vec3 d) { float s = max(dot(d, L.disc.xyz), 0); return L.fog.rgb * (0.55 + 0.35 * s * s) + L.rays.rgb * L.haze * pow(s, 12); }

// flames: tongues on a sheet that faces the eye, white-gold at the coals, deep and torn at the tips; sparks above them
vec3 TownFires(vec3 eye, vec3 d, float far, float time)
{
    vec3 sum = vec3(0);
    for (int i = 0; i < 8; i++)
    {
        vec4 a = L.fire[i];
        if (a.w <= 0) break;
        vec3 to = a.xyz - eye;
        float along = dot(to, d);
        if (dot(to, to) - along * along > 6.6 * a.w * a.w) continue;        // the way passes too far off to meet the sheet below
        vec3 side = normalize(vec3(to.z, 0, -to.x)), out_ = vec3(-side.z, 0, side.x);
        float t = dot(to, out_) / dot(d, out_);
        if (t < 0.2 || t - 0.3 > far) continue;
        vec3 q = d * t - to;
        float x = dot(q, side) / a.w, y = q.y / a.w;
        if (abs(x) > 0.9 || y < -0.1 || y > 2.4) continue;
        float seed = float(i) * 17.3, shut = smoothstep(-0.05, 0.25, far - t + 0.25) * smoothstep(1.2, 3, t), heat = 0;
        // the whole body of the fire sways, small licks run up through it
        float up = clamp(y, 0, 1.4), sway = (Noise(vec2(seed, y * 1.3 - time * 1.7)) - 0.5) * 0.34 * up;
        for (int k = 0; k < 6; k++)
        {
            float r = seed + float(k) * 5.1, home = (float(k) - 2.5) * 0.125, age = time * (1.5 + 0.35 * Hash1(vec2(r, 1))) + r;
            float tall = (0.50 + 0.55 * Noise(vec2(r, time * 2.3))) * (1.05 - 1.5 * abs(home)), v = y / tall;
            if (v > 1 || v < -0.2) continue;
            float bend = sway + (Noise(vec2(x * 3 + r, y * 3.2 - age * 1.6)) - 0.5) * 0.30 * up + (Noise(vec2(x * 9 + r, y * 7 - age * 3)) - 0.5) * 0.10 * up;
            float wide = 0.125 * pow(1 - max(v, 0), 0.6) * smoothstep(-0.2, 0.12, v) * (1 + 0.5 * smoothstep(0.35, 0, v)), off = abs(x + bend - home * (1 - 0.65 * max(v, 0)));
            heat += clamp(1 - off / max(wide, 1e-3), 0, 1) * (1 - 0.72 * max(v, 0));
        }
        heat *= 0.62 + 0.62 * Noise(vec2(x * 8 + seed, y * 5 - time * 4.2));
        vec3 deep = Lin(Fires[STYLE * 2 + 1]), hot = Lin(Fires[STYLE * 2]);
        sum += (deep * 1.5 * smoothstep(0.05, 0.45, heat) + hot * 1.7 * smoothstep(0.35, 0.95, heat) + mix(hot, vec3(1), 0.25) * 2.4 * smoothstep(0.85, 1.5, heat)) * (L.glow * shut);
        for (int k = 0; k < 7; k++)
        {
            float h = Hash1(vec2(seed + 3, float(k))), r = fract(time * (0.35 + 0.1 * float(k % 4)) + Hash1(vec2(float(k), seed)));
            vec2 at = vec2((h - 0.5) * 0.4 + sin(r * 6 + h * 40) * 0.13 * r + 0.18 * r * r, 0.5 + r * 1.8);
            vec2 e = (vec2(x, y) - at) * vec2(1, 0.35);
            sum += mix(deep, hot, 1 - r) * (7 * shut * (1 - r) * smoothstep(1, 0.3, length(e) / (0.0022 + 0.0028 * h)));
        }
    }
    return sum;
}
#undef L
