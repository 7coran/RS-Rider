"""
A very small software renderer for inventory pictures: orthographic, z-buffer, a handful of hard shades, no smoothing, 36 x 32 pixels.
x goes right, y up, z towards the eye. A Mesh is built from the shapes below, turned as a whole and fitted into the picture by Mesh.icon().
Shades change the lightness of a colour only, and every colour lands on a grid of 64 hues, 8 saturations and 128 lights: that gives the look of the time.
"""
import colorsys, math
import numpy as np

W, H, SS = 36, 32, 5
OUTLINE, SHADOW = (0, 0, 1), (0x30, 0x20, 0x20)
LIGHT = np.array([-0.52, 0.62, 0.59]); LIGHT /= np.linalg.norm(LIGHT)
STEPS = 7

def turn(x=0, y=0, z=0):
    """Degrees, about x first (the top comes forward), then y, then z (counter-clockwise)."""
    x, y, z = (math.radians(a) for a in (x, y, z)); c, s = math.cos, math.sin
    return (np.array([[c(z), -s(z), 0], [s(z), c(z), 0], [0, 0, 1]]) @ np.array([[c(y), 0, s(y)], [0, 1, 0], [-s(y), 0, c(y)]]) @ np.array([[1, 0, 0], [0, c(x), -s(x)], [0, s(x), c(x)]]))

def curve(*p, n=5):
    """A soft line through the points, of any number of numbers each."""
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        for k in range(n):
            t = k / n; out.append(tuple(0.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in range(len(b))))
    return out + [tuple(p[-1])]

def arc(r, a, b, n=10, x=0, y=0, ry=None):
    ry = r if ry is None else ry
    return [(x + r * math.cos(math.radians(a + (b - a) * i / n)), y + ry * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)]

def mirror(half):
    """The whole outline from its right half, listed from the top to the bottom."""
    return list(half) + [(-x, y) for x, y in reversed(half) if abs(x) > 1e-6]

def rgb(c): return ((c >> 16) & 255, (c >> 8) & 255, c & 255)
def shade(c, f):
    """A colour brighter or darker, on the grid."""
    h, l, s = colorsys.rgb_to_hls(*(v / 255 for v in rgb(c)))
    h, s, l = round(h * 64) / 64, round(s * 7) / 7, min(120, max(5, round(l * f * 128))) / 128
    return tuple(int(round(v * 255)) for v in colorsys.hls_to_rgb(h % 1, l, s))

