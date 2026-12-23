"""The fifteen tabs, and what stands round the map: the orbs' signs and the compass."""
from ui_pen import *
from ui_skills import heart
from ui_small import star4


def combat():
    p = Pic()
    def one():
        q = Pic(); q.rod(17, -8, 17, ['#eef2f4', '#a9b0b6', '#61676d']); q.dots('#eef2f4', (18, 0)); q.dots('#a9b0b6', (18, 1))
        q.line([(2, 10), (8, 16)], '#ffe06a', w=1); q.line([(2, 11), (7, 16)], '#94690e'); q.rod(17, -16, -10, ['#a87842', '#5a3618']); q.dots('#e8c048', (0, 17), (1, 17), (0, 18), (1, 18)); q.dots('#94690e', (1, 18))
        return q
    a = one(); p.lay(shift(a.mirror(), -21, 0)); p.lay(a, over='#1a1712'); return p.edge().shadow(24, 24)


def skills():
    p = Pic()
    for i, (h, c) in enumerate(((11, RED), (18, GREEN), (14, BLUE))):
        x = 1 + i * 6; p.box(x, 20 - h, x + 4, 19, c, deep=3); p.line([(x, 20 - h), (x + 4, 20 - h)], c[4])
    return p.edge().shadow(24, 24)


def quests():
    p = Pic(); star4(p, 10, 10, 10, 5.2, '#b4d0ff', '#2c4ca8'); p.ball(10, 10, 1.6, ['#d8e6ff', '#ffffff']); return p.edge().shadow(24, 24)


def inventory():
    p = Pic(); c = ramp('#33200e', '#7c552a', '#bd8f55')
    p.line(curve((6, 4), (6, 0), (13, 0), (13, 4)), c[2], w=2)
    p.box(0, 11, 4, 18, c, deep=2); p.box(15, 11, 19, 18, c[:4], deep=2)
    p.poly([(3, 4), (6, 2), (13, 2), (16, 4), (17, 19), (15, 20), (4, 20), (2, 19)], c, deep=5, over=c[0])
    p.poly([(4, 3), (15, 3), (17, 8), (13, 11), (6, 11), (2, 8)], c[1:], deep=3, over=c[0]); p.poly([(5, 13), (14, 13), (14, 18), (5, 18)], c, deep=2, over=c[0])
    p.box(9, 9, 10, 14, '#5a3a1a'); p.box(8, 11, 11, 13, GOLD, 'slope'); p.box(9, 12, 10, 12, '#5e3f06')
    return p.edge().shadow(24, 24)


def worn():
    p = Pic(); c = STEEL
    p.poly([(4, 9), (15, 9), (16, 12), (14, 14), (13, 20), (5, 20), (5, 14), (2, 12)], c, deep=5); p.line([(9, 11), (9, 19)], c[1]); p.line([(5, 18), (13, 18)], GOLD[2])
    p.poly(curve((9, 0), (13, 2), (13, 8), (9, 9), (5, 8), (5, 2), closed=True), c, deep=4, over='#24262a'); p.line([(6, 4), (12, 4)], '#14120f'); p.line([(9, 4), (9, 7)], '#14120f'); p.line([(9, 0), (9, 2)], RED[3])
    q = Pic(); q.poly([(12, 9), (15, 8), (20, 9), (20, 14), (16, 20), (12, 14)], BLUE, deep=4); q.line([(16, 9), (16, 18)], GOLD[3]); q.line([(13, 12), (19, 12)], GOLD[3]); p.lay(q, over='#14120f')
    return p.edge().shadow(24, 24)


def prayer():
    p = Pic(); p.star(10, 10, 7.6, 3.2, 4, '#e0d6ac', '#9c8f5c', turn=-45); p.star(10, 10, 10, 2.6, 4, '#ffffff', '#d0c794'); p.ball(10, 10, 2, ['#ffffff', '#ffffff']); return p.edge().shadow(24, 24)


