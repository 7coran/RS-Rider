"""Ten hats that riders win or buy: python3 looks_hats.py OUT [names, by commas]
Made as trophies.py makes its own: gear/NAME/rider_m.glb and rider_f.glb, names are the ids of Rules/Items.cs. Each is shaped on a little stand of its own (y = 0 is where it touches the head) and then set on the skull, a bit askew."""
import sys
from trophies import *

def set_on(g, q, at, tip=0, lean=0, yaw=0, scale=1.0): return g.put(q, turn(UP, yaw) @ turn((1, 0, 0), -tip) @ turn((0, 0, 1), lean), at, scale)       # tip: degrees backwards, lean: to the rider's left
def hair(g, b, y, push=.007):
    """the hair below a hat, its edge turned in to the skin; a height that leaves one corner of the scalp alone cannot be worked out, so a hair's breadth further then"""
    for d in (0, .002, -.002, .004, -.004, .007):
        q = b.cut(scalp(b)[0] - .02, y + d - b.at[:, 1]); q.relax(3, .5)
        if np.isfinite(q.at[np.unique(q.quads)]).all(): break
    q.at = np.nan_to_num(q.at); n0 = q.normals(); d = cKDTree(q.at[np.concatenate(q.loops())]).query(q.at)[0]; near = push * (.55 + .45 * np.clip(d / .03, 0, 1)); q.push(near)
    for ring in q.loops():
        if len(ring) > 5: q.rim(ring, [-n0[ring] * (near[ring, None] + .004)], 0)
    q.W[:] = on('Head'); return PLAIN.fit(g, q, 'hair_' + b.who)
FONT = dict(C=[[(1, .82), (.65, 1), (.3, 1), (0, .75), (0, .25), (.3, 0), (.65, 0), (1, .18)]], D=[[(0, 0), (0, 1), (.6, 1), (1, .7), (1, .3), (.6, 0), (0, 0)]], E=[[(1, 1), (0, 1), (0, 0), (1, 0)], [(0, .5), (.8, .5)]], I=[[(.5, 0), (.5, 1)]], N=[[(0, 0), (0, 1), (1, 0), (1, 1)]], O=[[(.3, 1), (.7, 1), (1, .7), (1, .3), (.7, 0), (.3, 0), (0, .3), (0, .7), (.3, 1)]], S=[[(1, .85), (.7, 1), (.3, 1), (0, .78), (.3, .55), (.7, .47), (1, .24), (.7, 0), (.3, 0), (0, .15)]], T=[[(0, 1), (1, 1)], [(.5, 1), (.5, 0)]], V=[[(0, 1), (.5, 0), (1, 1)]])
def words(g, text, at, size, mat, m, out):
    """printed on flat: two triangles a stroke. m: columns right and up, out: towards the reader"""
    P, x, k = [], -len(text) * size * .37, size * .085
    for ch in text:
        for s in FONT[ch]:
            for a, e in zip(s, s[1:]): a, e = (np.array([x + u * size * .55, (v - .5) * size]) for u, v in (a, e)); d = unit(e - a); n = V(-d[1], d[0]); P += [a - d * k - n * k, e + d * k - n * k, e + d * k + n * k, a - d * k + n * k]
        x += size * .77
    P = np.array(P); A = np.asarray(at) + P[:, :1] * m[:, 0] + P[:, 1:] * m[:, 1]; T = np.array([t for i in range(0, len(P), 4) for t in ((i, i + 1, i + 2), (i, i + 2, i + 3))]); return g.add(A, P, T, mat, 1.0, np.cross(A[1] - A[0], A[2] - A[0]) @ out < 0)
def full(g, b, h): hair(g, b, h.top + .05, .011)                                            # all of the hair, for what covers little of it
def feather(q, way, wide, thick, mat, side=(1, 0, 0), tint=1.0):
    p = curve(way, 3); u = np.linspace(0, 1, len(p)); q.sweep(p, SQUARE(.5), [(max(.004, wide * math.sin(min(1, .22 + x * 1.0) * math.pi) ** .6) if x < .99 else .004, thick * (1 - .6 * x)) for x in u], mat, side=side, tint=tint)
