"""Sixteen flags for the pole behind the saddle: python3 looks_flags.py OUT [names, by commas]
Same command line and same place on the bike as flag_painting in trophies.py. Nothing here moves by itself, so cloth is shaped as it hangs in the wind of the ride: back, and out to the left, where it is seen
from behind as well as from the side and leaves the rider's hat and cape in view. Boards and signs face whoever rides behind. What is printed (a newspaper, faces, a card) is drawn here too, as a picture."""
from PIL import Image, ImageDraw, ImageFont
from kit import *

A, E = V(-.058, .780, -.255), V(-.165, 1.62, -.470); ALONG = unit(E - A); LONG = np.linalg.norm(E - A); UP = V(0, 1, 0)
at = lambda t: A + ALONG * t                                                            # a place on the pole, metres from its foot
def flown(deg): d = V(-math.sin(math.radians(deg)), 0, -math.cos(math.radians(deg))); return d, UP, np.cross(d, UP)     # where the wind carries cloth: out, up, across
def signed(yaw=16): y = ALONG; z = turn(UP, yaw) @ V(0, 0, 1); z = unit(z - y * (z @ y)); return np.stack([np.cross(y, z), y, z], 1)  # columns: right, up and away for whoever rides behind

# ---- printed pictures

def printed(name, wide, high, draw, kind='cloth', rough=.9, grain=.5):
    """a picture of its own, drawn with PIL, with the weave of the painted cloth in it; stored with sides that are powers of two, which the engine asks for"""
    if name in paint._made: return name
    im = Image.new('RGB', (wide * 2, high * 2)); draw(ImageDraw.Draw(im), im); wide, high = (2 ** round(math.log2(k)) for k in (wide, high)); im = np.asarray(im.resize((wide, high), Image.LANCZOS), float) / 255; w = np.asarray(Image.open(paint.pictures('cloth')[0]).convert('L').resize((wide, high)), float) / 255
    paint._made[name] = (paint.file('flags_' + name, im * (1 + grain * (w - w.mean()))[..., None]), None); paint.KINDS[name] = (name, (1., 1., 1.), kind, rough, 0); paint.TILE[name] = 1.0; return name
def words(d, xy, text, size, fill, bold=0, anchor='mm'): d.text(xy, text, fill, ImageFont.load_default(size), anchor=anchor, stroke_width=bold, stroke_fill=fill)

# ---- cloth

def spread(f, nu, nv, closed=False):
    U, W = np.meshgrid(np.linspace(0, 1, nu + 1), np.linspace(0, 1, nv + 1), indexing='ij'); P = np.array([[f(u, v) for v in W[0]] for u in U[:, 0]]); du = np.gradient(P, axis=0)
    if closed: du[0] = du[-1] = P[1] - P[-2]
    N = np.cross(du, np.gradient(P, axis=1)); return U, W, P, N / np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-12)
def sheet(g, f, nu, nv, mat, thick=.007, size=None, closed=False, back=None, both=True):
    """Cloth with two sides and an edge: f(u, v) is a place, u out from the pole, v down. mat: a name, or a function of the square's row and column. size: metres (u, v) for a tiling cloth; without it a picture is
    laid over all of it, to be read from both sides (both=False: it shows through, mirrored). closed: u goes round; f then turns so that u x v points outwards."""
    U, W, P, N = spread(f, nu, nv, closed); w = nv + 1; i, j = [q.ravel() for q in np.meshgrid(np.arange(nu), np.arange(nv), indexing='ij')]; a = i * w + j; T = np.stack([np.stack([a, a + w, a + w + 1], 1), np.stack([a, a + w + 1, a + 1], 1)], 1)
    for s, m in ((1, mat), (-1, back or mat)):
        uv = np.stack([U * size[0], W * size[1]], -1) if size else np.stack([np.clip(U if s > 0 or not both else 1 - U, .003, .997), np.clip(1 - W, .003, .997)], -1); q = (P + N * s * thick / 2).reshape(-1, 3); names = [m(x, y) if callable(m) else m for x, y in zip(i, j)]
        for n in dict.fromkeys(names): g.add(q, uv.reshape(-1, 2), T[[k for k, o in enumerate(names) if o == n]].reshape(-1, 3), n, flip=s < 0); g.g -= 1
        g.g += 1
    I = np.arange((nu + 1) * w).reshape(nu + 1, w); rims = [I[:, 0], I[::-1, -1]] if closed else [np.concatenate([I[:-1, 0], I[-1, :-1], I[:0:-1, -1], I[0, :0:-1], I[:1, 0]])]; F, B = (P + N * thick / 2).reshape(-1, 3), (P - N * thick / 2).reshape(-1, 3); m = mat if isinstance(mat, str) else mat(0, nv - 1)
    for r in rims:
        if np.ptp(F[r], axis=0).max() < 1e-4: continue                                       # closed at a point
        n = len(r); u = U.ravel()[r], W.ravel()[r]; uv = np.stack([np.clip(u[0], .003, .997) * (size[0] if size else 1), np.clip(1 - u[1], .003, .997) * (size[1] if size else 1)], 1); k = np.arange(n - 1); g.add(np.concatenate([B[r], F[r]]), np.concatenate([uv, uv]), np.concatenate([np.stack([k, k + 1, k + n + 1], 1), np.stack([k, k + n + 1, k + n], 1)]), m)
    return g
def on_cloth(f, u, v, lift, s=1, e=1e-3): p = f(u, v); n = unit(np.cross(f(u + e, v) - f(u - e, v), f(u, v + e) - f(u, v - e))); return p + n * lift * s
def patch(g, f, c, r, mat, shape=None, lift=.0045, s=1, n=16, size=.1):
    """something sewn on: an outline round c in the cloth's own u and v, r wide, seen on side s; its rim goes down into the cloth"""
    q = np.array(shape if shape is not None else ROUND(n), float); k = max(1, round(20 / len(q))); q = np.concatenate([a + (b - a) * np.arange(k)[:, None] / k for a, b in zip(q, np.roll(q, -1, 0))]); n = len(q); K = ((.35, lift + .001), (.68, lift + .001), (.93, lift), (1, 0)); P = [on_cloth(f, *c, lift + .001, s)] + [on_cloth(f, c[0] + x * r[0] * k, c[1] + y * r[1] * k, h, s) for k, h in K for x, y in q]
    T = [(0, 1 + j, 1 + (j + 1) % n) for j in range(n)] + [t for k in range(len(K) - 1) for j in range(n) for a, b in [(1 + k * n + j, 1 + k * n + (j + 1) % n)] for t in ((a, a + n, b + n), (a, b + n, b))]; area = np.sum(q[:, 0] * np.roll(q[:, 1], -1) - q[:, 1] * np.roll(q[:, 0], -1)); uv = np.concatenate([[(0, 0)]] + [q * k * size for k, _ in K]); return g.add(P, uv, T, mat, flip=(area < 0) != (s < 0))
def stitch(g, f, way, wide, mat, lift=.0045, s=1): return g.sweep([on_cloth(f, u, v, lift, s) for u, v in way], SQUARE(.3), (wide, .004), mat, side=None)
def hose(way, sizes, side=(1, 0, 0), wave=0.0, folds=5):
    """a sleeve round a line: f(u round, v along) for sheet and patch"""
    way = np.array(way, float); s = np.array(sizes, float); n = len(way); k = np.linspace(0, len(s) - 1, n); s = np.stack([np.interp(k, np.arange(len(s)), s[:, i]) for i in (0, 1)], 1) / 2; d = np.gradient(way, axis=0); t = np.linspace(0, 1, n); lerp = lambda a, v: np.array([np.interp(v, t, a[:, i]) for i in range(a.shape[1])])
    def f(u, v): v = min(max(v, 0), 1); z = unit(lerp(d, v)); x = np.array(side, float); x = unit(x - z * (x @ z)); y = np.cross(z, x); a = u * 2 * math.pi; w = lerp(s, v) * (1 + wave * math.sin(folds * a + 5 * v)); return lerp(way, v) + x * math.cos(a) * w[0] + y * math.sin(a) * w[1]
    return f

