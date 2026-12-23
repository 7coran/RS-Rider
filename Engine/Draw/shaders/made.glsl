// Materials that came through the bake (MaterialNote in Core/Model.cs, written by Scene.Packs.cs): any kind from 16 on.
// map: colour; facing: two numbers, green up; extra: red open, green rough, blue metal; smoothness: 1 - rough; pad1: metal in the low byte, then flags; pad2: glow, three bytes and a power of two; glowMap: what of it shines.
uint PictureOf(uint i) { return i == NONE ? 0 : i; }        // some drivers look the picture up even where nothing asks for it
const uint MADE = 16, MADE_COLOURED = 256, MADE_DARK = 1024, MADE_DARK_BRIGHTEST = 2048;          // its corners have colours of their own; it shines once it is dark; only the bright and warm part of its picture does

vec3 MadeGlow(uint g) { return vec3(g & 255, g >> 8 & 255, g >> 16 & 255) / 255 * exp2(float(g >> 24) - 128); }

// Tells the loading of pictures how many pixels wide this material's pictures would have to be for one of theirs to cover one of the screen's: a vote for 64, 128, ... 8192.
// One pixel in sixteen votes each frame, another one every time; 17: all of them.
void MadeSeen(uint material, ivec2 p, vec2 ux, vec2 uy)
{
    if (f.seenEvery == 0 || f.seenEvery < 17 && uint((p.x & 3) + (p.y & 3) * 4) != f.seenEvery - 1) return;
    float a = length(ux), b = length(uy), g = max(min(a, b), max(a, b) / 8);        // seen at a slant, the sampler takes up to nine steps along the longer side
    atomicAdd(f.seen.v[material * 8 + uint(clamp(ceil(-log2(max(g, 1e-7))) - 6, 0, 7))], 1);
}

// at: corners from the eye, in the world; normal: the corners' own, already turned into the world; albedo: the colour map times the material's colour
void MadeSurface(Material m, uvec3 t, vec3 w, vec3 at[3], vec2 uv[3], vec2 u, vec2 ux, vec2 uy, inout vec3 albedo, inout vec3 normal, out float rough, out float metal, out float open, out vec3 glow)
{
    rough = 1 - m.smoothness; metal = float(m.pad1 & 255) / 255; open = 1; glow = MadeGlow(m.pad2);
    if (m.glowMap != NONE) glow *= textureGrad(maps[nonuniformEXT(PictureOf(m.glowMap))], u, ux, uy).rgb;
    if ((m.pad1 & MADE_COLOURED) != 0)
    {
        vec3 c = vec3(0);
        for (int i = 0; i < 3; i++) { uint k = f.colours.v[t[i]]; c += w[i] * vec3(k & 255, k >> 8 & 255, k >> 16 & 255); }
        albedo *= c / 255;
    }
    if (m.extra != NONE) { vec3 k = textureGrad(maps[nonuniformEXT(PictureOf(m.extra))], u, ux, uy).rgb; open = k.r; rough *= k.g; metal *= k.b; }
    if (m.facing != NONE)
    {
        vec2 n2 = textureGrad(maps[nonuniformEXT(PictureOf(m.facing))], u, ux, uy).xy * 2 - 1;
        // the way the picture's u runs over this triangle
        vec3 e1 = at[1] - at[0], e2 = at[2] - at[0];
        vec2 d1 = uv[1] - uv[0], d2 = uv[2] - uv[0];
        float det = d1.x * d2.y - d1.y * d2.x;
        vec3 along = (e1 * d2.y - e2 * d1.y) * (det < 0 ? -1 : 1), down = (e2 * d1.x - e1 * d2.x) * (det < 0 ? -1 : 1);
        along -= normal * dot(normal, along);
        if (dot(along, along) > 1e-20)
        {
            along = normalize(along);
            vec3 up = cross(normal, along);
            if (dot(up, down) > 0) up = -up;            // v runs down the picture, green up
            normal = normalize(along * n2.x + up * n2.y + normal * sqrt(max(1 - dot(n2, n2), 0.0025)));
        }
    }
}
