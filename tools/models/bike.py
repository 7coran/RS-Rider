"""The rider's bike in four shapes, one for each two tiers: python3 bike.py CONTENT.  Parts are packs of their own under bike/, each with its origin where
it turns, in the axes and at the points of Game/Bicycle.cs. `tier` and `tier_trim` are swapped by the game for the metal of what is worn.
    1 bronze, iron       what a smith makes who has heard of bikes: round tubes, sleeves with rivets, wooden rims, a sprung leather saddle
    2 steel, mithril     a knight's: angular tubes, a shield on the head tube, steel rims
    3 adamant, rune      fast: deep tubes with an inlaid line, deep rims
    4 dragon, hellforged horned and clawed, scales along the top tube, rims with teeth
"""
import sys
from kit import *
R, CRANK = 0.31, 0.15
BOTTOM, REAR, FRONT, SADDLE = V(0, 0.265, -0.02), V(0, R, -0.40), V(0, R, 0.55), V(0, 0.845, -0.20)
SEAT, HEAD, NECK, BARS = V(0, 0.70, -0.155), V(0, 0.735, 0.385), V(0, 0.62, 0.425), V(0, 0.815, 0.44)
STEER = unit(HEAD - NECK)
x = lambda s, a=1.0: V(s * a, 0, 0)
def between(a, b, t): return a + (b - a) * t
def inplane(ahead): return basis(ahead)   # columns: across, in the plane of the bike, along


def sleeve(g, a, b, r, mat='tier_trim', rivets=3, long=0.05):
    """a collar round the tube that starts at a"""
    d = unit(b - a); g.sweep([a, a + d * long * 0.15, a + d * long * 0.85, a + d * long], ROUND(14), np.array([1.0, 1.10, 1.10, 1.0]) * r * 2, mat)
    B = basis(d)
    for k in range(rivets):
        for s in (-1, 1): q = B @ V(math.cos(0.0) * s, 0, 0); g.rivet(a + d * long * (0.28 + 0.44 * k / max(rivets - 1, 1)) + q * r * 1.09, q, 0.0038)
def spike(g, at, way, long, thick, mat, n=8, bend=0.35, side=(1, 0, 0)):
    w = unit(np.array(way, float)); b = unit(np.cross(w, side)); t = np.linspace(0, 1, 6); p = [np.array(at) + w * long * i + b * long * bend * i * i for i in t]
    g.sweep(p, ROUND(n), np.array([1, .86, .68, .48, .26, .02]) * thick, mat, dome=0)


