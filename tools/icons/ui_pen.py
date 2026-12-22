"""The pen the interface pictures are drawn with: hard pixels only, light from the upper left.

A Pic has a margin all round, so a drawing may start at 0,0 and still get its outline; `done` cuts it to what is there.
Colours are '#rrggbb'. Where a picture is shaded a ramp is given instead, a list from dark to light made by `ramp`.
"""
import math
import numpy as np
from PIL import Image, ImageDraw

INK = '#000001'
MARGIN = 6
LIGHT = np.array([-.52, -.62, .59])


def rgb(c): return tuple(int(c[i:i + 2], 16) for i in (1, 3, 5))
def hexa(c): return '#%02x%02x%02x' % tuple(int(max(0, min(255, round(float(v))))) for v in c)
def mix(a, b, t): a, b = rgb(a), rgb(b); return hexa([a[i] + (b[i] - a[i]) * t for i in range(3)])


def ramp(*stops, n=5):
    """n colours from dark to light through the given ones."""
    out = []
    for i in range(n):
        t = i / (n - 1) * (len(stops) - 1); k = min(int(t), len(stops) - 2)
        out.append(mix(stops[k], stops[k + 1], t - k))
    return out


STEEL = ramp('#33363b', '#7d8288', '#d9dde0')
IRON = ramp('#24221f', '#55514b', '#96918a')
GOLD = ramp('#5e3f06', '#c1901b', '#ffe873')
WOOD = ramp('#3a220c', '#7a4e20', '#b98644')
SKIN = ramp('#6d3f22', '#c08a5c', '#f0c79c')
RED = ramp('#4c0806', '#a82018', '#e8685a')
FIRE = ramp('#8a1c02', '#e2650c', '#ffd83a')
GREEN = ramp('#16300c', '#3a7224', '#86b852')
BLUE = ramp('#141e4c', '#3a54a0', '#8ea8e0')
PURPLE = ramp('#28123c', '#68388a', '#b888d4')
BONE = ramp('#57503f', '#b3a98c', '#f4eed8')
WHITE = ramp('#7c7864', '#d9d3b6', '#ffffff')
CLOTH = ramp('#4a4130', '#93855f', '#d8caa0')
LEATHER = ramp('#2e1a0a', '#6b4320', '#a87842')