# ---- what every one of them has

def pole(g, top=LONG, mat='light_wood', knob='gold', thick=.022):
    g.tube(A, at(top), thick, mat, thick * .82, n=9); [g.box((.050, .016, .024), at(t) + V(.018, 0, 0), 'steel', bevel=.003) for t in (.012, .050)]
    if knob: g.lathe([(0, -.012), (.013, -.010), (.015, -.004), (.009, 0), (.016, .010), (.018, .019), (.012, .031), (0, .036)], at(top), ALONG, 12, knob)
    return g
def ties(g, ts, mat='rope', r=.034):
    for t in ts: g.sweep([at(t - .007), at(t + .007)], ROUND(10), r, mat)
def flag(top, high, long, deg, amp, waves=1.1, sag=.05, lean=.9):
    """the usual way of a flag: fast to the pole, looser the further out"""
    d, y, n = flown(deg); return lambda u, v: at(top - high * v) + d * long * u + n * amp * min(1.2, max(u, 0) ** .8) * math.sin(2 * math.pi * waves * u + lean * v) + y * (-sag * u * u + .012 * u * math.sin(5 * u + 3 * v))
def twice(g, c, m, build):
    """the same thing on both sides of a board: drawn once, x to the right, y up, -z towards whoever looks"""
    q = Shape(); build(q); g.put(q, m, c); g.put(q, m @ np.diag([-1., 1, -1]), c)
def frame_(g, c, m, w, h, wide, deep, mat, corner=None):
    for s in (-1, 1):
        g.box((2 * w + wide, wide, deep), c + m @ V(0, s * h, 0), mat, m, .006); g.box((wide, 2 * h - wide * .9, deep), c + m @ V(s * w, 0, 0), mat, m, .006)
        if corner: [g.ball(c + m @ V(s * w, q * h, 0), (wide * .62, wide * .62, deep * .72), corner, n=10) for q in (-1, 1)]
HEART = [(math.sin(a) ** 3, -(13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a)) / 16) for a in np.arange(18) * math.pi / 9]

# ---- the sixteen

def flag_white():
    """a bedraggled one: whoever gives up has given up before"""
    g = pole(Shape(), mat='wood', knob=None); g.ball(at(LONG), .017, 'wood', n=8, rough=.1); d, y, n = flown(48); base = flag(LONG - .03, .30, .46, 48, .050, 1.15, .06)
    f = lambda u, v: base(u - u ** 9 * (.050 * max(0, math.sin(v * 23)) + .025 * math.sin(v * 9)), v); sheet(g, f, 26, 18, 'cloth#FBF8F0', size=(.46, .30))
    for s in (-1, 1):
        for c, r, m in (((.66, .30), (.11, .15), 'cloth#CFC6B0'), ((.30, .74), (.09, .13), 'cloth#B9C2C6')): patch(g, f, c, r, m, SQUARE(.12), s=s); [stitch(g, f, [(c[0] + x * r[0], c[1] + z * r[1] - .035), (c[0] + x * r[0], c[1] + z * r[1] + .035)], .006, 'ink', .006, s) for z in (-1, 1) for x in (-.55, 0, .55)]
    ties(g, (LONG - .045, LONG - .175, LONG - .31)); [g.sweep(curve([at(t) + n * .012, at(t) - d * .02 + n * .03 - y * .02, at(t) + d * .03 + n * .045 - y * .06], 4), ROUND(6), .008, 'rope', side=None) for t in (LONG - .045, LONG - .31)]; return g

def line_(g, w, c, m, mat='light_wood', r=.017): g.tube(c - m[:, 0] * w, c + m[:, 0] * w, r, mat, n=9); [g.ball(c + m[:, 0] * s * w, r * .8, 'gold', n=8) for s in (-1, 1)]; g.sweep([c - m[:, 1] * .02, c + m[:, 1] * .02], ROUND(10), .034, 'rope')

def flag_pants():
    """boxer shorts with hearts, pegged to a crossbar and full of wind"""
    g = pole(Shape(), LONG - .02); m = signed(22); c = at(LONG - .045); line_(g, .185, c, m); X, y = m[:, 0], UP; back = unit(V(-.35, 0, -1)); w = .325; cloth = 'cloth#F1ECE2'
    waist = c - y * .040 + back * .055; crotch = waist - y * .150 + back * .070
    f = hose([waist, waist - y * .03 + back * .006, waist - y * .09 + back * .034, crotch + y * .010, crotch - y * .012 + back * .008], [(w * .93, .115), (w * .94, .120), (w * 1.06, .175), (w * 1.08, .190), (w * .98, .150)], X, .018, 9); sheet(g, f, 26, 8, cloth, size=(.8, .2), closed=True)
    band = hose([waist + y * .008, waist - y * .026 + back * .004], [(w * .955, .124)] * 2, X, .012, 18); sheet(g, band, 36, 2, 'cloth#C23348', .011, (.9, .04), True); hearts = [(f, (a, v)) for a, v in ((.05, .42), (.19, .55), (.31, .34), (.44, .55), (.57, .38), (.69, .60), (.81, .36), (.93, .62))]
    for s in (-1, 1):
        o = crotch + X * s * w * .265 + y * .045 - back * .010; leg = hose([o, o - y * .06 + back * .030 + X * s * .004, o - y * .13 + back * .080 + X * s * .012, o - y * .185 + back * .135 + X * s * .020], [(.150, .110), (.176, .160), (.190, .172), (.205, .180)], X, .03, 7); sheet(g, leg, 26, 7, lambda i, j: 'cloth#C23348' if j == 6 else cloth, size=(.5, .25), closed=True); hearts += [(leg, (a, v)) for a, v in ((.08, .62), (.30, .52), (.56, .66), (.80, .50))]
        g.box((.016, .060, .022), c + X * s * .125 - y * .016 + back * .006, 'light_wood', m, .004); g.box((.020, .008, .026), c + X * s * .125 - y * .010 + back * .006, 'steel', m, .002)
        g.sweep([on_cloth(band, .75 + s * .10, .2, .004), c + X * s * .125 - y * .034 + back * .006], SQUARE(.3), (.022, .010), 'cloth#C23348', side=X); g.sweep([on_cloth(band, .25 - s * .10, .2, .004), c + X * s * .125 - y * .034 + back * .006], SQUARE(.3), (.022, .010), 'cloth#C23348', side=X)
    for h, q in hearts: along = np.linalg.norm(h(q[0], q[1] + .01) - h(q[0], q[1] - .01)) / .02; round_ = np.linalg.norm(h(q[0] + .01, q[1]) - h(q[0] - .01, q[1])) / .02; patch(g, h, q, (.031 / round_, .031 / along), 'cloth#D02038', HEART)
    return g

def flag_finish():
    """the whole line, posts and all, taken along: whoever is behind you is always just short of it"""
    def draw(d, im):
        W, H = im.size; d.rectangle((0, 0, W, H), '#F4F0E6'); k = W / 12
        for i in range(12):
            for j in range(2): (i + j) % 2 and d.rectangle((i * k, j * H * .17, (i + 1) * k, (j + 1) * H * .17), '#17171A'); (i + j) % 2 and d.rectangle((i * k, H - (2 - j) * H * .17, (i + 1) * k, H - (1 - j) * H * .17), '#17171A')
        words(d, (W / 2, H * .5), 'FINISH', int(H * .36), '#B51E1E', int(H * .018))
    p = printed('finish', 512, 192, draw); g = Shape(); m = signed(0); w = .265; [g.box((.050, .016, .024), at(t) + V(.018, 0, 0), 'steel', bevel=.003) for t in (.012, .050)]; low = at(.46); g.tube(A, low, .024, 'steel', n=9); X, Y, Z = m.T; g.tube(low - X * (w + .010), low + X * (w + .010), .022, 'steel', n=9); g.sweep([low - Y * .022, low + Y * .016], ROUND(10), .040, 'black')
    top = .415; b0, b1 = low + Y * (top - .02), low + Y * (top - .205)
    for s in (-1, 1):
        q = low + X * s * w; n = 7; [g.sweep([q + Y * (-.02 + (top + .02) * i / n), q + Y * (-.02 + (top + .02) * (i + 1) / n)], ROUND(12), .030, 'cloth#EFE9DC' if i % 2 else 'cloth#C1272B') for i in range(n)]; g.sweep([q - Y * .032, q + Y * .010], ROUND(12), .038, 'black'); g.lathe([(0, -.004), (.019, -.002), (.019, .006), (.012, .010), (.024, .024), (.026, .036), (.018, .052), (0, .058)], q + Y * top, Y, 14, 'gold')
        for e in (b0, b1): [g.sweep([e + X * s * w + Y * o, e + X * s * w + Y * (o + .010)], ROUND(10), .038, 'rope') for o in (-.005,)]
    f = lambda u, v: b0 + (b1 - b0) * v + X * (2 * u - 1) * (w - .012) - Z * (.075 * math.sin(math.pi * u) ** .8 * (.35 + .65 * v) + .012 * math.sin(u * 15) * v) - Y * .014 * math.sin(math.pi * u) * (1 - v)
    return sheet(g, f, 28, 8, p)