def wedge(q, L, wide, deep, mats, tip=.72, n=11):
    """a pointed ear, standing on y = 0 and open towards z: its back round, its front hollow"""
    out, back, dark = mats; T = np.linspace(0, 1, n); k = 9; cut = int(round(tip * (n - 1)))
    w = lambda t: wide * (.80 + .55 * t - 1.35 * t ** 2.2) if t < 1 else .001
    def grid(front):
        R = []
        for t in T:
            c = np.linspace(1, -1, k); z = -np.sqrt(1 - c ** 2 * .98) * (deep * .35 if front else deep) * (w(t) / wide + .1) + (.004 if front else 0) * (1 - t); R.append([V(x * w(t) * (.97 if front else 1), L * t, -.10 * L * t * t + v) for x, v in zip(c, z)])
        return np.array(R)
    for front in (False, True):
        P = grid(front)
        for a, e, m in ((0, cut, back if front else out), (cut, n - 1, dark)):
            G = P[a:e + 1]; r, c = G.shape[:2]; I = np.arange(r * c).reshape(r, c); t = np.concatenate([np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, 1:], I[1:, :-1]], -1).reshape(-1, 3)]); f = np.cross(G.reshape(-1, 3)[t[:, 1]] - G.reshape(-1, 3)[t[:, 0]], G.reshape(-1, 3)[t[:, 2]] - G.reshape(-1, 3)[t[:, 0]]).sum(0)
            q.add(G.reshape(-1, 3), G.reshape(-1, 3)[:, :2], t, m, 1.0, (f[2] < 0) == front)
        if front: F = P
        else: O = P
    for s in (0, -1): q.sweep((O[:, s] + F[:, s]) / 2, ROUND(6), [.007] * (n - 1) + [.003], out, side=None)      # the edge, thick enough to see

def hat_apple(b):
    """an apple nobody has ever hit, on a cap that shows where the arrows went"""
    g, h, y, r = head(b); y0, top = bowl(g, h, 'leather#7A5230', .015, .010, high=.012); hair(g, b, y0 + .010); g.sweep(h.ring(y0 + .005, .018, 36)[:-1], SQUARE(.4), (.018, .012), 'dark_leather', side=UP, closed=True)
    q = Shape(); R = .092; prof = [(0, .012), (.026, .003), (.046, .0), (.068, .016), (.086, .046), (.093, .080), (.091, .110), (.078, .135), (.056, .149), (.036, .150), (.018, .140), (.006, .128), (0, .126)]; q.lathe(prof, axis=UP, n=30, mat='plain#C41D1A', side=(1, 0, 0)); p = q.at[0]; a = np.arctan2(p[:, 0], p[:, 2]); low = np.clip(1 - p[:, 1] / .08, 0, 1); p[:, 1] += .007 * np.cos(5 * a) * (np.hypot(p[:, 0], p[:, 2]) / R) * (p[:, 1] > .09) - .006 * np.cos(5 * a) * low; p[:, [0, 2]] *= (1 - .10 * np.clip(.07 - p[:, 1], 0, 1) / .07 * .8)[:, None]
    deep = np.clip((.060 - np.hypot(p[:, 0], p[:, 2])) / .05, 0, 1) * (p[:, 1] > .1); blush = np.clip(np.sin(a * 1 + .6), 0, 1) ** 2 * .35 + .75 * deep; q.tint[0] = np.stack([1 + .12 * blush, 1 + 4.2 * blush, 1 + 1.0 * blush], 1)
    q.sweep(curve([V(0, .122, 0), V(.002, .155, -.002), V(.012, .186, -.008)], 4), ROUND(7), [.011, .010, .015], 'dark_wood', side=None); way = curve([V(.004, .152, 0), V(.030, .182, -.012), V(.066, .186, -.026), V(.094, .166, -.038)], 4); q.sweep(way, SQUARE(.5), [(max(.004, .056 * math.sin(min(1, .06 + x) * math.pi) ** .7) if x < 1 else .003, .006) for x in np.linspace(0, 1, len(way))], 'plain#4C8A2C', side=(.2, .1, 1)); q.sweep(way[1:-1] + [0, .003, 0], ROUND(5), .005, 'plain#8DBB55', side=None)
    set_on(g, q, V(0, top - .016, h.z), 4, -5)
    # where they went instead
    def arrow(tip, way, L, turn_, vanes):
        d = unit(way); M = basis(d); g.tube(tip, tip + d * L, .010, 'light_wood', n=8); e = tip + d * L; g.ball(e, .007, 'black', n=8)
        for i in range(3): o = M @ turn((0, 0, 1), turn_ + 120 * i) @ UP; g.plate([(0, 0), (.062, 0), (.072, .024), (.016, .024)], .004, vanes[i > 0], np.stack([d, o, np.cross(d, o)], 1), e - d * .070 + o * .003, .001)
    at = lambda a, up: V(math.sin(math.radians(a)) * h.x * .90, y0 + up, h.z + math.cos(math.radians(a)) * h.d * .90)
    for a, up, d, L in ((62, .034, V(1, .42, .20), .150), (-158, .040, V(-.62, .40, -1), .165), (-78, .030, V(-1, .16, .10), .130)): arrow(at(a, up), d, L, a, ('cloth#C8322B', 'cloth#F1EADB'))
    return g
