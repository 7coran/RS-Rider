"""Bells for the bars, and what goes for one: python3 looks_bells.py OUT [names, by commas]
Each is bike/NAME/NAME.glb and turns with the fork, as bell_dumbbell of trophies.py does. Here 0 is the middle of the bars, x to the rider's right, z ahead. Thumbs reach in to .11 on both sides at the height of
the bars, so whatever is wider stands above or ahead of them. All are far too big for bells, or nobody would know from behind what they are."""
import sys
from kit import *
import bike

def clamp(g, x=0, w=.018, mat='black'): return g.sweep([(x - w / 2, 0, 0), (x + w / 2, 0, 0)], ROUND(16), .048, mat, side=UP)
UP = (0, 1, 0)
def cup(g, at, r, h, mat, axis=UP, thick=.005, n=30, clapper='black', flare=1.0, band=()):
    """a bell with its mouth at `at` and its crown h along the axis; band: heights, 0 to 1, of the rings turned into it"""
    form = [(1, 0), (1.0, .035), (.93, .09), (.80, .20), (.71, .36), (.66, .54), (.62, .70), (.54, .84), (.40, .94), (.20, .99), (0, 1.0)]; out = [(r * (1 + (a - 1) * flare), b * h) for a, b in form]
    for b in band: i = next(i for i, p in enumerate(out) if p[1] > b * h); f = lambda y: np.interp(y, [p[1] for p in out], [p[0] for p in out]); e = h * .022; out[i:i] = [(f(b * h - e), b * h - e), (f(b * h) + r * .05, b * h - e * .4), (f(b * h) + r * .05, b * h + e * .4), (f(b * h + e), b * h + e)]
    inner = [(max(0, a - thick * 1.6), min(b, h - thick) if b > 0 else .001) for a, b in [(r * (1 + (a - 1) * flare), b * h) for a, b in form][::-2]]; g.lathe(inner + out, at, axis, n, mat)
    if clapper: B = unit(V(*axis)); g.tube(V(*at) + B * h * .9, V(*at) + B * h * .08, r * .10, clapper, n=7); g.ball(V(*at) + B * h * .03, r * .24, clapper, n=10)
    return g
def ring(g, at, r, thick, mat, m=None, n=18, squash=1.0):
    """a ring that stands across the bike"""
    a = np.arange(n) * 2 * math.pi / n; m = np.eye(3) if m is None else m; return g.sweep([V(*at) + m @ V(math.cos(q) * r, math.sin(q) * r * squash, 0) for q in a], ROUND(8), thick, mat, side=None, closed=True)
def arch(wide, foot, top, n=15):
    """a line up from one side of the bars, over and down on the other"""
    a = np.linspace(0, math.pi, n); return [V(wide * math.cos(q), foot + (top - foot) * math.sin(q) ** .62, 0) for q in a]

def bell_brass():
    """the one everybody means, only more of it: a dome, a lever and a ding"""
    g = Shape(); c = V(-.066, .044, .006); clamp(g, c[0], .020, 'steel'); g.tube((c[0], .018, .003), c + V(0, .006, 0), .018, 'steel', n=12)
    g.lathe([(0, .002), (.050, 0), (.053, .004), (.053, .010), (.046, .012), (0, .012)], c, UP, 30, 'steel'); r, h = .058, .046
    g.lathe([(0, .036), (.050, .006), (r - .002, -.001), (r + .002, .002), (r + .002, .006), (r - .003, .009), (r - .008, .020), (r - .017, .031), (.026, .041), (.012, h), (0, h)], c + V(0, .012, 0), UP, 34, 'brass')
    g.lathe([(.013, -.001), (.013, .003), (.007, .009), (0, .010)], c + V(0, .012 + h, 0), UP, 14, 'steel')
    # the lever, for the left thumb
    g.sweep(curve([c + V(.010, .006, -.030), c + V(-.012, .006, -.060), c + V(-.030, .008, -.080)], 4), SQUARE(.4), [(.016, .007), (.013, .006), (.020, .007)], 'steel', side=UP); g.ball(c + V(-.032, .009, -.082), (.013, .007, .011), 'black', n=10); return g
