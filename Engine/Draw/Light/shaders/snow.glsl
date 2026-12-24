// Snow that lies on whatever the sky can see (Mood.White): first a dusting in joints and patches, then a blanket with soft borders. Roads keep a thin, trodden cover with their stones showing, and banks beside them.

// noise as Grain has it, and in xyz how it climbs: lumps get their facing without asking the noise again
vec4 Lumps(vec3 p)
{
    vec3 i = floor(p), u = fract(p), d = 6 * u * (1 - u); u = u * u * (3 - 2 * u); float r[8];
    for (int k = 0; k < 8; k++) { uvec3 c = uvec3(ivec3(i) + ivec3(k & 1, k >> 1 & 1, k >> 2) + 4096); r[k] = float(Hash(c.x + Hash(c.y + Hash(c.z))) >> 8) / 16777216.0; }
    float a = mix(r[0], r[1], u.x), b_ = mix(r[2], r[3], u.x), c = mix(r[4], r[5], u.x), e = mix(r[6], r[7], u.x), low = mix(a, b_, u.y), high = mix(c, e, u.y);
    return vec4(d * vec3(mix(mix(r[1] - r[0], r[3] - r[2], u.y), mix(r[5] - r[4], r[7] - r[6], u.y), u.z), mix(b_ - a, e - c, u.z), high - low), mix(low, high, u.z));
}

// hot: how much it glows by itself, as lava does
void Snow(Object o, uint which, uint kind, float hot, vec3 world, vec3 face, inout vec3 albedo, inout vec3 normal, inout float rough, inout float metal)
{
    // not on people, nor on what moves or is picked up: bikes, coins
    if (kind == K_WATER || kind == M_GLASS || kind == M_FLAME || hot > 0.02 || o.body != NONE || (o.flags & OWN_VIEW) != 0 || which >= f.still && which < f.arena) return;
    bool leaves = (o.flags & SWAYS) != 0, plants = (o.flags & STIRS) != 0, grows = leaves || plants, land = kind == K_GROUND;
    // leaves are flat cards that hang every way: for a tree it counts how round the crown is there, for a plant how flat the leaf lies
    float up = leaves ? normal.y : plants ? min(abs(face.y) * 1.25, normal.y + 0.4) : face.y + 0.25 * max(normal.y - face.y, 0); if (up < 0.2) return;
    float sky = Rained(world + vec3(face.x * 0.35, 0.35 + 0.4 * clamp(1 / max(face.y, 0.3) - 1, 0, 1.6), face.z * 0.35)); if (sky <= 0) return;

    float far = distance(world, g.now.eye), close = 1 - smoothstep(12, 40, far); vec4 wide = Lumps(world * 0.42), some = Lumps(world * (grows ? 2.3 : 1.45)), tiny = Lumps(world * (grows ? 7.0 : 6.3));
    // the first snow is a fine dusting, later it lies in wide sheets
    float sheets = smoothstep(0.1, 0.5, g.white), lum = Lum(albedo); vec3 share = mix(vec3(0.30, 0.32, 0.38), vec3(0.58, 0.31, 0.11), sheets);
    float rolls = (dot(share, vec3(wide.w, some.w, mix(0.5, tiny.w, close))) - 0.5) * 1.75 + 0.5;       // 0 where it stays bare longest
    float much = g.white * 1.3 + 0.05, trodden = 0;
    if (land)
    {
        vec2 beside = textureLod(cloud[C_GROUND], vec3(((world.xz - g.aheadBox.xy) / g.aheadBox.z + 0.5) / g.aheadSize.xz, 0.5), 0).ba; float edge = beside.x + (some.w - 0.5) * 1.2;
        trodden = 1 - smoothstep(-0.4, 0.4, edge); float bank = smoothstep(0, 0.6, edge) * smoothstep(3.2, 0.9, edge);
        // wheels keep to two lines
        float rut = trodden * smoothstep(0.34, 0.1, abs(beside.y + (wide.w - 0.5) * 0.5 - 0.62));
        much = mix(much + bank * 0.35, 0.1 + 0.52 * g.white - rut * 0.12, trodden) - 0.12 * smoothstep(0.05, 0.02, lum) * (1 - trodden);       // ash shows through
        rolls = mix(rolls, 0.5 + (rolls - 0.5) * 0.6 + clamp((0.09 - lum) * 4, -0.2, 0.11), max(trodden, 0.8 - 0.8 * sheets));        // worn evenly, and stones are bare before the joints
    }
    else if (grows) much = much * (leaves ? 0.95 : 0.8) - (1 - smoothstep(0.3, 0.85, up)) * 0.65;
    else
    {
        much = much * 1.15 + 0.1 - (1 - smoothstep(0.3, 0.72, up)) * 0.75;
        // presents and the like stay bright
        float most = max(albedo.r, max(albedo.g, albedo.b)), least = min(albedo.r, min(albedo.g, albedo.b)); much -= 0.8 * smoothstep(0.75, 0.9, 1 - least / max(most, 0.001)) * smoothstep(0.12, 0.3, most);
    }
    float deep = much - (1 - rolls), lies = smoothstep(0, mix(0.13, 0.055, close), deep) * sky * (grows ? 1 : smoothstep(0.28, 0.42, up + (some.w - 0.5) * 0.2)); if (lies <= 0) return;

    // thick snow is round and bright; thin snow and its lower border are bluish and let the ground through
    float thick = smoothstep(0.02, 0.4, deep);
    vec3 snow = mix(vec3(0.63, 0.75, 0.93), vec3(0.93, 0.965, 1), smoothstep(0, 1, thick * 1.2)); snow = mix(snow, snow * mix(vec3(0.66, 0.73, 0.85), vec3(0.96), smoothstep(0.02, 0.16, lum)), trodden * 0.8);
    if (grows) snow *= 0.78 + 0.22 * smoothstep(0.02, 0.2, lum);
    // a lip where it ends, and soft waves on top
    float lip = (1 - smoothstep(0.05, 0.22, deep)) * 0.7 + 0.35; vec3 climbs = wide.xyz * 0.42 * 0.58 + some.xyz * 1.45 * 0.31 + tiny.xyz * 6.3 * 0.05 * close, base = normalize(mix(normal, land ? normal : face + vec3(0, 0.6, 0), grows ? 0 : 0.7 * thick));
    normal = normalize(mix(normal, base - lip * (climbs - base * dot(climbs, base)), lies * (grows ? 0.5 : 1)));
    albedo = mix(albedo, snow, lies * mix(0.8, 1, thick) * mix(1, 0.88, trodden)); rough = mix(rough, 0.75, lies); metal *= 1 - lies;
}
