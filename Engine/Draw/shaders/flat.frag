#version 460
#extension GL_GOOGLE_include_directive : require
#include "flat.glsl"
layout(location = 0) in vec2 at;
layout(location = 1) flat in uint which;
layout(location = 0) out vec4 c;
layout(set = 0, binding = 0) uniform sampler2D letters;
layout(set = 0, binding = 1) uniform sampler2D pages[64];

// Colours come out multiplied by how much they cover.
vec4 ink(uint v) { vec4 k = unpackUnorm4x8(v); return vec4(k.rgb * k.a, k.a); }

/// How far outside a box with round corners, in pixels.
float outside(vec2 p, vec2 half_, vec4 round_)
{
    float r = p.y < 0 ? (p.x < 0 ? round_.x : round_.y) : (p.x < 0 ? round_.w : round_.z);
    vec2 q = abs(p) - half_ + r;
    return min(max(q.x, q.y), 0) + length(max(q, vec2(0))) - r;
}
float cover(vec2 p, vec2 half_, vec4 round_) { return clamp(0.5 - outside(p, half_, round_), 0, 1); }

// A box blurred as wide as sigma, exact across and summed up and down (after Evan Wallace).
float erf(float x) { float a = abs(x), t = 1 + (0.278393 + (0.230389 + 0.078108 * a * a) * a) * a; t *= t; return sign(x) * (1 - 1 / (t * t)); }
float blurred(vec2 p, vec2 half_, vec4 round_, float sigma)
{
    if (sigma < 0.3) return cover(p, half_, round_);
    float low = p.y - half_.y, high = p.y + half_.y, a = clamp(-3 * sigma, low, high), b = clamp(3 * sigma, low, high), one = (b - a) / 6, y = a + one / 2, sum = 0;
    for (int i = 0; i < 6; i++, y += one)
    {
        float dy = p.y - y, r = dy < 0 ? (p.x < 0 ? round_.x : round_.y) : (p.x < 0 ? round_.w : round_.z), d = min(half_.y - r - abs(dy), 0), wide = half_.x - r + sqrt(max(0, r * r - d * d));
        float across = 0.5 * (erf((p.x + wide) / (sigma * 1.41421)) - erf((p.x - wide) / (sigma * 1.41421)));
        sum += across * exp(-y * y / (2 * sigma * sigma)) / (2.50663 * sigma) * one;
    }
    return clamp(sum, 0, 1);
}

vec4 along(Flat s, float t)
{
    vec4 k = ink(s.ink.x);
    k = mix(k, ink(s.ink.y), clamp((t - s.uv.x) / max(s.uv.y - s.uv.x, 1e-5), 0, 1));
    k = mix(k, ink(s.ink.z), clamp((t - s.uv.y) / max(s.uv.z - s.uv.y, 1e-5), 0, 1));
    k = mix(k, ink(s.ink.w), clamp((t - s.uv.z) / max(s.uv.w - s.uv.z, 1e-5), 0, 1));
    // too fine for the eye, but it keeps long dark blends from showing bands
    float grain = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))) - 0.5;
    return k.a > 0 ? max(k + vec4(grain / 255), vec4(0)) : k;
}

void paint()
{
    Flat s = said.shapes.v[which];
    vec2 here = gl_FragCoord.xy, half_ = s.box.zw, share = at / half_ * 0.5 + 0.5;
    uint kind = s.kind & 127, page = s.kind >> 8;
    vec2 uv = mix(s.uv.xy, s.uv.zw, share);
    // asked for everywhere, so that the size of a step is known next to an edge too
    vec4 picture = vec4(0);
    if (kind == PICTURE || kind == TILES)
    {
        vec2 dx = dFdx(uv), dy = dFdy(uv);
        if (kind == PICTURE)
        {
            // parts of a sheet must not take in their neighbours
            vec2 size = vec2(textureSize(pages[nonuniformEXT(page)], 0)), step_ = max(vec2(0.5) / size, 0.5 * max(abs(dx), abs(dy)));
            vec2 lo = min(s.uv.xy, s.uv.zw), hi = max(s.uv.xy, s.uv.zw);
            step_ = min(step_, (hi - lo) * 0.5);
            uv = clamp(uv, lo + step_, hi - step_);
        }
        picture = textureGrad(pages[nonuniformEXT(page)], uv, dx, dy);
    }
    if (s.lean.y != 0 ? here.y < s.clip.y || here.y > s.clip.w : any(lessThan(here, s.clip.xy)) || any(greaterThan(here, s.clip.zw))) discard;
    switch (kind)
    {
        case ARC:
        {
            float thick = s.edges.x * 0.5, r = length(at), mid = (s.uv.x + s.uv.y) * 0.5, wide = (s.uv.y - s.uv.x) * 0.5;
            vec2 q = vec2(at.x * cos(mid) + at.y * sin(mid), at.x * sin(mid) - at.y * cos(mid));      // its middle straight up
            float off = max(abs(r - half_.x + thick) - thick, (abs(atan(q.x, q.y)) - wide) * r);
            c = ink(s.ink.x) * clamp(0.5 - off, 0, 1);
            return;
        }
        case LETTER: c = ink(s.ink.x) * textureLod(letters, uv, 0).r; return;
        case FILL: c = ink(s.ink.x) * cover(at, half_, s.round); return;
        case BLEND: c = along(s, (s.kind & DOWN) != 0 ? share.y : share.x) * cover(at, half_, s.round); return;
        case GLOW: c = along(s, length(at / half_) * 0.70711) * cover(at, half_, s.round); return;
        case EDGE:
        {
            vec2 lo = -half_ + s.edges.xy, hi = half_ - s.edges.zw, mid = (lo + hi) / 2, in_ = max((hi - lo) / 2, vec2(0));
            vec4 r = max(s.round - vec4(max(s.edges.x, s.edges.y), max(s.edges.z, s.edges.y), max(s.edges.z, s.edges.w), max(s.edges.x, s.edges.w)), vec4(0));
            // sides meet at the corners' diagonals
            c = ink((at.y + half_.y) * s.edges.x < (half_.x - abs(at.x)) * s.edges.y ? s.ink.y : s.ink.x) * max(cover(at, half_, s.round) - cover(at - mid, in_, r), 0);
            return;
        }
        case SHADOW:
        {
            vec4 r = mix(vec4(0), max(s.round + s.edges.z, vec4(0)), greaterThan(s.round, vec4(0)));
            c = ink(s.ink.x) * blurred(at - s.edges.xy, half_ + s.edges.z, r, s.blur * 0.5) * (1 - cover(at, half_, s.round));
            return;
        }
        case HOLLOW: c = ink(s.ink.x) * (1 - blurred(at - s.edges.xy, half_ - s.edges.z, max(s.round - s.edges.z, vec4(0)), s.blur * 0.5)) * cover(at, half_, s.round); return;
        default:
        {
            vec4 t = unpackUnorm4x8(s.ink.x);
            c = picture * vec4(t.rgb * t.a, t.a) * cover(at, half_, s.round);
            return;
        }
    }
}

void main()
{
    paint();
    // cut to something that leans: its sides are soft, or they would show steps
    Flat s = said.shapes.v[which];
    if (s.lean.y != 0)
    {
        float x = gl_FragCoord.x + (gl_FragCoord.y - (s.clip.y + s.clip.w) * 0.5) * s.lean.y;
        c *= clamp(min(x - s.clip.x, s.clip.z - x) + 0.5, 0, 1);
    }
}