class Pic:
    def __init__(s, w=40, h=48):
        s.w, s.h = w + 2 * MARGIN, h + 2 * MARGIN
        s.c = np.zeros((s.h, s.w, 3), np.uint8)
        s.a = np.zeros((s.h, s.w), bool)

    # --- shapes as masks -------------------------------------------------------------------------------------------
    def _draw(s, what, pts, **k):
        im = Image.new('L', (s.w, s.h), 0)
        getattr(ImageDraw.Draw(im), what)([(x + MARGIN, y + MARGIN) for x, y in pts], fill=255, **k)
        return np.asarray(im) > 0

    def m_poly(s, *pts): return s._draw('polygon', pts)
    def m_oval(s, x0, y0, x1, y1):
        """The oval that fills the pixels from x0,y0 to x1,y1, both within."""
        y, x = np.mgrid[0:s.h, 0:s.w] - MARGIN
        cx, cy, rx, ry = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0 + 1) / 2, (y1 - y0 + 1) / 2
        return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0
    def m_box(s, x0, y0, x1, y1):
        m = np.zeros((s.h, s.w), bool); m[y0 + MARGIN:y1 + MARGIN + 1, x0 + MARGIN:x1 + MARGIN + 1] = True; return m
    def m_line(s, *pts, w=1): return s._draw('line', pts, width=w)

    # --- painting ------------------------------------------------------------------------------------------------
    def paint(s, m, col, how='round', lift=1.0, bias=0.0, over=None, deep=3.0, speck=0.0):
        """Fill a mask. A colour is laid flat; a ramp is lit as `round` (swollen) or `slope` (one bent sheet, light to dark).
        `over`: a colour for the pixels around it that something else already holds, which parts the two."""
        if not m.any(): return s
        if over: ring = grow(m) & ~m & s.a; s.c[ring] = rgb(over)
        if isinstance(col, str): s.c[m] = rgb(col); s.a |= m; return s
        y, x = np.mgrid[0:s.h, 0:s.w].astype(float)
        if how == 'round':
            d = np.minimum(depth(m), deep) / deep; z = np.sqrt(np.clip(1 - (1 - d) ** 2, 0, 1)) * deep * lift
            gy, gx = np.gradient(blur(z)); n = np.stack([-gx, -gy, np.ones_like(gx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
            v = (n @ LIGHT) * .78 + .12
        else:
            t = (x + y)[m]; v = 1 - ((x + y) - t.min()) / max(1, t.max() - t.min()); v = .5 + (v - .5) * lift
        s.tone(m, v + bias, col, speck)
        return s

    def tone(s, m, v, col, speck=0.0):
        """Lay a ramp by a value from 0 (dark) to 1 at every pixel."""
        if speck: v = v + (np.random.default_rng(7).random(v.shape) - .5) * speck
        k = np.clip((v * len(col)).astype(int), 0, len(col) - 1)
        s.c[m] = np.array([rgb(c) for c in col], np.uint8)[k][m]; s.a |= m

    def poly(s, pts, col, *a, **k): return s.paint(s.m_poly(*pts), col, *a, **k)
    def oval(s, x0, y0, x1, y1, col, *a, **k): return s.paint(s.m_oval(x0, y0, x1, y1), col, *a, **k)
    def box(s, x0, y0, x1, y1, col, *a, **k): return s.paint(s.m_box(x0, y0, x1, y1), col, *a, **k)
    def line(s, pts, col, w=1, **k): return s.paint(s.m_line(*pts, w=w), col, **k)
    def dots(s, col, *pts):
        for x, y in pts: s.c[y + MARGIN, x + MARGIN] = rgb(col); s.a[y + MARGIN, x + MARGIN] = True
        return s
    def clear(s, m): s.a &= ~m; return s

    def limb(s, a, b, ra, rb, col, over=None, bias=0.0):
        """A round rod from a to b, ra thick at one end and rb at the other."""
        y, x = np.mgrid[0:s.h, 0:s.w].astype(float) - MARGIN
        dx, dy = b[0] - a[0], b[1] - a[1]; l2 = dx * dx + dy * dy or 1e-9
        t = np.clip(((x - a[0]) * dx + (y - a[1]) * dy) / l2, 0, 1); r = ra + (rb - ra) * t
        ox, oy = x - a[0] - dx * t, y - a[1] - dy * t; d = np.hypot(ox, oy); m = d <= r
        if over: ring = grow(m) & ~m & s.a; s.c[ring] = rgb(over)
        nz = np.sqrt(np.clip(1 - (d / np.maximum(r, .1)) ** 2, 0, 1))
        v = (ox / np.maximum(r, .1) * LIGHT[0] + oy / np.maximum(r, .1) * LIGHT[1] + nz * LIGHT[2]) * .62 + .36
        if isinstance(col, str): s.c[m] = rgb(col); s.a |= m
        else: s.tone(m, v + bias, col)
        return s

    def ball(s, x, y, r, col, **k): return s.limb((x, y), (x, y), r, r, col, **k)

    def rod(s, total, near, far, cols):
        """A straight thing from lower left to upper right: the pixels where x+y runs from `total` on, one colour a step, x-y from near to far."""
        y, x = np.mgrid[0:s.h, 0:s.w] - MARGIN
        for i, c in enumerate(cols):
            if c: s.paint((x + y == total + i) & (x - y >= near) & (x - y <= far), c)
        return s

    def art(s, text, keys, x=0, y=0):
        """Pixels written by hand, a letter a pixel; '.' and ' ' stay empty, '#' is ink."""
        for j, row in enumerate(text.strip('\n').split('\n')):
            for i, k in enumerate(row):
                if k in '. ': continue
                s.dots(INK if k == '#' else keys[k], (x + i, y + j))
        return s

    def star(s, x, y, long, short, points, light, dark, turn=-90.0):
        """A star of folded paper: every ray has a lit and a dark half."""
        q = [(x + (long if i % 2 == 0 else short) * math.cos(math.radians(turn + i * 180 / points)),
              y + (long if i % 2 == 0 else short) * math.sin(math.radians(turn + i * 180 / points))) for i in range(points * 2)]
        for i in range(points * 2):
            a, b = q[i], q[(i + 1) % (points * 2)]; mx, my = (a[0] + b[0]) / 2 - x, (a[1] + b[1]) / 2 - y
            s.poly([(x, y), a, b], light if (i % 2 == 1) == (mx - my * .2 < 0) or my < -abs(mx) * 3 and mx < 0 else dark)
        return s

    # --- finishing -----------------------------------------------------------------------------------------------
    def edge(s, col=INK, corners=False):
        m = grow(s.a, corners) & ~s.a; s.c[m] = rgb(col); s.a |= m; return s
    def shadow(s, wide=25, high=25, col='#1c1711'):
        """A dark pixel down right of everything, left out where it would grow past the size the picture may have."""
        m = np.zeros_like(s.a); m[1:, 1:] = s.a[:-1, :-1]; m &= ~s.a
        ys, xs = np.nonzero(s.a); m[ys.min() + high:] = False; m[:, xs.min() + wide:] = False
        s.c[m] = rgb(col); s.a |= m; return s
    def under(s, other, dx=0, dy=0):
        """Put another picture behind this one."""
        o = shift(other, dx, dy); m = o.a & ~s.a; s.c[m] = o.c[m]; s.a |= m; return s
    def lay(s, other, dx=0, dy=0, over=None):
        """Put another picture on top of this one."""
        o = shift(other, dx, dy)
        if over: ring = grow(o.a) & ~o.a & s.a; s.c[ring] = rgb(over)
        s.c[o.a] = o.c[o.a]; s.a |= o.a; return s
    def scale(s, k):
        """The same picture k times as large, nearest pixel."""
        o = s.copy(); y, x = np.mgrid[0:s.h, 0:s.w]; q = lambda v, n: np.clip(np.floor((v - MARGIN + .5) / k).astype(int) + MARGIN, 0, n - 1)
        o.c, o.a = s.c[q(y, s.h), q(x, s.w)], s.a[q(y, s.h), q(x, s.w)]; return o
    def copy(s): o = Pic.__new__(Pic); o.w, o.h, o.c, o.a = s.w, s.h, s.c.copy(), s.a.copy(); return o
    def mirror(s): o = s.copy(); o.c = o.c[:, ::-1].copy(); o.a = o.a[:, ::-1].copy(); return o
    def recolour(s, f):
        """Every colour through f (r,g,b as 0..255 floats in an n by 3 array)."""
        o = s.copy(); o.c[o.a] = np.clip(f(o.c[o.a].astype(float)), 0, 255).round().astype(np.uint8); return o
    def few(s, n=16):
        """At most n colours: the two nearest become one until it fits. Ink stays ink."""
        while True:
            cols, count = np.unique(s.c[s.a], axis=0, return_counts=True)
            if len(cols) <= n: return s
            f = cols.astype(float); d = ((f[:, None] - f[None]) ** 2).sum(-1); d[np.diag_indices(len(f))] = 1e9
            dark = f.sum(1) < 4; d[dark] = 1e9; d[:, dark] = 1e9
            i, j = np.unravel_index(d.argmin(), d.shape)
            if count[i] < count[j]: i, j = j, i
            s.c[(s.c == cols[j]).all(-1) & s.a] = cols[i]

    def cut(s):
        ys, xs = np.nonzero(s.a); return s.c[ys.min():ys.max() + 1, xs.min():xs.max() + 1], s.a[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    def image(s):
        c, a = s.cut(); return Image.fromarray(np.dstack([c * a[..., None], a.astype(np.uint8) * 255]).astype(np.uint8), 'RGBA')


def shift(p, dx, dy):
    o = p.copy(); o.c[:] = 0; o.a[:] = False
    ys, xs = np.nonzero(p.a); y, x = ys + dy, xs + dx; ok = (y >= 0) & (x >= 0) & (y < p.h) & (x < p.w)
    o.c[y[ok], x[ok]] = p.c[ys[ok], xs[ok]]; o.a[y[ok], x[ok]] = True; return o


def grow(m, corners=False):
    o = m.copy(); o[1:] |= m[:-1]; o[:-1] |= m[1:]; o[:, 1:] |= m[:, :-1]; o[:, :-1] |= m[:, 1:]
    if corners: o[1:, 1:] |= m[:-1, :-1]; o[:-1, :-1] |= m[1:, 1:]; o[1:, :-1] |= m[:-1, 1:]; o[:-1, 1:] |= m[1:, :-1]
    return o


def depth(m):
    """How far each pixel of a mask lies from its rim."""
    iy, ix = np.nonzero(m); oy, ox = np.nonzero(~m); d = np.zeros(m.shape)
    if len(iy): d[iy, ix] = np.sqrt(((iy[:, None] - oy[None]) ** 2 + (ix[:, None] - ox[None]) ** 2).min(1)) - .5
    return d


def blur(z):
    q = np.pad(z, 1, mode='edge'); return (q[1:-1, 1:-1] * 4 + (q[:-2, 1:-1] + q[2:, 1:-1] + q[1:-1, :-2] + q[1:-1, 2:]) * 2
        + q[:-2, :-2] + q[2:, 2:] + q[:-2, 2:] + q[2:, :-2]) / 16


def curve(*p, n=10, closed=False):
    """A smooth way through the points."""
    out, m = [], len(p); at = (lambda i: p[i % m]) if closed else (lambda i: p[max(0, min(m - 1, i))])
    for i in range(m if closed else m - 1):
        a, b, c, d = at(i - 1), at(i), at(i + 1), at(i + 2)
        for k in range(n):
            t = k / n
            out.append(tuple(.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1)))
    return out if closed else out + [p[-1]]
