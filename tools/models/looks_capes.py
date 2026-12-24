"""Capes to show off with, beside those of trophies.py: python3 looks_capes.py OUT [names, by commas]
Writes gear/NAME/rider_m.glb and rider_f.glb, by the ids of Rules/Items.cs. A cape is a Hang: a sheet laid over the shoulders and down the body's own back, that knows where each of its points is and on which
bones it hangs, so whatever is sewn onto it (dots, letters, papers) is laid on by place and follows its folds. In the saddle the part below the hips swings out behind: `long` over .86 reaches the rear wheel."""
import sys
from scipy.ndimage import gaussian_filter, map_coordinates
from bosses import *
from gear import WHO, Body
from kit import Vector, BVHTree

class Hang:
    """long: metres from the nape to the hem in the middle; half: half its width, from 0 at the top to 1 at the hem; hem(u): so much longer at u (-1 left, 1 right); fold: how deep and how many; flare: how far
    the hem stands off; clear: off the skin, with room for armour; drop: how far under the shoulders it begins"""
    def __init__(s, b, long, half, hem=lambda u: 0 * u, fold=(.010, 3), flare=.05, clear=.036, drop=0.0, bend=lambda x, y, t: 0):
        s.b, J = b, b.joints; s.J, s.k = J, (J[3][1] - J[0][1]) / .507; s.long, s.half, s.hem, s.fold, s.flare, s.clear, s.drop, s.bend = long * s.k, half, hem, fold, flare, clear, drop, bend; s.top = J[3][1] + .004
        if not hasattr(b, 'rear'):      # the back as cloth meets it: nothing goes in again under what stands out, and it goes on level past the sides
            P = b.at[skin(b) & (b.weight('Chest', 'Spine', 'Hips', 'Shoulder.L', 'Shoulder.R', 'Neck') > .5)]; tree = cKDTree(P[:, :2]); xs, ys = np.arange(0, .36, .01), np.arange(s.top + .03, .2, -.01); Z = np.full((len(ys), len(xs)), np.nan); sh = np.abs(P[:, 2] - J[2 + 3][2]) < .06; b.ridge = np.array([max(P[sh & (np.abs(np.abs(P[:, 0]) - max(x, .08)) < .012)][:, 1], default=np.nan) for x in xs]); ok = np.isfinite(b.ridge); b.ridge = np.interp(xs, xs[ok], b.ridge[ok])
            for i, y in enumerate(ys):
                for j, x in enumerate(xs): q = tree.query_ball_point((x, y), .024) + tree.query_ball_point((-x, y), .024); Z[i, j] = P[q][:, 2].min() if q else np.nan
                ok = np.isfinite(Z[i]); Z[i] = np.interp(xs, xs[ok], Z[i][ok]) if ok.any() else Z[i - 1]
            b.rear = (gaussian_filter(np.minimum.accumulate(np.where(np.isfinite(Z), Z, 9), 0), (2, 2), mode='nearest'), ys[0])
    def ridge(s, x): return np.interp(np.abs(x), np.arange(0, .36, .01), s.b.ridge)
    def begin(s, x): return np.minimum(s.top, s.ridge(x) + .012) - s.drop
    def end(s, u): return s.top - s.long - s.hem(np.asarray(u, float))
    def back(s, x, y): Z, y0 = s.b.rear; return map_coordinates(Z, np.stack(np.broadcast_arrays(np.atleast_1d(y0 - np.asarray(y, float)) / .01, np.abs(x) / .01)), order=1, mode="nearest").reshape(np.broadcast(x, y).shape)
    def at(s, u, t):
        """the point at u across, t down"""
        u, t = np.broadcast_arrays(np.asarray(u, float), np.asarray(t, float)); x = u * s.half(t); y0 = s.begin(u * s.half(0)); y = y0 - t * (y0 - s.end(u)); off = s.clear * np.clip((y0 - y) / .06, .25, 1)
        z = s.back(x, y) - off - s.flare * t ** 2 + s.fold[0] * np.clip(t * 1.4, 0, 1) ** .7 * np.cos(u * math.pi * s.fold[1]); return np.stack([x, y, z + s.bend(x, y, t)], -1)
    def place(s, x, y):
        """which u and t are at this place"""
        x, y = np.asarray(x, float), np.asarray(y, float); t = np.clip((s.top - y) / s.long, 0, 1.2); u = x / s.half(t)
        for _ in range(8): u = x / s.half(t); y0 = s.begin(u * s.half(0)); t = (y0 - y) / (y0 - s.end(u))
        return u, t
    def on(s, x, y, lift=0.0):
        """a place on the outside of the cloth, given from behind: x to the right, y up. And which way it looks"""
        e = .004; f = lambda a, c: s.at(*s.place(a, c)); x, y = np.asarray(x, float), np.asarray(y, float); N = unit(np.cross(f(x, y + e) - f(x, y - e), f(x + e, y) - f(x - e, y))); N = N * -np.sign(N[..., 2:]); return onto(s, f(x, y), x, y) + N * (np.asarray(lift, float)[..., None]), N
    def w(s, y): d = (s.J[3][1] - np.asarray(y, float)) / s.k; f, k = np.clip((d - .10) / .36, 0, 1)[..., None], np.clip((d - .46) / .30, 0, 1)[..., None]; return (on('Chest') * (1 - f) + on('Spine') * f) * (1 - k) + on('Hips') * k
    def rows(s, n=15, m=21, over=True, us=None, ts=None):
        us = np.linspace(-1, 1, m) if us is None else np.asarray(us, float); ts = np.r_[.035, np.linspace(.08, 1, n - 1)] if ts is None else np.asarray(ts, float); R = s.at(us[None], ts[:, None])
        if over:                        # and up onto the shoulders, behind the neck
            x = us * s.half(0); y = s.begin(x); side = smooth(.070, .100, np.abs(x)); z = s.J[2 + 3][2]; R = np.concatenate([np.stack([x, y - .002, (s.back(x, y) - .008) * (1 - side) + (z + .030) * side], 1)[None], np.stack([x, y + .003, (s.back(x, y) - .012) * (1 - side) + (z - .006) * side], 1)[None], R])
        return R, s.w(R[..., 1])

def onto(s, P, x, y):
    """points moved onto what was really made, whose fields are flat"""
    if getattr(s, 'laid', None) is None: return P
    P = np.array(P, float); q = P.reshape(-1, 3); X, Y = (np.broadcast_to(a, P.shape[:-1]).ravel() for a in (x, y))
    for i, (a, b) in enumerate(zip(X, Y)):
        h = s.laid.ray_cast(Vector((a, b, -3)), Vector((0, 0, 1)))
        if h[0] is not None: q[i] = h[0]
    return q.reshape(P.shape)