def frame(k):
    g = Shape(); T, M = 'tier', 'tier_trim'
    down, up, top = NECK + V(0, 0.018, -0.008), SEAT + V(0, 0.03, -0.012), HEAD - STEER * 0.012
    tail = lambda s: REAR + x(s, 0.062)
    if k == 1:
        g.sweep([BOTTOM, down], ROUND(16), [0.046, 0.050], T).sweep([BOTTOM, up], ROUND(16), [0.040, 0.036], T).sweep([SEAT, top], ROUND(16), [0.034, 0.038], T)
        g.sweep([NECK - STEER * 0.022, HEAD + STEER * 0.018], ROUND(18), 0.056, T)
        for a, b, r in ((BOTTOM + unit(down - BOTTOM) * 0.028, down, 0.0236), (down - unit(down - BOTTOM) * 0.078, BOTTOM * 2 - down, 0), (SEAT + unit(top - SEAT) * 0.015, top, 0.0178), (top - unit(top - SEAT) * 0.068, None, 0), (BOTTOM + unit(up - BOTTOM) * 0.03, up, 0.0205), (up - unit(up - BOTTOM) * 0.075, None, 0)):
            if r: sleeve(g, a, b, r)
        for a, b, r in ((down, BOTTOM, 0.0252), (top, SEAT, 0.0192), (up, BOTTOM, 0.0186)): sleeve(g, a + unit(b - a) * 0.022, b, r)
        for e in (NECK - STEER * 0.022, HEAD + STEER * 0.004): g.sweep([e, e + STEER * 0.004, e + STEER * 0.012, e + STEER * 0.016], ROUND(18), [0.058, 0.066, 0.066, 0.058], M)
        for s in (-1, 1):
            g.sweep(curve([BOTTOM + x(s, 0.022) + V(0, 0, -0.018), BOTTOM + x(s, 0.044) + V(0, 0.015, -0.17), tail(s)], 6), ROUND(10), [0.026, 0.022, 0.020], T)
            g.sweep(curve([SEAT + x(s, 0.012) + V(0, -0.02, -0.012), SEAT + x(s, 0.042) + V(0, -0.15, -0.085), tail(s)], 6), ROUND(10), [0.021, 0.018, 0.017], T)
        # wound with cord where the legs rub
        a, b = between(SEAT, top, 0.40), between(SEAT, top, 0.62); g.sweep([a, b], ROUND(14), 0.0385, 'rope')
        for e in (a, b): g.sweep([e - V(0, 0, 0.004), e + V(0, 0, 0.004)], ROUND(14), 0.042, 'dark_leather')
    if k == 2:
        H = np.array([(1, -.34), (1, .34), (.52, 1), (-.52, 1), (-1, .34), (-1, -.34), (-.52, -1), (.52, -1)])
        g.sweep([BOTTOM, between(BOTTOM, down, .15), between(BOTTOM, down, .85), down], H, [(0.050, .050), (0.046, .060), (0.044, .062), (0.050, .054)], T).sweep([BOTTOM, up], H, [(0.040, .050), (0.034, .036)], T).sweep([SEAT, top], H, [(0.030, .038), (0.036, .046)], T)
        g.sweep([NECK - STEER * 0.022, HEAD + STEER * 0.018], H, [(0.054, .060), (0.050, .056)], T)
        for s in (-1, 1):
            g.sweep(curve([BOTTOM + x(s, 0.022) + V(0, 0, -0.018), BOTTOM + x(s, 0.044) + V(0, 0.012, -0.17), tail(s)], 5), H, [(0.022, .034), (0.018, .028), (0.014, .024)], T)
            g.sweep([SEAT + x(s, 0.012) + V(0, -0.012, -0.012), SEAT + x(s, 0.044) + V(0, -0.10, -0.068), tail(s)], H, [(0.018, .024), (0.014, .020), (0.013, .020)], T)
            # plates over the corners, with rivets
            for c, a, b, r in ((BOTTOM, down, up, 0.024), (SEAT, top, BOTTOM, 0.0175), (HEAD, SEAT, None, 0.0235)):
                if b is None: continue
                u, w = unit(a - c), unit(b - c); P = [c - (u + w) * 0.012, c + u * 0.10, c + u * 0.082 + w * 0.016, c + (u + w) * 0.034, c + w * 0.082 + u * 0.016, c + w * 0.10]; m = np.array([(0, 0, 1), (0, 1, 0), (s, 0, 0)], float).T
                g.plate([(p[2] - c[2], p[1] - c[1]) for p in P], 0.005, M, m, c + x(s, r), 0.0016)
                for p in (P[1] * .86 + c * .14, P[5] * .86 + c * .14, c + (u + w) * 0.012): g.rivet(V(s * (r + 0.0022), p[1], p[2]), (s, 0, 0), 0.004, T)
        # a bright band and the shield in front
        for t in (.30, .70): a = between(BOTTOM, down, t); d = unit(down - BOTTOM); g.sweep([a - d * .006, a - d * .004, a + d * .004, a + d * .006], H, [(0.046, .062), (0.050, .067), (0.050, .067), (0.046, .062)], M)
        B = np.stack([V(1, 0, 0), STEER, np.cross(V(1, 0, 0), STEER)], 1); B[:, 2] *= np.sign(B[2, 2]); c = between(NECK, HEAD, 0.52) + unit(np.cross(V(1, 0, 0), STEER)) * np.sign(B[2, 2]) * 0
        o = unit(V(0, -STEER[2], STEER[1])) ; o = o if o[2] > 0 else -o; B = np.stack([V(1, 0, 0), STEER, o], 1); shield = np.array([(-.031, .030), (-.016, .034), (0, .042), (.016, .034), (.031, .030), (.030, -.004), (.018, -.032), (0, -.048), (-.018, -.032), (-.030, -.004)])
        g.plate(shield, 0.007, M, B, c + o * 0.031, 0.002, bulge=0.004).plate(shield * 0.78, 0.007, T, B, c + o * 0.034, 0.002, bulge=0.004).plate([(-.0035, -.026), (.0035, -.026), (.0035, .006), (.013, .006), (.013, .013), (.0035, .013), (.0035, .024), (-.0035, .024), (-.0035, .013), (-.013, .013), (-.013, .006), (-.0035, .006)], 0.005, M, B, c + o * 0.041, 0.001)
    if k == 3:
        W = np.array([(.30, 1), (.72, .72), (1, .30), (.92, -.25), (.62, -.75), (.24, -1), (-.24, -1), (-.62, -.75), (-.92, -.25), (-1, .30), (-.72, .72), (-.30, 1)])
        g.sweep(curve([BOTTOM + V(0, .004, .01), between(BOTTOM, down, .5) + V(0, -.006, .004), down], 6), W[::-1] * (1, -1), [(0.050, .078), (0.042, .088), (0.046, .082)], T)
        g.sweep(curve([BOTTOM, between(BOTTOM, up, .55) + V(0, 0, -.010), up + V(0, .012, -.004)], 6), W[::-1] * (1, -1), [(0.044, .070), (0.034, .066), (0.032, .052)], T).sweep(curve([SEAT + V(0, .006, 0), between(SEAT, top, .5) + V(0, .001, 0), top], 5), W, [(0.026, .040), (0.030, .044), (0.038, .060)], T)
        g.sweep([NECK - STEER * 0.024, between(NECK, HEAD, .5), HEAD + STEER * 0.02], W[::-1] * (1, -1), [(0.050, .080), (0.044, .092), (0.048, .074)], T)
        for s in (-1, 1):
            g.sweep(curve([BOTTOM + x(s, 0.020) + V(0, .004, -0.018), BOTTOM + x(s, 0.044) + V(0, 0.014, -0.17), tail(s)], 6), W, [(0.020, .046), (0.015, .036), (0.013, .026)], T)
            g.sweep(curve([between(BOTTOM, up, .78) + x(s, 0.010) + V(0, 0, -0.02), between(BOTTOM, up, .62) + x(s, 0.046) + V(0, 0, -0.105), tail(s)], 6), W, [(0.016, .034), (0.013, .028), (0.012, .024)], T)
            # inlaid lines, with a diamond at the ends
            for a, b, w, off in ((between(BOTTOM, down, .20), between(BOTTOM, down, .84), .0215, V(0, -.004, .003)), (between(BOTTOM, up, .24), between(BOTTOM, up, .72), .0175, V(0, 0, -.008))):
                p = np.linspace(0, 1, 9); L = [between(a, b, t) + off * math.sin(math.pi * min(1, max(0, .5 + (t - .5) * .8))) + x(s, w) for t in p]; g.sweep(L, SQUARE(.4), (0.0055, 0.0075), M)
                B = basis(b - a)
                for e in (L[0], L[-1]): m = np.stack([B[:, 2], B[:, 1] * s, V(s, 0, 0)], 1); g.plate([(-.014, 0), (0, -.009), (.014, 0), (0, .009)], .007, M, m, e, .0015)
        o = unit(V(0, -STEER[2], STEER[1])); o = o if o[2] > 0 else -o; B = np.stack([V(1, 0, 0), STEER, o], 1); c = between(NECK, HEAD, .55) + o * .046
        g.plate([(0, .040), (-.017, .012), (-.010, -.008), (0, -.040), (.010, -.008), (.017, .012)], .008, M, B, c, .002, bulge=.004)
    if k == 4:
        W = np.array([(.22, 1), (.80, .45), (1, -.05), (.75, -.62), (.20, -1), (-.20, -1), (-.75, -.62), (-1, -.05), (-.80, .45), (-.22, 1)])
        spine = curve([SEAT + V(0, .004, 0), between(SEAT, top, .35) + V(0, .018, 0), between(SEAT, top, .75) + V(0, .016, 0), top + V(0, -.004, 0)], 6)
        belly = curve([BOTTOM + V(0, .006, 0), between(BOTTOM, down, .35) + V(0, -.020, .018), between(BOTTOM, down, .75) + V(0, -.012, .010), down], 6)
        g.sweep(belly, W, [(0.050, .070), (0.048, .078), (0.042, .066), (0.048, .062)], T).sweep(curve([BOTTOM, between(BOTTOM, up, .5) + V(0, 0, -.016), up], 6), W, [(0.044, .060), (0.034, .046), (0.034, .042)], T).sweep(spine, W, [(0.030, .040), (0.032, .042), (0.036, .052)], T)
        g.sweep([NECK - STEER * 0.024, HEAD + STEER * 0.02], W, [(0.054, .070), (0.050, .064)], T)
        for s in (-1, 1):
            g.sweep(curve([BOTTOM + x(s, 0.022) + V(0, 0, -0.018), BOTTOM + x(s, 0.046) + V(0, -0.006, -0.16), tail(s) + V(0, -.004, .02), tail(s)], 6), W, [(0.020, .040), (0.016, .030), (0.014, .026)], T)
            g.sweep(curve([SEAT + x(s, 0.012) + V(0, -0.012, -0.012), SEAT + x(s, 0.044) + V(0, -0.10, -0.095), tail(s)], 6), W, [(0.018, .030), (0.014, .026), (0.013, .022)], T)
            # scales laid over one another along the belly, a fin where the chain stays meet
            d = np.gradient(belly, axis=0)
            for i in range(3, len(belly) - 2, 2):
                B = basis(d[i]); m = np.stack([B[:, 1] * s, B[:, 2], V(s, 0, 0)], 1); m = turn(B[:, 1], s * 9) @ m; g.plate([(-.022, -.020), (.022, -.020), (.024, .002), (0, .030), (-.024, .002)], .005, M if i % 4 == 1 else T, m, belly[i] + x(s, .0225), .0015, bulge=.003, tint=0.92)
            spike(g, tail(s) + V(0, .012, -.012) + x(s, .004), (0, .35, -1), .070, .022, M, bend=-.35)
        d = np.gradient(spine, axis=0)
        for i in range(2, len(spine) - 2, 2): n = basis(d[i])[:, 1]; n = n if n[1] > 0 else -n; f = 1 - abs(i / len(spine) - .5) * .9; g.plate([(-.020, -.004), (.020, -.004), (.006, .012 * f + .004), (-.022, .034 * f)], .009, M, np.stack([unit(d[i]), n, np.cross(unit(d[i]), n)], 1), spine[i] + n * .017, .003)
        # a dragon's face on the head tube
        o = unit(V(0, -STEER[2], STEER[1])); o = o if o[2] > 0 else -o; B = np.stack([V(1, 0, 0), STEER, o], 1); c = between(NECK, HEAD, .5) + o * .034
        g.plate([(0, .046), (-.026, .034), (-.034, .010), (-.018, -.010), (-.013, -.046), (0, -.056), (.013, -.046), (.018, -.010), (.034, .010), (.026, .034)], .012, M, B, c, .003, bulge=.012)
        for s in (-1, 1): g.plate([(s * .007, .004), (s * .024, .016), (s * .022, .005)], .006, 'black', B, c + o * .0105, .001); spike(g, c + B @ V(s * .024, .032, -.004), B @ V(s * .55, 1, -.45), .085, .020, 'tier_trim', bend=.25, side=B @ V(0, .3, 1))
    # bottom bracket, dropouts, post and clamp are alike
    g.lathe([(0, -.044), (.026, -.044), (.030, -.040), (.030, .040), (.026, .044), (0, .044)], BOTTOM, n=22, mat='tier' if k < 3 else 'tier_trim')
    for s in (-1, 1): g.lathe([(0, -.006), (.017, -.006), (.019, -.003), (.019, .003), (.017, .006), (0, .006)], tail(s), n=16, mat='tier_trim'); g.lathe([(0, 0), (.0085, 0), (.0085, .006), (.005, .009), (0, .009)], tail(s) + x(s, .005), (s, 0, 0), 6, 'steel')
    post = unit(SADDLE - SEAT); foot = SEAT + V(0, 0.02, -0.006); hat = SADDLE - V(0, .034, 0); g.sweep([foot, hat], ROUND(14), .026, 'steel' if k < 3 else 'black'); d = unit(hat - foot); g.sweep([foot, foot + d * .004, foot + d * .016, foot + d * .020], ROUND(16), [.036, .042, .042, .036], 'tier_trim')
    saddle(g, k); return g