def bell_gold():
    """a million and a half, and it shows: gold, gems and a bow"""
    g = Shape(); clamp(g, 0, .050, 'gold'); g.lathe([(0, 0), (.022, 0), (.016, .014), (.012, .040), (.012, .10)], (0, .016, 0), UP, 14, 'gold'); r, h, y = .082, .135, .050
    cup(g, (0, y, 0), r, h, 'gold', thick=.006, n=36, clapper=None, band=(.17, .62)); ring(g, (0, y + h + .017, 0), .019, .010, 'gold')
    for i in range(10): q = i * math.tau / 10 + .3; g.ball(V(math.cos(q) * r * .87, y + h * .105, math.sin(q) * r * .87), .0095, ('gem#2E62D8', 'gem#1FA04A', 'gem#D02A2A')[i % 3], n=10)
    # its bow, before and behind
    red = 'cloth#C4201E'; g.sweep([V(math.cos(a) * r * .50, y + h * .885, math.sin(a) * r * .50) for a in np.arange(24) * math.tau / 24], SQUARE(.3), (.018, .007), red, side=UP, closed=True)
    for z in (-1, 1):
        k = V(0, y + h * .89, z * (r * .52 + .005)); g.ball(k, (.012, .012, .009), red, n=10)
        for s in (-1, 1): g.sweep(curve([k, k + V(s * .026, .017, z * .010), k + V(s * .052, .014, z * .012), k + V(s * .054, -.012, z * .012), k + V(s * .026, -.010, z * .010), k], 4), SQUARE(.3), (.020, .005), red, side=(0, .15, z)); g.sweep(curve([k, k + V(s * .015, -.026, z * .012), k + V(s * .026, -.052, z * .026)], 4), SQUARE(.3), [(.012, .004), (.018, .004), (.021, .004)], red, side=(1, 0, 0))
    return g
def bell_church():
    """an actual one, with the beam it hung on. Somebody will want it back by Sunday"""
    g = Shape(); wood, old = 'dark_wood', 'metal#7E6330'; z = .030; top = .262
    for s in (-1, 1): clamp(g, s * .050, .022); g.box((.024, .030, .070), (s * .050, .030, z * .4), 'black', bevel=.004)
    g.box((.215, .026, .050), (0, .054, z), wood, bevel=.004)
    for s in (-1, 1): g.box((.026, top - .050, .034), (s * .110, (top + .056) / 2, z), wood, bevel=.004); g.box((.032, .012, .041), (s * .110, .086, z), 'black', bevel=.002); g.box((.032, .012, .041), (s * .110, top - .024, z), 'black', bevel=.002)
    g.box((.290, .042, .052), (0, top + .016, z), wood, bevel=.006); [g.box((.014, .050, .060), (s * .046, top + .015, z), 'black', bevel=.002) for s in (-1, 1)]; g.tube((0, top + .002, z), (0, top - .024, z), .030, 'black', n=10)
    y, r, h = .088, .087, .158; cup(g, (0, y, z), r, h, old, thick=.007, n=34, clapper='black', band=(.19, .72))
    for s in (-1, 1): d = V(0, y + h * .44, z + s * (r * .685 + .001)); g.box((.011, .050, .007), d, 'gilt#D9B45A', bevel=.0015); g.box((.033, .011, .007), d + V(0, .009, 0), 'gilt#D9B45A', bevel=.0015)
    # the rope, for whoever gets up early
    g.sweep(curve([(-.138, top + .010, z), (-.153, top - .030, z - .002), (-.150, top - .080, z + .002)], 4), ROUND(7), .010, 'rope', side=None); g.lathe([(0, -.034), (.013, -.032), (.010, -.010), (.012, 0), (0, .004)], (-.150, top - .078, z + .002), UP, 10, 'cloth#A32622'); return g