def magic():
    p = Pic(); c = ramp('#1b2150', '#3c4c9c', '#7f94da')
    p.poly([(4, 1), (19, 1), (19, 18), (17, 20), (3, 20)], '#e4dcbc')
    for y in (18, 19): p.line([(4, y), (17, y)], '#b0a47c' if y == 19 else '#d4c89c')
    p.line([(18, 3), (18, 18)], '#b0a47c')
    p.poly([(1, 1), (16, 0), (16, 17), (1, 18)], c, 'slope'); p.line([(1, 1), (1, 19)], c[0]); p.line([(2, 19), (3, 20), (17, 20)], c[1]); p.line([(4, 1), (4, 17)], c[0]); p.line([(5, 1), (5, 17)], c[3])
    p.star(11, 9, 5, 1.8, 4, '#fff08a', '#d49c20'); p.dots('#ffffff', (11, 9))
    p.dots(GOLD[2], (7, 2), (15, 2), (7, 16), (15, 15), (8, 2), (14, 2), (8, 16), (14, 15), (7, 3), (15, 3), (7, 15), (15, 14))
    return p.edge().shadow(24, 24)


def head(p, x, y, skin, hair, over=None):
    p.poly(curve((x, y - 5), (x + 4, y - 3), (x + 4, y + 1), (x + 2, y + 5), (x - 2, y + 5), (x - 4, y + 1), (x - 4, y - 3), closed=True), skin, deep=4, over=over)
    p.poly(curve((x - 4, y), (x - 5, y - 4), (x - 1, y - 7), (x + 4, y - 5), (x + 5, y)) + [(x + 3, y - 2), (x - 3, y - 3)], hair, deep=2)
    p.dots(INK, (x - 2, y), (x + 2, y)); p.dots('#5a2c16', (x - 1, y + 3), (x, y + 3), (x + 1, y + 3))


BROWNHAIR = ramp('#241206', '#5a3412', n=3); FAIRHAIR = ramp('#8a6416', '#e0c060', n=3)


def company():
    p = Pic(); p.poly([(8, 13), (17, 13), (20, 16), (20, 19), (8, 19)], ramp('#1e3c14', '#5c9a40', n=3), deep=3); head(p, 14, 7, SKIN, FAIRHAIR)
    q = Pic(); q.poly([(3, 15), (9, 15), (13, 18), (13, 20), (0, 20), (0, 18)], ramp('#6a120c', '#d04a3a', n=3), deep=3); head(q, 6, 9, SKIN, BROWNHAIR); p.lay(q, over='#14100c')
    return p.edge().shadow(24, 24)


def people():
    p = Pic(); p.oval(0, 0, 19, 19, ramp('#8a6206', '#e8bc1c', '#fff48a'), deep=6)
    for x in (6, 12): p.box(x, 5, x + 1, 8, INK)
    p.line([(4, 11), (4, 12), (6, 14), (8, 15), (11, 15), (13, 14), (15, 12), (15, 11)], INK); p.line([(7, 14), (12, 14)], INK)
    return p.edge().shadow(24, 24)


def rider():
    """A rider's bust: helmet with vents, jersey."""
    p = Pic(); p.poly([(5, 15), (14, 15), (19, 18), (19, 20), (0, 20), (0, 18)], ramp('#5a1408', '#c4482a', n=4), deep=3); p.line([(9, 17), (9, 20)], '#f0e4c0'); p.line([(10, 17), (10, 20)], '#c0b48c'); p.poly([(7, 13), (12, 13), (11, 16), (8, 16)], SKIN[1])
    p.poly(curve((5, 6), (14, 6), (14.5, 10), (12, 14), (7, 14), (4.5, 10), closed=True), SKIN[1:], deep=4); p.dots(INK, (7, 9), (12, 9)); p.dots('#5a2c16', (8, 12), (9, 12), (10, 12), (11, 12))
    p.poly(curve((2, 7), (3, 3), (9, 0), (15, 2), (17, 6)) + [(15, 7), (4, 7)], STEEL, deep=4, over='#2a2016')
    for x in (6, 9, 12): p.line([(x, 2), (x - 1, 5)], '#33363b')
    return p.edge().shadow(24, 24)


def logout():
    p = Pic(); p.box(0, 0, 12, 20, ramp('#2e2a24', '#6c655a', '#a49b8a'), deep=2); p.box(2, 2, 10, 20, '#0c0906')
    p.poly([(2, 2), (7, 4), (7, 21), (2, 20)], WOOD, 'slope'); p.line([(4, 4), (4, 19)], WOOD[1]); p.dots(GOLD[4], (6, 12), (6, 13))
    q = Pic(); q.poly([(9, 9), (14, 9), (14, 5), (21, 11), (14, 17), (14, 13), (9, 13)], ramp('#7a5208', '#e0a820', '#fff08a'), deep=3); p.lay(q, over=INK)
    return p.edge().shadow(24, 24)