def sheet(g, R, w, pick, thick=.005, dark=.72, rim=None, h=None):
    """cloth from rows of points, with a back of its own; pick(row, column) names the material of each field. h: whose cloth it is, so that more can be laid on it"""
    R = np.asarray(R, float); n, m = R.shape[:2]; w = np.broadcast_to(w, (n, m, 21)).reshape(-1, 21); gx, gy = np.gradient(R, axis=0), np.gradient(R, axis=1); N = unit(np.cross(gy, gx)); N = N * -np.sign(N[..., 2].sum()); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))]; U = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).mean(0))]
    uv = np.stack(np.broadcast_arrays(U[None], L[:, None]), -1).reshape(-1, 2); I = np.arange(n * m).reshape(n, m); f = np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:], I[1:, :-1]], -1); P, Q = R.reshape(-1, 3), N.reshape(-1, 3); mats = np.array([[pick(i, j) for j in range(m - 1)] for i in range(n - 1)], object) if callable(pick) else np.full((n - 1, m - 1), pick, object)
    if h is not None: h.laid = BVHTree.FromPolygons([Vector(p) for p in P + Q * thick / 2], [t for q in f.reshape(-1, 4).tolist() for t in ((q[0], q[1], q[2]), (q[0], q[2], q[3]))])
    q = f.reshape(-1, 4); a = np.einsum('ij,ij->i', np.cross(P[q[:, 1]] - P[q[:, 0]], P[q[:, 2]] - P[q[:, 0]]), Q[q[:, 0]]).sum() < 0
    for k in dict.fromkeys(mats.ravel().tolist()):
        q = f[mats == k]; T = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]])
        for s in (1, -1): g.add(P + Q * s * thick / 2, uv, T, k, 1.0 if s > 0 else dark, a if s > 0 else not a, w); g.g -= 1
    g.g += 1; e = np.r_[I[0], I[1:, -1], I[-1, -2::-1], I[-2:0:-1, 0]]; near = [*mats[0], *mats[:, -1], *mats[-1, ::-1], *mats[::-1, 0]]; k = len(e); A = np.concatenate([P[e] + Q[e] * thick / 2, P[e] - Q[e] * thick / 2]); c = R.reshape(-1, 3).mean(0)
    for name in dict.fromkeys(near):
        T = np.array([q for i in range(k) if near[i] == name for q in ((i, (i + 1) % k, k + (i + 1) % k), (i, k + (i + 1) % k, k + i))]); g.add(A, A[:, :2], T, rim or name, 1.0, not a, np.concatenate([w[e]] * 2)); g.g -= 1
    g.g += 1
def patch(g, h, line, c, mat, lift=.004, rings=(1, .90, .5), tint=1.0):
    """a flat thing sewn on: an outline round c that can be seen whole from its middle; its edge lies in the cloth. lift: one height, or one a ring and the middle"""
    lift = [-.002] + [lift] * len(rings) if np.ndim(lift) == 0 else lift; q = np.asarray(line, float); a = np.sum(q[:, 0] * np.roll(q[:, 1], -1) - q[:, 1] * np.roll(q[:, 0], -1)); q = q if a > 0 else q[::-1]; k = len(q); X = np.concatenate([q * r for r in rings] + [np.zeros((1, 2))]) + np.asarray(c, float); up = np.r_[np.repeat(lift[:-1], k), lift[-1]]; T = []
    for r in range(len(rings) - 1): T += [t for j in range(k) for t in ((r * k + j, r * k + (j + 1) % k, r * k + k + (j + 1) % k), (r * k + j, r * k + k + (j + 1) % k, r * k + k + j))]
    r = (len(rings) - 1) * k; T += [(r + j, r + (j + 1) % k, len(X) - 1) for j in range(k)]; P, _ = h.on(X[:, 0], X[:, 1], up); g.add(P, X, T, mat, tint, True, h.w(X[:, 1]))
def stroke(g, h, way, wide, mat, lift=.004, step=.035):
    """a line drawn on the cloth, or sewn"""
    p = np.asarray(way, float); q = [p[0]]
    for a, c in zip(p[:-1], p[1:]): k = max(1, int(np.ceil(np.linalg.norm(c - a) / step))); q += [a + (c - a) * i / k for i in range(1, k + 1)]
    q = np.array(q); d = np.gradient(q, axis=0); e = np.r_[0, np.linalg.norm(np.diff(q, axis=0), axis=1)]; d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9); q[0] -= d[0] * np.min(wide) * .35; q[-1] += d[-1] * np.min(wide) * .35; o = np.stack([d[:, 1], -d[:, 0]], 1); n = len(q); w = np.interp(np.linspace(0, 1, n), np.linspace(0, 1, np.size(wide)), np.atleast_1d(wide))[:, None] / 2; lift = float(lift)
    X = np.concatenate([q - o * w, q - o * w * .8, q + o * w * .8, q + o * w]); up = np.repeat([-.002, lift, lift, -.002], n); T = [t for r in range(3) for i in range(n - 1) for t in ((r * n + i, r * n + n + i, r * n + n + i + 1), (r * n + i, r * n + n + i + 1, r * n + i + 1))]; P, _ = h.on(X[:, 0], X[:, 1], up); g.add(P, X, T, mat, 1.0, True, h.w(X[:, 1]))
FONT = dict(A=[[(0, 0), (.5, 1), (1, 0)], [(.2, .36), (.8, .36)]], C=[[(1, .82), (.65, 1), (.3, 1), (0, .7), (0, .3), (.3, 0), (.65, 0), (1, .18)]], D=[[(0, 0), (0, 1), (.6, 1), (1, .68), (1, .32), (.6, 0), (0, 0)]], E=[[(1, 1), (0, 1), (0, 0), (1, 0)], [(0, .52), (.8, .52)]], F=[[(1, 1), (0, 1), (0, 0)], [(0, .5), (.8, .5)]], G=[[(1, .82), (.65, 1), (.3, 1), (0, .7), (0, .3), (.3, 0), (.7, 0), (1, .2), (1, .48), (.6, .48)]], H=[[(0, 0), (0, 1)], [(1, 0), (1, 1)], [(0, .5), (1, .5)]],
    V=[[(0, 1), (.5, 0), (1, 1)]], I=[[(.5, 0), (.5, 1)], [(.15, 1), (.85, 1)], [(.15, 0), (.85, 0)]], L=[[(0, 1), (0, 0), (.95, 0)]], N=[[(0, 0), (0, 1), (1, 0), (1, 1)]], O=[[(.3, 0), (0, .3), (0, .7), (.3, 1), (.7, 1), (1, .7), (1, .3), (.7, 0), (.3, 0)]], P=[[(0, 0), (0, 1), (.7, 1), (1, .78), (.7, .5), (0, .5)]], R=[[(0, 0), (0, 1), (.7, 1), (1, .78), (.7, .5), (0, .5)], [(.45, .5), (1, 0)]], S=[[(1, .84), (.7, 1), (.3, 1), (0, .78), (.3, .55), (.7, .47), (1, .24), (.7, 0), (.3, 0), (0, .16)]], T=[[(0, 1), (1, 1)], [(.5, 1), (.5, 0)]], **{'1': [[(.15, .75), (.55, 1), (.55, 0)], [(.15, 0), (.95, 0)]]})
