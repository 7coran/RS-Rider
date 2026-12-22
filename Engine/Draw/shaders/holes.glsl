// Leaves, hair and other sheets: what may have holes in it, or is seen from both sides. They have lists of their own (clusters.comp), so that
// everything whole keeps a pass without a question to each pixel.
bool Hole(uint material, vec2 uv, bool front)
{
    Material m = f.materials.v[material];
    // asked before any branch: a picture's size is chosen from what the neighbouring pixels ask
    float solid = texture(maps[nonuniformEXT(m.map == NONE ? 0 : m.map)], uv).a;
    if (!front && (m.pad1 & SHEET) == 0) return true;
    uint least = m.pad1 >> 16 & 255;
    return least != 0 && (m.map == NONE ? 1 : solid) * m.colour.a * 255 < float(least);
}