def bell_cow():
    """for the first over the hill, or the last: they ring it for both"""
    g = Shape(); red, tin = 'cloth#B3211F', 'brass'; [clamp(g, s * .088, .022, 'steel') for s in (-1, 1)]; way = arch(.088, .014, .222); g.sweep(way, SQUARE(.3), (.036, .008), red, side=(0, 0, 1))
    for i in (2, 4, 10, 12):
        d = unit(way[i + 1] - way[i - 1]); o = V(d[1], -d[0], 0); g.ball(way[i] + o * .004, .0085, 'plain#F4EFE0', n=8); g.ball(way[i] + o * .010, .0045, 'gold', n=6)
    # four flat sides folded out of one sheet, wider below, open there
    rows = [(.150, .098, .044), (.146, .094, .050), (.124, .080, .098), (.098, .060, .150), (.090, .050, .166), (.070, .030, .173)]; box = SQUARE(.22); P = [np.stack([box[:, 0] * a / 2, np.full(8, y), box[:, 1] * b / 2], 1) for a, b, y in rows]; I = [np.stack([box[:, 0] * (a / 2 - .006), np.full(8, max(y - .004, .044)), box[:, 1] * (b / 2 - .006)], 1) for a, b, y in rows]
    loft(g, I[::-1] + P, tin); g.box((.040, .008, .022), (0, .175, 0), tin, bevel=.002); ring(g, (0, .1985, 0), .015, .008, 'steel')
    for s in (-1, 1): g.box((.006, .112, .014), (s * .0605, .104, 0), tin, turn((0, 0, 1), s * 13), .0015); [g.rivet((s * (.0695 - .009 * i), .066 + .034 * i, 0), (s, .25, 0), .005, 'steel') for i in range(3)]
    for s in (-1, 1):       # a flower on both sides
        c = V(0, .106, s * .0455); lean = turn((1, 0, 0), -s * 11); [g.ball(c + lean @ V(math.cos(q) * .017, math.sin(q) * .017, 0), (.0115, .0115, .004), 'plain#F4F1E6', n=8) for q in np.arange(6) * math.tau / 6]; g.ball(c + V(0, 0, s * .002), (.009, .009, .005), 'gold', n=8)
    g.tube((0, .160, 0), (0, .050, 0), .009, 'black', n=7); g.ball((0, .040, 0), .018, 'black', n=10); return g
def loft(g, rows, mat):
    """rings of as many points each, one over the other, closed at both ends if they come to nothing"""
    R = np.array(rows, float); n, m = R.shape[:2]; R = np.concatenate([R, R[:, :1]], 1); w = m + 1; u = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(R.mean(0), axis=0), axis=1))]); v = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))])
    i, j = np.meshgrid(np.arange(n - 1), np.arange(m), indexing='ij'); a = (i * w + j).ravel(); T = np.concatenate([np.stack([a, a + w + 1, a + 1], 1), np.stack([a, a + w, a + w + 1], 1)])
    A, B = R[0, :-1].mean(0), R[-1, :-1].mean(0); P = np.concatenate([R.reshape(-1, 3), [A, B]]); k = n * w; T = np.concatenate([T, [(k, j, j + 1) for j in range(m)], [(k + 1, (n - 1) * w + j + 1, (n - 1) * w + j) for j in range(m)]]); uv = np.concatenate([np.stack(np.broadcast_arrays(u[None], v[:, None]), -1).reshape(-1, 2), [[0, 0], [0, 0]]]); return g.add(P, uv, T, mat)
def bell_goat():
    """the goat's own, horns and all: whoever rang it first is not known to have asked"""
    g = Shape(); clamp(g, 0, .030, 'leather'); g.sweep([(0, .012, .004), (0, .060, .004)], SQUARE(.3), (.034, .014), 'leather', side=(1, 0, 0)); tin = 'metal#8A7C6A'; q = Shape(); y, h, r = .042, .112, .066
    cup(q, (0, y, 0), r, h, tin, thick=.005, n=22, flare=.85, band=(.80,)); m = np.diag([1, 1, .78]); g.put(q, turn((0, 0, 1), 5) @ m, (.004, 0, .010))
    # a collar round its neck, with the buckle to the front
    g.sweep([V(math.cos(a) * .052 - .004, y + h * .60 + .004 * math.cos(a), .010 + math.sin(a) * .042) for a in np.arange(24) * math.tau / 24], SQUARE(.3), (.022, .008), 'leather', side=UP, closed=True)
    for s in (-1, 1): c = V(-.004, y + h * .60, .010 + s * .047); [g.box(b, c + V(*o), 'brass', bevel=.0015) for b, o in (((.030, .005, .005), (0, .013, 0)), ((.030, .005, .005), (0, -.013, 0)), ((.005, .031, .005), (-.0135, 0, 0)), ((.005, .031, .005), (.0135, 0, 0)))]
    for s in (-1, 1):       # ribbed, up and out and back
        way = curve([(s * .018, y + h - .012, .006), (s * .036, y + h + .040, .004), (s * .072, y + h + .070, -.012), (s * .108, y + h + .062, -.034), (s * .122, y + h + .030, -.052)], 5); n = len(way); u = np.linspace(0, 1, n); g.sweep(way, ROUND(10), [(.034 * (1 - .84 * t) * (1.12 if i % 2 else .94),) * 2 for i, t in enumerate(u)], 'plain#BFA77A', side=None)
    g.ball((-.004, y + h - .002, .008), (.024, .016, .020), tin, n=12); return g
