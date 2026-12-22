// Stone, wood, slate, lead, floors and stained glass of a finished building (the cathedral first): kinds MASONRY and WINDOW of resolve.comp.
// Ported from Assets/_Project/Shaders/Building. The stone is neutral on purpose: a part's facts picture says how open, worn and hollow every spot
// is and which stone it belongs to (Blender/cathedral/facts.py), and Masonry() below turns that into a look. Change the look here, not the kit.
const uint COURSES = 1, SLABS = 2, OUTSIDE = 4, OWN_COLOUR = 8, LANTERN = 16;       // Paint.flags; OWN_COLOUR: wood, metal and marble keep their colour in the dirt
layout(set = 0, binding = 12) uniform sampler3D air[4];     // inside: mean light and where it comes from; outside: the same for an even white sky

struct Air { vec3 mean, way; float lean; };      // way: unit length, in the building's axes; lean: 0 even .. 1 all from one side
vec3 AirOn(Air a, vec3 n)
{
    float q = 0.5 + 0.5 * dot(a.way, n), k = (1 - a.lean) / (1 + a.lean);
    return a.mean * (k + (1 - k) * (2 + 2 * a.lean) * pow(max(q, 1e-3), 1 + 2 * a.lean));
}
// p and n in the building's axes; reading a little off the surface keeps the light of the other side of a wall out
Air ReadAir(uint box, vec3 p, vec3 n)
{
    AirBox b = f.building.air[box];
    vec3 q = (p + n * (b.cell * 0.7) - b.lo) * b.perMetre, w = textureLod(air[box * 2 + 1], q, 0).xyz * 2 - 1;
    Air a;
    a.mean = textureLod(air[box * 2], q, 0).rgb;
    a.lean = min(length(w), 0.96);
    a.way = w / max(a.lean, 1e-3);
    return a;
}

