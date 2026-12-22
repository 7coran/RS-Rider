// corner shading at half size, from the four nearest that lie at about the same depth
float FromHalf(sampler2D from, ivec2 p)
{
    float z = texelFetch(hardDepth, p, 0).x, sum = 0, all_ = 1e-4;
    ivec2 q = (p - 1) >> 1, most = ivec2(f.size + 1) / 2 - 1;
    vec2 t = (vec2(p) - vec2(q) * 2) * 0.5;
    for (int i = 0; i < 4; i++)
    {
        ivec2 o = ivec2(i & 1, i >> 1), at = clamp(q + o, ivec2(0), most);
        float w = mix(1 - t.x, t.x, float(o.x)) * mix(1 - t.y, t.y, float(o.y)), other = texelFetch(hardDepth, min(at << 1, ivec2(f.size) - 1), 0).x;
        w = (w + 1e-3) / (1 + 400 * abs(other - z) / max(z, 1e-7));
        sum += w * texelFetch(from, at, 0).x; all_ += w;
    }
    return clamp(sum / all_, 0, 1);
}
float Corners(ivec2 p) { return f.halfCorners == 0 ? texelFetch(corners, p, 0).x : min(FromHalf(corners, p) + 1e-4, 1); }