def word(g, h, text, c, size, mat, bold=.20, wide=.62, lift=.004):
    """letters on the cloth, round c, as they are read from behind"""
    step = size * (wide + .30); x = c[0] - (len(text) * step - size * .30) / 2
    for ch in text:
        for s in FONT.get(ch, []): stroke(g, h, [(x + u * size * wide, c[1] + (v - .5) * size) for u, v in s], size * bold, mat, lift)
        x += step * (.6 if ch == ' ' else 1)
def round_neck(g, mat, sizes=(.018, .030, .034, .036, .034, .030, .018), a=(35, 325), n=17, grow=0.0, up=0.0, prof=ROUND(9)):
    J = g.b.joints; g.hang('Chest'); g.sweep([V(math.sin(q) * (.066 + grow + .020 * abs(math.sin(q))), J[3][1] - .004 + up - .010 * math.cos(q), J[3][2] + math.cos(q) * (.072 + grow) - .004) for q in np.radians(np.linspace(*a, n))], prof, [*sizes], mat, side=None)
def throat(g, dx=0.0, down=.050):
    """on the chest, so far under the throat"""
    b, J = g.b, g.b.joints; P = b.at[skin(b)]; y = J[3][1] - down; return V(dx, y, P[(np.abs(P[:, 1] - y) < .02) & (np.abs(P[:, 0] - dx) < .03)][:, 2].max())
def tied(g, mat, thick=.013, flat=None, knot=True, prof=None):
    """two ends from the shoulders to the throat: gives the place where they meet"""
    J = g.b.joints; g.hang('Chest'); c = throat(g) + V(0, 0, .016)
    for s in (-1, 1): g.sweep(curve([V(s * .100, J[3][1] - .012, J[5][2] + .010), V(s * .082, J[3][1] - .006, J[5][2] + .052), V(s * .044, J[3][1] - .026, c[2] - .004), c], 4), ROUND(8) if prof is None else prof, thick, mat, side=None)
    if knot: g.ball(c, (.018, .016, .013), mat, n=10)
    return c
def disc(r, n=14, turn_=0.0): a = np.arange(n) * 2 * math.pi / n + turn_; return np.stack([np.cos(a) * r, np.sin(a) * r], 1)
lerp = lambda a, c, p=1.0: (lambda t: a + (c - a) * np.clip(t, 0, 2) ** p)

def cape_dots(b):
    """for whoever was first on many hills: white, with a round tail and red dots far too big"""
    g = Suit(b); r = 'cloth#C41E1E'; h = Hang(b, .82, lerp(.142, .235, .7), hem=lambda u: -.30 * np.abs(u) ** 2.6, fold=(.007, 2), flare=.080); R, w = h.rows(15, 23); n, m = R.shape[:2]; sheet(g, R, w, lambda i, j: r if i == n - 2 else 'cloth#EFECE4', h=h)
    for i in range(8):
        for j in range(-3, 4):
            x, y = (j + .5 * (i % 2)) * .094, h.top - .075 - i * .083 * h.k; u, t = h.place(x, y)
            if abs(u) < .84 and t < .93: patch(g, h, disc(.030, 14), (x, y), r, .003)
    round_neck(g, r); tied(g, r, .016); return g
def cape_yellow(b):
    """the leader's: a pennant with two tails, and the cup nobody has seen"""
    g = Suit(b); c, k = 'cloth#F2C414', 'cloth#1E1C1E'; h = Hang(b, .60, lerp(.128, .275, .85), hem=lambda u: .30 * np.abs(u) ** 1.1, fold=(.012, 3), flare=.085); us = np.r_[-1, np.linspace(-.93, .93, 23), 1]; R, w = h.rows(15, 25, us=us); n, m = R.shape[:2]; sheet(g, R, w, lambda i, j: k if i >= n - 2 else c, h=h)
    y = h.top - .250 * h.k; stroke(g, h, [(0, y - .030), (0, y - .080)], (.034, .022, .030), k, .004, .02); patch(g, h, [(-.046, -.014), (.046, -.014), (.034, .012), (-.034, .012)], (0, y - .088), k, .006, (1, .88))
    for s in (-1, 1): stroke(g, h, [(s * .060, y + .054), (s * .094, y + .056), (s * .102, y + .026), (s * .080, y - .002), (s * .040, y - .014)], .015, k, .005, .02)
    patch(g, h, [(-.072, .072), (-.066, .020), (-.044, -.022), (0, -.044), (.044, -.022), (.066, .020), (.072, .072), (.036, .068), (0, .066), (-.036, .068)], (0, y), k, .008, (1, .92, .5)); word(g, h, '1', (0, y + .018), .062, c, .24, .62, .017); round_neck(g, k); tied(g, k, .016); return g
