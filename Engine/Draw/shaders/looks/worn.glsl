// Worn and real: years of use on every surface. Enamel knocked off the edges down to bare steel, rust in the corners, waxed cloth and leather that have been
// rained on, and the road's mud up to the knee.
#ifdef LOOK_SURFACE
const uint R_ROAD = 32;
// the road: wet and dark where it lies low, dry and pale on top, trodden; the scan alone would show its repeat
void Worn_Road(LookPoint q, inout LookPaint k)
{
    // matt clods, dark where they are damp; only the last hand's breadth above a puddle shines
    vec3 a = q.world, flat_ = vec3(a.x, 0, a.z); float wide = LookCloud(flat_ * 0.45), mid = LookCloud(flat_ * 2.3 + 3), clods = LookNoise(flat_ * 26) * 0.6 + LookNoise(flat_ * 61 + 9) * 0.4;
    float up = a.y + 0.030 * (mid - 0.5) + 0.012 * (clods - 0.5), damp = smoothstep(0.045, -0.045, up), wet = smoothstep(-0.060, -0.078, up);
    k.albedo *= mix(vec3(1.35, 1.24, 1.10), vec3(0.75, 0.70, 0.66), smoothstep(0.3, 0.7, wide)) * mix(1, 0.52, damp) * (0.62 + 0.75 * clods) * (0.85 + 0.3 * mid);
    k.rough = mix(mix(0.95, 0.84, damp), 0.22, wet); k.open *= 0.55 + 0.6 * clods;
    // water stands in the hollows between the clods wherever the ground stays damp
    float film = smoothstep(0.075, 0.0, up) * smoothstep(0.58, 0.34, clods) * smoothstep(0.38, 0.62, LookCloud(flat_ * 1.4 + 7)) * (1 - wet); k.rough = mix(k.rough, 0.30, film); k.albedo *= 1 - 0.35 * film;
    float e = max(q.wide, 0.004); vec3 x = vec3(e, 0, 0), z = vec3(0, 0, e);
    #define CLOD(p) (LookNoise((p) * 26) * 0.013 + LookNoise((p) * 61 + 9) * 0.005)
    float h = CLOD(flat_); vec3 g = vec3(CLOD(flat_ + x) - h, 0, CLOD(flat_ + z) - h) / e * (1 - wet) * smoothstep(0.03, 0.006, q.wide);
    #undef CLOD
    k.normal = normalize(mix(k.normal - (g - k.normal * dot(g, k.normal)), q.round, wet * 0.8));
}
void Worn_Surface(LookPoint q, inout LookPaint k)
{
    if (q.role == R_ROAD) { Worn_Road(q, k); return; }
    vec3 a = q.at; float tone = q.facts.x, edge = q.facts.z, crease = q.facts.w, metre = max(q.wide, 0.0004);
    float big = LookCloud(a * 6), mid = LookCloud(a * 31 + 5), fine = LookNoise(a * 240);
    float shows = smoothstep(0.0022, 0.0009, metre);          // what is smaller than a pixel would only sparkle
    vec3 colour = k.albedo * (0.86 + 0.28 * tone);
    if (q.role == R_PLATE || q.role == R_HELMET || q.role == R_FINGER || q.role == R_GOLD || q.role == R_STUD)
    {
        bool gold = q.role == R_GOLD, dark = Lum(k.albedo) < 0.1, stud = q.role == R_STUD;
        vec3 steel = dark ? vec3(0.21, 0.205, 0.20) : vec3(0.40, 0.385, 0.36);
        // long scratches in three directions, each only here and there
        float scratch = 0;
        for (int i = 0; i < 3; i++)
        {
            vec3 d = i == 0 ? vec3(0.8, 0.5, 0.33) : i == 1 ? vec3(-0.55, 0.75, 0.36) : vec3(0.2, -0.3, 0.93), s = normalize(cross(d, vec3(0.3, 0.9, 0.1)));
            float line = LookNoise(vec3(dot(a, s) * 620, dot(a, d) * 9, float(i) * 9 + dot(a, cross(s, d)) * 40));
            scratch = max(scratch, smoothstep(0.86, 0.93, line) * smoothstep(0.52, 0.62, LookNoise(a * 17 + float(i) * 31)));
        }
        scratch *= shows;
        // where it knocks against things: high edges first, and there only in places, never as an even rim
        float knocks = LookNoise(a * 19 + 40), bite = LookNoise(a * 130) * 0.5 + LookNoise(a * 58 + 9) * 0.5;
        float chip = gold || stud ? 0 : smoothstep(0.60, 0.66, edge * edge * 0.50 + bite * 0.42 + knocks * 0.36 - 0.10);
        chip = max(chip, gold ? 0 : smoothstep(0.70, 0.73, bite * 0.45 + big * 0.62));
        float primer = gold || stud ? 0 : max(smoothstep(0.555, 0.60, edge * edge * 0.50 + bite * 0.42 + knocks * 0.36 - 0.10), smoothstep(0.672, 0.70, bite * 0.45 + big * 0.62)) * (1 - chip);
        chip = max(chip, scratch * (gold ? 0.3 : 0.75));
        float rust = smoothstep(0.50, 0.72, crease * 0.45 + big * 0.55 + (1 - q.facts.y) * 0.18) * (gold ? 0 : dark ? 0.45 : 1);
        // painted metal is dull; where it is bare it is metal, and polished on the highest edges by hands and straps
        float stain = smoothstep(0.40, 0.72, big), streak = smoothstep(0.45, 0.85, LookNoise(vec3(a.x * 55, a.y * 4, a.z * 55)));
        vec3 paint = colour * mix(vec3(1), vec3(0.62, 0.52, 0.38), (dark ? 0.3 : 1) * clamp(0.75 * stain + 0.45 * streak * (0.4 + crease), 0, 1)) * (0.88 + 0.2 * fine);
        k.albedo = gold ? colour * mix(vec3(0.42, 0.40, 0.36), vec3(1.05), clamp(smoothstep(0.32, 0.62, big * 0.6 + mid * 0.4) + 0.5 * edge, 0, 1)) : mix(mix(paint, paint * vec3(0.42, 0.36, 0.30), primer), steel * (0.7 + 0.5 * fine), chip);
        k.metal = gold || stud ? 1 : chip * (1 - rust * 0.8);
        k.rough = gold ? mix(0.52, 0.22, edge) + 0.5 * (mid - 0.45) : mix(dark ? 0.44 : 0.36 + 0.30 * smoothstep(0.35, 0.65, big), 0.26, chip) + 0.35 * (mid - 0.5);
        vec3 rusty = mix(vec3(0.105, 0.040, 0.016), vec3(0.20, 0.085, 0.03), fine);
        float halo = gold || stud ? 0 : max(chip * smoothstep(0.35, 0.65, big) * 0.65, 0.5 * streak * smoothstep(0.1, 0.6, crease));
        k.albedo = mix(k.albedo, rusty, max(rust * 0.8, halo * (1 - scratch))); k.rough = mix(k.rough, 0.88, max(rust * 0.8, halo));
        // hammered, knocked and dented; the paint has a thickness
        float e = max(metre, 0.001);
        #define DENT(p) (LookNoise((p) * 13) * 0.0045 + LookNoise((p) * 41) * 0.0009)
        vec3 g = vec3(DENT(a + vec3(e, 0, 0)), DENT(a + vec3(0, e, 0)), DENT(a + vec3(0, 0, e))) - DENT(a); g = (g / e) * q.turn;
        k.normal = normalize(k.normal - (g - k.normal * dot(g, k.normal)) * (gold ? 0.6 : 1));
        #undef DENT
    }
    else if (q.role == R_TRIM || q.role == R_STRAP)
    {
        // oiled leather: cracked, rubbed pale on the outside of every fold
        float crack = smoothstep(0.05, 0.0, abs(LookNoise(a * 95) - 0.5)) * shows, rub = smoothstep(0.45, 0.8, edge * 0.5 + mid * 0.6);
        k.albedo = mix(colour * (0.65 + 0.5 * big), colour * 2.1 + vec3(0.03, 0.022, 0.015), rub * 0.55) * (1 - 0.6 * crack);
        k.rough = mix(0.44, 0.68, rub) + 0.2 * (mid - 0.5); k.metal = 0;
        float e = max(metre, 0.0008); vec3 g = (vec3(LookNoise((a + vec3(e, 0, 0)) * 170), LookNoise((a + vec3(0, e, 0)) * 170), LookNoise((a + vec3(0, 0, e)) * 170)) - LookNoise(a * 170)) * (0.0009 * shows / e) * q.turn;
        k.normal = normalize(k.normal - (g - k.normal * dot(g, k.normal)));
    }
    else if (q.role == R_CLOTH || q.role == R_CAPE || q.role == R_UNDER)
    {
        // heavy wool and canvas: a weave up close, faded where the sun gets at it, dark where it is wet
        vec3 w = abs(q.round); vec2 s = (w.y > max(w.x, w.z) ? a.xz : w.x > w.z ? a.zy : a.xy) * 520;
        float weave = (sin(s.x * 6.283) * sin(s.y * 6.283) * 0.5 + 0.5), seen = smoothstep(0.0009, 0.0003, metre);
        k.albedo = colour * (0.62 + 0.62 * big) * mix(1, 0.7 + 0.6 * weave, seen) + colour * edge * 0.5; k.rough = 0.88 - 0.3 * smoothstep(0.55, 0.8, mid);
        float e = max(metre, 0.002), hang = q.role == R_CAPE ? 0.055 : 0.0;
        #define FOLD(p) (LookNoise((p) * vec3(9, 1.6, 9)) * hang + LookNoise((p) * vec3(24, 7, 24)) * 0.010 + LookNoise((p) * 60) * 0.0016)
        vec3 g = (vec3(FOLD(a + vec3(e, 0, 0)), FOLD(a + vec3(0, e, 0)), FOLD(a + vec3(0, 0, e))) - FOLD(a)) / e * q.turn; k.normal = normalize(k.normal - (g - k.normal * dot(g, k.normal)));
        #undef FOLD
    }
    else if (q.role == R_LIGHT) { k.rough = 0.35; }
    // soot and grease lie where nothing rubs them off
    float dirt = clamp((1 - q.facts.y) * 0.75 + crease * 0.45 + 0.6 * big - 0.30, 0, 1);
    k.albedo *= mix(vec3(1), vec3(0.42, 0.37, 0.31), dirt); k.rough = mix(k.rough, 0.75, dirt * 0.6); k.metal *= 1 - 0.6 * dirt;
    // the road: caked round the boots, splashed to the knee, a few drops higher
    float splash = LookNoise(a * 23 + 3) * 0.6 + LookNoise(a * 70) * 0.4, height = a.y + 0.10 * (big - 0.5) - (q.role == R_CAPE ? 0.28 : 0);
    float caked = smoothstep(0.30, 0.05, height + 0.16 * (splash - 0.5)), drops = smoothstep(0.66, 0.70, splash) * smoothstep(1.0, 0.25, a.y), mudded = clamp(max(caked, drops * 0.85), 0, 1);
    float clods = LookNoise(a * 55) * 0.6 + LookNoise(a * 130) * 0.4; vec3 mud = mix(vec3(0.028, 0.021, 0.015), vec3(0.088, 0.066, 0.045), clamp(mid * 0.6 + clods * 0.7 - 0.2, 0, 1));
    k.albedo = mix(k.albedo, mud, mudded); k.metal *= 1 - mudded; k.rough = mix(k.rough, 0.62 + 0.35 * mid, mudded);
    if (mudded > 0.02)
    {
        float e = max(metre, 0.0015);
        #define LUMP(p) (LookNoise((p) * 55) * 0.007 + LookNoise((p) * 130) * 0.0025)
        vec3 g = (vec3(LUMP(a + vec3(e, 0, 0)), LUMP(a + vec3(0, e, 0)), LUMP(a + vec3(0, 0, e))) - LUMP(a)) / e * mudded; k.normal = normalize(k.normal - (g - k.normal * dot(g, k.normal)));
        #undef LUMP
    }
    // rain has run down everything that stands upright
    float run = smoothstep(0.60, 0.80, LookNoise(vec3(a.x * 38, a.y * 2.2, a.z * 38))) * (1 - abs(k.normal.y));
    k.rough = mix(k.rough, k.rough * 0.55, run * 0.7); k.albedo *= 1 - 0.18 * run;
}
#endif
#ifdef LOOK_LIGHT
void Worn_Light(LookLit q, inout vec3 colour)
{
    // old lamps behind scratched glass: uneven, dim in places, never a clean bright line
    if (q.role == R_LIGHT) { float a = LookCloud(q.at * 9), b = LookNoise(q.at * 75); colour *= (0.10 + 1.0 * smoothstep(0.35, 0.75, a)) * (0.45 + 0.6 * b) * mix(0.06, 1, smoothstep(0.12, 0.42, q.at.y + 0.22 * (b - 0.5))); }
}
// smoke from the chimneys: it stands in the air over the roofs, leans with the wind and thins out
void Worn_Sky(vec3 way, inout vec3 colour)
{
    const vec4 FIRE[6] = vec4[](vec4(-5.7, 11.2, 46.5, 0.55), vec4(9.2, 13.6, 47.5, 0.5), vec4(11.5, 11.2, 35, 0.45), vec4(-17, 11, 50, 0.6), vec4(4.3, 13.2, 48, 0.4), vec4(-27, 11, 58, 0.7));
    vec2 flat_ = normalize(way.xz); float thick = 0;
    for (int i = 0; i < 6; i++)
    {
        vec3 from = FIRE[i].xyz - g.now.eye; float far = dot(from.xz, flat_); if (far < 1) continue;
        vec3 at = way * (far / max(length(way.xz), 1e-3)) - from; float up = at.y, side = dot(at.xz, vec2(flat_.y, -flat_.x));
        if (up < 0 || up > 9) continue;
        float lean = 0.35 * up + 0.05 * up * up, wide = 0.30 + 0.24 * up; vec3 p = vec3(side - lean, up * 0.75, float(i) * 7);
        float d = (side - lean + (LookCloud(p * 0.45) - 0.5) * (0.8 + 0.7 * up)) / wide;
        thick += FIRE[i].w * exp(-d * d) * (0.2 + 1.5 * LookCloud(vec3((side - lean) * 0.8, up * 0.55, float(i) * 3))) * smoothstep(9.0, 0.5, up) * smoothstep(0.0, 0.3, up);
    }
    colour = mix(colour, colour * 0.42, clamp(thick, 0, 0.8));
}
#endif
#ifdef LOOK_FINISH
vec3 Worn_Picture(ivec2 p, vec3 c, sampler2D whole, float exposure) { return c; }
vec3 Worn_Print(ivec2 p, vec3 c) { return c; }
#endif