def saddle(g, k):
    # an outline seen from above, over sections across it
    n = 18; t = np.linspace(0, 1, n); z = -.128 + t * .262; wide = np.interp(t, [0, .06, .22, .42, .62, .85, .96, 1], [.060, .108, .138, .096, .052, .040, .034, .016]); high = .004 * np.cos(t * 6.3) + np.interp(t, [0, .1, .5, 1], [.010, .006, -.002, -.006]); drop = np.interp(t, [0, .15, .5, 1], [.030, .040, .034, .018])
    c = np.array([(-1.0, -1), (-1.03, -.55), (-.93, -.12), (-.62, .06), (-.25, .02), (0, -.07), (.25, .02), (.62, .06), (.93, -.12), (1.03, -.55), (1.0, -1)]); A, uv = [], []
    for i in range(n):
        for a, b in c: A.append(SADDLE + V(a * wide[i] / 2 * (1 if b > -.9 else .93), high[i] + b * drop[i] if b < 0 else high[i] + b * .1, z[i])); uv.append((a * wide[i] / 2, z[i] + (b if b < -.3 else 0) * .02))
    m = len(c); T = []
    for i in range(n - 1):
        for j in range(m - 1): q = i * m + j; T += [(q, q + m, q + m + 1), (q, q + m + 1, q + 1)]
    for e, fl in ((0, 1), (n - 1, 0)): T += [((e * m), e * m + j, e * m + j + 1)[::1 if fl else -1] for j in range(1, m - 1)]
    low = [(i * m, i * m + m - 1, (i + 1) * m + m - 1) for i in range(n - 1)] + [(i * m, (i + 1) * m + m - 1, (i + 1) * m) for i in range(n - 1)]
    lea = 'leather' if k < 3 else 'dark_leather'; g.add(A, uv, T, lea); g.g -= 1; g.add(A, uv, low, 'dark_leather')
    for s in (-1, 1):
        g.sweep(curve([SADDLE + V(s * .012, -.018, .118), SADDLE + V(s * .021, -.034, .03), SADDLE + V(s * .021, -.034, -.05), SADDLE + V(s * .034, -.018, -.112)], 5), ROUND(8), .0075, 'steel')
        if k == 1:                                  # springs, and nails with broad heads
            a = SADDLE + V(s * .036, -.062, -.095); h = np.linspace(0, 1, 42); g.sweep([a + V(math.cos(q * 25) * .013, q * .040, math.sin(q * 25) * .013) for q in h], ROUND(6), .0055, 'steel'); g.sweep([a, SADDLE + V(s * .021, -.036, -.03)], ROUND(8), .008, 'steel')
        for i in (1, 3, 5) if k < 3 else (2,): g.rivet(SADDLE + V(s * wide[i] * .47, high[i] - drop[i] * .22, z[i]), (s, .5, 0), .0062 if k == 1 else .0045, 'brass' if k == 1 else 'tier_trim', 10)
    g.box((.05, .018, .05), SADDLE - V(0, .036, 0), 'steel', bevel=.004)
    if k == 4:
        for i, q in enumerate((-.118, -.086, -.054)): spike(g, SADDLE + V(0, -.002, q - .010), (0, .5, -1), .040 - i * .007, .018, 'tier_trim', bend=-.5)
    if k == 3: g.plate([(-.030, -.010), (.030, -.010), (.022, .012), (-.022, .012)], .006, 'tier_trim', at=SADDLE + V(0, -.010, -.128), bevel=.002)