def cape_ermine(b):
    """400,000 coins' worth: as wide as a door, white fur all round and a short mantle over it"""
    g = Suit(b); red, fur, k = 'cloth#9A1026', 'cloth#F6F1E6', 'cloth#17141A'; h = Hang(b, .84, lerp(.140, .305, .75), hem=lambda u: -.07 * u ** 2, fold=(.013, 4), flare=.095); R, w = h.rows(15, 27); n, m = R.shape[:2]; sheet(g, R, w, lambda i, j: red, .006)
    # the border is a fat roll: down one side, along the hem, up the other
    way = [*R[2:, 0], *R[-1, 1:-1], *R[2:, -1][::-1]]; way = np.array(way); L = np.array([h.w(p[1]) for p in way]); q = Shape(); k0 = 8; q.sweep(way, ROUND(k0), (.050, .034), fur, side=None, dome=.6); lay(g, q, way, L)
    tail = lambda x, y, s=1.0: patch(g, h, np.array([(0, .016), (.0075, .008), (.0085, -.008), (0, -.026), (-.0085, -.008), (-.0075, .008)]) * s, (x, y), k, .004, (1, .8))
    mantle = Hang(b, .29, lerp(.140, .232, .8), hem=lambda u: -.05 * u ** 2, fold=(.006, 4), flare=.045, clear=.050, bend=lambda x, y, t: off_arms(x, t)); R2, w2 = mantle.rows(6, 21); sheet(g, R2, w2, fur, .014, .8, h=mantle); h, keep = mantle, h
    for i, y in enumerate((.075, .145, .215)):
        for j in range(-4, 5):
            x = (j + .5 * (i % 2)) * .052 * (1 + .16 * i); u, t = h.place(x, h.top - y * h.k)
            if abs(u) < .90 and t < .92: tail(x, h.top - y * h.k, .95)
    # tails on the roll too
    for i in range(3, len(way) - 3, 2):
        p, o = way[i], unit(way[i] - way[len(way) // 2] * V(0, 1, 0) - V(0, h.top - .4, way[i][2])); q = Shape(); d = unit(np.gradient(way, axis=0)[i]); side = np.cross(d, V(0, 0, 1)); g.hang(L[i]); g.ball(p + V(0, .002, -.0165), (.008, .017, .004), k, n=8)
    round_neck(g, fur, (.030, .050, .060, .064, .060, .050, .030), up=.006)
    c = throat(g) + V(0, 0, .016); g.hang('Chest')
    for s in (-1, 1): g.lathe([(0, -0.004), (0.018, -0.004), (0.018, 0.001), (0.012, 0.006), (0, 0.008)], V(s * .080, g.b.joints[3][1] - .012, g.b.joints[5][2] + .072), unit(V(s * .3, .5, 1)), 14, 'gold')
    for s in (-1, 1): g.sweep(curve([V(s * .080, g.b.joints[3][1] - .014, g.b.joints[5][2] + .074), V(s * .046, g.b.joints[3][1] - .038, c[2] + .002), c - V(0, .008, 0)], 5), ROUND(6), [.010, .007] * 5 + [.010], 'gold', side=None)
    g.lathe([(0, -0.004), (0.02, -0.004), (0.02, 0.002), (0.012, 0.009), (0, 0.01)], c - V(0, .008, .002), (0, 0, 1), 16, 'gold'); g.ball(c + V(0, -.008, .008), (.010, .010, .006), 'gem#C22A22', n=10); return g
def lay(g, q, way, W_):
    """a shape swept along the cloth's edge, each corner on the bones of the nearest point of it"""
    d, i = cKDTree(way).query(np.concatenate(q.at)); g.put(q, w=W_[i])
def cape_curtain(b):
    """still on its rail: it came down with it"""
    g = Suit(b); J = b.joints; olive, plum = 'cloth#98A040', 'cloth#7A4C84'; wide = .262; y = J[3][1] - .050; bar = min(Hang(b, .5, lerp(.1, .1)).back(x, y) for x in (0, .1, .16)) - .058
    h = Hang(b, .80, lerp(wide * .93, wide * 1.0), fold=(.017, 7), flare=.070, clear=.052, drop=.052); h.begin = lambda x: y - .016 + 0 * x; m = 43; us = np.linspace(-1, 1, m); ts = np.r_[0, .03, .10, np.linspace(.2, 1, 9)]; R = h.at(us[None], ts[:, None]); f = np.cos(us * math.pi * 7)
    for i, t in enumerate(ts): a = float(smooth(.0, .22, t)); R[i, :, 2] = R[i, :, 2] * a + (bar + .013 * f) * (1 - a)
    top = R[0].copy(); top[:, 1] += .030; top[:, 2] = bar + .020 * f; R = np.concatenate([top[None], R]); w = h.w(R[..., 1]); n = len(R); near = R.reshape(-1, 3); g.hang('Chest'); sheet(g, R, w, lambda i, j: plum if i >= n - 3 else olive, .005, h=h)
    # flowers, laid on the cloth as it hangs by the rail
    for i, (x, d) in enumerate(((-.150, .13), (.040, .11), (.190, .17), (-.050, .25), (.120, .31), (-.200, .33), (.010, .42), (.205, .46), (-.125, .49), (.100, .56), (-.215, .59), (-.020, .60))):
        c = (x, y - d * h.k - .02); [patch(g, h, disc(.0195, 7), (c[0] + math.cos(a) * .023, c[1] + math.sin(a) * .023), 'cloth#E27AA4', .004, (1, .75)) for a in np.arange(5) * 2 * math.pi / 5 + math.pi / 2 + i]; patch(g, h, disc(.012, 7), c, 'cloth#F4D44A', .009, (1, .75))
    # the rail, its rings and two hooks over the shoulders that carry it
    g.hang('Chest'); e = wide + .055; g.tube(V(-e, y + .022, bar), V(e, y + .022, bar), .017, 'gold', n=10)
    for s in (-1, 1): g.ball(V(s * (e + .012), y + .022, bar), .021, 'gold', n=12); g.lathe([(.009, 0), (.015, .003), (.015, .008), (.009, .011)], V(s * (e - .012), y + .022, bar), (s, 0, 0), 10, 'gold')
    for x in us[3::6]: a = np.arange(10) * 2 * math.pi / 10; g.sweep([V(x * wide * .93, y + .020 + math.cos(q) * .018, bar + math.sin(q) * .018) for q in a], ROUND(5), .006, 'steel', side=(1, 0, 0), closed=True)
    for s in (-1, 1): x = s * .098; r = h.ridge(x); g.sweep(curve([V(x, y + .008, bar - .002), V(x, y + .032, bar - .012), V(x, y + .040, bar + .014), V(x, r + .020, J[5][2] - .040), V(x, r + .021, J[5][2] + .010), V(x * .92, r - .008, J[5][2] + .060), V(x * .80, r - .045, throat(g, x * .8, .075)[2] + .014)], 4), ROUND(8), .012, 'gold', side=None)
    c = throat(g, 0, .075) + V(0, 0, .015); g.sweep(curve([V(-.0784, h.ridge(.098) - .040, throat(g, -.0784, .075)[2] + .014), V(-.04, c[1] - .006, c[2]), V(0, c[1] - .014, c[2] + .002), V(.04, c[1] - .006, c[2]), V(.0784, h.ridge(.098) - .040, throat(g, .0784, .075)[2] + .014)], 5), ROUND(8), .012, plum, side=None); return g
def off_arms(x, t): return -.55 * np.clip(np.abs(x) - .135, 0, 1) * np.clip(1 - t * 2.2, 0, 1)       # corners that stand clear of shoulders reaching for the bars
class Flat:
    """a board to write on, where a Hang is cloth: c its middle, w its bones"""
    def __init__(s, c, w): s.c, s.bones = np.asarray(c, float), w
    def on(s, x, y, lift=0.0): x, y, lift = np.broadcast_arrays(np.asarray(x, float), y, lift); return s.c + np.stack([x, y, -lift], -1), np.broadcast_to(V(0, 0, -1), (*x.shape, 3))
    def w(s, y): return np.broadcast_to(s.bones, (*np.shape(y), 21))
class Laid:
    """a sheet of paper on the cloth: written on in its own upright axes from its middle, however it is turned"""
    def __init__(s, h, c, tilt): s.h, s.c, s.T = h, np.asarray(c, float), turn((0, 0, 1), tilt)[:2, :2]
    def turned(s, x, y): x, y = np.broadcast_arrays(np.asarray(x, float), y); X = np.stack([x, y], -1) @ s.T.T + s.c; return X[..., 0], X[..., 1]
    def on(s, x, y, lift=0.0): X, Y = s.turned(x, y); P, N = s.h.on(X, Y, 0.0); return onto(s, P, X, Y) + N * np.asarray(lift, float)[..., None], N
    def w(s, y): return s.h.w(np.asarray(y, float) + s.c[1])
def slip(g, h, c, size, tilt, mat, lift=(.004, .013), n=4, thick=.003):
    """paper sewn to the cloth at its top; lift: how high its top and its bottom stand"""
    s = Laid(h, c, tilt); s.w_, s.t_ = size[0] / 2, size[1] / 2; X, Y = np.meshgrid(np.linspace(-s.w_, s.w_, n), np.linspace(s.t_, -s.t_, n)); P, _ = s.on(X, Y, lift[0] + (lift[1] - lift[0]) * (1 - Y / s.t_) / 2); sheet(g, P, s.w(Y), mat, thick, h=s); return s
def written(g, s, u0, u1, v, mat, wide=.008): stroke(g, s, [(u0 * s.w_, v * s.t_), (u1 * s.w_, v * s.t_)], wide, mat, .003, .03)

def cape_complaints(b):
    """all four thousand, closed and sewn together. Number one is on top"""
    g = Suit(b); r = np.random.default_rng(4); h = Hang(b, .76, lerp(.140, .265, .8), hem=lambda u: .03 * np.cos(u * 9), fold=(.010, 3), flare=.085); R, w = h.rows(13, 17); sheet(g, R, w, 'cloth#8C6C4C', h=h); pap = ['plain#EDE2BE', 'plain#D8BE74', 'plain#86B0D0', 'plain#E0907E', 'plain#F6F3E6', 'plain#A9C684']; last = -1
    for i in reversed(range(7)):
        y = h.top - (.085 + i * .112) * h.k; half = float(h.half(min(1, (h.top - y) / h.long))); many = 3 if i < 2 else 4
        for j in range(many):
            x = ((j + .5) / many * 2 - 1) * (half - .012) + r.uniform(-.008, .008); k = r.choice([q for q in range(6) if q != last]); last = k; s = slip(g, h, (x, y - r.uniform(0, .024)), (half * 2 / many * 1.12, .146 + r.uniform(0, .02)), r.uniform(-10, 10), pap[k], (.003 + .006 * (j % 2), .016 + .006 * (j % 2)), 4, .004)
            for q in range(2): written(g, s, -.68, r.uniform(.2, .72), -.08 - q * .36, 'plain#5A5048', .011)
            if 0 < i < 6 and j < many - 1 and not (i < 4 and j in (1, many - 2)):          # the thread that holds them
                for q in (-1, 1): stroke(g, s, [(s.w_ - .020, .030 - q * .016), (s.w_ + .012, .030 + q * .016)], .008, 'plain#B3201C', .005, .02)
    s = slip(g, h, (.0, h.top - .300 * h.k), (.205, .235), -5, 'plain#FBF8EE', (.024, .030), 6, .004); red = 'plain#C01E1E'; written(g, s, -.75, .7, .82, 'plain#5A5048', .010); written(g, s, -.75, .45, .66, 'plain#5A5048', .010)
    word(g, s, '1', (.002, -.026), .100, red, .22, .55); stroke(g, s, [(math.cos(a) * .076, math.sin(a) * .076 - .026) for a in np.linspace(0, 2 * math.pi, 21)], .012, red); round_neck(g, 'rope', (.012, .016, .018, .018, .018, .016, .012)); tied(g, 'rope', .012); return g
def cape_book(b):
    """the last page, torn out: it says THE END, and that you've got a moustache"""
    g = Suit(b); pp, ink, red = 'plain#EBDDB4', 'plain#6C5A40', 'plain#8A1A1A'; half = .200; h = Hang(b, .74, lerp(half, half), fold=(.006, 1.4), flare=.055, clear=.046, drop=.030, bend=lambda x, y, t: -.115 * np.clip(x / half * .8 - .35 + (np.minimum(t, 1) - .80) * 2.6, 0, 1.2) ** 2 + .014 * np.cos(x / half * 1.5) - .014 + off_arms(x, t)); h.begin = lambda x: h.top - .030 + 0 * x
    n, m = 31, 13; R, w = h.rows(n, m, over=False, ts=np.linspace(0, 1, n)); r = np.random.default_rng(3); tear = np.clip(gaussian_filter(r.normal(0, .034, n), 1.0) + r.uniform(-.011, .011, n), -.03, .026); R[:, 0, 0] += tear; sheet(g, R, w, pp, .006, .82, h=h); y = lambda d: h.top - d * h.k
    for i, d in enumerate((.110, .142, .174, .206, .238)):
        x, e = -.140, .160 if i < 4 else -.02
        while x < e - .02: l = min(r.uniform(.03, .085), e - x); stroke(g, h, [(x, y(d)), (x + l - .012, y(d))], .013, ink, .0025); x += l
    word(g, h, 'THE', (.004, y(.330)), .100, red, .19, .62, .0035); word(g, h, 'END', (.004, y(.460)), .100, red, .19, .62, .0035)
    for s in (-1, 1): stroke(g, h, [(s * .004 + .004, y(.588)), (s * .026 + .004, y(.581)), (s * .052 + .004, y(.594)), (s * .080 + .004, y(.606)), (s * .102 + .004, y(.594)), (s * .108 + .004, y(.573))], (.020, .038, .036, .024, .013, .004), 'plain#2A2018', .004, .02)
    # hung on the ribbon that kept its place
    J = b.joints; c = tied(g, 'cloth#B3201C', (.024, .006), prof=SQUARE(.3)); z = h.at(np.array([-.45, .45]), .03)
    for s, p in zip((-1, 1), z):
        g.hang('Chest'); g.sweep(curve([V(s * .100, J[3][1] - .013, J[5][2] + .014), V(s * .104, h.ridge(.10) + .012, J[5][2] - .034), p + V(0, .020, .008), p + V(0, -.004, .007)], 4), SQUARE(.3), (.024, .006), 'cloth#B3201C', side=(1, 0, 0)); g.lathe([(0, -0.012), (0.016, -0.012), (0.016, 0), (0.011, 0.005), (0, 0.006)], p + V(0, 0, -.004), (0, 0, -1), 12, 'gold')
    return g
def cape_carpet(b):
    """for special occasions: brings its own rope, and is still rolled up at the end"""
    g = Suit(b); red, gold = 'cloth#B0141E', 'cloth#D9A62E'; half = .132; h = Hang(b, .80, lerp(half, half * 1.06), fold=(.004, 1), flare=.080); us = np.array([-1, -.93, -.76, -.4, 0, .4, .76, .93, 1]); R, w = h.rows(14, us=us); e = R[-1]; d = unit(R[-1] - R[-2]); o = np.cross(d, V(1, 0, 0)); o = o * -np.sign(o[:, 2:]); turns = np.arange(1, 24) * math.pi / 8; rad = lambda q: .062 - .0165 * q / math.pi / 2 * 1.0
    roll = np.array([e + o * rad(0) - o * rad(q) * math.cos(q) + d * rad(q) * math.sin(q) for q in turns]); w = np.concatenate([w, np.broadcast_to(w[-1], (len(turns), *w.shape[1:]))]); sheet(g, np.concatenate([R, roll]), w, lambda i, j: gold if j in (1, 6) else red, .010, .80, h=h)
    for i in range(5): patch(g, h, [(0, .034), (.024, 0), (0, -.034), (-.024, 0)], (0, h.top - (.13 + i * .135) * h.k), gold, .005, (1, .82))
    # the rope from beside it, on two brass hooks
    J = b.joints; g.hang('Chest'); y = h.ridge(.1); c = throat(g, 0, .105) + V(0, 0, .022); P = [V(s * .098, y + .022, J[5][2] + .022) for s in (-1, 1)]
    for s, p in zip((-1, 1), P): g.tube(p + V(0, -.008, -.050), p + V(0, -.004, .012), .022, 'gold', n=12); g.ball(p + V(0, -.004, .012), .016, 'gold', n=10); g.ball(p + V(0, -.010, -.052), .016, 'gold', n=10)
    q = lambda x, dy: throat(g, x, dy) + V(0, 0, .020); g.sweep(curve([P[0] + V(0, 0, .014), q(-.080, .062), q(-.045, .100), c, q(.045, .100), q(.080, .062), P[1] + V(0, 0, .014)], 5), ROUND(9), .026, 'cloth#8E1020', side=None); return g
def cape_fur(b):
    """Olaf, back and sides. The label says who it is; don't dry-clean him"""
    g = Suit(b); r = np.random.default_rng(12); C = ['fur#80583A', 'fur#8E6646', 'fur#70492E']; h = Hang(b, .60, lambda t: .150 + .030 * np.cos(np.clip(t, 0, 1.3) * 6.6) + .100 * np.clip(t, 0, 1.3) ** 2.5, hem=lambda u: .24 * smooth(.30, .80, np.abs(u)) - .05 * smooth(.85, 1.0, np.abs(u)), fold=(.006, 2), flare=.060); R, w = h.rows(14, 21); sheet(g, R, w, C[2], .012, h=h)
    def lock(u, t, long, wide, lean, c, up=.004):
        x0, y0 = u * float(h.half(t)), float(h.at(u, t)[1]); D = np.array([math.sin(lean), -math.cos(lean)]); O = np.array([-D[1], D[0]]); X = np.array([np.array([x0, y0]) + D * long * a + O * wide * s for a, s in ((0, -.5), (0, 0), (0, .5), (.55, -.46), (.55, 0), (.55, .46), (1, .06))]); P, _ = h.on(X[:, 0], X[:, 1], np.array([up, up + .008, up, up + .006, up + .015, up + .006, up + .010])); g.add(P, X, [(0, 3, 4), (0, 4, 1), (1, 4, 5), (1, 5, 2), (3, 6, 4), (4, 6, 5), (0, 1, 2), (0, 5, 3), (0, 2, 5), (3, 5, 6)], c, r.uniform(.90, 1.10), True, h.w(X[:, 1]))
    many = 17
    for i in reversed(range(many)):
        t = .035 + .965 * i / (many - 1); half = float(h.half(t)); k = max(7, int(half * 2 / .027)); 
        for j in range(k): u = ((j + .5 * (i % 2) + .25) / k * 2 - 1) * 1.02; lock(np.clip(u + r.uniform(-.03, .03), -1.03, 1.03), min(1, t + r.uniform(-.012, .012)), r.uniform(.105, .140), r.uniform(.026, .036), u * .40 + r.uniform(-.16, .16), C[r.choice(3, p=(.5, .28, .22))])
    # the arms, tied in front
    J = b.joints; c = throat(g, 0, .070) + V(0, 0, .024); g.hang('Chest'); y = h.ridge(.11)
    for s in (-1, 1):
        g.sweep(curve([V(s * .112, y - .010, J[5][2] - .050), V(s * .112, y + .012, J[5][2] + .004), V(s * .090, y - .016, J[5][2] + .058), throat(g, s * .050, .045) + V(0, 0, .020), c], 4), ROUND(9), [(.060, .034), (.062, .038), (.052, .036), (.042, .034), (.036, .030)], C[0], side=None)
        for q, L in ((0, .10), (.35, .085), (-.3, .08)): e = throat(g, s * .045, .070 + L)[2] + .020; g.sweep([c + V(s * .008, -.004, .004), V(s * (.028 + q * .04), c[1] - L * .55, max(c[2], e) + .008), V(s * (.045 + q * .10), c[1] - L, e)], ROUND(6), [.022, .030, .003], C[1 if q else 0], side=None)
    g.ball(c + V(0, 0, .006), (.026, .024, .020), C[1], n=12, rough=.10)
    x, yy = .030, h.top - .235 * h.k; s = slip(g, h, (x, yy), (.200, .092), -9, 'plain#F3E8C8', (.034, .036), 6, .005); word(g, s, 'OLAF', (.008, 0), .054, 'plain#4A2A18', .20, .55); a = h.on(np.array(x - .078), np.array(yy + .012), .040)[0]; g.hang(h.w(yy)); e = h.on(np.array(x - .110), np.array(yy + .090), .018)[0]; g.sweep(curve([a, (a + e) / 2 + V(-.010, 0, -.012), e], 4), ROUND(5), .006, 'plain#B3201C', side=None); return g
def cape_parcel(b):
    """somebody else's, still in its wrap: most of the bubbles are left"""
    g = Suit(b); r = np.random.default_rng(6); film, bub, tape = 'gem#9FC3D2', 'gem#D2E8F0', 'plain#B98A4C'; half = .225; h = Hang(b, .64, lerp(half * .80, half, .5), fold=(.007, 1.5), flare=.030, clear=.040, bend=lambda x, y, t: -.055 * np.clip(t - .72, 0, .4) ** 2 / .08 + off_arms(x, t)); h.begin = lambda x: np.minimum(h.top, h.ridge(np.minimum(np.abs(x), .150)) + .022); R, w = h.rows(14, 19); sheet(g, R, w, film, .006, .85, h=h); ty, tx = h.top - .335 * h.k, 0; step = .049; i = 0; y = h.top - .050
    while True:
        y = h.top - .052 - i * step * .88
        if float(h.place(0, y)[1]) > .955: break
        for j in range(-6, 7):
            x = (j + .5 * (i % 2)) * step; u, t = h.place(x, y)
            if abs(u) > .93 or t < .07 or abs(x) < .034 or abs(y - ty) < .042: continue
            pop = r.random() < .07; patch(g, h, disc(.0215, 9), (x, y), bub if not pop else film, (.0005, .010, .015) if not pop else (.0005, .003, .0015), (1, .74))
        i += 1
    e = lambda x: float(h.half(0)) * .98; stroke(g, h, [(0, h.top - .020), (0, float(h.end(0)) + .004)], .052, tape, .003); stroke(g, h, [(-half * .80, ty), (half * .80, ty)], .052, tape, .0045)
    s = slip(g, h, (0, ty), (.280, .118), 4, 'plain#FAF6EA', (.008, .010), 8, .004); word(g, s, 'FRAGILE', (0, 0), .058, 'plain#C41E1E', .20, .42); [stroke(g, s, [(-.120, v), (.120, v)], .007, 'plain#C41E1E') for v in (.045, -.045)]
    # taped on, over both shoulders and across
    J = b.joints; c = throat(g, 0, .090) + V(0, 0, .012); g.hang('Chest')
    for s in (-1, 1): y = h.ridge(.095); g.sweep(curve([h.on(np.array(s * .100), np.array(h.top - .115), .004)[0], h.on(np.array(s * .098), np.array(y - .030), .006)[0], V(s * .096, y + .022, J[5][2] - .008), V(s * .094, y + .016, J[5][2] + .036), throat(g, s * .080, .050) + V(0, 0, .010), throat(g, s * .040, .075) + V(0, 0, .010), c + V(-s * .012, -.012, .003 * s)], 4), SQUARE(.2), (.040, .004), tape, side=(1, 0, 0))
    return g
def cape_season(b):
    """a pass as big as its price, on its cord, with all four seasons on it; winter is locked"""
    g = Suit(b); J = b.joints; g.hang('Chest'); wn, au = 'plain#8A1C40', 'gilt#E2AE3C'; w, t = .150, .205; back = lambda x, y: float(Hang(b, .5, lerp(.1, .1)).back(x, y)); y = J[3][1] - .072 - t; c = V(0, y, min(back(x, yy) for x in (0, .08, .14) for yy in np.linspace(y - t, y + t, 7)) - .034); o = .030
    box = lambda a, h_, r_: np.concatenate([np.array([sx * (a - r_), sy * (h_ - r_)]) + np.stack([np.cos(q), np.sin(q)], 1) * r_ for sx, sy, q0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)) for q in [np.radians(q0 + np.linspace(0, 90, 5))]])
    g.plate(box(w, t, .030), .016, wn, at=c, bevel=.003); way = np.c_[box(w - .002, t - .002, .030), np.zeros(20)] + c; g.sweep(way, ROUND(9), (.030, .026), au, side=(0, 0, 1), closed=True); f = Flat(c - V(0, 0, .0078), on('Chest'))
    word(g, f, 'SEASON', (0, .145), .048, 'plain#FFD860', .22, .58); word(g, f, 'PASS', (.052, .078), .048, 'plain#FFD860', .22, .58)
    g.plate(box(.044, .056, .006), .006, 'plain#EFE4C4', at=c + V(-.082, .046, -.009), bevel=.001); q = Flat(c + V(-.082, .046, -.0118), on('Chest')); patch(g, q, box(.034, .018, .014), (0, -.034), 'plain#3C64A0', .005); patch(g, q, disc(.021, 14) * [.9, 1.1], (0, .006), 'plain#D9A07A', .007); patch(g, q, [(.022, -.002), (.023, .012), (.014, .022), (0, .025), (-.014, .022), (-.023, .012), (-.022, -.002), (-.010, .002), (.010, .002)], (0, .012), 'plain#6A3A1C', .010, (1, .85, .6))
    # how far you've come: one step of eight
    for i in range(8): patch(g, f, box(.0145, .024, .004), (-.119 + i * .034, -.135), au if i == 0 else 'plain#4A0E24', .004, (1, .85))
    word(g, f, 'LEVEL 1', (.004, -.068), .046, 'plain#F2E2B0', .20, .52)
    # spring, summer, autumn, winter
    for i, (x, yy) in enumerate(((-.099, -.105), (-.033, -.105), (.033, -.105), (.099, -.105))):
        col = ('plain#7CC25A', 'plain#5FB4E0', 'plain#E08A34', 'plain#DDEBF4')[i]; p = c + V(x, yy, -.006); y0 = c[1] - t - .046; p[1] = y0; g.lathe([(0, -0.006), (0.034, -0.006), (0.036, 0), (0.034, 0.01), (0.029, 0.013), (0.026, 0.008), (0, 0.008)], p, (0, 0, -1), 18, au); m = Flat(p - V(0, 0, .0078), on('Chest')); patch(g, m, disc(.0265, 16), (0, 0), col, .0012, (1, .9))
        g.sweep([p + V(math.cos(a) * .009, .038 + math.sin(a) * .012, 0) for a in np.arange(8) * math.pi / 4], ROUND(5), .005, 'steel', side=(0, 0, 1), closed=True)
        if i == 0: [patch(g, m, disc(.0075, 7), (math.cos(a) * .011, math.sin(a) * .011), 'plain#F08CB4', .004, (1, .7)) for a in np.arange(5) * 2 * math.pi / 5 + math.pi / 2]; patch(g, m, disc(.006, 7), (0, 0), 'plain#F6DC50', .006, (1, .7))
        if i == 1: patch(g, m, np.array([(math.cos(a), math.sin(a)) for a in np.arange(16) * math.pi / 8]) * np.tile([.021, .012], 8)[:, None], (0, 0), 'plain#FFD83A', .004, (1, .8))
        if i == 2: patch(g, m, [(0, -.021), (.004, -.010), (.017, -.011), (.012, -.001), (.019, .008), (.008, .008), (0, .021), (-.008, .008), (-.019, .008), (-.012, -.001), (-.017, -.011), (-.004, -.010)], (0, 0), 'plain#9C2A14', .004, (1, .8))
        if i == 3: patch(g, m, box(.015, .012, .003), (0, -.006), 'plain#50545E', .007, (1, .85)); stroke(g, m, [(-.009, .004), (-.009, .014), (0, .020), (.009, .014), (.009, .004)], .006, 'plain#50545E', .005, .02)
    # a wide blue cord through its clip
    top = c + V(0, t, 0); g.box((.060, .026, .016), top + V(0, .016, 0), 'steel', bevel=.004); r = Hang(b, .5, lerp(.1, .1)); e = throat(g, 0, .090) + V(0, 0, .012)
    for s in (-1, 1): g.sweep(curve([top + V(s * .012, .018, .000), V(s * .050, top[1] + .040, back(.05, top[1] + .04) - .016), V(s * .084, r.ridge(.09) + .026, J[5][2] - .010), V(s * .086, r.ridge(.09) + .012, J[5][2] + .040), throat(g, s * .060, .055) + V(0, 0, .012), e], 5), SQUARE(.25), (.030, .006), 'cloth#2A62B8', side=(1, 0, 0))
    g.box((.034, .020, .010), e, 'gold', bevel=.003); return g