def hat_bear(b):
    """a bear who has agreed to this: his face over yours, his paws down your cheeks"""
    g, h, y, r = head(b); fur, dark, pale, X, D = 'fur#8A5630', 'fur#6B3F22', 'fur#D3AC7C', h.x + .024, h.d + .024; y0, top = bowl(g, h, fur, .024, .006, high=.034); hair(g, b, y0 + .010); g.sweep(h.ring(y0 + .004, .024, 36)[:-1], ROUND(8), .022, dark, side=None, closed=True)
    nape = [h.ring(yy, gr, 16, 108, 252) for yy, gr in ((y - r * 4.2, .018), (y - r * 2.6, .020), (y - r * .8, .024), (y0 + .010, .025))]; shell(g, nape, fur, .012, closed=False)
    z1 = h.z + D; m = V(0, y0 + .036, z1 - .002); g.ball(m, (.038, .028, .036), pale, n=16); g.ball(m + V(0, .016, .030), (.017, .012, .012), 'black', n=10); g.sweep([m + V(0, .006, .036), m + V(0, -.008, .036)], ROUND(5), .005, 'black', side=None)
    for s in (-1, 1): g.sweep(curve([m + V(0, -.007, .0355), m + V(s * .010, -.014, .031), m + V(s * .020, -.010, .027)], 3), ROUND(5), .005, 'black', side=None)
    for s in (-1, 1):
        e = V(s * .038, y0 + .064, h.z + D * .80); g.ball(e, (.0115, .0135, .010), 'black', n=10); g.ball(e + V(-.003, .005, .009), .0035, 'plain#FFFFFF', n=6); g.sweep([e + V(-s * .013, .021, -.005), e + V(s * .012, .024, -.014)], ROUND(6), .011, dark, side=None)
        c = V(s * X * .74, top - .012, h.z + .006); M = basis(V(s * .35, .05, 1)) @ turn((0, 0, 1), -s * 26); g.ball(c, (.040, .042, .018), fur, n=16, m=M); g.ball(c + M @ V(0, -.002, .011), (.026, .028, .011), 'plain#D9958A', n=12, m=M)
        g.sweep(curve([V(s * (h.x + .018), y0 + .012, h.z - .004), V(s * (h.x + .034), y - r * 1.2, h.z + .004), V(s * (h.x + .036), y - r * 3.6, h.z + .016), V(s * (h.x + .030), h.chin + .010, h.z + .026)], 4), ROUND(12), [(.050, .034), (.058, .040), (.060, .042), (.058, .044)], fur, side=(0, 0, 1)); p = V(s * (h.x + .030), h.chin - .004, h.z + .028); g.ball(p, (.027, .030, .036), dark, n=14)
        for i in (-1, 0, 1): g.sweep([p + V(s * .012, -.016, i * .018 + .004), p + V(s * .016, -.032, i * .020 + .008), p + V(s * .010, -.044, i * .021 + .012)], ROUND(6), [.011, .009, .002], 'bone', side=None)
    return g