class Mesh:
    def __init__(self): self.faces, self.marks = [], []

    # what everything else is made of
    def face(self, pts, col, normals=None, glow=None, two=True):
        """A flat face of any outline, or a triangle with a normal at each corner. A glowing one has the same light from everywhere."""
        self.faces.append((np.asarray(pts, float), None if normals is None else np.asarray(normals, float), col, glow, two)); return self
    def quad(self, a, b, c, d, col, na=None, nb=None, nc=None, nd=None, glow=None, two=False):
        if na is None: return self.face([a, b, c], col, None, glow).face([a, c, d], col, None, glow)
        return self.face([a, b, c], col, [na, nb, nc], glow, two).face([a, c, d], col, [na, nc, nd], glow, two)
    def add(self, other, at=(0, 0, 0), rot=(0, 0, 0), scale=1):
        m = turn(*rot); s = np.ones(3) * scale; at = np.array(at, float)
        for p, n, c, g, two in other.faces: self.faces.append(((p * s) @ m.T + at, None if n is None else (n / s) @ m.T, c, g, two))
        for k, p, *rest in other.marks: self.marks.append((k, (np.asarray(p, float) * s) @ m.T + at, *rest))
        return self
    # single pixels laid on top where nothing stands in front of them
    def dot(self, p, col, w=1, h=1): self.marks.append(("dot", [p], col, w, h)); return self
    def line(self, pts, col, w=1): self.marks.append(("line", pts, col, w)); return self
    def stamp(self, p, rows, col, over=False):
        """A sign set pixel by pixel. `col` is a colour for every #, or a table of letters."""
        self.marks.append(("stamp", [p], rows, col if isinstance(col, dict) else {"#": col}, over)); return self

    # shapes
    def box(self, at, size, col, top=(1, 1), rot=(0, 0, 0), topcol=None, glow=None):
        w, h, d = (s / 2 for s in size); tx, tz = top; m = turn(*rot); at = np.array(at, float)
        v = [np.array(p) @ m.T + at for p in [(-w, -h, -d), (w, -h, -d), (w, -h, d), (-w, -h, d), (-w * tx, h, -d * tz), (w * tx, h, -d * tz), (w * tx, h, d * tz), (-w * tx, h, d * tz)]]
        for i, f in enumerate([(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]): self.face([v[k] for k in f], topcol if i == 1 and topcol is not None else col, None, glow)
        return self
    def lathe(self, prof, col, n=12, at=(0, 0, 0), rot=(0, 0, 0), smooth=True, flat=1.0, caps=True, glow=None):
        """Turned round the y axis. `prof` is (radius, y) from the top down; `col` one colour or one a step; `flat` squeezes its depth."""
        out = Mesh(); k = len(prof); cols = col if isinstance(col, (list, tuple)) else [col] * (k - 1)
        if prof[0][1] < prof[-1][1]: prof, cols = prof[::-1], cols[::-1] # its normals would point inwards
        ang = [2 * math.pi * (i + 0.5) / n for i in range(n + 1)]
        P = [[np.array([r * math.cos(a), y, r * flat * math.sin(a)]) for a in ang] for r, y in prof]
        seg = []
        for (r0, y0), (r1, y1) in zip(prof, prof[1:]):
            l = math.hypot(r1 - r0, y1 - y0) or 1; seg.append(((y0 - y1) / l, (r1 - r0) / l))
        for j in range(k - 1):
            for i in range(n):
                if smooth:
                    N = lambda jj, a: _unit([seg[jj][0] * math.cos(a), seg[jj][1], seg[jj][0] * math.sin(a) / flat])
                    def V(row, a):
                        o = j - 1 if row == j else j + 1
                        n0 = N(j, a)
                        if 0 <= o < k - 1:
                            n1 = N(o, a)
                            if n0 @ n1 > 0.55: return _unit(n0 + n1)
                        return n0
                    out.quad(P[j][i], P[j][i + 1], P[j + 1][i + 1], P[j + 1][i], cols[j], V(j, ang[i]), V(j, ang[i + 1]), V(j + 1, ang[i + 1]), V(j + 1, ang[i]), glow)
                else: out.quad(P[j][i], P[j][i + 1], P[j + 1][i + 1], P[j + 1][i], cols[j], glow=glow)
        if caps:
            if prof[0][0] > 0.01: out.face(P[0][:-1], cols[0], None, glow)
            if prof[-1][0] > 0.01: out.face(P[-1][:-1], cols[-1], None, glow)
        return self.add(out, at, rot)
    def ball(self, at, r, col, n=10, m=6, rot=(0, 0, 0), smooth=True, glow=None):
        r = (r, r, r) if np.isscalar(r) else r
        s = Mesh().lathe([(math.sin(math.pi * i / m), math.cos(math.pi * i / m)) for i in range(m + 1)], col, n, smooth=smooth, caps=False, glow=glow)
        return self.add(s, at, rot, np.array(r, float))
    def tube(self, pts, r, col, n=7, smooth=True, caps=True, capcol=None, glow=None):
        """A pipe along the points; `r` one radius or one a point, `col` one colour or one a step."""
        P = [np.array(p if len(p) == 3 else (*p, 0), float) for p in pts]; k = len(P); R = [r] * k if np.isscalar(r) else list(r); cols = col if isinstance(col, (list, tuple)) else [col] * (k - 1)
        T = [_unit(P[min(i + 1, k - 1)] - P[max(i - 1, 0)]) for i in range(k)]
        u = _unit(np.cross(T[0], [0.13, 0.21, 1] if abs(T[0][2]) < 0.9 else [0, 1, 0.1])); rings, norms = [], []
        for i in range(k):
            u = _unit(u - T[i] * (u @ T[i])); v = np.cross(T[i], u)
            nn = [u * math.cos(a) + v * math.sin(a) for a in [2 * math.pi * j / n for j in range(n + 1)]]; norms.append(nn); rings.append([P[i] + q * R[i] for q in nn])
        for i in range(k - 1):
            for j in range(n):
                q = (rings[i][j], rings[i][j + 1], rings[i + 1][j + 1], rings[i + 1][j]); a = (norms[i][j], norms[i][j + 1], norms[i + 1][j + 1], norms[i + 1][j]) if smooth else ()
                self.quad(*q, cols[i], *a, glow=glow)
        if caps:
            for i, c in ((0, cols[0]), (-1, cols[-1])):
                if R[i] > 0.05: self.face(rings[i][:-1], c if capcol is None else capcol, None, glow)
        return self
    def ring(self, at, r, thick, col, n=16, m=6, rot=(0, 0, 0), a=0, b=360, ry=None, glow=None, smooth=True):
        """Lies in the plane of the picture; part of one from angle a to b."""
        p = arc(r, a, b, n, ry=ry); whole = abs(b - a) >= 360
        s = Mesh()
        if whole: p = p + [p[1]]
        s.tube(p, thick, col, m, smooth, not whole, glow=glow); return self.add(s, at, rot)
    def plate(self, pts, depth, col, at=(0, 0, 0), rot=(0, 0, 0), edge=None, bevel=0, glow=None, holes=()):
        """An outline cut out of a sheet, facing the eye. With a bevel the face is smaller than the outline and its sides catch the light."""
        s = Mesh(); d = depth / 2; edge = col if edge is None else edge; n = len(pts)
        area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)); pts = list(pts) if area > 0 else list(reversed(pts))
        front = _inset(pts, bevel) if bevel else pts
        def rim(o, i, z0, z1):
            for a in range(len(o)):
                b = (a + 1) % len(o); s.quad((*o[a], z0), (*o[b], z0), (*i[b], z1), (*i[a], z1), edge, glow=glow)
        for z in (d, -d): s.faces.append((np.array([(*p, z) for p in front], float), None, col, glow, [np.array([(*p, z) for p in h], float) for h in holes] or True))
        if bevel: rim(pts, front, 0, d); rim(pts, front, 0, -d)
        else: rim(pts, pts, -d, d)
        for h in holes: rim(h, h, -d, d)
        return self.add(s, at, rot)
    def sheet(self, f, nu, nv, col, at=(0, 0, 0), rot=(0, 0, 0), smooth=False):
        """Cloth: f(u, v) gives a point for u, v from 0 to 1; `col` is a colour or a function of the step (i, j)."""
        s = Mesh(); P = [[np.array(f(i / nu, j / nv), float) for j in range(nv + 1)] for i in range(nu + 1)]
        N = [[_unit(np.cross(P[min(i + 1, nu)][j] - P[max(i - 1, 0)][j], P[i][min(j + 1, nv)] - P[i][max(j - 1, 0)])) for j in range(nv + 1)] for i in range(nu + 1)]
        for i in range(nu):
            for j in range(nv):
                c = col(i, j) if callable(col) else col
                if c is None: continue
                s.quad(P[i][j], P[i + 1][j], P[i + 1][j + 1], P[i][j + 1], c, *((N[i][j], N[i + 1][j], N[i + 1][j + 1], N[i][j + 1]) if smooth else ()), two=True)
        return self.add(s, at, rot)
    def rock(self, at, r, cols, seed=0, rough=0.22, chance=0.3, rot=(0, 0, 0), n=1):
        """A lump of flat faces. Of `cols` the first is the stone, the others come up on a share of the faces."""
        g = np.random.default_rng(seed); v, f = _ico(n); v = v * (1 + g.uniform(-rough, rough, (len(v), 1))) * np.array(r if not np.isscalar(r) else (r, r, r), float); s = Mesh()
        for t in f: s.face(v[list(t)], cols[0] if len(cols) == 1 or g.random() > chance else cols[1 + int(g.integers(len(cols) - 1))])
        return self.add(s, at, rot)

    # the picture
    def icon(self, rot=(0, 0, 0), fit=(30, 27), at=(0, 0), cover=0.45, scale=None):
        """Turned, made to fit and drawn: a 32 x 36 array of colours and alpha, outline and shadow included."""
        m = Mesh().add(self, rot=rot); pts = np.concatenate([f[0] for f in m.faces] + [np.asarray(k[1]).reshape(-1, 3) for k in m.marks if k[0] != "stamp"])
        lo, hi = pts[:, :2].min(0), pts[:, :2].max(0); k = scale or min(fit[0] / max(hi[0] - lo[0], 1e-6), fit[1] / max(hi[1] - lo[1], 1e-6)); mid = (lo + hi) / 2
        def screen(p): p = np.asarray(p, float).reshape(-1, 3); return np.stack([(p[:, 0] - mid[0]) * k + W / 2 - 0.5 + at[0], H / 2 - 0.5 - at[1] - (p[:, 1] - mid[1]) * k, p[:, 2] * k], 1)
        zb = np.full((H * SS, W * SS), -1e9); key = np.full((H * SS, W * SS), -1, int); table = {}
        for p, n, c, g, two in m.faces: _raster(screen(p), n, c, g, [screen(h) for h in two] if isinstance(two, list) else two, zb, key, table)
        cells = key.reshape(H, SS, W, SS).transpose(0, 2, 1, 3).reshape(H * W, SS * SS); back = {i: v for v, i in table.items()}
        img = np.zeros((H * W, 4), np.uint8); need = SS * SS * cover
        for i in np.nonzero((cells >= 0).sum(1) >= need)[0]:
            got = cells[i][cells[i] >= 0]; ids, cnt = np.unique(got, return_counts=True); c, st = back[ids[cnt.argmax()]]; img[i] = (*shade(c, st), 255)
        img = img.reshape(H, W, 4); deep = zb.reshape(H, SS, W, SS).max((1, 3))
        def put(x, y, z, c, over=False):
            x, y = int(x), int(y)
            if 1 <= x < W - 1 and 1 <= y < H - 1 and (over or z >= deep[y, x] - 1.2): img[y, x] = (*shade(c, 1), 255)
        for kind, p, *a in m.marks:
            q = screen(p)
            if kind == "dot":
                c, w, h = a; x0, y0 = math.floor(q[0, 0] - w / 2 + 0.5), math.floor(q[0, 1] - h / 2 + 0.5)
                for i in range(w):
                    for j in range(h): put(x0 + i, y0 + j, q[0, 2], c)
            elif kind == "line":
                c, w = a
                for s, e in zip(q, q[1:]):
                    steps = max(1, int(round(max(abs(e[0] - s[0]), abs(e[1] - s[1])))))
                    for i in range(steps + 1):
                        t = s + (e - s) * i / steps
                        for o in range(w): put(math.floor(t[0]) + o, math.floor(t[1]), t[2], c)
            else:
                rows, pal, over = a; x0, y0 = math.floor(q[0, 0]) - len(rows[0]) // 2, math.floor(q[0, 1]) - len(rows) // 2
                for j, r in enumerate(rows):
                    for i, ch in enumerate(r):
                        if ch in pal: put(x0 + i, y0 + j, q[0, 2], pal[ch], over)
        return finish(img)