def cape_towel(b):
    """Colin's, with his name in it: tied round the neck, as all heroes began"""
    g = Suit(b); cream, blue, red = 'cloth#F0EADA', 'cloth#2F74B4', 'cloth#CF4A2E'; half = .222; h = Hang(b, .62, lerp(.150, half, .45), fold=(.011, 2.2), flare=.045, clear=.042); us = np.array([-1, -.86, -.70, -.62, -.50, -.40, -.24, -.10, .10, .24, .40, .50, .62, .70, .86, 1]); lines = {1: blue, 3: red, 4: red, 10: red, 11: red, 13: blue}; ts = np.r_[.035, .10, .18, .26, .34, .42, .50, .585, .67, .755, .84, .92, 1]; R, w = h.rows(us=us, ts=ts); n = len(R); m = len(us)
    sheet(g, R, w, lambda i, j: cream if 8 <= i <= 10 or i == n - 2 else blue if i in (7, 11) else lines.get(j, cream), .015, .85, h=h)
    word(g, h, 'COLIN', (0, float(h.at(0, .7125)[1])), .062, 'cloth#22406E', .23, .60, .006)
    for j in range(23): u = (j + .5) / 23 * 2 - 1; p = h.at(u, 1.0); g.hang(h.w(p[1])); L = .040 + .006 * (j % 2); g.sweep([p + V(0, .004, 0), p + V(.002 * (-1) ** j, -L * .5, -.002), p + V(0, -L, -.004)], ROUND(5), [.008, .012, .010], cream, side=(1, 0, 0))
    c = tied(g, cream, [(.050, .026), (.046, .028), (.036, .026), (.026, .022)], knot=False); g.ball(c + V(0, 0, .008), (.026, .024, .020), cream, n=12)
    for s in (-1, 1): L = .115 - .018 * s; e = throat(g, s * .05, .050 + L)[2] + .024; g.hang('Chest'); q = [c + V(s * .010, -.006, .006), V(s * .034, c[1] - L * .5, max(c[2] + .004, e + .004)), V(s * .054, c[1] - L, e)]; g.sweep(curve(q, 4), SQUARE(.4), [(.026, .020), (.052, .016), (.064, .012)], cream, side=(1, 0, 0)); d = q[2] - q[1]; g.sweep([q[1] + d * .52, q[1] + d * .74], SQUARE(.4), [(.0615, .0195), (.0655, .0175)], blue, side=(1, 0, 0)); [g.sweep([q[2] + V(k * .010, .003, 0), q[2] + V(k * .012, -.026, 0)], ROUND(5), .009, cream, side=(1, 0, 0)) for k in (-2, -1, 0, 1, 2)]
    return g