def hat_chicken(b):
    """the champion, asleep on her challenger. Nobody dares to move"""
    g, h, y, r = head(b); full(g, b, h); q = Shape(); white, cream, comb, leg = 'cloth#F6F1E4', 'cloth#E2D8C2', 'plain#C9221C', 'plain#E08A24'
    way = [V(0, .142, -.150), V(0, .112, -.118), V(0, .080, -.066), V(0, .066, 0), V(0, .076, .058), V(0, .112, .088), V(0, .150, .094), V(0, .172, .098)]; size = [(.026, .034), (.080, .080), (.158, .132), (.196, .152), (.174, .150), (.122, .108), (.084, .078), (.066, .062)]; p = curve(way, 2); s = np.stack([np.interp(np.arange(len(p)) / 2, np.arange(len(way)), np.array(size)[:, i]) for i in (0, 1)], 1); q.sweep(p, ROUND(18), s, white, side=(1, 0, 0)); q.ball(V(0, .040, -.006), (.093, .058, .106), white, n=16)
    M = turn((1, 0, 0), 24); c = V(0, .180, .104); q.ball(c, (.037, .037, .042), white, n=16, m=M); q.lathe([(.017, 0), (.014, .012), (.007, .026), (0, .036)], c + M @ V(0, -.004, .034), M @ V(0, -.15, 1), 8, leg)
    for i, (z, rr) in enumerate(((.024, .017), (.004, .023), (-.017, .022), (-.034, .016))): q.ball(c + M @ V(0, .038 - .012 * abs(i - 1.2) * .7, z), (.010, rr * 1.2, rr * .80), comb, n=10, m=M)
    for k in (-1, 1):
        q.ball(c + M @ V(k * .009, -.034, .036), (.008, .016, .010), comb, n=10); e = c + M @ V(k * .0345, .004, .014); q.sweep(curve([e + M @ V(-k * .004, .007, .013), e + M @ V(k * .002, -.005, .003), e + M @ V(-k * .001, -.001, -.012)], 3), ROUND(5), .006, 'black', side=None)      # shut
        w = V(k * .088, .082, .010); q.ball(w, (.022, .046, .072), white, n=14, m=turn(UP, k * 6) @ turn((1, 0, 0), 12))
        for i in range(4): feather(q, [w + V(k * .014, .030 - .020 * i, .010 - .008 * i), w + V(k * (.020 - .002 * i), .026 - .018 * i, -.045), w + V(k * .002, .036 - .018 * i, -.108 + .010 * i)], .032, .012, (white, cream)[i % 2], side=(0, 1, 0))
        x = k * .036; foot = V(x, -.006, h.d + .012); q.tube(V(x, .022, .070), foot, .014, leg, n=7)
        for j in (-1, 0, 1): q.sweep(curve([foot, foot + V(j * .014, -.016, .008), foot + V(j * .020, -.040, .006)], 3), ROUND(6), [.011, .011, .004], leg, side=None)
    for i, a in enumerate((-46, -23, 0, 23, 46)): d = turn((0, 0, 1), -a) @ V(0, 1, 0); feather(q, [V(d[0] * .012, .104, -.112), V(d[0] * .060, .110 + d[1] * .062, -.160), V(d[0] * .104, .104 + d[1] * .136, -.180)], .064, .016, (cream, white)[i % 2], side=np.cross(d, (0, 0, 1)))
    q.ball(V(0, .128, -.140), (.040, .026, .026), white, n=12, rough=.10, seed=4)
    # her medal
    q.sweep([V(math.sin(a) * .0555, .124 + .020 * -math.cos(a), .090 + math.cos(a) * .056) for a in np.arange(18) * math.pi / 9], SQUARE(.3), (.005, .012), 'cloth#2F4FA0', side=None, closed=True); q.lathe([(0, -.004), (.018, -.004), (.020, 0), (.018, .004), (0, .005)], V(0, .086, .150), V(0, .15, 1), 14, 'gold')
    return set_on(g, q, V(0, h.top - .006, h.z - .004), 2, 3)
def hat_colander(b):
    """full of holes, and so holy; the halo is held up by a wire"""
    g, h, y, r = head(b); y0 = y + r * 1.9; hair(g, b, y0 + .022); q = Shape(); H = h.top + .024 - y0; R = 1.0; prof = [(.72, .070), (.88, .034), (.955, .0), (1.0, -.002)]; dome_ = [(math.cos(a) ** .72 * 1.0, H * math.sin(a)) for a in np.radians(np.linspace(0, 88, 11))]
    X = h.x + .022; Z = h.d + .022; f = Z / X; q.lathe([(X * a, z) for a, z in prof + dome_] + [(0, H)], axis=UP, n=36, mat='metal#B9BEC6', side=(1, 0, 0)); q.lathe([(X * .93, .001), (X + .020, -.005), (X + .025, -.001), (X + .021, .005), (X * .98, .010)], axis=UP, n=36, mat='steel', side=(1, 0, 0)); q.lathe([(.046, H - .010), (.047, H + .008), (.043, H + .011), (.038, H + .008), (.037, H - .010)], axis=UP, n=24, mat='steel', side=(1, 0, 0))
    q.bend(lambda p: p * [1, 1, f])
    def out(a, t): a, e = math.radians(a), math.radians(t); k = math.cos(e) ** .72; return V(math.sin(a) * X * k, H * math.sin(e), math.cos(a) * Z * k)
    for j, (t, n) in enumerate(((13, 16), (27, 16), (42, 14), (56, 10))):
        for i in range(n): a = (i + .5 * (j % 2)) * 360 / n; p = out(a, t); d = unit(np.cross(out(a + 3, t) - out(a - 3, t), out(a, t - 3) - out(a, t + 3))); d = d * np.sign(d @ p); q.lathe([(.0072, -.0012), (.0072, .0009), (0, .0009)], p, d, 7, 'soot')
    for s in (-1, 1): e = V(s * (X + .016), .001, 0); q.sweep(curve([e + V(0, 0, -.038), e + V(s * .030, .004, -.034), e + V(s * .042, .006, 0), e + V(s * .030, .004, .034), e + V(0, 0, .038)], 4), ROUND(8), .013, 'steel', side=None)
    c = V(0, H + .066, -.004); q.sweep([c + V(math.sin(a) * .092, 0, math.cos(a) * .092) for a in np.arange(28) * math.pi / 14], ROUND(9), .022, 'gilt#FFD95A', side=None, closed=True); q.sweep(curve([V(0, .030, -Z + .004), V(0, .060, -Z - .014), V(0, H + .010, -Z + .004), c + V(0, 0, -.092)], 5), ROUND(6), .006, 'steel', side=None)
    return set_on(g, q, V(0, y0, h.z), 5, 4)