def fork(k):
    """with stem, bars and brakes; origin where the steering turns, which is NECK"""
    g = Shape(); T, M = 'tier', 'tier_trim'; H = {1: ROUND(12), 2: np.array([(1, -.34), (1, .34), (.52, 1), (-.52, 1), (-1, .34), (-1, -.34), (-.52, -1), (.52, -1)]), 3: WING(12), 4: np.array([(.22, 1), (.80, .45), (1, -.05), (.75, -.62), (.20, -1), (-.20, -1), (-.75, -.62), (-1, -.05), (-.80, .45), (-.22, 1)])}[k]
    crown = NECK - STEER * .034; g.sweep([crown + STEER * .012, crown + STEER * .003, crown - STEER * .012], ROUND(16), [.050, .060, .054], M)
    for s in (-1, 1):
        foot = FRONT + x(s, .052); way = curve([crown + V(s * .012, 0, 0), crown + V(s * .046, -.022, .010), FRONT + V(s * .052, .13, -.052), foot], 6)
        g.sweep(way, H, {1: [.034, .031, .024, .020], 2: [(.030, .036), (.028, .038), (.018, .030), (.014, .022)], 3: [(.024, .050), (.022, .058), (.015, .046), (.012, .026)], 4: [(.032, .044), (.028, .046), (.020, .036), (.014, .024)]}[k], T)
        g.lathe([(0, -.006), (.015, -.006), (.017, -.003), (.017, .003), (.015, .006), (0, .006)], foot, n=16, mat=M); g.lathe([(0, 0), (.0085, 0), (.0085, .006), (.005, .009), (0, .009)], foot + x(s, .005), (s, 0, 0), 6, 'steel')
        if k == 1: a = way[7]; d = unit(way[8] - way[6]); g.sweep([a - d * .010, a - d * .007, a + d * .007, a + d * .010], ROUND(12), [.031, .036, .036, .030], M)
        if k == 2: a = way[8]; d = unit(way[9] - way[7]); g.sweep([a - d * .006, a - d * .004, a + d * .004, a + d * .006], H, [(.024, .036), (.028, .041), (.028, .041), (.024, .036)], M)
        if k == 3: L = way[5:14]; g.sweep(L + x(s, 1) * np.linspace(.0105, .0075, len(L))[:, None], SQUARE(.4), (.005, .006), M)
        if k == 4:
            for i, l in ((5, .05), (8, .042), (11, .032)): spike(g, way[i] + V(0, 0, -.012), (s * .12, .15, -1), l, .017, M, bend=.5)
    # stem and bars
    top = HEAD + STEER * .020; mid = BARS - V(0, 0, .072); mid = V(0, mid[1] - .002, mid[2]); metal = 'steel' if k < 3 else 'black'; g.sweep([top, top + STEER * .006, top + STEER * .012], ROUND(16), [.050, .046, .038], M)
    g.sweep([top + STEER * .008, mid], ROUND(14), .031, metal).sweep(curve([mid - V(0, .004, .008), mid + V(0, .004, .02), BARS], 4), ROUND(12) if k < 3 else SQUARE(.35), (.034, .030), M if k != 1 else metal).ball(mid, .0175, metal, 12)
    g.lathe([(0, -.022), (.018, -.022), (.021, -.019), (.021, .019), (.018, .022), (0, .022)], BARS, n=16, mat=M)
    B = lambda s, a, y, z: BARS + V(s * a, y, z)
    g.sweep(curve([B(-1, .172, 0, 0), B(-1, .08, 0, 0), B(1, .08, 0, 0), B(1, .172, 0, 0)], 4), ROUND(10), .0235, metal)
    tape = {1: 'leather', 2: 'leather', 3: 'dark_leather', 4: 'dark_leather'}[k]
    for s in (-1, 1):
        w = curve([B(s, .085, 0, 0), B(s, .150, 0, .002), B(s, .183, -.004, .020), B(s, .190, -.012, .072), B(s, .192, -.052, .100), B(s, .195, -.100, .070), B(s, .198, -.113, -.004), B(s, .199, -.113, -.030)], 7); n = len(w)
        # tape: wound, so its edge shows as a low step every centimetre
        z = np.arange(n) % 2; g.sweep(w, ROUND(10), .0285 + .0022 * z, tape, dome=.6)
        g.sweep([w[0] + V(-s * .004, 0, 0), w[0] + V(s * .006, 0, 0)], ROUND(12), .031, M)
        g.sweep([w[-1] + V(0, 0, .004), w[-1] - V(0, 0, .006)], ROUND(12), .032, M, dome=.4)
        # a hood to hold on to, and the lever under it
        g.sweep(curve([B(s, .188, -.002, .052), B(s, .189, .012, .090), B(s, .189, .034, .118), B(s, .189, .050, .124)], 4), ROUND(12), [(.034, .038), (.032, .042), (.030, .036), (.024, .024)], 'dark_leather', dome=.7)
        g.sweep(curve([B(s, .189, .012, .124), B(s, .191, -.030, .142), B(s, .193, -.075, .136), B(s, .194, -.108, .116)], 4), SQUARE(.3), [(.016, .010), (.013, .008), (.012, .007), (.010, .005)], 'steel' if k < 4 else M)
        g.lathe([(0, -.018), (.007, -.018), (.007, .018), (0, .018)], B(s, .189, .010, .122), n=10, mat='steel')
        if k == 4: spike(g, B(s, .189, .056, .124), (0, 1, .55), .050, .020, M, bend=-.5)
    if k == 1:                                      # a bell
        c = BARS + V(.055, .030, 0); g.lathe([(.022, 0), (.0225, .003), (.019, .011), (.010, .017), (0, .019)], c, (0, 1, 0), 18, 'brass'); g.tube(BARS + V(.055, .008, 0), c, .008, 'steel'); g.rivet(c + V(0, .0185, 0), (0, 1, 0), .004, 'steel')
    # a brake over the wheel
    a = crown - STEER * .004 + V(0, 0, .034); g.lathe([(0, -.008), (.010, -.008), (.010, .008), (0, .008)], a, (0, 0, 1), 12, 'steel')
    for s in (-1, 1): g.sweep(curve([a, a + V(s * .032, -.010, 0), a + V(s * .036, -.034, -.002), a + V(s * .020, -.050, -.004)], 3), SQUARE(.3), (.012, .010), 'steel')
    g.at = [q - NECK for q in g.at]; return g