def flag_ghost():
    """a bedsheet over the end of the pole; it looks back at whoever follows"""
    top = LONG - .02; g = pole(Shape(), top, knob=None); c = at(top) + UP * .045; back = unit(V(-.42, 0, -1)); prof = np.array([(0, 0), (.052, .008), (.088, .036), (.106, .080), (.108, .125), (.116, .165), (.142, .215), (.166, .280), (.186, .345), (.204, .410), (.218, .465)]); t = np.linspace(0, 1, len(prof)); side = np.cross(back, UP)
    def f(u, v):
        v = min(max(v, 0), 1); r, h = np.interp(v, t, prof[:, 0]), np.interp(v, t, prof[:, 1]); a = u * 2 * math.pi; loose = max(0, v - .38) / .62; r *= 1 + (.13 * math.sin(7 * a + 1.0) + .05 * math.sin(4 * a)) * loose ** 1.1; o = side * math.sin(a) + back * math.cos(a); arm = sum(math.exp(-((abs(math.remainder(a - s * 1.25, 2 * math.pi)) / .34) ** 2 + ((v - .53) / .10) ** 2)) for s in (-1, 1))
        return c - UP * (h - .055 * arm + .026 * math.sin(5 * a) * loose ** 2) + o * (r + .085 * arm) + back * .235 * loose ** 1.5 + side * .02 * math.sin(6 * v) * loose
    g.ball(at(top) - UP * .035, (.092, .070, .092), 'rope', n=12); hem = ('cloth#F6FAFC', 'cloth#7FA6C9'); sheet(g, f, 56, 22, lambda i, j: hem[j in (19,)], size=(1.2, .6), closed=True, thick=.006, back='cloth#C3CFD8')
    e = lambda u, v, a, b: patch(g, f, (u, v), (a / (2 * math.pi * .106), b / .5), 'black', lift=.016); e(-.062, .275, .020, .032); e(.062, .275, .020, .032); e(0, .395, .017, .026)
    p = (.10, .72); r = (.045, .055); patch(g, f, p, r, 'cloth#5C86B0', SQUARE(.1), lift=.012); [stitch(g, f, [(p[0] - s * .022, p[1] - .028), (p[0] + s * .022, p[1] + .028)], .007, 'cloth#F4F4EE', .0155) for s in (-1, 1)]; return g

def flag_lantern():
    """the red lantern of the last: hung from a crook, blown back"""
    paint.KINDS['redlight'] = ('plain', (.80, .05, .04), 'plain', .5, 0, (.90, .05, .03), 1.5)
    top = LONG - .10; g = pole(Shape(), top, 'black', None, .024); d, y, n = flown(40); r = [at(top) - ALONG * .01, at(top + .06), at(top + .115) + d * .03, at(top + .135) + d * .085, at(top + .105) + d * .140, at(top + .062) + d * .150, at(top + .052) + d * .125]; g.sweep(curve(r, 5), ROUND(8), [.021] * 5 + [.013], 'black', side=None); g.sweep([at(top - .02), at(top + .012)], ROUND(10), .032, 'brass'); hook = at(top + .098) + d * .143 - y * .032
    q = Shape(); k = 1.0; q.sweep([V(math.cos(a) * .042, -.052 + math.sin(a) * .046, 0) for a in np.linspace(-.35, math.pi + .35, 15)], ROUND(7), .010, 'black', side=(0, 0, 1)); y0, y1 = -.128, -.300; hexa = ROUND(6) @ np.array([[math.cos(.5236), .5], [-.5, math.cos(.5236)]])
    q.sweep([V(0, h, 0) for h in (-.056, -.066, -.070, -.098, -.126, -.130, y0 - .008)], hexa, [.030, .060, .074, .110, .190, .200, .196], 'black', side=(1, 0, 0)); q.sweep([V(0, h, 0) for h in (y1 + .010, y1 - .004, y1 - .008, y1 - .026, y1 - .034)], hexa, [.186, .206, .212, .212, .190], 'black', side=(1, 0, 0)); q.sweep([V(0, y0, 0), V(0, y1, 0)], hexa, .160, 'redlight', side=(1, 0, 0))
    for a in np.arange(6) * math.pi / 3:
        o = V(math.cos(a), 0, math.sin(a)); w = V(-o[2], 0, o[0]); b = V(math.cos(a + .5236), 0, math.sin(a + .5236)); q.tube(b * .086 + UP * (y0 + .004), b * .086 + UP * (y1 - .004), .014, 'black', n=6); c = o * .0695 + UP * (y1 + .064); M = np.stack([w, UP, np.cross(w, UP)], 1); [q.plate([(x * s, z * s - .012 * (1 - s)) for x, z in ((0, -.040), (.020, -.026), (.023, -.004), (.011, .022), (.002, .058), (-.010, .024), (-.022, .002), (-.019, -.026))], .010 + .004 * i, mt, M, c, .002) for i, (s, mt) in enumerate(((1, 'fire'), (.55, 'fire_core')))]
    # the tag says which one this is
    q.box((.120, .058, .010), (0, y1 - .074, 0), 'light_wood', bevel=.003); [q.tube((s * .042, y1 - .030, 0), (s * .042, y1 - .052, 0), .006, 'steel', n=5) for s in (-1, 1)]
    def draw(D, im): D.rectangle((0, 0, *im.size), '#D9B98A'); words(D, (im.size[0] / 2, im.size[1] * .52), 'LAST', int(im.size[1] * .74), '#3A1512', 5)
    p = printed('last', 256, 116, draw, 'plain'); face(q, p, .112, .050, V(0, y1 - .074, -.0062)); face(q, p, .112, .050, V(0, y1 - .074, .0062), np.diag([-1., 1, -1]))
    m = turn(UP, 14); return g.put(q, turn((n), -20) @ m, hook, 1.02)
def face(g, mat, w, h, c, m=None):
    """a printed card laid on something flat: looked at from -z"""
    m = np.eye(3) if m is None else m; P = [(-w / 2, -h / 2, 0), (w / 2, -h / 2, 0), (w / 2, h / 2, 0), (-w / 2, h / 2, 0)]; return g.add(np.array(P) @ m.T + c, [(.003, .003), (.997, .003), (.997, .997), (.003, .997)], [(0, 2, 1), (0, 3, 2)], mat)