def settings():
    p = Pic(); p.limb((4, 16), (13, 7), 2.4, 2.2, STEEL); p.ball(4, 16, 3.6, STEEL); p.ball(14, 6, 5.4, STEEL)
    p.clear(p.m_poly((14, 6), (16, 4), (21, -1), (21, 2), (17, 7), (14, 7))); p.clear(p.m_poly((13, 5), (18, 0), (20, 2), (15, 7)))
    p.dots('#14120f', (4, 15), (4, 16), (3, 16), (3, 15)); return p.edge().shadow(24, 24)


def emotes():
    p = Pic(); c = ramp('#6a3408', '#d0821c', '#ffd878'); k = '#2a1404'
    p.limb((8, 12), (5, 16), 1.8, 1.5, c); p.limb((5, 16), (3, 20), 1.4, 1.2, c); p.limb((11, 12), (15, 14), 1.8, 1.5, c); p.limb((15, 14), (13, 19), 1.4, 1.2, c); p.limb((13, 20), (15, 20), 1, 1, c)
    p.limb((7, 7), (3, 6), 1.5, 1.3, c); p.limb((3, 6), (2, 1), 1.3, 1.2, c); p.limb((12, 7), (16, 8), 1.5, 1.3, c); p.limb((16, 8), (19, 4), 1.3, 1.2, c)
    p.limb((9.5, 7), (9.5, 12), 2.8, 2.2, c, over=k); p.ball(10, 2.5, 2.8, c, over=k)
    return p.edge().shadow(24, 24)


def workouts():
    p = Pic(); p.box(8, 0, 11, 3, STEEL, deep=2); p.line([(16, 3), (18, 5)], STEEL[3], w=2); p.line([(1, 5), (3, 3)], STEEL[2], w=2)
    p.oval(1, 3, 18, 20, GOLD, deep=3); p.oval(3, 5, 16, 18, '#ece6d0', over='#5e3f06')
    p.poly([(10, 11), (10, 6), (14, 7), (15, 11)], '#d8543c'); p.line([(10, 11), (10, 6)], INK); p.line([(10, 12), (13, 14)], INK); p.dots(INK, (9, 11), (9, 12), (10, 12))
    p.dots('#5c5644', (4, 11), (4, 12), (9, 17), (10, 17), (15, 12)); return p.edge().shadow(24, 24)


def music():
    p = Pic(); c = ramp('#5a3a08', '#c89020', '#ffe38a')
    p.line([(6, 4), (6, 16)], c[2], w=2); p.line([(16, 2), (16, 14)], c[2], w=2); p.poly([(6, 3), (17, 0), (17, 5), (6, 8)], c, deep=3)
    p.oval(0, 14, 7, 20, c, deep=3); p.oval(10, 12, 17, 18, c, deep=3); return p.edge().shadow(24, 24)


# --- orbs, 17x17 --------------------------------------------------------------------------------------------------

def orb_heart(): p = heart(Pic(), 1, 0, 13.4, 13.6); p.dots('#ffd8cc', (3, 3), (4, 3), (3, 4)); return p.edge()
def orb_prayer():
    p = Pic(); p.star(7, 7, 6, 2.8, 4, '#eae0b8', '#a89a63', turn=-45); p.star(7, 7, 7, 2.2, 4, '#ffffff', '#d8cfa0'); p.dots('#ffffff', (6, 7), (7, 7), (8, 7), (7, 6), (7, 8)); return p.edge()


BOOT = '''
.........bBBBn.
w..w.....bBBBn.
wwwWww...GGGGo.
.wwwwWww.bBBBn.
.WwwwwWWwbBBBn.
..wwwwwwWbBBBn.
..WWwwwWWBBBBn.
...wwwWWbBBBBn.
...aWWWbBBBBBn.
....aabbBBBBBnn
...bbbBBBBBBBnn
.bbbBBBBBBBBBnn
bbBBBBBBBnnnnnn
nnnnnnnn...nnnn
nnnnnnn....nnnn
'''