def hat_cone(b):
    """found in the road, after a night out"""
    g, h, y, r = head(b); y0 = y + r * 2.0; hair(g, b, y0 + .030); q = Shape(); orange, white = 'plain#EE5A12', 'plain#F4F1EA'; H, r0, r1 = .380, h.d + .024, .026; R = lambda t: r0 + (r1 - r0) * t; w = r0 + .034; c = .030
    corner = lambda s: [(x * (w - s - c) + math.sin(a) * c * 1.0, z * (w - s - c) + math.cos(a) * c) for x, z, a0 in ((1, 1, 0), (1, -1, 90), (-1, -1, 180), (-1, 1, 270)) for a in np.radians([a0, a0 + 45, a0 + 90])]
    a = np.arange(24) * math.pi / 12; q.plate([(x, -z) for x, z in corner(0)], .022, orange, np.stack([V(1, 0, 0), V(0, 0, -1), UP], 1), (0, .002, 0), .005, holes=[[(math.cos(t) * (r0 - .008), math.sin(t) * (r0 - .008)) for t in a]])
    cuts = [0, .10, .30, .50, .70, 1]; q.lathe([(R(.10) - .009, H * .10), (r0 - .009, .0), (r0 + .010, .012), (r0 + .002, .022), (R(.10), H * .10)], axis=UP, n=28, mat=orange)
    for i, (t0, t1) in enumerate(zip(cuts[1:], cuts[2:])): m = (white, orange)[i % 2]; e = .0022 * (i % 2 == 0); q.lathe([(R(t0), H * t0), (R(t0) + e, H * t0 + .001), (R(t1) + e, H * t1 - .001), (R(t1), H * t1)], axis=UP, n=28, mat=m)
    q.lathe([(r1, H), (r1 - .004, H + .005), (r1 - .009, H + .004), (r1 - .011, H - .012), (0, H - .014)], axis=UP, n=28, mat=orange); 
    # a tyre has been over one corner of it
    for i in range(6): p = V(w - .062 + .011 * i, .0145, -w + .020 + .010 * i); q.box((.030, .002, .006), p, 'black', turn(UP, 45 + (i % 2) * 30 - 15), .0005)
    return set_on(g, q, V(0, y0, h.z), 7, -5, 12)
def hat_crown(b):
    """slightly stolen: the police label is still on it"""
    g, h, y, r = head(b); y0 = y + r * 2.0; hair(g, b, y0 + .026); q = Shape(); n = 32; X, Z = h.x + .020, h.d + .020; H = .058
    ring = lambda yy, gr: [V(math.sin(a) * (X + gr), yy, math.cos(a) * (Z + gr)) for a in np.radians(np.linspace(22.5, 382.5, n + 1))]; wave = [1 - abs((i % 4) - 2) / 2 for i in range(n + 1)]
    tall = [.074 * w ** 1.15 * (1.25 if i % 8 in (5, 6, 7) else 1) for i, w in enumerate(wave)]; rows = [ring(0, 0), ring(H * .55, .002), ring(H, .004)] + [[p + V(0, H + t * f, 0) for p, t in zip(ring(0, .004 + .026 * f), tall)] for f in (.5, 1)]
    shell(q, rows, 'gold', .007); [q.sweep(ring(yy, gr)[:-1], SQUARE(.3), (.013, .012), 'gilt#D9A02C', side=UP, closed=True) for yy, gr in ((.004, .003), (H * .72, .005))]
    gems = ('gem#C61F2B', 'gem#2A6FD0', 'gem#27A04A', 'gem#2A6FD0')
    for k in range(8):
        i = (k * 4 + 30) % n; p = rows[-1][i]; q.ball(p + UP * .001, .0145 if k % 2 == 0 else .0115, gems[k % 4] if k % 2 == 0 else 'gilt#FFE08A', n=8); a = math.radians(k * 45 + 22.5); d = V(math.sin(a), 0, math.cos(a)); q.ball(V(math.sin(a) * (X + .003), H * .38, math.cos(a) * (Z + .003)), (.0125, .0100, .007), gems[(k + 1) % 3], n=8, m=basis(d))
    top = h.top + .030 - y0; velvet = [[V(p[0] * f, yy, p[2] * f) for p in ring(0, -.010)] for yy, f in ((.028, 1), (top * .55, .96), (top * .85, .74), (top * .97, .42))]; shell(q, velvet, 'cloth#8E1B2C', top=V(0, top, 0))
    # EVIDENCE, on a string from the band behind
    s0 = V(.030, .020, -Z - .004); c = V(.052, -.052, -Z - .034); M = turn((0, 0, 1), -8); q.sweep(curve([s0, s0 + V(-.004, -.012, -.014), c + M @ V(-.064, .004, -.004)], 4), ROUND(5), .005, 'string', side=None); q.ball(s0, .007, 'string', n=8)
    q.plate([(-.062, -.026), (.060, -.026), (.060, .026), (-.062, .026), (-.074, .012), (-.074, -.012)], .005, 'paper#F0DDA6', M, c, .001); q.box((.118, .008, .0062), c + M @ V(0, .0195, 0), 'cloth#C8322B', M, .0005); words(q, 'EVIDENCE', c + M @ V(0, -.005, -.0032), .0178, 'plain#2A2024', M, -M[:, 2])
    return set_on(g, q, V(0, y0, h.z), 3, 7)