def flag_mop():
    """the pole is the mop. Something in it is looking at you"""
    top = LONG - .05; g = pole(Shape(), top, knob=None, thick=.026); d, y, n = flown(38); rng = np.random.default_rng(4); c = at(top); g.lathe([(.013, -.060), (.022, -.056), (.026, -.030), (.040, -.004), (.044, .020), (.036, .030), (0, .032)], c, ALONG, 14, 'cloth#2F6FA8'); g.sweep([c - ALONG * .034, c - ALONG * .022], ROUND(12), .060, 'steel')
    for k in range(27):
        a = k * 2.399; r = .014 + .020 * ((k * .618) % 1); o = unit(V(math.cos(a), 0, math.sin(a))); L = rng.uniform(.30, .44); w = rng.uniform(-1, 1); lift = rng.uniform(.020, .075); s = c + o * r + ALONG * .022
        out = [s, s + ALONG * lift * .8 + o * .030 + d * .015, s + d * .075 + o * .060 + y * (lift * .75 + .010), s + d * L * .50 + o * .078 - y * .050 + n * w * .025, s + d * L * .80 + o * .085 - y * (.13 + .05 * abs(w)) + n * w * .055, s + d * L * .98 + o * .080 - y * (.215 + .07 * abs(w)) + n * w * .035]
        g.sweep(curve(out, 3), ROUND(5), [.024, .028, .030, .031, .029, .021], ('cloth#E6E0CF', 'cloth#CFC8B4', 'cloth#B7B09C', 'cloth#DCD5C2')[k % 4], side=None)
    look = unit(V(-.05, .12, -1)); e = c + d * .150 + look * .108 + y * .006; g.ball(e, .034, 'plain#F3F0E6', n=14); g.lathe([(0, .0025), (.010, .0015), (.0175, -.003), (.018, -.008)][::-1], e + look * .032, look, 14, 'cloth#3F8B4A'); g.lathe([(.0095, -.002), (.008, .003), (0, .004)], e + look * .034, look, 12, 'black')
    b0, b1 = c + d * .20 + n * .05 - y * .030, c + d * .31 + n * .04 + y * .100; g.tube(b0, b1, .020, 'bone', n=8); q = unit(np.cross(b1 - b0, look)); [g.ball(p + q * s * .012, .017, 'bone', n=8) for p in (b0, b1) for s in (-1, 1)]; return g

def flag_pen():
    """the bank's pen; its chain came along, with what it was screwed to"""
    top = LONG - .10; g = pole(Shape(), top, knob=None); m = signed(10) @ turn((0, 0, 1), 42); c = at(top) + m[:, 1] * .015; Y = m[:, 1]; blue = 'plain#2546C8'; hexa = ROUND(6)
    g.sweep([c + Y * h for h in (-.150, -.148, .172, .176)], hexa, [.050, .056, .056, .050], blue, side=m[:, 0]); g.lathe([(.006, -.080), (.010, -.076), (.024, -.030), (.029, -.022), (.029, -.006), (.027, 0)], c - Y * .148, Y, 14, 'steel'); g.lathe([(0, -.016), (.0055, -.012), (.007, .004)], c - Y * .226, Y, 10, 'gold'); g.sweep([c + Y * h for h in (.168, .172, .204, .216)], ROUND(14), [.058, .064, .062, .046], 'steel'); g.sweep([c + Y * .214, c + Y * .236], ROUND(10), .030, 'plain#182C86'); [g.sweep([c + Y * h, c + Y * (h + .014)], ROUND(14), .063, 'gold') for h in (-.110,)]
    clip = -m[:, 2] * .030; g.sweep(curve([c + Y * .190 + clip, c + Y * .184 + clip * 1.55, c + Y * .120 + clip * 1.40, c + Y * .060 + clip * 1.25], 4), SQUARE(.3), (.018, .007), 'steel', side=m[:, 0]); g.ball(c + Y * .056 + clip * 1.25, .010, 'steel', n=8)
    g.sweep([at(top - .035), at(top - .005)], ROUND(10), .040, 'dark_leather'); [g.sweep([c + Y * (o - .010), c + Y * (o + .010)], ROUND(12), .068, 'dark_leather') for o in (-.030, .030)]
    d, y, n = flown(34); s = c + Y * .245; way = curve([s, s + d * .06 + y * .005, s + d * .15 - y * .060, s + d * .235 - y * .150, s + d * .30 - y * .215], 12); g.sweep([s - Y * .012 + m[:, 0] * math.cos(a) * .012 + Y * math.sin(a) * .012 for a in np.arange(10) * math.pi / 5], ROUND(6), .006, 'steel', side=None, closed=True)
    step = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(way, axis=0), axis=1))]); [g.ball([np.interp(t, step, way[:, i]) for i in range(3)], .0125, 'steel', n=6, tint=1.15) for t in np.arange(.008, step[-1], .0225)]; g.sweep(way[::3], ROUND(5), .006, 'steel', side=None)
    def draw(D, im): W, H = im.size; D.rectangle((0, 0, W, H), '#D9A93A'); D.rectangle((10, 10, W - 10, H - 10), outline='#7A5514', width=8); words(D, (W / 2, H * .5), 'BANK', int(H * .52), '#3B2708', 5)
    p = printed('bank', 256, 160, draw, 'metal', .4, .3); M = signed(14) @ turn((0, 0, 1), -14) @ turn((1, 0, 0), 24); e = way[-1] + M @ V(0, -.050, 0); g.box((.150, .094, .014), e, 'gilt#C99A2E', M, .004); g.box((.128, .074, .026), e + M @ V(.004, -.002, .018), 'wood', M, .006); [face(g, p, .138, .082, e + M @ V(0, 0, -.0075), M), g.lathe([(0, 0), (.020, 0), (.020, .006), (.012, .014), (0, .015)], e + M @ V(0, .046, 0), M[:, 1], 10, 'brass')]
    for s_ in (-1, 1): g.tube(e + M @ V(s_ * .055, -.030, .020), e + M @ V(s_ * .060, -.036, .064), .010, 'steel', .003, n=6)
    return g

def flag_potato():
    """a share of the potato, framed: the ring shows which bit of the skin is yours"""
    g = pole(Shape(), LONG - .24, knob=None); m = signed(20); c = at(LONG - .115); w, h = .165, .140; g.box((2 * w, 2 * h, .014), c, 'dark_wood', m, .003); frame_(g, c, m, w, h, .040, .038, 'wood', 'gilt#C99A2E')
    def draw(D, im): W, H = im.size; D.rectangle((0, 0, W, H), '#E3B94C'); words(D, (W / 2, H * .5), '1 SHARE', int(H * .70), '#3B2708', 4)
    p = printed('share', 320, 80, draw, 'metal', .4, .3)
    def side(q):
        q.box((2 * w - .035, 2 * h - .035, .004), (0, 0, -.008), 'cloth#1F5A45', bevel=.001); r = turn((0, 0, 1), -14); o = V(0, .020, -.018); q.ball(o, (.098, .068, .030), 'plain#C99B56', n=18, m=r, rough=.05, seed=3)
        for x, y, s in ((-.045, .020, 1), (.020, .036, .8), (.048, -.012, 1.1), (-.012, -.030, .9), (-.068, -.012, .8)): z = math.sqrt(max(0, 1 - (x / .098) ** 2 - (y / .068) ** 2)) * .030; q.ball(o + r @ V(x, y, -z), (.0085 * s, .005 * s, .003), 'plain#6E4A22', n=8, m=r)
        z = lambda x, y: -math.sqrt(max(0, 1 - (x / .098) ** 2 - (y / .068) ** 2)) * .030 - .003; ring = [(.030 + math.cos(a) * .024, .012 + math.sin(a) * .020) for a in np.arange(16) * math.pi / 8]; q.sweep([o + r @ V(x, y, z(x, y)) for x, y in ring], ROUND(6), .007, 'cloth#C4201F', side=(0, 0, 1), closed=True)
        q.box((.150, .040, .008), (0, -.092, -.014), 'gilt#C99A2E', bevel=.003); face(q, p, .142, .033, V(0, -.092, -.0185)); [q.rivet((s * .083, -.092, -.010), (0, 0, -1), .005, 'brass') for s in (-1, 1)]
    twice(g, c, m, side); return g