def wheel(k, rear):
    """round its own axle; tyre 28 mm. The rear one has room for the sprockets."""
    g = Shape(); M = 'tier_trim'; ring = lambda prof, mat, n=56: g.lathe(prof if prof[0][0] < prof[len(prof) // 2][0] else prof[::-1], n=n, mat=mat)
    r = R; tyre = [(r - .0245, -.0085), (r - .019, -.0135), (r - .010, -.0140), (r - .003, -.0088), (r, 0), (r - .003, .0088), (r - .010, .0140), (r - .019, .0135), (r - .0245, .0085)]; ring(tyre, 'rubber')
    o = r - .0215
    if k == 1: ring([(o, -.012), (o + .001, -.0148), (o - .020, -.0148), (o - .025, -.010), (o - .025, .010), (o - .020, .0148), (o + .001, .0148), (o, .012)], 'wood'); g.uv[-1] = g.uv[-1][:, ::-1]; inner = o - .024
    if k == 2: ring([(o + .001, -.0125), (o - .002, -.0138), (o - .013, -.0138), (o - .027, -.0060), (o - .030, 0), (o - .027, .0060), (o - .013, .0138), (o - .002, .0138), (o + .001, .0125)], 'tier'); inner = o - .029
    if k == 3: ring([(o + .001, -.0125), (o - .002, -.0142), (o - .020, -.0150), (o - .050, -.0085), (o - .060, 0), (o - .050, .0085), (o - .020, .0150), (o - .002, .0142), (o + .001, .0125)], 'tier'); inner = o - .058
    if k == 4: ring([(o + .001, -.0125), (o - .002, -.0145), (o - .018, -.0145), (o - .034, -.0070), (o - .038, 0), (o - .034, .0070), (o - .018, .0145), (o - .002, .0145), (o + .001, .0125)], 'tier'); inner = o - .036
    at = lambda a, q, s=0.0: V(s, math.cos(a) * q, math.sin(a) * q)
    if k == 1:
        for i in range(8):                          # iron straps over the joints of the wood
            a = i * math.pi / 4 + .2; m = basis(at(a, 1)); q = np.stack([np.cross(at(a, 1), V(1, 0, 0)), at(a, 1), V(1, 0, 0)], 1)
            for s in (-1, 1): g.plate([(-.009, -.013), (.009, -.013), (.009, .009), (-.009, .009)], .003, 'tier', np.stack([np.cross(at(a, 1), V(s, 0, 0)), at(a, 1), V(s, 0, 0)], 1), at(a, o - .011, s * .0152), .0008); g.rivet(at(a, o - .012, s * .0166), (s, 0, 0), .0034, 'steel')
    if k == 3:
        for s in (-1, 1): g.lathe([(o - .030, -.0008), (o - .030, .0012), (o - .036, .0012), (o - .036, -.0008)], x(s, .0125), (s, 0, 0), 56, M)
        for i in range(9): a = i * 2 * math.pi / 9; [g.plate([(0, .011), (-.007, 0), (0, -.011), (.007, 0)], .003, M, np.stack([np.cross(at(a, 1), V(s, 0, 0)), at(a, 1), V(s, 0, 0)], 1) @ np.eye(3), at(a, o - .014, s * .0150), .001) for s in (-1, 1)]
    if k == 4:
        for i in range(20):
            a = i * 2 * math.pi / 20; q = np.stack([np.cross(at(a, 1), V(1, 0, 0)), at(a, 1), V(1, 0, 0)], 1); g.plate([(-.026, .006), (.020, .006), (.004, -.010), (-.010, -.034)], .011, M, q, at(a, inner + .002), .003)
    # hub: flanges, a barrel, axle ends; the rear one is pushed over by the sprockets
    c = -.007 if rear else 0; f = .024
    g.lathe([(0, c - f - .006), (.012, c - f - .006), (.021, c - f - .003), (.021, c - f + .002), (.0125, c - f + .007), (.0115, c), (.0125, c + f - .007), (.021, c + f - .002), (.021, c + f + .003), (.012, c + f + .006), (0, c + f + .006)], n=20, mat='tier' if k > 1 else 'steel'); g.lathe([(0, -.056), (.007, -.056), (.007, .056), (0, .056)], n=10, mat='steel')
    if k < 4:
        n = {1: 20, 2: 24, 3: 16}[k]
        for i in range(n):
            a = i * 2 * math.pi / n; b = a + (.50 if i % 4 < 2 else -.50) * (1 if k < 3 else .7); s = c + (f if i % 2 else -f); wide = {1: .0046, 2: .0036, 3: (.0026, .0070)}[k]; p, q = at(b, .0185, s), at(a, inner + .002, s * .10); g.sweep([p, q], ROUND(5) if k < 3 else SQUARE(.3), wide, 'steel' if k < 3 else 'black', ends=False)
            g.sweep([between(q, p, .055), q], ROUND(6), .0072 if k < 3 else .006, 'brass' if k == 1 else 'steel', ends=False)
    else:
        for i in range(6):                          # claws from the hub out to the rim
            a = i * math.pi / 3; way = curve([at(a - .55, .017, c * .6), at(a - .30, .085, c * .4), at(a - .06, .165, 0), at(a + .02, inner + .006, 0)], 5); g.sweep(way, SQUARE(.45), [(.030, .036), (.020, .030), (.014, .024), (.012, .046)], 'tier')
            g.sweep(way[4:12] + V(0, 0, 0), SQUARE(.45), [(.028, .010), (.018, .006)], M)
    # a valve: nobody rides without one
    g.tube(at(.13, inner + .004), at(.13, inner - .020), .005, 'brass', n=6)
    return g


def ring(k):
    """right crank arm with its chainrings, round the bottom bracket; hangs down at rest"""
    g = Shape(); n = 44; a = np.arange(n * 2) * math.pi / n; c = .048
    def toothed(r, z, mat, holes): g.plate([(math.cos(q) * (r + (.0035 if i % 2 else -.0015)), math.sin(q) * (r + (.0035 if i % 2 else -.0015))) for i, q in enumerate(a)], .0045, mat, np.stack([V(0, 1, 0), V(0, 0, 1), V(1, 0, 0)], 1), V(z, 0, 0), .001, holes=holes)
    hole = lambda r, m=40: [(math.cos(q) * r, math.sin(q) * r) for q in np.arange(m) * 2 * math.pi / m]
    toothed(.078, c + .006, 'tier', [hole(.060)]); toothed(.058, c - .003, 'steel', [hole(.047)])
    for i in range(5):
        q = i * 2 * math.pi / 5 + (math.pi if k < 9 else 0); d = V(0, math.cos(q), math.sin(q)); m = np.stack([np.cross(d, V(1, 0, 0)), d, V(1, 0, 0)], 1)
        shape = {1: [(-.009, .010), (-.006, .064), (.006, .064), (.009, .010)], 2: [(-.012, .010), (-.0045, .045), (-.009, .064), (.009, .064), (.0045, .045), (.012, .010)], 3: [(-.010, .010), (-.013, .040), (-.005, .066), (.005, .066), (.013, .040), (.010, .010)], 4: [(-.012, .008), (-.014, .034), (.002, .068), (.007, .066), (.003, .034), (.012, .008)]}[k]
        g.plate(shape, .008, 'tier_trim' if k > 1 else 'tier', m, V(c + .001, 0, 0), .002); g.lathe([(0, 0), (.0052, 0), (.0052, .003), (.003, .004), (0, .004)], d * .0615 + V(c + .006, 0, 0), (1, 0, 0), 8, 'steel')
    crank(g, k, 1); return g
def crank(g, k, s):
    c = .058; H = {1: ROUND(10), 2: SQUARE(.35), 3: SQUARE(.5), 4: SQUARE(.45)}[k]
    g.sweep([V(s * (c - .002), .010, 0), V(s * c, -.01, 0), V(s * (c + .004), -CRANK * .5, 0), V(s * (c + .009), -CRANK * .93, 0), V(s * (c + .009), -CRANK - .009, 0)], H, [(.018, .030), (.018, .034), (.014, .024), (.013, .024), (.013, .020)], 'tier')
    g.lathe([(0, -.016), (.018, -.016), (.021, -.012), (.021, .007), (.017, .011), (.008, .012), (0, .010)], V(s * c, 0, 0), (s, 0, 0), 18, 'tier_trim'); g.lathe([(0, -.009), (.0125, -.009), (.014, -.006), (.014, .006), (.0125, .009), (0, .009)], V(s * (c + .009), -CRANK, 0), (s, 0, 0), 14, 'tier')
    if k == 4: spike(g, V(s * (c + .009), -CRANK - .006, 0), (0, -1, 0), .026, .014, 'tier_trim', bend=0)
def arm(k): g = Shape(); crank(g, k, -1); return g
def pedal(k, s=1):
    """level, its axle towards the crank; the foot stands on y = 0.010"""
    g = Shape(); g.lathe([(0, -.036), (.0055, -.036), (.0055, .034), (0, .034)], n=8, mat='steel'); g.lathe([(0, -.030), (.010, -.030), (.011, .026), (0, .026)], n=12, mat='steel')
    if k == 1:
        for z in (-.036, 0, .036): g.box((.066, .017, .018), (0, 0, z), 'wood', bevel=.003)
        for q in (-.030, .030): g.box((.008, .022, .100), (q, 0, 0), 'tier', bevel=.002)
    else:
        P = {2: [(-.034, -.040), (.034, -.040), (.034, .040), (-.034, .040)], 3: [(-.032, -.030), (-.020, -.044), (.020, -.044), (.032, -.030), (.032, .030), (.020, .044), (-.020, .044), (-.032, .030)], 4: [(-.034, -.030), (-.016, -.042), (.016, -.042), (.034, -.030), (.030, .030), (.036, .052), (.012, .042), (-.012, .042), (-.036, .052), (-.030, .030)]}[k]
        g.plate(P, .014, 'tier', np.stack([V(1, 0, 0), V(0, 0, 1), V(0, 1, 0)], 1), bevel=.003, holes=[[(q[0] * .60, q[1] * .60) for q in P[:4] if 1] if k == 2 else [(-.017, -.022), (.017, -.022), (.017, .022), (-.017, .022)]])
        for a in (-.026, .026):
            for b in (-.030, .030): g.rivet((a, .007, b), (0, 1, 0), .0032, 'steel', 6); g.rivet((a, -.007, b), (0, -1, 0), .0032, 'steel', 6)
    return g


def sprockets(k):
    """turn with the rear wheel"""
    g = Shape(); a = np.arange(36) * math.pi / 18
    for i in range(7): r = .049 - i * .0052; g.plate([(math.cos(q) * (r + (.0022 if j % 2 else -.0022)), math.sin(q) * (r + (.0022 if j % 2 else -.0022))) for j, q in enumerate(a)], .0024, 'steel' if i % 3 else 'tier', np.stack([V(0, 1, 0), V(0, 0, 1), V(1, 0, 0)], 1), V(.026 + i * .0042, 0, 0), .0006, holes=[[(math.cos(q) * .010, math.sin(q) * .010) for q in np.arange(10) * math.pi / 5]])
    g.lathe([(0, .024), (.013, .024), (.013, .054), (.009, .057), (0, .057)], n=12, mat='steel'); return g
def chain(k):
    """the chain as it runs, and the changer that keeps it tight; stands still"""
    g = Shape(); X = .044; o = REAR + V(X, 0, 0); c = BOTTOM + V(.054, 0, 0); r1, r2 = .0405, .079; up, low = o + V(.004, -.074, .010), o + V(.004, -.128, .034); rj = .0145
    tang = lambda a, ra, b, rb, side: (lambda d: (a + (d * ((ra - rb) / np.linalg.norm(b - a)) + V(0, -d[2], d[1]) * side * math.sqrt(1 - ((ra - rb) / np.linalg.norm(b - a)) ** 2)) * ra * 1, b + (d * ((ra - rb) / np.linalg.norm(b - a)) + V(0, -d[2], d[1]) * side * math.sqrt(1 - ((ra - rb) / np.linalg.norm(b - a)) ** 2)) * rb))(unit((b - a) * V(0, 1, 1)))
    arc = lambda m, r, a, b, n: [m + V(0, math.cos(q), math.sin(q)) * r for q in np.linspace(a, b, n)]; ang = lambda m, p: math.atan2(p[2] - m[2], p[1] - m[1])
    p0, p1 = tang(o, r1, c, r2, -1); p0, p1 = (p0, p1) if p0[1] > o[1] else tang(o, r1, c, r2, 1)
    q0, q1 = tang(c, r2, low, rj, 1); q0, q1 = (q0, q1) if q0[1] < c[1] else tang(c, r2, low, rj, -1)
    a1, a2 = ang(c, p1), ang(c, q0); a2 += 2 * math.pi if a2 < a1 else 0; way = [between(p0, p1, t) for t in np.linspace(0, 1, 8)] + arc(c, r2, a1, a2, 14)[1:-1] + [between(q0, q1, t) for t in np.linspace(0, 1, 8)]
    b1 = ang(low, q1); way += arc(low, rj, b1, b1 - 2.2, 5)[1:]; way += arc(up, rj, 1.9, 0.2 - .6, 4); b2 = ang(o, p0); way += arc(o, r1, -math.pi - .5, b2 - (2 * math.pi if b2 > 0 else 0), 12)[1:]
    way = np.array(way); L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(way, axis=0), axis=1))]); n = int(L[-1] / .0125); P = np.stack([np.interp(np.arange(n) * L[-1] / n, L, way[:, i]) for i in range(3)], 1)
    for i in range(n):
        a, b = P[i], P[(i + 1) % n]; e = (.0072 if i % 2 else .0046); g.sweep([a - (b - a) * .10, a + (b - a) * 1.10], SQUARE(.3), (e, .0078), 'steel' if i % 2 else 'black')
    # cage, two little wheels, the arm to the frame
    m = lambda s: np.stack([V(0, 1, 0), V(0, 0, 1), V(1, 0, 0)], 1); d = unit(low - up); w = V(0, -d[2], d[1]); Q = [up - d * .012 + w * .008, up - d * .012 - w * .008, low + d * .012 - w * .008, low + d * .012 + w * .008]
    for z in (-.008, .008): g.plate([(q[1] - up[1], q[2] - up[2]) for q in Q], .003, 'tier' if z > 0 else 'steel', m(1), up + V(z, 0, 0), .001)
    for p in (up, low): g.lathe([(0, -.004), (.0135, -.004), (.0135, .004), (0, .004)], p, n=12, mat='black'); g.rivet(p + V(.009, 0, 0), (1, 0, 0), .0045, 'steel')
    g.sweep(curve([REAR + V(.064, -.012, 0), REAR + V(.070, -.040, -.012), up + V(.018, .006, -.006), up + V(.010, 0, 0)], 4), SQUARE(.4), [(.016, .024), (.018, .030), (.014, .022)], 'tier'); return g


PARTS = dict(frame=frame, fork=fork, front=lambda k: wheel(k, False), rear=lambda k: wheel(k, True), ring=ring, arm=arm, pedal=pedal, sprockets=sprockets, chain=chain)


def tiers():
    """nothing to look at: it carries the sixteen metals"""
    g = Shape()
    for i, t in enumerate(paint.TIERS): g.box((.01, .01, .01), (i * .02, 0, 0), t); g.box((.01, .01, .01), (i * .02, .02, 0), t + '_trim')
    return g


if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else None
    for m in ('metal', 'leather', 'rubber', 'wood', 'rope'): paint.pictures(m)
    def one(a): name, k = a; return f'{name}_{k}', PARTS[name](k).save(f'{to}/bike/{name}_{k}/{name}_{k}.glb', reach=.05)
    todo = [(n, k) for n in PARTS for k in (1, 2, 3, 4) if not only or n in only or f'{n}_{k}' in only]
    with Pool(4) as p: print(p.map(one, todo, chunksize=1))
    if not only: tiers().save(f'{to}/bike/tiers/tiers.glb')