def hat_ears(b):
    """a fox would like them back"""
    g, h, y, r = head(b); full(g, b, h); arc = lambda a, o: V(math.sin(a) * (h.x + .009 + o), y + r * .6 + (h.top + .010 + o - y - r * .6) * math.cos(a) if abs(a) < math.pi / 2 else y + r * .6, h.z + .012)
    g.sweep([arc(a, .002) for a in np.radians(np.linspace(-92, 92, 25))], SQUARE(.35), (.030, .010), 'cloth#2A2632', side=(0, 0, 1))
    for s in (-1, 1): q = Shape(); wedge(q, .185, .050, .026, ('fur#D9691E', 'cloth#F7E9D2', 'cloth#241C1C')); q.ball(V(0, .002, -.008), (.043, .018, .024), 'fur#D9691E', n=14); [feather(q, [V(x, .010, -.004), V(x * .9, .045, .010), V(x * .4, .080 + .012 * (x == 0), .004)], .022, .008, 'cloth#FFF8EA') for x in (-.018, 0, .018)]; a = s * math.radians(35); g.put(q, turn((0, 0, 1), -s * 17) @ turn(UP, s * 14), arc(a, -.002))
    return g
def hat_egg(b):
    """Harald, possibly. There is a beak already, and a tiny, tiny axe"""
    g, h, y, r = head(b); full(g, b, h); q = Shape(); blue, band_ = 'plain#3F78C4', 'plain#F2EEE2'
    q.lathe([(.040, -.020), (.066, -.016), (.070, -.006), (.060, .004), (.034, .014), (.024, .026), (.030, .038), (.060, .052), (.080, .072), (.088, .096), (.089, .104), (.084, .106), (.080, .100), (.070, .076), (0, .060)], axis=UP, n=30, mat=blue); q.lathe([(.0815, .072), (.0880, .084), (.0905, .096), (.0895, .098)], axis=UP, n=30, mat=band_)
    y1, Ry = .056, .205; rad = lambda t: .083 * (math.sin(math.pi * t ** .84)) ** .62 if 0 < t < 1 else 0; prof = [(rad(t), y1 + Ry * t) for t in (1 - np.cos(np.linspace(0, math.pi, 17))) / 2]; q.lathe(prof, axis=UP, n=30, mat='plain#EBCFA2'); on_egg = lambda a, t, o=.0: (lambda d: V(math.sin(a) * (rad(t) + o * 1.0), y1 + Ry * t + o * (t - .5) * 1.4, math.cos(a) * (rad(t) + o)))(0)
    rng = np.random.default_rng(3); T = lambda k: math.radians(k)
    for _ in range(34): a, t = rng.uniform(0, 6.28), rng.uniform(.34, .92); p, e = on_egg(a, t, -.001), on_egg(a, t, .02); s = rng.uniform(.003, .0065); q.ball(p, (s, s * 1.2, .0022), 'plain#B07A4A', n=6, m=basis(e - p))
    # the hole: dark, its edge broken, and who is in it
    a0, t0 = 0, .60; k = 14; edge_ = [(a0 + (.50 if i % 2 else .36) * math.sin(q_), t0 + (.155 if i % 2 else .105) * math.cos(q_)) for i, q_ in enumerate(np.arange(k) * 2 * math.pi / k)]; mid = on_egg(a0, t0, .0025); P = np.array([mid] + [on_egg(a, t, .0025) for a, t in edge_]); P2 = np.array([on_egg(a * .5, t0 + (t - t0) * .5, .0030) for a, t in edge_]); A = np.concatenate([P, P2]); tr = [(0, 1 + k + (i + 1) % k, 1 + k + i) for i in range(k)] + [f for i in range(k) for f in ((1 + k + i, 1 + k + (i + 1) % k, 1 + (i + 1) % k), (1 + k + i, 1 + (i + 1) % k, 1 + i))]; f = np.cross(A[tr[0][1]] - A[0], A[tr[0][2]] - A[0]); q.add(A, A[:, :2], tr, 'soot', 1.0, f[2] < 0); q.sweep([on_egg(a, t, .002) for a, t in edge_], ROUND(5), .007, 'plain#FFF1D4', side=None, closed=True)
    c = on_egg(0, t0, -.008); q.ball(c, (.030, .028, .020), 'cloth#F2C62E', n=14); q.lathe([(.011, 0), (.008, .008), (0, .020)], c + V(0, -.004, .017), V(0, -.1, 1), 6, 'plain#E07A1C'); [q.ball(c + V(s * .013, .007, .0165), (.0048, .0058, .004), 'black', n=8) for s in (-1, 1)]
    for way in ([(.50, .62), (.85, .70), (1.10, .60), (1.55, .69), (1.85, .60), (2.30, .70), (2.60, .63)], [(-.50, .58), (-.80, .50), (-1.10, .61), (-1.50, .53), (-1.90, .64), (-2.25, .55)], [(1.55, .69), (1.70, .80), (1.45, .87)], [(-1.90, .64), (-2.10, .75), (-1.80, .83)], [(.1, .745), (.25, .84), (.0, .90)]): q.sweep([on_egg(a, t, .0004) for a, t in way], ROUND(5), [.0065] * (len(way) - 1) + [.002], 'plain#4A3020', side=None)
    e0 = on_egg(.42, .585, -.012); d = unit(V(.80, .62, .42)); q.tube(e0, e0 + d * .118, .010, 'light_wood', n=8); M = np.stack([unit(np.cross(d, V(-.35, 0, 1))), d, unit(V(-.35, 0, 1) - d * (V(-.35, 0, 1) @ d))], 1); M[:, 0] = np.cross(M[:, 1], M[:, 2]); q.plate([(-.008, -.010), (.012, -.010), (.034, -.030), (.042, -.012), (.044, .006), (.040, .022), (.030, .034), (.012, .014), (-.008, .014)], .010, 'steel', M, e0 + d * .098, .003)
    return set_on(g, q, V(0, h.top + .002, h.z), 3, -4)
