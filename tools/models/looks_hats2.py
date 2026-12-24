"""Ten hats to be won or bought: python3 looks_hats2.py OUT [names, by commas]
halo, high-vis, horns, nest, peg, shower cap, second skull, Timothy, the understudy's face and the judge's wig. Written like trophies.py: gear/NAME/rider_m.glb and rider_f.glb, ids of Rules/Items.cs.
The felt face is the player's own: its materials are called skin and hair, so the game colours them as it colours the body (Game/Dresser.cs)."""
import sys
from bosses import *
from gear import scalp, outside, WHO, Body

_about = paint.about
def about(name):
    """felt in the colours of the body it is worn on"""
    if name == 'skin': return ('cloth', (.80, .565, .42), 'cloth', .95, 0)
    if name.startswith('hair_felt_'): return ('cloth', (.606, .356, .174) if name[-1] == 'm' else (.712, .250, .114), 'cloth', .95, 0)
    return _about(name)
paint.about = about

def head(b): g = Suit(b); h = Skull(b); g.hang('Head'); return g, h, h.eye[1], h.r
def crop(g, b, y=9., thick=.004):
    """all the hair there is when a hat covers little of it, or what shows below y: like gear.fringe, but closed at its edges and never sunk into the head"""
    x, yy = np.abs(b.at[:, 0]), b.at[:, 1]; e = b.eyes['L'][0][1]; bare = own(b) & (b.weight('Head') > .8); wide = x[bare & (yy > e + .035)].max(); ear = b.at[bare & (x > wide + .001) & (yy < e + .035)]; off = cKDTree(ear).query(b.at)[0]          # the ears stay out
    q = b.cut(scalp(b)[0] - .02, y - yy, off - .007); q.relax(3, .5); wave = np.sin(np.arctan2(q.at[:, 0], q.at[:, 2]) * 34); q.push(.005 + thick * smooth(0, .05, q.at[:, 1] - b.eyes['L'][0][1]) + .0015 * wave); outside(b, q, .0045); N = q.normals()
    tree, P, M = b.shown
    for ring in q.loops(): i = tree.query(q.at[ring])[1]; q.rim(ring, [P[i] - M[i] * .003 - q.at[ring]], 1)
    q.W = np.broadcast_to(on('Head'), (len(q.at), 21)).copy(); return PLAIN.fit(g, q, 'hair_' + b.who)
def words(g, text, at, size, mat, m, thick=.002):
    """flat letters, each stroke a piece of its own; at: the middle"""
    F = dict(H=['a0 a2', 'c0 c2', 'a1 c1'], I=['b0 b2'], R=['a0 a2 c2 c1 a1', 'b1 c0'], E=['c2 a2 a0 c0', 'a1 c1'], O=['a0 a2 c2 c0 a0'], N=['a0 a2', 'a2 c0', 'c0 c2'], **{'2': ['a2 c2 c1 a1 a0 c0']}); x = -(len(text) * .72 - .22) * size / 2
    for ch in text:
        for i, s in enumerate(F[ch]): g.sweep([at + m @ V(x + 'abc'.index(p[0]) * .25 * size, (int(p[1]) - 1) * size / 2, -i * .0002) for p in s.split()], SQUARE(.2), (thick, size * .15), mat, side=m @ V(0, 0, 1))
        x += .72 * size