def flag_sandwich():
    """found at the bottom of a jersey pocket and dated: on a stick, with its museum card"""
    g = pole(Shape(), LONG - .02, knob=None, thick=.018); tip = at(LONG - .02); g.ball(tip + ALONG * .012, (.026, .022, .026), 'plain#7F8F35', n=12); g.ball(tip + ALONG * .032, .008, 'plain#C4301F', n=8)
    m = turn(UP, 16) @ turn((1, 0, 0), -32) @ turn((0, 0, 1), 4); c = at(LONG - .135) + V(0, 0, -.012); w, k = .185, .180                                 # x along the cut, y up through the layers, z from the cut (-) to the corner (+)
    out = [(-w, -k * .40), (w * .50, -k * .40)] + [(w * .53 + .004 * i, -k * .40 + .024 * i + (.012 if i % 2 else 0)) for i in range(1, 4)] + [(w * .70, -k * .02), (.030, k * .56), (0, k * .62), (-.030, k * .56)]
    M = m @ np.array([[1., 0, 0], [0, 0, 1], [0, -1, 0]]); lay = lambda o, y, t, mat, bulge=0, b=.003: g.plate([(x, -z) for x, z in o], t, mat, M, c + m @ V(0, y, 0), b, bulge=bulge); grow = lambda s, o=out: [(x * s, z * s) for x, z in o]
    crumb = 'cloth#DCCB9C'
    for y in (-.046, .050): lay(out, y, .040, crumb, 0, .005)
    for y in (-.046, .050):                                                               # crusts along the two short sides
        for way in ([(-w - .002, -k * .40), (-w * .52, k * .151), (-.030, k * .57), (0, k * .635), (.030, k * .57), (w * .70, -k * .02)],): g.sweep([c + m @ V(x, y, z) for x, z in way], SQUARE(.3), (.044, .020), 'cloth#7A4A22', side=m[:, 1])
    lay(grow(1.02), -.018, .014, 'plain#7C3B22'); lay(grow(1.03), -.003, .013, 'plain#D9A52C'); lay(grow(1.01), .010, .010, 'plain#A95A4E')
    ed = [(-w, -k * .40), (-w * .5, -k * .42), (0, -k * .40), (w * .50, -k * .40), (w * .66, -k * .05), (.02, k * .60), (0, k * .64), (-.02, k * .60), (-w * .55, k * .06)]; ring = curve([(x, z, 0) for x, z in ed + ed[:1]], 5)[:-1]; R = [c + m @ V(x * 1.03, .022 + .0085 * math.sin(i * 1.9), z * 1.03) for i, (x, z, _) in enumerate(ring)]; g.sweep(R, SQUARE(.4), (.010, .026), 'plain#6F9A35', side=m[:, 1], closed=True); lay(grow(.96), .022, .010, 'plain#6F9A35')
    for x, y, z, r in ((-.075, .0705, -.030, .026), (.030, .0705, .020, .030), (-.020, .0705, .070, .018), (.060, .0705, -.040, .017)): g.ball(c + m @ V(x, y, z), (r, .004, r * .8), 'fur#6FA38A', n=10, m=m, rough=.12, seed=int(r * 1000)); g.ball(c + m @ V(x + .003, y + .002, z), (r * .5, .005, r * .4), 'fur#C5D8C4', n=8, m=m)
    for x, y, r in ((-.110, .050, .015), (.040, -.046, .017), (-.030, -.048, .012)): g.ball(c + m @ V(x, y, -k * .40), (r, r * .8, .004), 'fur#6FA38A', n=8, m=m)
    def draw(D, im): W, H = im.size; D.rectangle((0, 0, W, H), '#F3ECD8'); D.rectangle((8, 8, W - 8, H - 8), outline='#6B4A22', width=6); words(D, (W / 2, H * .34), 'DO NOT EAT', int(H * .25), '#9E1F1B', 4); words(D, (W / 2, H * .70), '4,000 YEARS OLD', int(H * .16), '#2A211B', 2)
    p = printed('sandwich', 384, 200, draw, 'plain'); s = signed(16); q = at(LONG - .325) - s[:, 2] * .012; g.box((.200, .108, .008), q, 'light_wood', s, .002); face(g, p, .194, .102, q - s[:, 2] * .0046, s); face(g, p, .194, .102, q + s[:, 2] * .0046, s @ np.diag([-1., 1, -1])); g.sweep([at(LONG - .285), at(LONG - .268)], ROUND(10), .030, 'brass'); g.sweep([at(LONG - .405), at(LONG - .385)], ROUND(10), .030, 'brass'); return g

def straws(g, c, way, r, n, long, wide, seed, thick=.009):
    q = np.random.default_rng(seed); B = basis(way)
    for i in range(n): a, k = i * 2.399, math.sqrt((i + .5) / n); o = B[:, 0] * math.cos(a) * k + B[:, 1] * math.sin(a) * k; L = long * q.uniform(.7, 1.1); g.sweep([c + o * r, c + o * (r + wide * .4) + B[:, 2] * L * .55, c + o * (r + wide) + B[:, 2] * L - UP * .012 * k], SQUARE(.4), [thick, thick * .9, .002], ('cloth#E3BC4A', 'cloth#C99A2E', 'cloth#F0D27A')[i % 3], side=None)
def flag_scarecrow():
    """an arm of his, still waving"""
    def draw(D, im):
        W, H = im.size; D.rectangle((0, 0, W, H), '#9C2A24')
        for i in range(4): x = i * W / 4; D.rectangle((x + W * .05, 0, x + W * .13, H), '#571A20'); D.rectangle((0, x + W * .05, W, x + W * .13), '#571A20'); D.rectangle((x + W * .19, 0, x + W * .205, H), '#E0B650'); D.rectangle((0, x + W * .19, W, x + W * .205), '#E0B650')
    p = printed('plaid', 256, 256, draw, grain=.8); paint.TILE[p] = .16; g = pole(Shape(), LONG - .03, 'wood', None); d, y, n = flown(56); s = at(LONG - .16); X = n
    way = curve([s + d * .012, s + d * .09 - y * .020, s + d * .19 - y * .048, s + d * .255 - y * .020, s + d * .285 + y * .060, s + d * .310 + y * .125], 6); f = hose(way, [(.150, .165), (.140, .150), (.135, .140), (.130, .135), (.112, .115), (.074, .076)], X, .035, 6); sheet(g, f, 22, 18, p, size=(.45, .42), closed=True, back='cloth#5A1D1E')
    ring = [f(u, 0) for u in np.arange(18) / 18]; g.sweep(ring, ROUND(6), .012, 'rope', side=None, closed=True); [g.sweep([at(LONG - .16 + s_ * .070), s + d * .010 + y * s_ * .078], ROUND(6), .012, 'rope', side=None) for s_ in (-1, 1)]; ties(g, (LONG - .09, LONG - .23))
    e, w = way[-1], unit(way[-1] - way[-4]); g.sweep([e - w * .022, e - w * .008], ROUND(14), [.090, .088], 'rope'); g.sweep([e - w * .006, e + w * .030], ROUND(14), [(.074, .074), (.100, .100)], p, side=X)
    straws(g, s + d * .02, -d, .055, 16, .070, .030, 2); hand = e + w * .015; g.ball(hand + w * .022, .036, 'cloth#D8AE42', n=10, rough=.1); side = unit(np.cross(X, w))                                                                         # a hand of straw: four fingers and a thumb
    for k, (a, L) in enumerate(((-46, .100), (-17, .128), (10, .130), (37, .108), (88, .085))):
        q = turn(X, a) @ w; q = unit(q + d * .08); g.sweep([hand + q * .010, hand + q * .050, hand + q * (.050 + L * .5), hand + q * (.045 + L)], ROUND(7), [.032, .030, .027, .016], ('cloth#E3BC4A', 'cloth#D8AE42')[k % 2], side=None); straws(g, hand + q * (.020 + L), q, .005, 4, .040, .012, 10 + k, .009); g.sweep([hand + q * .054, hand + q * .064], ROUND(8), .038, 'rope')
    for c, r, m in (((.25, .30), (.10, .11), 'cloth#3E6FA0'), ((.62, .62), (.11, .10), 'cloth#D9A83C'), ((.80, .26), (.09, .10), 'cloth#5F8A48'), ((.10, .66), (.08, .08), 'cloth#3E6FA0')): patch(g, f, c, r, m, SQUARE(.12), .006); [stitch(g, f, [(c[0] + x * r[0], c[1] + z * r[1] - .022), (c[0] + x * r[0], c[1] + z * r[1] + .022)], .005, 'cloth#F2E6C4', .008) for z in (-1, 1) for x in (-.5, .3)]
    return g