def hat_fez(b):
    """no questions"""
    g, h, y, r = head(b); y0 = y + r * 2.9; hair(g, b, y0 + .034); q = Shape(); X, Z = h.x + .012, h.d + .012; H = .148; red = 'cloth#B3202A'
    q.lathe([(.93, .034), (.93, .001), (.97, -.003), (1.0, .002), (.985, .030), (.90, H * .62), (.815, H - .008), (.79, H), (.74, H + .003), (.30, H + .001), (0, H + .002)], axis=UP, n=36, mat=red, side=(1, 0, 0)); p = q.at[0]; p[:] = p * [X, 1, Z]; q.uv[0] = q.uv[0] * [X, 1]; q.sweep([V(math.sin(a) * X, .006, math.cos(a) * Z) for a in np.arange(36) * math.pi / 18], SQUARE(.3), (.012, .007), 'cloth#7E121C', side=UP, closed=True)
    # a cord from its button, over the edge and down behind
    q.ball(V(0, H + .005, 0), (.014, .009, .014), 'black', n=12); d = unit(V(.62, 0, -.78)); rim = V(d[0] * X * .79, H, d[2] * Z * .79); over = lambda t, o: V(d[0] * (X * (.80 + .17 * t) + o), H * (1 - t), d[2] * (Z * (.80 + .17 * t) + o))
    q.sweep(curve([V(0, H + .010, 0), rim * .6 + V(0, H * .4 + .010, 0), rim + V(0, .009, 0), over(.12, .012), over(.42, .013)], 5), ROUND(8), .012, 'cloth#26222A', side=None); e = over(.42, .015); q.ball(e, .0155, 'gold', n=12); dn = unit(over(1, .024) - e); q.lathe([(0, .078), (.022, .076), (.025, .060), (.019, .022), (.013, .008), (.011, 0)][::-1], e, dn, 14, 'cloth#E8B62E'); [q.tube(e + dn * .012 + basis(dn) @ V(math.cos(a) * .012, math.sin(a) * .012, 0), e + dn * .084 + basis(dn) @ V(math.cos(a) * .022, math.sin(a) * .022, 0), .007, 'cloth#C08A1C', n=5) for a in np.arange(10) * math.pi / 5]
    return set_on(g, q, V(0, y0, h.z - .004), 6, 7)