def way(a): a = math.radians(a); return V(math.sin(a), 0, math.cos(a))
def hoop(g, h, y, grow, mat, size, n=36, prof=None): g.sweep(h.ring(y, grow, n)[:-1], SQUARE(.3) if prof is None else prof, size, mat, side=UP, closed=True)
class Dome:
    """a cap given by one function, so that things can be stuck on it: t from its edge (0) to the crown (1), a in degrees, 0 ahead"""
    def __init__(self, h, y0, top, grow, low=lambda a: 0, full=2.4): self.h, self.y0, self.top, self.grow, self.low, self.full = h, y0, top, grow, low, full
    def at(self, t, a):
        h, f, gr = self.h, math.sqrt(max(0, 1 - t ** self.full)), self.grow(t, a); y0 = self.y0 + self.low(a); d = way(a); return V(d[0] * (h.x + gr) * f, y0 + (self.top - y0) * t, h.z + d[2] * (h.d + gr) * f)
    def out(self, t, a): p = self.at(t, a); n = np.cross(self.at(t, a + 1) - p, self.at(min(t + .01, .999), a) - p); n = unit(n); return n * np.sign(n @ (p - V(0, self.y0 - .03, self.h.z)))
    def shell(self, g, mat, n=40, ts=None, thick=.006, **k): ts = np.linspace(0, .95, 10) if ts is None else ts; shell(g, [[self.at(t, a) for a in np.linspace(0, 360, n + 1)] for t in ts], mat, thick, top=V(0, self.top, self.h.z), **k)
    def line(self, g, points, mat, size, steps=5, prof=None):
        """a strip lying on it, through (t, a)"""
        q = curve([(t, a, 0) for t, a in points], steps); w = [self.at(min(t, .999), a) for t, a, _ in q]; g.sweep(w, SQUARE(.3) if prof is None else prof, size, mat, side=[*self.out(min(q[len(q) // 2][0], .98), q[len(q) // 2][1])] if False else None)

def hat_halo(b):
    """a ring of yellow plastic on a coat hanger, with the shop's tag still on it"""
    g, h, y, r = head(b); crop(g, b); y0 = y + r * 3.4; hoop(g, h, y0, .013, 'white_cloth', (.014, .007))
    c = V(0, h.top + .098, h.z - .008); R = .122; M = turn((1, 0, 0), 9); at = lambda a, r_=R: c + M @ (way(a) * r_); g.sweep([at(a) for a in np.arange(36) * 10], ROUND(12), (.036, .028), 'plain#FFD92E', side=UP, closed=True)
    for s in (-1, 1): p = h.ring(y0, .016, 1, 180 - s * 26, 180 - s * 26)[0]; e = at(180 - s * 26); g.sweep(curve([p - UP * .004, p + UP * .030 + V(0, 0, -.012), e + V(0, -.040, -.004), e], 5), ROUND(7), .0085, 'steel', side=None); g.ball(p, .010, 'steel', n=8)
    k = at(180); m = turn((1, 0, 0), 4); t = k + V(0, -.120, -.022); g.sweep([k + V(math.cos(q) * 0, math.sin(q) * .022, math.cos(q) * .022) for q in np.arange(12) * math.pi / 6], ROUND(5), .0045, 'red_cloth', side=(1, 0, 0), closed=True); g.sweep(curve([k + V(0, -.020, -.008), k + V(.003, -.040, -.018), t + V(0, .058, 0)], 4), ROUND(5), .0045, 'red_cloth', side=None)
    w, l = .058, .066; g.plate([(-w, -l), (w, -l), (w, l * .55), (w * .45, l), (-w * .45, l), (-w, l * .55)], .006, 'paper', m, t, .0015); o = m @ V(0, 0, -.0036)
    words(g, 'ON', t + m @ V(0, .024, 0) + o, .034, 'cloth#B3201C', m); words(g, 'HIRE', t + m @ V(0, -.026, 0) + o, .038, 'cloth#B3201C', m)
    return g

def hat_hivis(b):
    """seen from the moon: lime, an orange comb, two silver bands, and a lamp behind"""
    g, h, y, r = head(b); lime, orange, silver = 'plain#C6F01C', 'plain#FF6A14', 'polish#E4E9EE'; y0 = y + r * 2.5; crop(g, b, y0 + .006); d = Dome(h, y0, h.top + .046, lambda t, a: .022, full=2.6); d.shell(g, lime, 30, (0, .3, .5, .66, .8, .9, .97))
    hoop(g, h, y0 + .004, .024, lime, (.014, .010), 28); hoop(g, h, y0 + .030, .0225, silver, (.026, .006), 28); hoop(g, h, y0 + .030, .0215, orange, (.038, .004), 28)
    wide = lambda a: .020 + .034 * smooth(.1, 1, math.cos(math.radians(a))) + .022 * smooth(.2, 1, -math.cos(math.radians(a)))
    shell(g, [[h.ring(y0 + .002 - (.006 + .010 * (math.cos(math.radians(a)) < 0)) * u, .020 + wide(a) * u, 1, a, a)[0] for a in np.linspace(0, 360, 37)] for u in (0, .5, 1)], lime, .007)
    arc = lambda x, a0, a1, off, n=16: [V(x, 0, 0) + d_ for d_ in (lambda D: [D(q) for q in np.linspace(a0, a1, n)])(lambda q: V(0, y0 + (h.top + .046 - y0 + off) * math.sin(math.radians(q)) ** .86, h.z + (h.d + .022 + off) * np.sign(math.cos(math.radians(q))) * abs(math.cos(math.radians(q))) ** .90))]
    g.sweep(arc(0, 14, 166, .004), SQUARE(.35), [(.026, .014), (.032, .026), (.032, .030), (.032, .026), (.026, .014)], orange, side=(1, 0, 0))
    for s in (-1, 1): d.line(g, [(t, s * a) for t, a in ((.34, 50), (.66, 58), (.86, 90), (.66, 122), (.34, 130))], silver, .011, 4)
    p = h.ring(y0 + .030, .030, 1, 180, 180)[0]; g.box((.050, .034, .016), p, 'black', bevel=.004); g.lathe([(.014, 0), (.014, .005), (.009, .010), (0, .011)], p + V(0, 0, -.007), (0, 0, -1), 14, 'hot')
    for s in (-1, 1): g.sweep(curve([V(s * (h.x + .021), y0 + .004, h.z + .012), V(s * (h.x + .013), y - r * 2.2, h.z + .012), V(s * (h.x * .78 + .006), h.chin + .018, h.z + .024), V(s * .028, h.chin - .007, h.eye[2] - .040), V(0, h.chin - .011, h.eye[2] - .030)], 4), SQUARE(.3), (.012, .004), 'black', side=(0, 0, 1))
    return g

def hat_horns(b):
    """off an imp, on a hoop, a little fresh at the root"""
    g, h, y, r = head(b); crop(g, b); y0 = h.top - .014; H = lambda a: V(math.sin(a) * (h.x + .011), h.top - .070 + (.070 + .009) * math.cos(a) if abs(a) < 1.57 else 0, h.z + .018)
    g.sweep([H(a) for a in np.radians(np.linspace(-89, 89, 19))], SQUARE(.35), (.030, .012), 'dark_leather', side=(0, 0, 1))
    for s in (-1, 1):
        q = curve([V(s * .046, y0 - .004, h.z + .018), V(s * .098, y0 + .030, h.z + .016), V(s * .132, y0 + .088, h.z + .010), V(s * .120, y0 + .152, h.z + .010), V(s * .072, y0 + .196, h.z + .022)], 7); n = len(q); u = np.linspace(0, 1, n); size = lambda x: .056 * (1 - x) ** .75 + .003
        g.sweep(q, ROUND(12), [size(x) for x in u], 'leather#C4221C', side=None, tint=1.0); d = np.gradient(q, axis=0)
        for i in range(3, n - 6, 3): z = unit(d[i]); g.sweep([q[i] - z * .004, q[i], q[i] + z * .004], ROUND(12), [size(u[i]) * .98, size(u[i]) * 1.13, size(u[i]) * .92], 'leather#8E1512', side=None)
        k = n - 6; g.sweep(q[k:] + 0, ROUND(10), [size(x) * 1.06 + .001 for x in u[k:]], 'black', side=None); z = unit(q[1] - q[0]); g.lathe([(.036, -.010), (.038, 0), (.034, .010), (.024, .013)], q[1], z, 16, 'leather#5E0F0D')
    return g

def bird(g, at, k=1.0):
    """a small fat blue one, looking ahead"""
    q = Shape(); blue, dark, warm = 'plain#3E7FC8', 'plain#2A5A9C', 'plain#E8894A'; q.ball((0, 0, 0), (.046, .042, .060), blue, n=18, m=turn((1, 0, 0), -16)); q.ball((0, -.004, .018), (.040, .036, .046), warm, n=16); q.ball((0, .050, .040), (.034, .032, .034), blue, n=16)
    q.lathe([(0, -.008), (.013, 0), (.009, .014), (0, .034)], (0, .046, .068), (0, -.10, 1), 10, 'plain#F2B63A')
    for s in (-1, 1): q.ball((s * .024, .058, .060), (.0085, .010, .0085), 'plain#FFFFFF', n=8); q.ball((s * .028, .058, .065), (.006, .007, .006), 'black', n=8); q.sweep(curve([V(s * .040, .014, .020), V(s * .052, .008, -.018), V(s * .040, .018, -.066)], 4), SQUARE(.5), [(.014, .040), (.016, .046), (.012, .034), (.004, .006)], dark, side=(1, 0, 0))
    q.sweep(curve([V(0, .010, -.044), V(0, .036, -.084), V(0, .078, -.122)], 4), SQUARE(.4), [(.034, .018), (.044, .011), (.060, .008)], dark, side=(1, 0, 0)); return g.put(q, turn(UP, -14), at, k)
def hat_nest(b):
    """with its tenant, and what it is sitting on"""
    g, h, y, r = head(b); y0 = y + r * 2.6; crop(g, b, y0 + .02); lo, hi = y0, h.top + .050; m = np.diag([1, 1, 1.14]); q = Shape(); H = hi - lo
    prof = [(0, .004), (h.x + .006, 0), (.110, .010), (.142, H * .45), (.150, H * .86), (.138, H), (.112, H - .010), (.092, H - .034), (0, H - .040)]; q.lathe(prof, (0, 0, 0), UP, 24, 'bark#68482A'); c = V(0, lo, h.z); g.put(q, m, c); G = np.random.default_rng(4); P = np.array(prof[1:7])
    for i in range(112):
        t = G.uniform(.10, 1) if i < 80 else 1.0; k = np.interp(t, np.linspace(0, 1, 6), np.arange(6)); R, hh = (np.interp(k, np.arange(6), P[:, j]) for j in (0, 1)); a = G.uniform(0, 360); L = G.uniform(18, 40); lift = G.normal(0, .016); o = G.uniform(.000, .008); stick = G.uniform(.0, .030) if G.random() < .45 else 0
        w = [c + m @ (way(a + L * (x - .5)) * (R + o + stick * max(0, x - .5) * 2) + UP * (hh + lift * (x - .5) * 2)) for x in (0, .5, 1)]; g.sweep(w, ROUND(4), [G.uniform(.009, .013)] * 2 + [.005], ('bark#9A7040', 'bark#C49A58', 'bark#7A5430', 'bark#DDBB74')[G.integers(4)], side=None, tint=G.uniform(.85, 1.12))
    f = lo + H - .036; bird(g, V(0, f + .046, h.z + .014), 1.22)
    for x, z in ((-.052, -.066), (.050, -.070), (.076, -.020)): g.ball(V(x, f + .018, h.z + z), (.020, .027, .020), 'plain#CFE6DC', n=12, m=turn((0, 0, 1), x * 300))
    return g

def peg(wood, long=.120, gap=8.0):
    """a clothes peg: its jaws at 0, its legs along +z, its halves left and right"""
    q = Shape(); L = long; k = L / .12
    for s in (-1, 1):
        o = [(0, .001), (.050, .001), (.056, .004), (.062, .001), (.120, .004), (.120, .013), (.060, .018), (.012, .017), (0, .010)]; p = Shape(); p.plate([(z * k, x * k) for z, x in o], .024 * k, wood, np.stack([V(0, 0, 1), V(1, 0, 0), UP], 1), (0, 0, 0), .0018 * k); c = V(0, 0, .056 * k); m = turn(UP, s * gap); m = m if s > 0 else m @ np.diag([-1., 1, 1]); q.put(p, m, c - m @ c)
    for y in (-.009, 0, .009): q.sweep([V(math.sin(a) * .015 * k, y * k, .058 * k + math.cos(a) * .010 * k) for a in np.arange(8) * math.pi / 4], ROUND(4), .0058 * k, 'steel', side=UP, closed=True)
    return q
def hat_peg(b):
    """for the smell: one of beech on the nose, the spares on the line round the head"""
    g, h, y, r = head(b); crop(g, b); P = b.at[skin_(b)]; n = P[(np.abs(P[:, 0]) < .008) & (P[:, 1] < y - r) & (P[:, 1] > h.chin + .03)]; n = n[n[:, 2].argmax()]
    m = turn((1, 0, 0), 24); at = V(0, n[1] + .002, n[2] - .022); g.put(peg('light_wood', .150, 6.5), m, at); k = at + m @ V(0, 0, .070)
    y1 = lambda a: y - r * .9 + r * 2.4 * (1 - math.cos(math.radians(a))) / 2 * 1.0; ring = [h.ring(y1(a), .017, 1, a, a)[0] for a in np.linspace(62, 298, 27)]
    g.sweep([k + V(.024, 0, 0), V(h.x * .80, n[1] + .012, h.eye[2] - .004), *ring, V(-h.x * .80, n[1] + .012, h.eye[2] - .004), k - V(.024, 0, 0)], ROUND(6), .007, 'white_cloth', side=None)
    for i, (a, c) in enumerate(((104, 'light_wood'), (142, 'plain#D8362C'), (180, 'light_wood'), (218, 'plain#2F78C8'), (256, 'plain#F0C22E'))):
        p = h.ring(y1(a), .017, 1, a, a)[0]; d = way(a); down = unit(-UP + d * .16 + np.cross(UP, d) * (.06 * (-1) ** i)); M = np.stack([np.cross(d, down), d, down], 1); M[:, 0] = unit(M[:, 0]); M[:, 1] = np.cross(M[:, 2], M[:, 0]); g.put(peg(c, .118, 7), M, p + d * .004 - down * .016)
    return g
def skin_(b): return own(b)

def hat_shower(b):
    """for the hair one is keeping dry in the rain"""
    g, h, y, r = head(b); blue, pink, white = 'plain#6CC4DC', 'plain#F2699C', 'plain#F4FAFB'; y0 = y + r * 3.0; crop(g, b, y0 + .004); wave = lambda a, n, p=0: math.sin(math.radians(a) * n + p)
    grow = lambda t, a: .013 + .044 * min(1, t / .30) ** .7 * (1 - .15 * t) + .0045 * wave(a, 18) * max(0, 1 - t / .55) * min(1, t * 9) + .004 * wave(a, 5, t * 4); d = Dome(h, y0, h.top + .066, grow, lambda a: .010 * math.cos(math.radians(a)), 2.7); d.shell(g, blue, 45, (0, .06, .13, .22, .36, .55, .74, .88, .96, .995), .004)
    rows = [[h.ring(y0 + .010 * math.cos(math.radians(a)) - u * .030 + u * .008 * wave(a, 15), .013 + u * (.026 + .012 * wave(a, 15, 1.2)), 1, a, a)[0] for a in np.linspace(0, 360, 76)] for u in (0, .5, 1)]; shell(g, rows, white, .004)
    g.sweep([h.ring(y0 + .010 * math.cos(math.radians(a)) + .001, .016, 1, a, a)[0] for a in np.arange(36) * 10], ROUND(7), (.012, .010), pink, side=UP, closed=True)
    for i, (t, n) in enumerate(((.24, 7), (.52, 6), (.78, 4))):
        for j in range(n): a = 360 * (j + .5 * (i % 2)) / n; o = d.out(t, a); g.lathe([(0, -.004), (.0185, -.004), (.0175, .0022), (0, .0044)], d.at(t, a), o, 12, pink)
    return g

def hat_skull(b):
    """somebody else's, worn over one's own"""
    g, h, y, r = head(b); bone, pit = 'bone#EFE6CC', 'soot'; y0 = y + r * 1.7; top = h.top + .084; crop(g, b, y0 + .004)
    grow = lambda t, a: .020 + .016 * math.sin(min(1, t * 1.25) * math.pi) + .012 * max(0, -math.cos(math.radians(a))) * min(1, t * 3) - .010 * max(0, math.cos(math.radians(a) * 1)) ** 4 * (t < .5) * (1 - 2 * t); low = lambda a: -.066 * max(0, -math.cos(math.radians(a))) ** .8 if math.cos(math.radians(a)) < 0 else 0
    d = Dome(h, y0, top, grow, low, 3.3); d.shell(g, bone, 34, (0, .12, .26, .42, .58, .73, .85, .93, .975, .996), .008); f = lambda x, yy, out=0.: V(x, yy, h.z + (h.d + .018 + out) * math.sqrt(max(0, 1 - (x / (h.x + .045)) ** 2)))
    ys, ex = y + .090, .037                 # its eyes, its nose, its upper jaw with teeth
    for s in (-1, 1):
        a = np.arange(16) * math.pi / 8; c = f(s * ex, ys, .010); N = unit(V(s * .34, 0, 1)); M = basis(N, (1, 0, 0)); rim = [c + M @ V(math.cos(q) * .032, math.sin(q) * (.026 if math.sin(q) > 0 else .032), 0) - N * .005 for q in a]; g.sweep(rim, ROUND(8), (.015, .016), bone, side=N, closed=True); g.lathe([(.033, -.012), (.031, .001), (0, .003)], c - N * .001, N, 16, pit)
        g.sweep(curve([f(s * .010, ys + .026, .008), f(s * .040, ys + .036, .012), f(s * .072, ys + .016, .006)], 4), ROUND(8), [.012, .017, .010], bone, side=None)
        g.sweep(curve([f(s * .020, ys - .040, .012), f(s * .048, ys - .036, .014), V(s * (h.x + .022), ys - .022, h.z + .060), V(s * (h.x + .024), ys - .012, h.z + .020)], 4), ROUND(8), [.016, .022, .016, .006], bone, side=None)
        g.sweep([f(s * .010, ys - .038, .026), f(s * .006, ys - .024, .023), f(s * .003, ys - .010, .018)], SQUARE(.5), [(.013, .010), (.010, .010), (.003, .008)], pit, side=(1, 0, 0))
    rows = [[f(x, yy, o) for x in np.linspace(-w, w, 13)] for yy, w, o in ((ys - .070, .044, .018), (ys - .052, .046, .022), (ys - .036, .042, .021), (ys - .016, .022, .017), (ys + .010, .012, .010))]; shell(g, rows, bone, .020, closed=False)
    for i in range(8): x = (i - 3.5) * .0112; c = f(x, ys - .080, .017); g.box((.0098, .022, .012), c, 'bone#FBF6E6', turn(UP, x * 700), .0028); i < 7 and g.sweep([f(x + .0056, ys - .070, .0195), f(x + .0056, ys - .054, .0225)], SQUARE(.3), .0022, pit, side=(1, 0, 0))
    G = np.random.default_rng(3); z = [(t, 180 + (7 if i % 2 else -7)) for i, t in enumerate(np.linspace(.30, .93, 12))]; crack = lambda q, w=.0065: g.sweep([d.at(t, a) + d.out(t, a) * .0003 for t, a in q], SQUARE(.4), w, pit, side=None)       # where its plates meet, seen by whoever follows
    crack(z); [crack([(.30, 180), *((.30 - .06 * i - (.05 if i % 2 else 0), 180 + s * (13 * i + 4)) for i in range(1, 5))]) for s in (-1, 1)]; crack([(.62, 40), (.70, 52), (.66, 66), (.78, 80), (.74, 94)], .005); crack([(.70, 52), (.80, 40)], .004); return g

def hat_timothy(b):
    """a rat, senior grade, with his collar and bell; he holds on by himself"""
    g, h, y, r = head(b); crop(g, b); fur, pink = 'fur#756C65', 'plain#E79A94'; T = h.top; z = h.z
    g.ball(V(0, T + .046, z - .034), (.058, .052, .074), fur, n=20, m=turn((1, 0, 0), -4)); g.ball(V(0, T + .048, z + .026), (.045, .042, .056), fur, n=16); H = V(0, T + .070, z + .092); g.ball(H, (.037, .034, .042), fur, n=16)
    g.sweep(curve([H + V(0, -.004, .014), H + V(0, -.012, .046), H + V(0, -.017, .068)], 4), ROUND(12), [.058, .036, .016], fur, side=(1, 0, 0), dome=.6); g.ball(H + V(0, -.014, .074), .0095, pink, n=10); g.box((.010, .012, .004), H + V(0, -.032, .062), 'white_cloth', bevel=.001)
    for s in (-1, 1):
        o = unit(V(s * .55, .15, .9)); c = H + V(s * .037, .037, -.008); g.lathe([(0, -.006), (.028, -.005), (.033, .001), (.029, .004), (.025, .001), (0, .0005)], c, o, 16, fur); g.lathe([(.025, 0), (0, .002)], c + o * .0012, o, 14, pink)
        g.ball(H + V(s * .0235, .010, .028), .0085, 'black', n=10); g.ball(H + V(s * .027, .014, .034), .0028, 'plain#FFFFFF', n=6)
        for q in (-1, 0, 1): g.sweep([H + V(s * .010, -.016 + q * .002, .062), H + V(s * .062, -.012 + q * .015, .056 - abs(q) * .006)], ROUND(4), [.0032, .0012], 'black', side=None)
        g.ball(V(s * .044, T + .024, z - .058), (.026, .036, .040), fur, n=14)
        g.sweep(curve([V(s * .040, T + .034, z + .040), V(s * .052, T + .010, z + .062), V(s * .046, T - .014, z + .080)], 4), ROUND(8), [.026, .020, .014], fur, side=None)
        for (x, yy, zz) in ((.045, -.018, .086), (.060, -.004, -.044)):
            for q in (-1, 0, 1): g.sweep([V(s * x, T + yy + .006, z + zz - .006), V(s * (x + .004 + .006 * q), T + yy - .004, z + zz + .014)], ROUND(6), [.012, .007], pink, side=None)
    n = curve([V(0, T + .036, z - .096), V(.010, T + .010, z - .140), V(.030, T + .030, z - .178), V(.026, T + .100, z - .176), V(-.010, T + .150, z - .160), V(-.040, T + .196, z - .176)], 6); g.sweep(n, ROUND(8), np.linspace(.032, .011, len(n)), pink, side=None)
    for i in range(3, len(n) - 6, 3): k = .032 + (.011 - .032) * i / (len(n) - 1); g.sweep([n[i] - unit(n[i + 1] - n[i]) * .002, n[i] + unit(n[i + 1] - n[i]) * .002], ROUND(8), k * 1.10, 'plain#C97A76', side=None)
    c = V(0, T + .057, z + .056); m = turn((1, 0, 0), -20); g.ball(c, (.038, .040, .034), fur, n=14); g.sweep([c + m @ V(math.cos(q) * .043, math.sin(q) * .042, 0) for q in np.arange(18) * math.pi / 9], SQUARE(.3), (.015, .008), 'red_cloth', side=m @ V(0, 0, 1), closed=True)
    p = c + m @ V(0, -.044, .006); g.ball(p + V(0, -.008, .006), .0145, 'gold', n=12); g.box((.003, .012, .003), p + V(0, -.014, .019), 'black', bevel=.0005)
    return g

def hat_understudy(b):
    """the rider's face as somebody saw it who had only felt, two buttons and a grudge"""
    g, h, y, r = head(b); fur = 'hair_felt_' + b.who; thread = 'white_cloth'; top = h.top + .022; lo = h.chin - .022; mid = y - .02; n = 36
    def F(t, a, off=0.):
        """round the whole head: t 0 under the chin, 1 at the crown"""
        yy = lo + (top - lo) * t; e = (yy - (y - .012)) / ((top if yy > y - .012 else 2 * (y - .012) - lo) - (y - .012)); f = max(0, 1 - abs(e) ** 2.3 * (1. if e > 0 else .42)) ** .5; w = way(a); return V(w[0] * (h.x + .026 + off) * f, yy, h.z + .003 + w[2] * (h.d + .025 + off) * f)
    out = lambda t, a: unit(np.cross(F(t, a + 2) - F(t, a - 2), F(min(1, t + .02), a) - F(t - .02, a)))
    out_ = lambda t, a: out(t, a) * np.sign(out(t, a) @ (F(t, a) - V(0, y, h.z))); level = lambda yy: (yy - lo) / (top - lo)
    shell(g, [[F(t, a) for a in np.linspace(0, 360, n + 1)] for t in (0, .04, .10, .2, .35, .5, .65, .78)], 'skin', .008)
    line_ = lambda a: .44 + .29 * smooth(-.15, .42, math.cos(math.radians(a))) + .035 * ((round(a / 20 * 3) % 3 == 0)) * (math.cos(math.radians(a)) > .1)         # the edge of the hair: low behind, cut in points over the brow
    line2 = lambda a: line_(a) if True else 0; rows = [[F(line2(a) + (1 - line2(a)) * u, a, .007) for a in np.linspace(0, 360, 46)] for u in (0, .14, .38, .62, .82, .93, .98, .998)]; shell(g, rows, fur, .009, tint=.60, top=V(0, top + .0005, h.z))            # darker than the picture under real hair, so that it stands off from the skin
    dash = lambda t0, a0, t1, a1, off=.001, w=.0052: g.sweep([F(t0, a0, off), F(t1, a1, off)], SQUARE(.4), w, thread, side=None)
    for s in (-1, 1):
        ear = V(s * (h.x + .026), y - .010, h.z - .004); g.ball(ear, (.016, .034, .024), 'skin', n=14); g.ball(ear + V(s * .010, 0, .008), (.008, .020, .012), 'cloth#C4685A', n=10)
        a = s * 25; t = level(y - .002); p, o = F(t, a), out_(t, a); g.lathe([(.0235, -.004), (.0235, .0015), (0, .002)], p, o, 18, 'white_cloth'); g.lathe([(.0165, 0), (.0170, .006), (.013, .0085), (.011, .0065), (0, .006)], p + o * .001, o, 16, 'black'); M = basis(o, (1, 0, 0))
        for q in (1, -1): g.sweep([p + o * .0082 + M @ V(-.006, -.006 * q, 0), p + o * .0082 + M @ V(.006, .006 * q, 0)], ROUND(5), .0034, 'white_cloth', side=None)
        g.sweep([F(level(y + .032 + dy), s * q, .001) for q, dy in ((13, -.002), (24, .006), (37, -.003))], SQUARE(.3), [(.012, .006), (.014, .006), (.008, .006)], fur, side=None, tint=.45)
        t = level(y - .045); p, o = F(t, s * 39), out_(t, s * 39); g.lathe([(.017, -.003), (.0165, .0015), (0, .002)], p, o, 16, 'cloth#E2685C')
    p = F(level(y - .030), 0); g.ball(p + V(0, 0, .004), (.017, .018, .018), 'skin', n=14); g.sweep([F(level(y - .064 - .020 * math.cos(math.radians(q * 2.6))), q, .001) for q in np.linspace(-33, 33, 15)], ROUND(7), .0085, 'cloth#B3201C', side=None)
    for a in np.arange(-150, 181, 15): dash(.115, a - 3.6, .115, a + 3.6)                                              # stitched along the jaw and up the back
    q = np.linspace(.50, .94, 9); g.sweep([F(t, 180, .0072) for t in np.linspace(.45, .975, 12)], SQUARE(.3), .0035, 'cloth#3A2416' if b.man else 'cloth#451A0C', side=None); [dash(t - .012, 180 - 9 / (1.15 - t) * .5, t + .012, 180 + 9 / (1.15 - t) * .5, .0082, .0058) for t in q]; [dash(t + .012, 180 - 9 / (1.15 - t) * .5, t - .012, 180 + 9 / (1.15 - t) * .5, .0082, .0058) for t in q]
    t = level(y - .062); p, o = F(t, 180), out_(t, 180); M = np.stack([V(1, 0, 0), np.cross(V(1, 0, 0), o) * np.sign(np.cross(V(1, 0, 0), o)[1]), -o], 1); g.box((.082, .036, .005), p + o * .001, 'white_cloth', M, .0015); words(g, 'NO2', p + o * .0042, .027, 'cloth#B3201C', M)        # the label
    return g

def hat_knight(b):
    """the horse off the board, hollow, worn as a helmet: it goes two ahead and one to the side, and so does whoever wears it"""
    g, h, y, r = head(b); steel, red, dark = 'metal#C9D0D8', 'cloth#B3211F', 'metal#6E757E'; y0 = y + r * 2.2; crop(g, b, y0 + .004); top = h.top + .040
    d = Dome(h, y0, top, lambda t, a: .020 + .010 * (1 - t)); d.shell(g, steel, 40, (0, .08, .2, .36, .55, .72, .86, .95), .006); hoop(g, h, y0 + .004, .030, 'gold', (.020, .014)); hoop(g, h, y0 + .030, .029, dark, (.010, .008))
    m = np.stack([V(0, 0, 1), UP, V(-1, 0, 0)], 1); k = .0125; o = V(0, top - .040, h.z - .010); at_ = lambda p: [(-x * k, z * k) for x, z in p]          # the outline is the man's own, from tools/icons/chess.py, its nose ahead
    head_ = [(-6, 0), (-5.4, 4), (-2.6, 7), (-1.8, 9), (-4.2, 8.6), (-6.4, 7), (-9, 6.4), (-10.6, 7.8), (-10.8, 10.4), (-9.6, 12.8), (-6.6, 16.2), (-4.8, 19.2), (-2.2, 21), (1.4, 21), (4.8, 18), (6.6, 13.4), (7.2, 7), (7, 0)]
    mane = [(-1, 21.8), (2.6, 22.6), (3.8, 20.6), (6.4, 20), (6.8, 17.4), (9, 16), (8.6, 13.4), (10, 11.4), (8.8, 9), (9.6, 6), (8.2, 3), (6, 1), (5.4, 11), (3.6, 16.4), (.6, 19.8)]
    g.plate(at_(head_), .074, steel, m, o, .016); g.plate(at_(mane), .092, red, m, o, .006)
    for s in (-1, 1):
        g.sweep([o + V(s * .024, 20 * k, -.010), o + V(s * .030, 23 * k, -.006), o + V(s * .026, 26.4 * k, .004)], SQUARE(.5), [(.026, .020), (.024, .016), (.004, .003)], steel, side=(1, 0, 0))
        g.ball(o + V(s * .037, 15.4 * k, 3.6 * k), (.007, .012, .014), 'black', n=12); g.ball(o + V(s * .037, 9.8 * k, 9 * k), (.005, .007, .009), 'black', n=10); g.sweep([o + V(s * .0365, 7.8 * k, 8.8 * k), o + V(s * .0375, 8.6 * k, 6 * k)], SQUARE(.3), (.005, .004), 'black', side=UP)
    return g
def hat_wig(b):
    """horsehair, full bottomed: rows of curls, and as long as the sentence"""
    g, h, y, r = head(b); white, shade = 'plain#EFEADB', 'plain#CFC8B4'; y0 = y + r * 2.9; J = b.joints; full = lambda t, a: .024 + .010 * math.sin(t * 3)
    ahead = lambda a: max(0, math.cos(math.radians(a))); d = Dome(h, y0, h.top + .026, lambda t, a: .018 - .006 * ahead(a), lambda a: -.085 * max(0, -math.cos(math.radians(a)) + .25) / 1.25, 2.5); d.shell(g, shade, 26, (0, .3, .55, .78, .94))
    def curl(p, axis, long, fat, tint=1.0):
        """one roll of hair, hollow at its ends"""
        R, L = fat / 2, long / 2; g.lathe([(0, -L + .008), (R * .75, -L), (R, -L + R * .5), (R, L - R * .5), (R * .75, L), (0, L - .008)], p, unit(np.asarray(axis, float)), 7, white, tint=tint)
    for i, (t, n) in enumerate(((.05, 15), (.32, 14), (.56, 12), (.76, 9), (.92, 5))):                                  # round the head, row over row
        for j in range(n): a = 360 * (j + .5 * (i % 2)) / n; q = d.at(t, a + 3) - d.at(t, a - 3); long = np.linalg.norm(d.at(t, a + 180 / n) - d.at(t, a - 180 / n)); curl(d.at(t, a) + d.out(t, a) * .004, q, long * 1.04, .040 - .002 * i - .006 * ahead(a), 1 - .07 * ((i + j) % 2))
    for s in (-1, 1):                                                                                                   # the long sides
        for i in range(7):
            u = i / 6; p = V(s * (h.x + .020 + .022 * u), y0 - .012 - .200 * u, h.z + .036 + .010 * u); k = min(1, max(0, (u - .45) / .55)) * .35; g.hang(on('Head', 1 - k) + on('Neck', k)); curl(p, V(.18 * s, 0, 1), .094 - .006 * u, .044, 1 - .06 * (i % 2))
    g.hang('Head'); back = V(0, 0, h.z - h.d - .034); yb = y - .075; rows = [[V(math.sin(a) * (h.x + .016), yy, h.z + math.cos(a) * (h.d + gr)) for a in np.radians(np.linspace(74, 286, 15))] for yy, gr in ((yb - .020, .010), (yb + .020, .020), (y0 - .060, .026))]; shell(g, rows, shade, .006, closed=False)
    for i in range(2):                                                                                                  # two rows more at the nape
        for a in np.linspace(108, 252, 7): p = V(math.sin(math.radians(a)) * (h.x + .022), yb + .024 - .036 * i, h.z + math.cos(math.radians(a)) * (h.d + .020)); curl(p, V(math.cos(math.radians(a)), 0, -math.sin(math.radians(a))), .044, .038, 1 - .07 * (i % 2))
    for s in (-1, 1):                                                                                                   # and two tails, tied
        g.hang(on('Head', .7) + on('Neck', .3)); q = curve([V(s * .022, yb - .012, back[2] + .002), V(s * .026, yb - .050, back[2] - .010), V(s * .030, yb - .100, back[2] - .012)], 4); g.sweep(q, ROUND(9), [.026, .024, .022, .028], white, side=None); g.lathe([(0, -.014), (.017, -.011), (.020, 0), (.016, .011), (0, .014)], q[-1], (1, 0, 0), 10, white); g.sweep([q[4] - UP * .005, q[4] + UP * .005], ROUND(10), .029, 'black', side=(1, 0, 0))
    return g

WORN = {f.__name__: f for f in (hat_halo, hat_hivis, hat_horns, hat_knight, hat_nest, hat_peg, hat_shower, hat_skull, hat_timothy, hat_understudy, hat_wig)}
if __name__ == '__main__':
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else [*WORN]
    for m in ('metal', 'leather', 'wood', 'cloth', 'plain', 'bark', 'stone'): paint.pictures(m)
    for w in 'mf':
        b = Body(**WHO[w]); b.who, b.man = w, w == 'm'
        for n in only: print(w, n, WORN[n](b).save(f'{to}/gear/{n}/rider_{w}.glb'), flush=True)