def bell_crier():
    """oyez: a hand bell without the hand"""
    g = Shape(); x = -.030; m = turn((0, 0, 1), 17) @ turn((1, 0, 0), -6); clamp(g, x, .026); q = Shape(); q.tube((0, .010, 0), (0, .10, 0), .016, 'steel', n=10); cup(q, (0, .036, 0), .070, .092, 'brass', n=32, clapper=None, band=(.17, .55))
    q.lathe([(.022, .124), (.024, .130), (.017, .138), (.013, .150), (.019, .172), (.022, .196), (.017, .218), (.013, .226), (.022, .236), (.024, .248), (.016, .260), (0, .263)], (0, 0, 0), UP, 18, 'wood', tint=(1.05, .72, .55))
    blue = 'cloth#2A4FA8'; ring_ = [V(math.cos(a) * .017, .146, math.sin(a) * .017) for a in np.arange(16) * math.tau / 16]; q.sweep(ring_, SQUARE(.3), (.014, .007), blue, side=UP, closed=True)
    for s in (-1, 1): q.sweep(curve([V(s * .010, .146, -.018), V(s * .030, .128, -.046), V(s * .038, .092, -.068)], 4), SQUARE(.3), [(.012, .004), (.018, .004), (.022, .004)], blue, side=(1, 0, 0))
    g.put(q, m, (x, 0, 0))
    return g
def eye(g, at, r, look, white='plain#FFFFFF'):
    at, look = V(*at), unit(V(*look)); white and g.ball(at, r, white, n=10); g.ball(at + look * r * (.55 if white else 0), r * (.66 if white else 1), 'black', n=10); g.ball(at + look * r * (1.05 if white else .75) + V(0, r * .35, 0), r * .24, 'plain#FFFFFF', n=6)
def bell_duck():
    """it is for the bath. It looks where it is going, which is more than most"""
    g = Shape(); clamp(g, 0, .060, 'plain#E9E4D6'); q = Shape(); Y, O = 'plain#F4C61C', 'plain#EE7A1A'; q.ball((0, .058, -.006), (.064, .048, .082), Y, n=22)
    q.sweep(curve([(0, .062, -.050), (0, .086, -.086), (0, .118, -.112)], 4), ROUND(12), [(.090, .066), (.064, .040), (.012, .008)], Y, side=(1, 0, 0)); c = V(0, .136, .040); q.ball(c, .050, Y, n=22)
    for s in (-1, 1):
        q.sweep(curve([(s * .056, .066, .038), (s * .073, .072, -.006), (s * .066, .092, -.062)], 5), ROUND(10), [(.028, .020), (.060, .024), (.052, .020), (.010, .008)], Y, side=UP, tint=.93); eye(q, c + V(s * .029, .016, .034), .0125, (s * .45, .1, 1))
    q.sweep(curve([c + V(0, -.006, .040), c + V(0, -.006, .062), c + V(0, .003, .084)], 4), ROUND(12), [(.050, .024), (.050, .017), (.040, .008)], O, side=(1, 0, 0)); q.sweep([c + V(0, -.016, .040), c + V(0, -.020, .068)], ROUND(12), [(.040, .014), (.030, .006)], O, side=(1, 0, 0), tint=.85)
    g.put(q, turn((0, 1, 0), -20), (0, 0, .006)); return g
