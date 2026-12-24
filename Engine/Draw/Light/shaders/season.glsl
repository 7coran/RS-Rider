// What the time of the year does to whatever grows (Mood.Season): g.season holds how far it is spring, autumn and winter; summer is the land as it was made. How the leaves fall: Fallen in common.glsl.

// Dark and light of a painted range, by how bright the picture is there: the brush strokes stay, the colour is another.
vec3 Painted(vec3 colour, vec3 dark, vec3 light, float bright) { return mix(dark, light, smoothstep(0.12, bright, sqrt(Lum(colour)))) * (0.8 + 0.4 * smoothstep(0.1, 0.7, sqrt(Lum(colour)))); }

// An autumn tree's colour: gold, orange, red, russet, olive that still turns; and hues between them.
void AutumnOf(float which, out vec3 dark, out vec3 light)
{
    const vec3 DARK[6] = vec3[6](vec3(0.30, 0.135, 0.012), vec3(0.27, 0.075, 0.010), vec3(0.19, 0.022, 0.014), vec3(0.15, 0.045, 0.018), vec3(0.27, 0.105, 0.010), vec3(0.125, 0.105, 0.016));
    const vec3 LIGHT[6] = vec3[6](vec3(0.88, 0.53, 0.055), vec3(0.84, 0.31, 0.035), vec3(0.66, 0.105, 0.045), vec3(0.50, 0.19, 0.060), vec3(0.88, 0.42, 0.045), vec3(0.50, 0.46, 0.075));
    float at = which * 5.999; int i = int(at); dark = DARK[i]; light = LIGHT[i]; float on = (fract(at) - 0.5) * 0.5; int k = clamp(i + (on > 0 ? 1 : -1), 0, 5); dark = mix(dark, DARK[k], abs(on)); light = mix(light, LIGHT[k], abs(on));
}

// Slow patches some metres wide, so that no meadow turns everywhere at once.
float Patches(vec3 p) { return 0.5 + 0.27 * sin(p.x * 0.37 + 1.3 * sin(p.z * 0.23)) + 0.23 * sin(p.z * 0.51 - p.x * 0.19 + 1.7); }

// How green a colour is: paths, stone and blossoms are not.
float Greenness(vec3 c) { return smoothstep(-0.06, 0.16, (c.g * 1.06 - max(c.r, c.b * 1.2)) / max(c.g, 1e-4)); }

// The grass of the ground, and of blades that stand on it (call it with the blade's colour and foot): the same turning for both. Leaves whatever is not green alone.
vec3 SeasonGrass(vec3 colour, vec3 world)
{
    if (dot(g.season, vec3(1)) <= 0) return colour;
    float green = Greenness(colour), l = Lum(colour), some = Patches(world);
    vec3 spring = colour * vec3(0.98, 1.22, 0.72), autumn = l * vec3(1.50, 0.98, 0.26), winter = l * vec3(1.30, 1.04, 0.66) + 0.014;
    colour = mix(colour, spring, green * g.season.x * 0.85);
    colour = mix(colour, autumn, green * g.season.y * (0.35 + 0.45 * some));
    return mix(colour, winter, green * g.season.z * 0.9);
}

// Leaves that lie on the ground round the trees they came from, petals in spring: painted shapes a hand long, one to a cell. Fewer on paths, where one has to see what lies there to be picked up.
void Strewn(vec3 world, float green, inout vec3 colour, inout float rough)
{
    float lies = max(g.season.y, g.season.x * 0.45) + g.season.z * 0.3; if (lies <= 0 || g.aheadBox.z <= 0) return;
    vec3 at = world; vec2 over = vec2(1); Folded(at, over); vec2 q = (at.xz - g.aheadBox.xy) / g.aheadBox.z, u = fract(q); vec2 tree[4];
    for (int k = 0; k < 4; k++) tree[k] = TreeOf(texelFetch(cloud[C_GROUND], ivec3(clamp(ivec2(floor(q)) + ivec2(k & 1, k >> 1), ivec2(0), ivec2(g.aheadSize.xz) - 1), 0), 0).g);
    float near = mix(mix(tree[0].x, tree[1].x, u.x), mix(tree[2].x, tree[3].x, u.x), u.y); if (near <= 0) return;
    float which = tree[(u.x > 0.5 ? 1 : 0) + (u.y > 0.5 ? 2 : 0)].y; bool petals = g.season.x > 0; if (petals && which > 0.3) return;
    const float CELL = 0.23; vec2 p = at.xz / CELL, cell = floor(p); uint h = Hash(uint(int(cell.x) + 65536) + Hash(uint(int(cell.y) + 65536)));
    float there = near * lies * mix(0.42, 0.85, green), hue = float(h >> 8 & 255u) / 255, turn = float(h >> 16 & 255u) * 0.0246; vec3 dark, light;
    AutumnOf(fract(which + (hue - 0.5) * 0.3 + 1), dark, light); vec3 leaf = mix(dark, light, 0.35 + 0.5 * float(h >> 4 & 15u) / 15) * (g.season.z > 0 ? mix(vec3(1), vec3(0.42, 0.40, 0.5), g.season.z) : vec3(1));
    if (petals) leaf = which < 0.17 ? vec3(0.86, 0.46, 0.58) : vec3(0.86, 0.82, 0.78);
    // a leaf: pointed at both ends, lighter on one side of its rib
    vec2 d = p - cell - 0.5 - (vec2(h & 15u, h >> 24 & 15u) / 15 - 0.5) * 0.36, r = vec2(cos(turn), sin(turn)); d = vec2(dot(d, r), dot(d, vec2(-r.y, r.x))) / (petals ? 0.5 : 0.85 + 0.35 * hue);
    float wide = length(world - g.now.eye) / (g.now.fy * float(g.whole.y) * 0.5 * CELL), edge = 0.03 + wide * 1.5, shape = 0.2 * (1 - d.x * d.x * 7) - abs(d.y);
    float one = float(h >> 12 & 4095u) / 4095 < there ? smoothstep(-edge, edge, shape) : 0, far = smoothstep(0.12, 0.45, wide * 1.5);
    leaf *= mix(d.y > 0 ? 1.12 : 0.86, 1, far); colour = mix(colour, leaf, mix(one, there * 0.25, far)); rough = mix(rough, 0.75, one);
}