def hat_gold(b):
    """a cycling helmet of solid gold. The sticker is honest"""
    g, h, y, r = head(b); y0, top = bowl(g, h, 'black', .016, .004, high=.018, n=20); hair(g, b, y0 + .012); X, D, H = h.x + .030, h.d + .034, top + .020 - y0; C = V(0, y0 + .004, h.z)
    def P(th, ph, o=0.0): s, c = math.sin(th), math.cos(th); back = max(0, -c); return C + V((X + o) * s ** .62 * math.sin(ph), (H + o) * s ** .74 * math.cos(ph) + .006 * back, (D + o) * c * (1 + .20 * back ** 2))
    def strip(a0, a1, w, n=13, o=.0, mat='gold'):
        """a rib from front to back"""
        ths = np.linspace(.04, math.pi - .04, n); R = []
        for th in ths: k = w * (.75 + .25 * math.sin(th)); ph = a0; R.append([P(th, ph - k, -.022), P(th, ph - k, o - .004), P(th, ph - k * .72, o + .004), P(th, ph, o + .006), P(th, ph + k * .72, o + .004), P(th, ph + k, o - .004), P(th, ph + k, -.022), P(th, ph - k, -.022)])
        R = np.array(R); r_, c = R.shape[:2]; I = np.arange(r_ * c).reshape(r_, c); t = np.concatenate([np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, 1:], I[1:, :-1]], -1).reshape(-1, 3)]); A = R.reshape(-1, 3); f = np.cross(A[t[:, 1]] - A[t[:, 0]], A[t[:, 2]] - A[t[:, 0]]); g.add(A, A[:, [0, 2]], t, mat, 1.0, np.einsum('ij,ij->', f, A[t].mean(1) - C) < 0)
    q = math.radians
    for a in (-80, -48, -16, 16, 48, 80): strip(q(a), 0, q(10.5))
    for a0, a1, th in ((-80, 80, 38), (-80, -48, 88), (48, 80, 88), (-48, -16, 102), (16, 48, 102), (-16, 16, 82), (-80, 80, 146)): g.sweep([P(q(th), a, -.006) for a in np.radians(np.linspace(a0, a1, max(4, int((a1 - a0) / 13))))], SQUARE(.3), (.022, .018), 'gold', side=(0, 0, 1) if False else None)
    g.sweep([P(a, math.pi / 2 * (1 if a < math.pi else -1), -.002) if a < math.pi else P(2 * math.pi - a, -math.pi / 2, -.002) for a in np.arange(32) * math.pi / 16], SQUARE(.4), (.020, .024), 'gilt#D9A02C', side=UP, closed=True)
    for e in (0, 1): shell(g, [[P(math.pi * e + (1 - 2 * e) * t, ph, .007 - .006 * (t > .40)) for ph in np.radians(np.linspace(-89, 89, 15))] for t in (.015, .16, .28, .39, .42)], 'gold', .014, closed=False)      # its brow and its nape, whole
    # straps, and the sticker
    for s in (-1, 1):
        J = V(s * (h.x + .010), y - r * 3.4, h.z + .010)
        for z_ in (.052, -.050): g.sweep(curve([V(s * (h.x + .016), y0 + .004, h.z + z_), V(s * (h.x + .016), y - r * 1.2, h.z + .010 + (z_ - .010) * .62), J], 3), SQUARE(.3), (.013, .005), 'cloth#2A2730', side=(0, 0, 1))
        g.box((.007, .018, .022), J, 'black', bevel=.002); g.sweep(curve([J, V(s * (h.x - .008), h.chin + .022, h.z + .030), V(s * .030, h.chin - .008, h.eye[2] - .040), V(0, h.chin - .012, h.eye[2] - .034)], 3), SQUARE(.3), (.013, .005), 'cloth#2A2730', side=(0, 0, 1))
    g.box((.036, .008, .020), V(0, h.chin - .014, h.eye[2] - .036), 'black', bevel=.003)
    c = P(q(140), 0, .010); e1 = P(q(134), 0, .010); up = unit(e1 - P(q(146), 0, .010)); out = unit(np.cross(V(-1, 0, 0), up)); out = out * np.sign(out[1] + .01); M = np.stack([V(1, 0, 0), up, out], 1); g.box((.078, .044, .006), c, 'paper#F4F0E2', M, .001); [words(g, w_, c + M @ V(0, dy, .0037), .015, 'plain#B3202A', M, out) for w_, dy in (('NOT', .010), ('TESTED', -.010))]
    return g
MAKE = {k: v for k, v in list(globals().items()) if k.startswith('hat_') and v.__module__ == __name__}
if __name__ == '__main__':
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else [*MAKE]
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'plain'): paint.pictures(m)
    for w in 'mf':
        b = Body(**WHO[w]); b.who, b.man = w, w == 'm'
        for n in only: g = MAKE[n](b); print(w, n, g.save(f'{to}/gear/{n}/rider_{w}.glb'), [q for q in g.behind() if q[2] > .05], flush=True)