def finish(img):
    """The black line round the shape, then the shadow down right of it."""
    a = img[..., 3] > 0; near = np.zeros_like(a); near[1:] |= a[:-1]; near[:-1] |= a[1:]; near[:, 1:] |= a[:, :-1]; near[:, :-1] |= a[:, 1:]
    img[near & ~a] = (*OUTLINE, 255); a = a | near; low = np.zeros_like(a); low[1:, 1:] = a[:-1, :-1]; img[low & ~a] = (*SHADOW, 255); return img

def _unit(v): v = np.asarray(v, float); return v / (np.linalg.norm(v) or 1)

def _inset(p, d):
    out = []
    for i in range(len(p)):
        a, b, c = (np.array(p[(i + k) % len(p)], float) for k in (-1, 0, 1)); u, v = _unit(b - a), _unit(c - b); n = _unit(np.array([-u[1], u[0]]) + np.array([-v[1], v[0]])); k = max(0.45, n @ np.array([-u[1], u[0]]))
        out.append(tuple(b + n * d / k))
    return out

def _ico(n):
    t = (1 + 5 ** 0.5) / 2; v = [_unit(p) for p in [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]]
    f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    for _ in range(n):
        seen, g = {}, []
        def half(a, b):
            k = (min(a, b), max(a, b))
            if k not in seen: seen[k] = len(v); v.append(_unit(v[a] + v[b]))
            return seen[k]
        for a, b, c in f: d, e, h = half(a, b), half(b, c), half(c, a); g += [(a, d, h), (b, e, d), (c, h, e), (d, e, h)]
        f = g
    return np.array(v), f