def bell_rat():
    """squeaks when pressed, and when not"""
    g = Shape(); q = Shape(); F, P = 'cloth#9C9CA4', 'plain#E58C9C'; clamp(g, 0, .036); q.box((.052, .012, .130), (0, .032, -.002), 'wood', bevel=.004)
    for z in (-.044, .046):
        q.tube((-.050, .030, z), (.050, .030, z), .007, 'steel', n=8); [q.lathe([(0, -.008), (.022, -.008), (.025, -.005), (.025, .005), (.022, .008), (0, .008)], (s * .046, .030, z), (1, 0, 0), 18, 'plain#C2221E') for s in (-1, 1)]; [q.ball((s * .054, .030, z), (.004, .007, .007), 'gold', n=8) for s in (-1, 1)]
    q.ball((0, .074, -.026), (.047, .045, .062), F, n=20); q.ball((0, .076, .026), (.037, .036, .048), F, n=16); q.sweep(curve([(0, .086, .052), (0, .080, .084), (0, .070, .118)], 4), ROUND(14), [(.062, .058), (.046, .042), (.012, .012)], F, side=(1, 0, 0)); q.ball((0, .071, .119), .0095, P, n=10)
    for s in (-1, 1):
        e = turn((0, 1, 0), s * 24); q.ball((s * .033, .122, .050), (.024, .026, .007), F, n=14, m=e); q.ball(V(s * .033, .122, .050) + e @ V(0, 0, .0045), (.017, .019, .005), P, n=12, m=e); q.ball(V(s * .033, .122, .050) - e @ V(0, 0, .0045), (.013, .015, .004), P, n=10, m=e); eye(q, (s * .020, .096, .083), .0085, (s * .8, .4, .7), None)
        for t in (-.1, .25): q.sweep([(s * .008, .073, .108), (s * .050, .073 + .030 * t + .004, .102)], ROUND(4), [.0032, .0016], 'plain#EDE8DC', side=None)
        q.ball((s * .014, .054, .100), (.006, .005, .006), P, n=8)
    q.box((.013, .014, .004), (0, .053, .108), 'plain#FBF6E4', bevel=.001)
    way = curve([(0, .062, -.080), (.012, .056, -.112), (.034, .086, -.136), (.022, .134, -.128), (-.020, .160, -.132), (-.030, .192, -.146)], 5); q.sweep(way, ROUND(9), [.022, .017, .014, .011, .006], P, side=None); g.put(q, turn((0, 1, 0), 12), (0, 0, .012)); return g
def bell_squeak():
    """the mouse who steers. You only pedal"""
    g = Shape(); F, P, L = 'cloth#A88B70', 'plain#EBA0AC', 'cloth#EADCC6'; clamp(g, 0, .044); g.sweep([(0, .014, 0), (0, .038, 0)], SQUARE(.3), (.052, .058), 'leather', side=(1, 0, 0)); g.ball((0, .078, -.004), (.045, .050, .042), F, n=20); g.ball((0, .076, .008), (.034, .041, .036), L, n=16); h = V(0, .150, .008); g.ball(h, (.042, .038, .042), F, n=20)
    g.sweep(curve([h + V(0, -.006, .026), h + V(0, -.012, .062)], 2), ROUND(12), [(.050, .042), (.014, .013)], F, side=(1, 0, 0)); g.ball(h + V(0, -.012, .064), .0088, P, n=10)
    for s in (-1, 1):
        e = turn((0, 1, 0), s * 10) @ turn((0, 0, 1), -s * 18); c = h + V(s * .047, .041, -.004); g.ball(c, (.036, .037, .009), F, n=18, m=e); [g.ball(c + e @ V(0, 0, z * .006), (.026, .027, .005), P, n=14, m=e) for z in (-1, 1)]; eye(g, h + V(s * .021, .010, .034), .0095, (s * .5, .1, 1), None)
        # paws on bars of its own, feet over the edge
        hand = V(s * .074, .092, .066); g.sweep(curve([(s * .034, .106, .008), (s * .064, .092, .026), hand], 4), ROUND(9), [.026, .021, .017], F, side=None); g.ball(hand, .0125, P, n=10); g.ball((s * .030, .044, .036), (.015, .011, .026), P, n=10)
        g.tube(hand + V(-s * .012, 0, 0), hand + V(s * .034, 0, 0), .017, 'rubber', n=10)
        for t in (-.3, .5): g.sweep([h + V(s * .008, -.010, .054), h + V(s * .050, -.008 + .018 * t, .048)], ROUND(4), [.003, .0014], 'plain#F4F0E6', side=None)
    g.tube((-.070, .092, .066), (.070, .092, .066), .0105, 'steel', n=10); g.sweep([(0, .010, .010), (0, .020, .058), (0, .092, .066)], ROUND(10), .013, 'steel', side=(1, 0, 0)); g.ball((0, .092, .066), .012, 'steel', n=10)
    g.sweep(curve([(0, .046, -.036), (.020, .038, -.064), (.052, .056, -.078), (.060, .096, -.074), (.044, .118, -.080)], 5), ROUND(8), [.014, .011, .009, .005], P, side=None); return g