def cape_board(b):
    """sixty-four fields, or as many of them as fit on a back; the men stayed at home"""
    g = Suit(b); pale, dark, k = 'cloth#E6CF9E', 'cloth#5E3A22', 'cloth#C89A30'; h = Hang(b, .66, lerp(.132, .285, .82), fold=(.011, 3), flare=.088); R, w = h.rows(17, 27); n, m = R.shape[:2]; last = n - 2
    sheet(g, R, w, lambda i, j: k if j in (0, m - 2) or i >= last else (pale, dark)[((j - 1) * 8 // (m - 3) + i // 2) % 2], h=h); round_neck(g, k); tied(g, k, .016); return g
WORN = dict(cape_board=cape_board, cape_book=cape_book, cape_carpet=cape_carpet, cape_complaints=cape_complaints, cape_curtain=cape_curtain, cape_dots=cape_dots, cape_ermine=cape_ermine, cape_fur=cape_fur, cape_parcel=cape_parcel, cape_season=cape_season, cape_towel=cape_towel, cape_yellow=cape_yellow)
if __name__ == '__main__':
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else [*WORN]
    for m in ('metal', 'leather', 'rope', 'cloth', 'plain', 'bark'): paint.pictures(m)
    for w in 'mf':
        b = Body(**WHO[w]); b.who, b.man = w, w == 'm'
        for n in only: print(w, n, WORN[n](b).save(f'{to}/gear/{n}/rider_{w}.glb'), flush=True)