vec3 SkyFrom(vec3 n) { Building b = f.building; return n.y > 0 ? mix(b.skySide, b.skyUp, n.y) : mix(b.skySide, b.skyDown, -n.y); }
vec3 Lin(float r, float g, float b) { vec3 c = vec3(r, g, b) / 255; return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
float Rnd(float v, float k) { return fract(v * 9.17 * k + 3.3); }
vec3 Laid(vec3 v, float lying) { return lying < 0.25 ? v : lying < 0.75 ? v.yxz : v.xzy; }       // grain runs along the board
vec2 AlongWall(vec3 p, vec3 n) { vec3 a = abs(n); return a.x > max(a.y, a.z) ? p.zy : a.y > a.z ? p.xz : p.xy; }

// one flat picture for a face, two or three where it is slanted; lean is where the picture tips the surface
void Tiled(Paint m, vec3 p, vec3 dx, vec3 dy, vec3 n, out vec4 colour, out vec4 shape, out vec3 lean)
{
    vec3 a = abs(n), w = clamp((a - max(a.x, max(a.y, a.z)) * 0.72) * 6, 0, 1);
    w /= w.x + w.y + w.z;
    colour = shape = vec4(0); lean = vec3(0);
    #define SIDE(W, UV) textureGrad(maps[nonuniformEXT(m.colours)], p.UV, dx.UV, dy.UV) * W; t = textureGrad(maps[nonuniformEXT(m.shapes)], p.UV, dx.UV, dy.UV); shape += t * W
    vec4 t;
    if (w.x > 0.02) { colour += SIDE(w.x, zy); lean += vec3(0, t.g - 0.5, t.r - 0.5) * w.x; }
    if (w.y > 0.02) { colour += SIDE(w.y, xz); lean += vec3(t.r - 0.5, 0, t.g - 0.5) * w.y; }
    if (w.z > 0.02) { colour += SIDE(w.z, xy); lean += vec3(t.r - 0.5, t.g - 0.5, 0) * w.z; }
}

vec3 Gleam(vec3 n, vec3 l, vec3 view, float rough)
{
    vec3 h = normalize(l + view);
    float nh = clamp(dot(n, h), 0, 1), lh = clamp(dot(l, h), 0, 1), r2 = max(rough * rough, 0.01), d = nh * nh * (r2 * r2 - 1) + 1.0001;
    return vec3(0.04 * (r2 * r2 / (d * d * max(0.1, lh * lh) * (r2 * 4 + 2))));
}

// what a pixel of a building's surface knows: its spot and how that changes to the next pixel across and down
struct Spot
{
    vec3 at, atX, atY;          // in the piece's own axes, so that a stone keeps its picture wherever its piece stands
    vec3 world, worldX, worldY, eye, normal, turned;    // eye: towards the camera; normal: the shape's, in the piece's axes; turned: that in the world
    vec2 uv, uvX, uvY, halfSlab;
    vec4 what;                  // a number per stone, kind, which way a board lies
    mat3 turn;
    float corners, sun;
};

// what a spot is made of, before any light falls on it
struct Stuff { vec3 colour, facing; float rough, metal, open; };      // facing: in the world, with every small groove; open: how much of the light around gets in

Stuff Masonry(Spot i, Material mat)
{
    Building b = f.building;
    Paint m = b.paints.v[mat.extra];
    bool courses = (m.flags & COURSES) != 0, slabs = (m.flags & SLABS) != 0, outside = (m.flags & OUTSIDE) != 0;
    float plain = (m.flags & OWN_COLOUR) != 0 ? 1 : 0, stone = i.what.x;
    vec3 ng = i.normal, n = ng, lean, home = Move(b.x, b.y, b.z, i.world), face = normalize(Turn(b.x, b.y, b.z, i.turned));

    // ---- the shared picture, moved on for every stone unless it brings its own stones
    vec3 own = courses ? vec3(0) : vec3(Rnd(stone, 1), Rnd(stone, 2), Rnd(stone, 3)) * 7;
    float k = 1 / m.size;
    vec4 colour, shape;
    Tiled(m, Laid(i.at + own, i.what.z) * k, Laid(i.atX, i.what.z) * k, Laid(i.atY, i.what.z) * k, Laid(ng, i.what.z), colour, shape, lean);
    lean = Laid(lean, i.what.z);
    vec3 homeX = Turn(b.x, b.y, b.z, i.worldX), homeY = Turn(b.x, b.y, b.z, i.worldY);
    vec2 along = AlongWall(home, face), alongX = AlongWall(homeX, face), alongY = AlongWall(homeY, face);
    float big = textureGrad(maps[nonuniformEXT(b.clouds)], along / 23, alongX / 23, alongY / 23).r - 0.5, mid = textureGrad(maps[nonuniformEXT(b.clouds)], along / 4.7, alongX / 4.7, alongY / 4.7).g - 0.5;

    // ---- what the carving says about this spot
    float open = 1, edge, tight, number;
    if (slabs)
    {
        vec2 gap = i.halfSlab - abs(i.uv), wide = abs(i.uvX) + abs(i.uvY);
        float d = min(gap.x, gap.y), soft = max(gap.x < gap.y ? wide.x : wide.y, 0.002);
        tight = mix(0.35, 1, smoothstep(0.001, 0.009 + soft, d + soft * 0.5));      // worn lime mortar, not a gap
        number = stone;
        edge = (1 - smoothstep(0.008, 0.035, d)) * tight * 0.7;
    }
    else
    {
        vec4 t = textureGrad(maps[nonuniformEXT(mat.map)], i.uv, i.uvX, i.uvY);
        open = t.r; edge = t.g; tight = t.b; number = t.a;
        if (mat.facing != NONE) n = normalize(textureGrad(maps[nonuniformEXT(mat.facing)], i.uv, i.uvX, i.uvY).xyz * 2 - 1);
        if (courses) { number = shape.b; tight = min(tight, 0.35 + 0.65 * shape.a); }
    }

    // ---- colour: stone to stone, wide clouds, pale worn edges, dirt in the hollows
    // far away many stones share a texel: their numbers average, so the shade uses the number itself and the tint, which mixes it up, fades out
    float r1 = number, r2 = Rnd(number, 2);
    if (!slabs) r2 = mix(r2, 0.5, smoothstep(0.02, 0.08, length(abs(i.atX) + abs(i.atY))));
    vec3 c = mix(vec3(dot(colour.rgb, vec3(0.3, 0.6, 0.1))), colour.rgb, m.colourful) * m.tone;
    if (slabs) c *= mix(vec3(0.62, 0.61, 0.60), vec3(0.36, 0.38, 0.41), smoothstep(0.55, 0.6, r2));
    c *= 0.79 + 0.40 * r1 + big * mix(0.32, 0.5, m.weather);
    c *= mix(mix(vec3(1.04, 1, 0.93), vec3(0.97, 1, 1.05), r2), vec3(1), plain);
    c = mix(c, Lin(214, 205, 184), smoothstep(0.12, 0.55, edge) * smoothstep(-0.25, 0.12, mid) * m.worn);
    float cave = 1 - tight, deep = 1 - open, path = 0;
    float dirt = min(smoothstep(0.10, 0.85, cave + mid * 0.5) * 0.56 + smoothstep(0.40, 1, deep + big * 0.5) * 0.24, 0.62);
    c = mix(c, mix(Lin(66, 59, 49), c * 0.5, plain), dirt);
    vec2 streak = vec2(1 / 3.1, 0.023);
    float run = textureGrad(maps[nonuniformEXT(b.clouds)], along * streak + vec2(home.y * 0.006, 0), alongX * streak, alongY * streak).g - 0.5;
    if (outside)
    {
        // rain washes the faces, soot stays under ledges, lichen and dust lie on top, moss at the foot
        c = mix(c, Lin(70, 65, 56), smoothstep(-0.02, 0.30, run + deep * 0.45 + big * 0.25) * 0.46 * m.weather);
        c = mix(c, Lin(122, 120, 98), smoothstep(0.45, 0.9, face.y) * smoothstep(-0.18, 0.15, mid) * 0.62 * m.weather);
        c = mix(c, Lin(74, 74, 54), (1 - smoothstep(-1, 1.4, home.y + big * 2)) * 0.42 * m.weather);
    }
    else
    {
        // indoors: candle soot high up and in faint runs, dust on ledges, a dark band at the floor where feet and mops go
        float soft = 1 - 0.6 * plain;
        c = mix(c, Lin(94, 86, 73), smoothstep(0.02, 0.32, run + deep * 0.30 + big * 0.35) * 0.34 * soft);
        c *= 1 - 0.12 * smoothstep(5, 24, home.y);
        if (slabs)
        {
            path = (1 - smoothstep(1.2, 3.4, abs(home.x + big * 4))) * 0.9;        // the way everybody walks is cleaner and polished
            c = mix(c, Lin(84, 74, 58), smoothstep(-0.12, 0.22, mid + big * 0.7) * (0.42 - path * 0.3));
        }
        else
        {
            c = mix(c, Lin(146, 138, 120), smoothstep(0.55, 0.95, face.y) * smoothstep(-0.25, 0.10, mid) * 0.55 * soft);
            c = mix(c, Lin(74, 64, 50), (1 - smoothstep(-0.1, 0.95, home.y + mid * 1.6)) * 0.52 * soft);
        }
    }
    Stuff s;
    s.colour = c;
    s.facing = normalize(normalize(n + lean * (2 * m.bump)) * i.turn);
    s.rough = 1 - clamp((colour.a + m.shine + path * 0.22) * (0.55 + 0.45 * tight), 0, 1);
    s.metal = 0;
    s.open = mix(0.58, 1, open) * mix(0.62, 1, tight);
    return s;
}

// the light baked into the building's air, and the sun outdoors: for cards that don't trace rays
vec3 LitByAir(Spot i, Stuff s, Material mat)
{
    Building b = f.building;
    bool outside = (b.paints.v[mat.extra].flags & OUTSIDE) != 0;
    vec3 home = Move(b.x, b.y, b.z, i.world), face = normalize(Turn(b.x, b.y, b.z, i.turned)), c = s.colour, world = s.facing;
    vec3 at = normalize(Turn(b.x, b.y, b.z, world)), away = reflect(-i.eye, world), back = normalize(Turn(b.x, b.y, b.z, away));
    float rough = s.rough, shade = s.open * i.corners, grazing = pow(1 - clamp(dot(world, i.eye), 0, 1), 4);
    Air a = ReadAir(outside ? 1 : 0, home, face);
    vec3 fill, mirrored;
    if (outside) { fill = AirOn(a, at) * SkyFrom(world); mirrored = AirOn(a, back) * SkyFrom(away); }
    else { fill = mix(AirOn(a, at), a.mean, 0.55); mirrored = AirOn(a, back); }       // a room's far corners hand some light on that the cells miss
    vec3 lit = c * fill * shade;
    lit += mirrored * shade * mix(0.04, clamp(1.04 - rough, 0, 1), grazing) / (rough * rough * rough * rough + 1);
    lit += Gleam(world, normalize(a.way * mat3(b.x.xyz, b.y.xyz, b.z.xyz)), i.eye, rough) * a.mean * (a.lean * 2 * shade) * (outside ? b.skyUp : vec3(1));
    if (outside) lit += (c + Gleam(world, f.sun, i.eye, rough)) * f.sunColour * (i.sun * clamp(dot(world, f.sun), 0, 1) * mix(0.7, 1, clamp((s.open - 0.55) * 2.2, 0, 1)));
    else
    {
        // eyes lose colour in the dark; without this the film curve turns dim wood blood red
        float dim = dot(lit, vec3(0.3, 0.6, 0.1));
        lit = mix(vec3(dim), lit, clamp(0.25 + dim * 14, 0, 1)) + dim * 0.12 * clamp(1 - dim * 14, 0, 1);
    }
    return lit;
}

// Leaded windows. Indoors the daylight behind them glows through the picture; from outside they are dark, mirror the sky, and show their picture
// when the lamps inside are brighter than the day.
vec3 Window(Spot i, Material mat)
{
    Building b = f.building;
    Paint m = b.paints.v[mat.extra];
    vec3 seen = textureGrad(maps[nonuniformEXT(mat.map)], i.uv, i.uvX, i.uvY).rgb;
    if ((m.flags & LANTERN) != 0) return seen * b.glow * m.shine;
    if ((m.flags & OUTSIDE) == 0) return seen * b.day * m.shine;
    vec3 n = i.turned;
    n = dot(n, i.eye) < 0 ? -n : n;
    float pane = fract(sin(dot(floor(i.uv * vec2(23, 61)), vec2(12.9898, 78.233))) * 43758.5453) - 0.5;      // old panes sit a little askew
    return seen * (SkyFrom(n) * 0.10 + b.glow) + SkyFrom(reflect(-i.eye, normalize(n + vec3(pane, -pane, pane) * 0.05))) * mix(0.05, 0.8, pow(1 - clamp(dot(n, i.eye), 0, 1), 4)) + vec3(0.004, 0.005, 0.007);
}