def bell_tag():
    """a very good boy's: it jingles when you are"""
    g = Shape(); red = 'cloth#C01F1D'; [clamp(g, s * .092, .024, 'black') for s in (-1, 1)]; way = arch(.092, .014, .208); g.sweep(way, SQUARE(.3), (.030, .009), red, side=(0, 0, 1))
    for i in (2, 4, 10, 12): d = unit(way[i + 1] - way[i - 1]); g.rivet(way[i] + V(d[1], -d[0], 0) * .004, (d[1], -d[0], 0), .0085, 'gold', 10)
    top = way[7]; ring(g, top - V(0, .016, 0), .017, .0085, 'gold', turn((0, 1, 0), 0)); c = V(0, .123, 0)
    # a bone: four knobs and what is between them, as one outline
    knob = lambda x, y, f, t: [(x + .0245 * math.cos(math.radians(q)), y + .0245 * math.sin(math.radians(q))) for q in np.linspace(f, t, 11)]; line = knob(.046, .021, -35, 205 - 40) + knob(-.046, .021, 15, 215) + knob(-.046, -.021, 145, 345) + knob(.046, -.021, 195, 395); g.plate(line, .013, 'polish', np.eye(3), c, .003)
    ring(g, c + V(0, .042, 0), .013, .007, 'gold', turn((0, 1, 0), 90)); g.box((.016, .026, .009), c + V(0, .024, 0), 'polish', bevel=.002)
    t = np.linspace(0, math.tau, 26, endpoint=False); heart = np.stack([.00105 * 16 * np.sin(t) ** 3, .00105 * (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t))], 1); [g.plate(heart, .006, 'plain#D01F24', turn((0, 1, 0), 0 if s > 0 else 180), c + V(0, -.001, s * .007), .0015) for s in (-1, 1)]; return g
def bell_geode():
    """rock. Goes ding"""
    g = Shape(); clamp(g, 0, .040, 'steel'); q = Shape(); r = .088; n = 26; rng = np.random.default_rng(4); a = np.arange(n) * math.tau / n; rim = 1 + .05 * np.sin(a * 3 + 1) + .035 * np.sin(a * 5) + .02 * np.sin(a * 8 + 2)
    at = lambda f, y: np.stack([np.cos(a) * r * f * rim, np.full(n, y), np.sin(a) * r * f * rim], 1); rough = lambda R: [w + rng.uniform(-.0045, .0045, w.shape) for w in R]
    loft(q, rough([at(.30, -r * .84), at(.62, -r * .72), at(.86, -r * .48), at(.99, -r * .20)]) + [at(1.0, 0)], 'stone#6E6259'); loft(q, [at(1.0, -.0005), at(.985, .005), at(.86, .006), at(.80, 0), at(.74, -.012)], 'stone#EFEAF2'); loft(q, [at(.76, -.010), at(.55, -.030), at(.25, -.040)], 'gem#4B1E86')
    for ring_, k, y, tall, lean in ((.66, 13, -.016, .040, 30), (.42, 9, -.030, .054, 16), (.14, 4, -.038, .066, 5)):
        for i in range(k): p = i * math.tau / k + rng.uniform(-.15, .15); d = V(math.cos(p), 0, math.sin(p)); up = unit(V(0, 1, 0) - d * math.tan(math.radians(lean + rng.uniform(-8, 8)))); L, w = tall * rng.uniform(.75, 1.15), rng.uniform(.0095, .0145); q.lathe([(w, 0), (w * 1.05, L * .62), (0, L)], d * r * ring_ + V(0, y, 0), up, 6, ('gem#8B3FD6', 'gem#B77BEF', 'gem#6A2BB8', 'gem#D9B8FA')[rng.integers(4)])
    m = turn((1, 0, 0), -52); c = V(0, .100, .024); g.put(q, m, c)      # opened to the rider, who paid nothing for it
    g.sweep(curve([(0, .016, 0), (0, .034, .012), (0, .050, .030)], 3), ROUND(12), [.030, .030, .044], 'steel', side=(1, 0, 0))
    e = V(r * 1.02, .100, .024); g.sweep(curve([(.018, .010, -.004), (.066, .034, -.020), (.100, .078, -.030), (.104, .128, -.020)], 4), ROUND(8), .009, 'brass', side=None); g.ball((.103, .134, -.018), .0155, 'brass', n=12); return g