def orb_boot(): return Pic().art(BOOT, dict(b='#c89a5c', B='#8a5a28', n='#4a2c10', w='#ffffff', W='#d4dae0', a='#949ca6', G='#e8c048', o='#8a600c')).mirror().edge()
def orb_sword():
    p = Pic(); p.rod(13, -4, 13, ['#ffffff', '#b8c0c8', '#6a727a']); p.dots('#ffffff', (14, 0)); p.dots('#b8c0c8', (14, 1))
    p.line([(2, 7), (8, 13)], '#ffe06a'); p.line([(2, 8), (7, 13)], '#94690e'); p.rod(13, -12, -7, ['#b98644', '#5a3618']); p.dots('#e8c048', (0, 13), (0, 14), (1, 14)); return p.edge()
def orb_globe():
    p = Pic(); p.oval(0, 0, 14, 14, ramp('#0f2658', '#2c62b0', '#8cc4f0'), deep=6)
    p.paint((p.m_poly(*curve((3, 2), (7, 1), (8, 4), (6, 6), (7, 8), (5, 11), (3, 9), (1, 6), closed=True)) | p.m_poly((9, 6), (13, 4), (14, 8), (12, 12), (9, 13), (10, 9))) & p.a, GREEN[1:], deep=3); return p.edge()
def orb_xp():
    return Pic().art('''
xx..xx.PPPP..
xx..xx.PP.PP.
.xxxx..PP..PP
..xx...PP..PP
..xx...PP.PP.
.xxxx..PPPP..
xx..xx.PP....
xx..xx.PP....
''', dict(x='#ffe873', P='#e8a81c')).edge(corners=True).shadow(17, 17)


# --- the compass ----------------------------------------------------------------------------------------------------

def compass():
    """A wooden rose, 51 pixels round. Lit the same from every side, since it is turned."""
    p = Pic(51, 51); c = 25
    p.oval(0, 0, 50, 50, INK); p.oval(1, 1, 49, 49, '#4a2e12'); p.oval(2, 2, 48, 48, '#8a5e2c'); p.oval(4, 4, 46, 46, '#4a2e12'); p.oval(5, 5, 45, 45, '#c9a467')
    y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; r = np.hypot(x - c, y - c)
    p.paint((r < 20) & ((x * 7 + (y // 2) * 3) % 11 == 0), '#bd9555'); p.paint((r >= 14.6) & (r < 15.6), '#a67c40')
    for a in range(0, 360, 15): p.dots('#5e3c18', (round(c + 18.4 * math.sin(math.radians(a))), round(c - 18.4 * math.cos(math.radians(a)))))
    def ray(a, long, wide, light, dark, ink='#3a220c'):
        s, k = math.sin(math.radians(a)), math.cos(math.radians(a)); at = lambda f, o: (c + s * f + k * o, c - k * f + s * o)
        p.poly([at(0, 0), at(wide, -wide), at(long, 0)], light); p.poly([at(0, 0), at(long, 0), at(wide, wide)], dark)
        if ink: p.line([at(wide, -wide), at(long, 0)], ink); p.line([at(wide, wide), at(long, 0)], ink)
    for a in (45, 135, 225, 315): ray(a, 15, 4, '#a87a3e', '#7a5226', None)
    for a in (90, 180, 270): ray(a, 19, 4.4, '#ecd6a2', '#6b4420')
    red, dark, ink = '#d42a1a', '#8c140a', '#3a0804'
    p.poly([(25, 12), (31, 19), (28, 19), (28, 23), (25, 25), (22, 23), (22, 19), (19, 19)], red); p.poly([(26, 13), (31, 19), (28, 19), (28, 23), (26, 25)], dark)
    p.line([(25, 11), (32, 19), (32, 20), (29, 20), (29, 22)], ink); p.line([(25, 11), (18, 19), (18, 20), (21, 20), (21, 22)], ink)
    p.art('NN..N\nNNN.N\nNNNNN\nN.NNN\nN..NN\nN...N', dict(N=dark), 23, 4)
    p.oval(23, 23, 27, 27, '#3a220c'); p.oval(24, 24, 26, 26, '#e8c048')
    return p


TABS = 'combat skills quests inventory worn prayer magic company people rider logout settings emotes workouts music'.split()


def pictures():
    out = {'tab_' + n: (globals()[n](), 24, 24) for n in TABS}
    out |= {n: (globals()[n](), 17, 17) for n in ('orb_heart', 'orb_prayer', 'orb_boot', 'orb_sword', 'orb_globe', 'orb_xp')}
    out['compass'] = compass(), 51, 51
    return out