def _raster(q, normals, col, glow, two, zb, key, table):
    s = q[:, :2] * SS + SS / 2; x0, y0 = np.maximum(np.floor(s.min(0)).astype(int), 0); x1, y1 = np.ceil(s.max(0)).astype(int) + 1; x1, y1 = min(x1, zb.shape[1]), min(y1, zb.shape[0])
    if x1 <= x0 or y1 <= y0: return
    # the plane of the face, by Newell's way: right for any outline
    r = np.roll(q, -1, 0); n = np.array([((q[:, 1] - r[:, 1]) * (q[:, 2] + r[:, 2])).sum(), ((q[:, 2] - r[:, 2]) * (q[:, 0] + r[:, 0])).sum(), ((q[:, 0] - r[:, 0]) * (q[:, 1] + r[:, 1])).sum()])
    if abs(n[2]) < 1e-9: return
    X, Y = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5); inside = np.zeros(X.shape, bool)
    for loop in [s] + ([h[:, :2] * SS + SS / 2 for h in two] if isinstance(two, list) else []):
        for a, b in zip(loop, np.roll(loop, -1, 0)):
            if a[1] == b[1]: continue
            inside ^= ((a[1] <= Y) != (b[1] <= Y)) & (X < a[0] + (Y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]))
    px, py = (X - SS / 2) / SS, (Y - SS / 2) / SS; c = q.mean(0); z = c[2] - (n[0] * (px - c[0]) + n[1] * (py - c[1])) / n[2]
    ok = inside & (z > zb[y0:y1, x0:x1] + 1e-6)
    if not ok.any(): return
    if glow is not None: lit = np.full(X.shape, glow)
    else:
        if normals is None:
            u = np.array([n[0], -n[1], n[2]]) / np.linalg.norm(n); u = u if u[2] > 0 else -u; d = np.full(X.shape, u @ LIGHT)
        else:
            (ax, ay), (bx, by), (cx, cy) = q[:, :2]; den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
            wa = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den; wb = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den; m = wa[..., None] * normals[0] + wb[..., None] * normals[1] + (1 - wa - wb)[..., None] * normals[2]
            if two and normals.sum(0)[2] < 0: m = -m
            m /= np.linalg.norm(m, axis=-1, keepdims=True) + 1e-9; d = m @ LIGHT
        lit = 0.42 + 0.86 * np.round(np.clip(0.18 + 0.82 * d, 0, 1) * STEPS) / STEPS
    ids = np.empty(X.shape, int)
    for v in np.unique(lit[ok]): ids[lit == v] = table.setdefault((col, float(v)), len(table))
    zb[y0:y1, x0:x1][ok] = z[ok]; key[y0:y1, x0:x1][ok] = ids[ok]