def bell_glove():
    """it fell off a cyclist faster than you, and has been waving since"""
    g = Shape(); B, D = 'cloth#2F63B0', 'cloth#1D3E78'; clamp(g, 0, .034); g.tube((0, .014, 0), (0, .060, 0), .030, 'steel', n=12); q = Shape()
    q.sweep(curve([(0, .030, 0), (0, .056, 0), (0, .074, 0)], 3), ROUND(20), [(.086, .062), (.082, .056), (.074, .050)], D, side=(1, 0, 0)); q.sweep([(0, .026, 0), (0, .037, 0)], ROUND(20), (.095, .070), D, side=(1, 0, 0), tint=1.25)
    q.sweep(curve([(0, .068, 0), (0, .090, 0), (0, .118, 0), (0, .142, 0)], 3), SQUARE(.55), [(.074, .048), (.094, .052), (.104, .050), (.096, .038)], B, side=(1, 0, 0), dome=.12)
    for x, L, lean, w in ((-.037, .054, 13, .025), (-.0125, .070, 4, .027), (.0125, .074, -4, .027), (.037, .062, -13, .026)):
        d = turn((0, 0, 1), lean) @ V(0, 1, 0); a = V(x, .134, 0); q.sweep([a, a + d * L * .5, a + d * L], ROUND(12), [w, w * 1.02, w * .92], B, side=(1, 0, 0), dome=.8)
    q.sweep(curve([(-.036, .088, .002), (-.064, .108, .006), (-.078, .142, .008)], 4), ROUND(12), [.036, .030, .026], B, side=None, dome=.8)
    for s in (-1, 1):       # sewn on, both sides
        k = Shape(); k.lathe([(0, 0), (.031, 0), (.031, .005), (.024, .012), (.020, .030), (.015, .042), (0, .048)], (0, 0, 0), UP, 20, 'gilt#E8B32E'); k.ball((0, -.002, 0), .008, 'gilt#A87818', n=10); k.ball((0, .049, 0), .006, 'gilt#E8B32E', n=8); q.put(k, np.diag([1, 1, .42]), (0, .084, s * .024))
    g.put(q, turn((0, 0, 1), 8), (0, .004, 0)); return g
def bell_pawn():
    """a pawn that never got to the other side, and dings about it"""
    g = Shape(); clamp(g, 0, .034, 'black'); g.tube((0, .018, 0), (0, .046, 0), .022, 'steel', n=12); y = .040; k = 1.12
    g.lathe([(r * k, h * k) for r, h in ((0, .012), (.044, .002), (.050, 0), (.052, .008), (.050, .018), (.042, .026), (.028, .044), (.021, .068), (.019, .084), (.0185, .090))], (0, y, 0), UP, 32, 'brass')
    g.lathe([(r * k, h * k) for r, h in ((.018, .086), (.031, .090), (.034, .095), (.031, .100), (.018, .103))], (0, y, 0), UP, 28, 'gold'); g.ball((0, y + .126 * k, 0), .031 * k, 'brass', n=24)
    g.ball((0, y - .004, 0), .011, 'black', n=12); return g

ALL = {k: f for k, f in dict(globals()).items() if k.startswith('bell_')}
def made(name): r = Shape(); r.put(ALL[name](), None, bike.BARS - bike.NECK); return r
if __name__ == '__main__':
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'plain'): paint.pictures(m)
    for n in sys.argv[2].split(',') if len(sys.argv) > 2 else ALL: g = made(n); print(n, g.save(f'{sys.argv[1]}/bike/{n}/{n}.glb', reach=.05), g.behind(), flush=True)