def flag_silk():
    """the dear one: purple silk with a hem of gold, long and thin"""
    def draw(D, im):
        W, H = im.size; D.rectangle((0, 0, W, H), '#6C2496'); [D.polygon([(x, 0), (x + W * .035, 0), (x + W * .105, H), (x + W * .07, H)], '#7B31A8') for x in np.arange(-.1, 1, .14) * W]; e = H * .135; D.rectangle((0, 0, W, e), '#E5B23A'); D.rectangle((0, H - e, W, H), '#E5B23A'); D.rectangle((0, 0, W * .035, H), '#E5B23A'); D.rectangle((0, e, W, e * 1.25), '#A8761C'); D.rectangle((0, H - e * 1.25, W, H - e), '#A8761C')
        cx, cy = W * .20, H * .5; k = H * .20; D.ellipse((cx - k * .92, cy - k * 1.25, cx + k * .92, cy + k * 1.25), '#F0C44E'); D.polygon([(cx - k * .55, cy + k * .55), (cx - k * .62, cy - k * .45), (cx - k * .28, cy), (cx, cy - k * .75), (cx + k * .28, cy), (cx + k * .62, cy - k * .45), (cx + k * .55, cy + k * .55)], '#6C2496'); [D.ellipse((cx + x * W - H * .05, cy - H * .06, cx + x * W + H * .05, cy + H * .06), '#E5B23A') for x in (.20, .36, .52)]
    p = printed('silk', 768, 256, draw, 'cloth', .42, .15); g = pole(Shape(), LONG - .01, 'dark_wood', None); g.lathe([(.013, -.030), (.021, -.022), (.013, -.012), (.013, 0), (.022, .008), (.012, .018), (.020, .034), (.014, .062), (0, .090)], at(LONG - .01), ALONG, 8, 'gold'); d, y, n = flown(50); high = .235; o = LONG - .055
    def f(u, v): k = 1 - .93 * u ** .92; return at(o - high * (.5 + (v - .5) * k)) + d * .60 * u + n * .062 * min(1, u * 1.6) * math.sin(2 * math.pi * 1.35 * u + .4 * v) + y * (.020 * math.sin(6.5 * u) * u - .055 * u * u)
    sheet(g, f, 40, 8, p, .006, both=False); ties(g, (o - .010, o - .118, o - .226), 'gold', .030); tip = f(1, .5); w = unit(f(1, .5) - f(.95, .5))
    def tassel(c, w, k=1): g.ball(c, .013 * k, 'gold', n=10); g.lathe([(.010 * k, .004), (.011 * k, .014), (.017 * k, .056 * k), (.013 * k, .062 * k), (0, .060 * k)], c, w, 10, 'cloth#E5B23A'); g.sweep([c + w * .013 * k, c + w * .019 * k], ROUND(10), .027 * k, 'gold')
    tassel(tip + w * .006, unit(w - y * .35), 1.15)
    for k, L in ((1, .19), (-1, .145)): q = curve([at(o + .008), at(o - .010) - n * .030 * k + d * .015 + V(0, 0, .0), at(o - .10) - n * .062 * k + d * .045, at(o - .06 - L) - n * .055 * k + d * .10], 5); g.sweep(q, ROUND(6), .008, 'gold', side=None); tassel(q[-1], unit(d * .8 - y), 1)
    return g