// grows: Material.pad3; mark: whose tree the piece belongs to (Growing.Marks)
void Season(Object o, uint kind, uint grows, uint mark, vec3 world, vec3 face, inout vec3 albedo, inout float rough)
{
    if (kind == K_GROUND) { float green = Greenness(albedo); albedo = SeasonGrass(albedo, world); if (face.y > 0.6) Strewn(world, green, albedo, rough); return; }
    if (grows == 0) return;
    float first = float(mark & 255u) / 255, which = float(mark >> 8 & 255u) / 255; vec3 dark, light;
    if (grows == LEAFY)
    {
        // one tree after the other; and once they have fallen, what comes again is spring's. Tips that look up are lighter
        float fall = g.season.x > 0 ? 0 : g.season.y + g.season.z, tip = 0.88 + 0.24 * smoothstep(-0.2, 0.8, face.y);
        fall = smoothstep(0, 1, (fall - first * 0.62) / 0.38);
        if (fall > 0) { AutumnOf(which, dark, light); vec3 leaf = Painted(albedo, dark, light, 0.62) * tip; if (g.season.z > 0.55) leaf = mix(leaf, Lum(leaf) * vec3(0.66, 0.36, 0.19), min((g.season.z - 0.55) * 2.4, 1)); albedo = mix(albedo, leaf, fall * (which > 0.93 ? 0.35 : 0.94)); }
        float young = smoothstep(0, 1, (g.season.x - first * 0.62) / 0.38);
        if (g.season.z > 0 && g.season.x > 0) young = 1;
        if (young > 0)
        {
            // nearly a third stand in blossom, pink and white
            if (which < 0.17) { dark = vec3(0.40, 0.115, 0.20); light = vec3(0.94, 0.56, 0.68); } else if (which < 0.3) { dark = vec3(0.36, 0.33, 0.27); light = vec3(0.93, 0.89, 0.85); }
            else { dark = vec3(0.055, 0.125, 0.012); light = mix(vec3(0.36, 0.60, 0.085), vec3(0.52, 0.64, 0.10), first); }
            albedo = mix(albedo, Painted(albedo, dark, light, 0.62) * tip, young * (which < 0.3 ? 0.95 : 0.8));
        }
    }
    else if (grows == PLANT)
    {
        float green = Greenness(albedo * vec3(0.9, 1, 1)), some = Patches(world), l = Lum(albedo);
        albedo = mix(albedo, mix(albedo * vec3(1.12, 1.1, 1.12), albedo * vec3(1.05, 1.28, 0.6), green), g.season.x);
        vec3 straw = Painted(albedo, vec3(0.115, 0.080, 0.018), mix(vec3(0.44, 0.38, 0.10), vec3(0.62, 0.42, 0.11), some), 0.6);
        // of the flowers every third patch still has its colour
        albedo = mix(albedo, straw, g.season.y * mix(some > 0.62 ? 0.15 : 0.6, 0.30 + 0.62 * some, green));
        albedo = mix(albedo, Painted(albedo, vec3(0.085, 0.058, 0.030), vec3(0.36, 0.28, 0.165), 0.6), g.season.z * 0.92);
    }
    else if (grows == IVY)
    {
        albedo = mix(albedo, Painted(albedo, vec3(0.17, 0.024, 0.014), vec3(0.62, 0.15, 0.045), 0.55), g.season.y * (0.25 + 0.7 * Patches(world * 2)) * (1 - g.season.z)); albedo *= 1 - 0.3 * g.season.z;
    }
    else albedo *= mix(vec3(1), vec3(0.80, 0.86, 0.92), g.season.z);
}