def flag_sock():
    """the one that was missing. It flies like the things on airfields"""
    g = pole(Shape(), LONG - .02); d, y, n = flown(58); s = at(LONG - .085); m0 = s + d * .085 + y * .010; way = curve([m0, m0 + d * .040 - y * .060, m0 + d * .085 - y * .130, m0 + d * .120 - y * .200, m0 + d * .150 - y * .262, m0 + d * .215 - y * .300, m0 + d * .290 - y * .292, m0 + d * .345 - y * .272, m0 + d * .368 - y * .262], 4); N = len(way) - 1
    f = hose(way, [(.118, .122), (.112, .116), (.108, .112), (.108, .112), (.118, .136), (.116, .122), (.112, .110), (.088, .084), (.010, .010)], n, .012, 7); band = lambda i, j: 'cloth#2C4478' if j < 4 or j >= N - 7 else ('cloth#C22B35' if (j // 3) % 2 else 'cloth#F1EBDC'); sheet(g, f, 20, N, band, .008, (.36, .60), True, 'cloth#B7A99A')
    heel = min(((u, v) for u in np.linspace(0, 1, 33)[:-1] for v in np.linspace(.42, .62, 9)), key=lambda q: f(*q) @ (y + d * .55)); patch(g, f, heel, (.17, .105), 'cloth#2C4478', n=18, lift=.007)
    for u in np.arange(12) / 12: g.sweep([on_cloth(f, u, v, .0035) for v in (.004, .06, .118)], SQUARE(.4), (.010, .006), 'cloth#3C5A98', side=None)
    ring = [f(u, 0) for u in np.arange(20) / 20]; g.sweep(ring, ROUND(7), .012, 'steel', side=None, closed=True); near_ = min(ring, key=lambda q: np.linalg.norm(q - s)); g.tube(s, near_, .012, 'steel', n=7); far = max(ring, key=lambda q: q[1]); [g.sweep([at(LONG - .030), q], ROUND(5), .006, 'steel', side=None) for q in (ring[2], ring[8])]; g.sweep([at(LONG - .105), at(LONG - .065)], ROUND(10), .034, 'steel'); g.sweep([at(LONG - .040), at(LONG - .022)], ROUND(10), .032, 'steel')
    # a hole, darned once and given up on
    c = (.27, .36); patch(g, f, c, (.075, .042), 'cloth#5F8A48', lift=.006); [stitch(g, f, [(c[0] + x - .012, c[1] - .055), (c[0] + x + .012, c[1] + .055)], .005, 'cloth#8FC070', .008) for x in (-.040, 0, .040)]; return g

TICK = [(-.074, .008), (-.050, .034), (-.020, .000), (.062, .098), (.092, .072), (-.018, -.050)]
def flag_vote():
    """the badge they give you, at the size you meant it"""
    def draw(D, im):
        W = im.size[0]; D.rectangle((0, 0, W, W), '#F7F3E8'); words(D, (W * .5, W * .22), 'I VOTED', int(W * .165), '#1F3F92', 5); [D.polygon([(W * (x + .035 * (1 if k % 2 == 0 else .42) * math.sin(k * math.pi / 5)), W * (y - .035 * (1 if k % 2 == 0 else .42) * math.cos(k * math.pi / 5))) for k in range(10)], '#B9202A') for x, y in ((.30, .82), (.5, .87), (.70, .82))]
    p = printed('vote', 384, 384, draw, 'plain', .6, .2); g = pole(Shape(), LONG - .20, knob=None); m = signed(20); c = at(LONG - .125); r = .155; g.lathe([(0, -.012), (r - .008, -.012), (r, -.006), (r, .006), (r - .008, .012), (0, .012)], c, m[:, 2], 40, 'cloth#2B55B5')
    def side(q):
        n = 32; a = np.arange(n) * 2 * math.pi / n; R = ROUND(n); P = [(0, 0, -.026)] + [(x * k, y * k, z) for k, z in ((.045, -.0255), (.090, -.022), (.126, -.012)) for x, y in R]; T = [(0, 1 + (j + 1) % n, 1 + j) for j in range(n)] + [t for i in (0, 1) for j in range(n) for u, w in [(1 + i * n + j, 1 + i * n + (j + 1) % n)] for t in ((u, w + n, u + n), (u, w, w + n))]; q.add(P, [(.5 + x / .27, .5 + y / .27) for x, y, z in P], T, p)
        q.sweep([(x * .137, y * .137, -.013) for x, y in R], ROUND(8), (.030, .018), 'cloth#2B55B5', side=(0, 0, 1), closed=True); q.plate(TICK, .014, 'cloth#D11F26', None, (-.004, -.030, -.028), .004)
    twice(g, c, m, side); d, y, nn = flown(44)
    for k, (mt, x, L) in enumerate((('cloth#C1272B', .030, .27), ('cloth#F3EEDF', -.004, .30), ('cloth#2B55B5', -.040, .26))):                             # the ribbons of a rosette, flying
        o = c - m[:, 1] * .135 + m[:, 0] * (x - .005) + m[:, 2] * (.004 - .004 * k); s = m[:, 0]; f = lambda u, v, o=o, x=x, L=L, k=k: o + s * (v - .5) * .046 + (-m[:, 1] * (.66 - .05 * k) + d * (.50 + .10 * k)) * L * u * (1 - .10 * (1 - abs(v * 2 - 1)) * (u > .98)) + nn * .020 * math.sin(6 * u + k) * u + y * .05 * u * u * (k - .3); sheet(g, f, 12, 4, mt, .006, (.28, .05))
    return g

SHIELD = [(-.150, .165), (0, .176), (.150, .165), (.152, .040), (.138, -.045), (.105, -.112), (.056, -.162), (0, -.196), (-.056, -.162), (-.105, -.112), (-.138, -.045), (-.152, .040)]
def flag_duck():
    """a duck of arms. Its motto is the only thing it has ever said"""
    g = pole(Shape(), LONG - .26, knob=None); m = signed(20); c = at(LONG - .105); out = curve([(x, y, 0) for x, y in SHIELD[3:] + SHIELD[:4]], 3)[:-1]; out = np.concatenate([out, [(-.150, .165, 0), (-.075, .172, 0), (0, .178, 0), (.075, .172, 0), (.150, .165, 0)]]); q_ = np.array(SHIELD); g.plate(q_, .026, 'cloth#9C1B1E', m, c, .004); g.sweep([c + m @ V(x, y, 0) for x, y in np.concatenate([np.linspace(a, b, 3)[:-1] for a, b in zip(q_, np.roll(q_, -1, 0))])], ROUND(8), (.046, .028), 'gilt#D9A62E', side=m[:, 2], closed=True)
    def draw(D, im): W, H = im.size; D.rectangle((0, 0, W, H), '#F2E7C8'); words(D, (W / 2, H * .49), 'BREAD', int(H * .74), '#3A2314', 6)
    p = printed('bread', 384, 112, draw, grain=.3); y, o = 'plain#F2C92E', 'plain#E2701E'
    def side(q):
        b = V(.012, -.030, -.020); q.box((.200, .020, .006), (0, -.098, -.014), 'plain#EDE8DA', bevel=.002); q.ball(b, (.088, .056, .030), y, n=18); q.sweep(curve([b + V(.060, .010, 0), b + V(.092, .034, .002), b + V(.106, .060, .004)], 4), ROUND(10), [(.070, .040), (.045, .030), (.006, .008)], y, side=(0, 0, 1)); q.sweep([b + V(-.045, .020, 0), b + V(-.056, .060, 0)], ROUND(12), [(.050, .070), (.050, .064)], y, side=(0, 0, 1))
        h = b + V(-.060, .092, -.002); q.ball(h, (.048, .046, .032), y, n=16); q.ball(h + V(-.056, -.008, -.002), (.032, .011, .018), o, n=10); q.ball(h + V(-.050, -.018, -.001), (.022, .008, .015), 'plain#B9531A', n=8); q.ball(h + V(-.012, .012, -.028), (.0125, .0135, .006), 'plain#FFFFFF', n=10); q.ball(h + V(-.015, .011, -.033), (.0065, .008, .004), 'black', n=8); q.sweep([h + V(-.030, .036, -.022), h + V(-.004, .030, -.030)], SQUARE(.4), (.007, .006), 'black', side=None)
        q.ball(b + V(.022, .004, -.024), (.048, .028, .014), 'plain#D29A1C', n=12, m=turn((0, 0, 1), 10))
    twice(g, c, m, side)
    f = lambda u, v: c + m @ V((u - .5) * .400, -.170 - .062 * v + .030 * math.cos((u - .5) * 6.2), 0) + m[:, 2] * (-.030 + .055 * abs(u - .5) ** 1.5 * 2)                                     # the motto, before and behind
    g2 = lambda u, v: c + m @ V((.5 - u) * .400, -.170 - .062 * v + .030 * math.cos((u - .5) * 6.2), 0) + m[:, 2] * (.030 - .055 * abs(u - .5) ** 1.5 * 2); [sheet(g, h, 14, 2, p, .006) for h in (lambda u, v: f(1 - u, v), lambda u, v: g2(1 - u, v))]
    for s in (-1, 1): e = f(.5 + s * .5, .5) * .5 + g2(.5 - s * .5, .5) * .5; g.sweep([e - m[:, 0] * s * .030 - m[:, 1] * .016, e + m[:, 0] * s * .018 - m[:, 1] * .020 - m[:, 2] * .004, e + m[:, 0] * s * .052 - m[:, 1] * .004 - m[:, 2] * .018], SQUARE(.2), (.056, .010), 'cloth#CDBB8C', side=m[:, 1])
    return g

def flag_bounty():
    """the crossed-out list: everybody you ever met"""
    def draw(D, im):
        W, H = im.size; D.rectangle((0, 0, W, H), '#DDC48C'); r = np.random.default_rng(6); [D.ellipse((x, y, x + s, y + s * .7), '#D2B677') for x, y, s in zip(r.uniform(0, W, 16), r.uniform(0, H, 16), r.uniform(20, 90, 16))]; words(D, (W / 2, H * .075), 'EVERYONE', int(W * .165), '#3A2314', 5); D.line((W * .08, H * .135, W * .92, H * .135), '#3A2314', 6); k = W * .115
        who = (('#E8B48E', '#6B3A1C', '#3F6B3A', 'hair'), ('#E2A67C', '#B8B4AC', '#27345C', 'helm'), ('#7FA650', '#2F3A1E', '#6A4A2A', 'gob'), ('#F0C6A0', '#D9B040', '#8E2B4A', 'long'), ('#F2C92E', '#E2701E', '#F2C92E', 'duck'), ('#E9E4D4', '#E9E4D4', '#4A4650', 'skull'))
        for i, (skin, hair, coat, kind) in enumerate(who):
            x, y = W * (.27 + .46 * (i % 2)), H * (.265 + .275 * (i // 2)); b = '#2A1A12'; D.pieslice((x - k * 1.35, y + k * .55, x + k * 1.35, y + k * 2.9), 180, 360, coat, b, 5)
            if kind == 'long': D.rounded_rectangle((x - k * 1.15, y - k * 1.1, x + k * 1.15, y + k * 1.15), k * .8, hair, b, 5)
            if kind == 'gob': [D.polygon([(x + s * k * .6, y - k * .3), (x + s * k * 1.8, y - k * .55), (x + s * k * .7, y + k * .35)], skin, b, 5) for s in (-1, 1)]
            D.ellipse((x - k * .88, y - k, x + k * .88, y + k), skin, b, 5)
            if kind in ('hair', 'long'): D.chord((x - k * .92, y - k * 1.1, x + k * .92, y + k * .75), 195, 345, hair, b, 5)
            if kind == 'helm': D.chord((x - k * 1.0, y - k * 1.2, x + k * 1.0, y + k * .9), 180, 360, hair, b, 5); D.rectangle((x - k * .12, y - k * .3, x + k * .12, y + k * .45), hair, b, 4)
            if kind == 'duck': D.ellipse((x - k * .75, y + k * .05, x + k * .75, y + k * .55), hair, b, 5)
            z = .27 if kind == 'skull' else .13; [D.ellipse((x + s * k * .38 - k * z, y - k * .1 - k * z, x + s * k * .38 + k * z, y - k * .1 + k * z), b) for s in (-1, 1)]; kind != 'duck' and D.line((x - k * .32, y + k * .55, x + k * .32, y + k * .55), b, 7)
            for s in (-1, 1): D.line((x - k * 1.5, y - s * k * 1.35, x + k * 1.5, y + s * k * 1.55), '#C4161C', int(W * .034))
    p = printed('bounty', 512, 768, draw, 'cloth', .9, .25); g = pole(Shape(), LONG - .01); m = signed(20); c = at(LONG - .045); w = .165; X = m[:, 0]; back = unit(V(-.40, 0, -1)); line_(g, w + .035, c, m, 'dark_wood', .020); top = c + back * .012 - UP * .004; high = .47
    f = lambda u, v: top + X * (1 - 2 * u) * w * (1 - .012 * math.sin(v * 17 + 3 * (u > .5))) - UP * high * (v - .16 * v ** 2.4) + back * (.215 * v ** 1.7 + .018 * math.sin(v * 9) * v) + back * .016 * math.sin(u * 6 + 4 * v) * v
    sheet(g, f, 14, 20, p, .006)
    for v, r in ((0, .036), (1, .046)): e = [f(-.02 + 1.04 * u, v) + (UP * -.006 if v else UP * 0) for u in np.linspace(0, 1, 9)]; g.sweep(e, ROUND(12), r, 'cloth#CDB277', side=(0, 1, 0)); [g.sweep([q, q + X * s * .010, q + X * s * .022, q + X * s * .030], ROUND(9), [.020, .020, .030, .018], 'dark_wood', side=(0, 1, 0)) for q, s in ((e[0], 1), (e[-1], -1)) if v]
    ties(g, ()); return g

def flag_correction():
    """yesterday's corrections, read by everybody behind you"""
    def draw(D, im):
        W, H = im.size; D.rectangle((0, 0, W, H), '#E4DDC8'); k = '#211D1A'; words(D, (W / 2, H * .085), 'THE NEWS', int(W * .175), k, 6); D.line((W * .05, H * .150, W * .95, H * .150), k, 8); D.line((W * .05, H * .165, W * .95, H * .165), k, 3); words(D, (W / 2, H * .222), 'WE WERE WRONG', int(W * .098), '#B5181C', 4)
        x0, y0, x1, y1 = W * .06, H * .285, W * .54, H * .640; D.rectangle((x0, y0, x1, y1), '#A9B7B4', k, 5); D.rectangle((x0 + 5, y1 - H * .06, x1 - 5, y1 - 5), '#7E8C5A'); gx, gy, s = (x0 + x1) / 2, y1 - H * .10, W * .10                       # Norman, who is not a goose
        [D.line((gx + q * s * .4, gy + s * .4, gx + q * s * .4, gy + s * .95), '#C9691E', 10) for q in (-1, 1)]; D.ellipse((gx - s * 1.2, gy - s * .75, gx + s * 1.1, gy + s * .60), '#F6F3EA', k, 5); D.polygon([(gx + s * .8, gy - s * .35), (gx + s * 1.65, gy - s * .75), (gx + s * .9, gy + s * .2)], '#F6F3EA', k); D.line((gx - s * .8, gy - s * .3, gx - s * 1.0, gy - s * 1.75), k, int(s * .58)); D.line((gx - s * .8, gy - s * .3, gx - s * 1.0, gy - s * 1.75), '#F6F3EA', int(s * .48)); D.ellipse((gx - s * 1.42, gy - s * 2.15, gx - s * .62, gy - s * 1.45), '#F6F3EA', k, 5); D.polygon([(gx - s * 1.34, gy - s * 1.95), (gx - s * 1.95, gy - s * 1.70), (gx - s * 1.32, gy - s * 1.60)], '#C9691E', k); D.ellipse((gx - s * 1.16, gy - s * 1.92, gx - s * 1.0, gy - s * 1.76), k); D.rectangle((gx - s * 1.35, gy - s * 2.62, gx - s * .65, gy - s * 2.08), '#FFFFFF', k, 5)
        [D.line((x0 - 6, y0 + (y1 - y0) * a, x1 + 6, y1 - (y1 - y0) * a), '#C4161C', int(W * .026)) for a in (0, 1)]; r = np.random.default_rng(3)
        for a, b, y, n in ((.59, .94, .30, 9), (.06, .47, .690, 7), (.53, .94, .690, 7)):
            for i in range(n):
                z = H * (y + .040 * i); e = b - (r.uniform(.03, .16) if i % 3 == 2 else 0); D.rectangle((W * a, z, W * e, z + H * .014), '#5B544C')
                if i % 3 == 1: D.line((W * a - 6, z + H * .014, W * e + 6, z), '#C4161C', int(W * .015))
    p = printed('news', 640, 832, draw, 'plain', .9, .2); g = pole(Shape(), LONG - .005, 'dark_wood'); d, y, n = flown(50); o = LONG - .035
    def page(turned, drop, wide): return lambda u, v: at(o - .43 * v - drop) + d * wide * u + n * (turned * u + .036 * u ** .8 * math.sin(6.4 * u + 1.3 * v) + .040 * max(0, u - .72) * math.sin(3 * v + 1) * 3) + y * (.030 * u * u - .020 * u + .050 * max(0, u - .7) * (1 - 2 * v))
    f = page(0, 0, .345); sheet(g, f, 22, 14, p, .005); sheet(g, page(.026, .010, .338), 16, 8, p, .005); g.sweep([at(o + .008) - n * .003, at(o - .455) - n * .003], ROUND(10), .034, 'dark_wood'); [g.sweep([at(t - .010), at(t + .010)], ROUND(12), .041, 'brass') for t in (o - .002, o - .215, o - .445)]; return g

def flag_fallen():
    """the clock of somebody who thought for one second too long: their flag hangs down for all to see"""
    g = pole(Shape(), LONG - .10, 'dark_wood', knob=None); m = signed(10); c = at(LONG - .055); X, Y, Z = m.T; g.box((.300, .165, .070), c, 'wood', m, .010); g.box((.330, .022, .092), c - Y * .092, 'dark_wood', m, .006)
    for s, up in ((-1, .008), (1, .026)): g.lathe([(0, -.004), (.017, -.004), (.017, up), (.013, up + .006), (0, up + .007)], c + X * s * .085 + Y * .084, Y, 16, 'gold')
    def dials(q):
        for s in (-1, 1):
            o = V(s * .076, .004, -.0355); q.lathe([(.064, -.002), (.064, .006), (.058, .009), (.055, .005)], o, (0, 0, -1), 30, 'gold'); q.lathe([(.056, 0), (.056, .004), (0, .004)], o, (0, 0, -1), 30, 'plain#F6F1E2')
            for a in range(12): d = V(math.sin(a * math.pi / 6), math.cos(a * math.pi / 6), 0); q.tube(o + d * .041 + V(0, 0, -.005), o + d * .050 + V(0, 0, -.005), .005 if a % 3 else .008, 'black', n=5)
            for a, l in ((2 if s < 0 else 0, .044), (-55 if s < 0 else -62, .028)): d = V(math.sin(math.radians(a)), math.cos(math.radians(a)), 0); q.tube(o + V(0, 0, -.007), o + d * l + V(0, 0, -.007), .008, 'black', n=6)
            q.ball(o + V(0, 0, -.008), .007, 'gold', n=10)
        q.plate([(.006, 0), (.066, .008), (.052, -.045), (.074, -.092), (.004, -.112), (.012, -.050)], .006, 'cloth#D01F1F', None, V(.086, -.030, -.049), .001); q.ball(V(.118, -.030, -.049), .008, 'gold', n=10)
    twice(g, c, m, dials); return g

ALL = {n[5:]: f for n, f in list(globals().items()) if n.startswith('flag_')}; ON_BIKE = {'flag_' + n: f for n, f in ALL.items()}
if __name__ == '__main__':
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else [*ON_BIKE]
    for n in only: n in ON_BIKE and print(n, ON_BIKE[n]().save(f'{to}/bike/{n}/{n}.glb', reach=.05), flush=True)
