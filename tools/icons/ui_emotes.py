"""The emotes: a plain grey-blue figure in each pose, 36x44 at most."""
from ui_pen import *

BODY = ramp('#2c3642', '#6c7c90', '#bccad6')
SEAM = '#1a212a'


def figure(p=None, head=(15, 5), neck=(15, 12), hip=(15, 23), left=((8, 18), (7, 25)), right=((22, 18), (23, 25)), knees=((11.5, 31), (18.5, 31)), feet=((11, 39), (19, 39)), toes=(-2, 2), over_head='', side=False, look=0, face=''):
    """Joints in pixels. left and right are elbow and hand as they stand in the picture; `over_head` holds the arms (l, r) drawn in front of all."""
    p = p or Pic(40, 48); w = 1.5 if side else 4.2; h = 1 if side else 2.4
    def arm(s, a): p.limb((neck[0] + s * w, neck[1] + 1.6), a[0], 2.3, 1.8, BODY, over=SEAM); p.limb(a[0], a[1], 1.8, 1.5, BODY, over=SEAM); p.ball(*a[1], 2.0, BODY)
    for s, a, n in ((-1, left, 'l'), (1, right, 'r')):
        if n not in over_head: arm(s, a)
    for i, s in enumerate((-1, 1)):
        p.limb((hip[0] + s * h, hip[1]), knees[i], 2.8, 2.2, BODY, over=SEAM); p.limb(knees[i], feet[i], 2.2, 1.6, BODY, over=SEAM)
        p.limb(feet[i], (feet[i][0] + toes[i], feet[i][1] + .8), 1.7, 1.5, BODY, over=SEAM)
    n, o = neck, hip
    if side: p.limb((n[0], n[1] + 2), (o[0], o[1] - 1), 3.9, 3.2, BODY, over=SEAM)
    else: p.paint(p.m_poly((n[0] - 4, n[1] - .6), (n[0] + 4, n[1] - .6), (n[0] + 6, n[1] + 1.4), (o[0] + 4.2, o[1] - 5), (o[0] + 4.8, o[1] + 1), (o[0] - 4.8, o[1] + 1), (o[0] - 4.2, o[1] - 5), (n[0] - 6, n[1] + 1.4)), BODY, deep=5, over=SEAM)
    p.limb(neck, (head[0] + (neck[0] - head[0]) * .4, head[1] + 3), 1.6, 1.6, BODY)
    hx, hy = head; p.paint(p.m_oval(hx - 4, hy - 5, hx + 4, hy + 5), BODY, deep=5, over=SEAM)
    x = round(hx + look); y = round(hy)
    if face != 'none':
        e = {'': ((-2, 0), (2, 0)), 'shut': ((-3, 0), (-2, 0), (2, 0), (3, 0)), 'angry': ((-3, -2), (-2, -1), (2, -1), (3, -2), (-2, 0), (2, 0)), 'glad': ((-3, 0), (-2, -1), (2, -1), (3, 0))}[face.split()[0] if face and face.split()[0] in ('shut', 'angry', 'glad') else '']
        p.dots(SEAM, *[(x + a, y + b) for a, b in e]); m = face.split()[-1] if face else 'flat'
        q = dict(open=((-1, 2), (0, 2), (1, 2), (-1, 3), (0, 3), (1, 3)), smile=((-2, 2), (-1, 3), (0, 3), (1, 3), (2, 2)), laugh=((-2, 2), (-1, 2), (0, 2), (1, 2), (2, 2), (-1, 3), (0, 3), (1, 3)), sad=((-1, 3), (0, 2), (1, 3)), angry=((-1, 3), (0, 3), (1, 3))).get(m, ((-1, 3), (0, 3), (1, 3)))
        p.dots(SEAM, *[(x + a, y + b) for a, b in q])
    for s, a, k in ((-1, left, 'l'), (1, right, 'r')):
        if k in over_head: arm(s, a)
    return p


def done(p): return p.edge().shadow(36, 44)
def swish(p, *lines, col='#e8e0c0'):
    q = Pic(40, 48)
    for l in lines: q.line(l, col)
    return p.lay(q)


GREENS, REDS = '#8cc858', '#e05040'


def yes():
    p = figure(head=(15, 6), face='glad smile'); return done(swish(p, [(23, 1), (23, 8)], [(21, 6), (23, 8), (25, 6)], col=GREENS))
def no():
    p = figure(look=-1, face='flat', left=((7, 17), (10, 22)), right=((23, 17), (20, 22))); return done(swish(p, [(22, 4), (28, 4)], [(26, 2), (28, 4), (26, 6)], [(8, 4), (2, 4)], [(4, 2), (2, 4), (4, 6)], col=REDS))
def bow():
    p = Pic(40, 48); p.limb((11, 22), (13, 31), 3, 2.3, BODY); p.limb((13, 31), (11, 39), 2.2, 1.7, BODY); p.limb((11, 39), (15, 40), 1.7, 1.5, BODY)
    p.limb((13, 13), (18, 18), 2.1, 1.7, BODY, over=SEAM); p.limb((18, 18), (14, 21), 1.7, 1.6, BODY)
    p.limb((21, 10), (12, 20), 4, 3.4, BODY, over=SEAM); p.limb((22, 10), (26, 11), 1.7, 1.7, BODY); p.paint(p.m_oval(23, 7, 32, 15), BODY, deep=5, over=SEAM)
    p.limb((12, 21), (9, 31), 3, 2.3, BODY, over=SEAM); p.limb((9, 31), (7, 39), 2.2, 1.7, BODY, over=SEAM); p.limb((7, 39), (11, 40), 1.7, 1.5, BODY, over=SEAM)
    p.limb((20, 11), (15, 16), 2.3, 1.9, BODY, over=SEAM); p.limb((15, 16), (19, 21), 1.9, 1.7, BODY, over=SEAM); return done(p)
def angry():
    p = figure(left=((6, 17), (4, 10)), right=((24, 17), (26, 10)), face='angry angry'); return done(swish(p, [(24, 0), (25, 3)], [(28, 1), (26, 4)], [(6, 0), (5, 3)], [(2, 1), (4, 4)], col=REDS))
def think():
    p = figure(head=(15, 5), left=((8, 18), (19, 19)), right=((22, 18), (17, 11)), over_head='lr', look=1, face='flat')
    return done(p.art('...wwww.\n..wwwwwW\n..wwwwWW\n...wwWW.\n........\n.ww.....\n.wW.....\n........\nw.......', dict(w='#f4eed8', W='#bcb498'), 22, 0))
def wave():
    p = figure(right=((24, 10), (26, 2)), face='glad smile'); return done(swish(p, [(22, 0), (21, 3)], [(30, 0), (31, 3)]))
def shrug():
    p = figure(head=(15, 6), left=((7, 18), (1, 14)), right=((23, 18), (29, 14)), face='flat'); p.limb((1, 14), (0, 13), 1.6, 1.2, BODY); p.limb((29, 14), (30, 13), 1.6, 1.2, BODY); return done(p)
def cheer():
    p = figure(head=(15, 8), neck=(15, 14), left=((7, 10), (4, 2)), right=((23, 10), (26, 2)), hip=(15, 24), face='glad laugh', feet=((9, 39), (21, 39))); return done(swish(p, [(1, 0), (0, 2)], [(29, 0), (30, 2)], [(9, 0), (10, 2)], [(21, 0), (20, 2)], col='#ffd83a'))
def beckon():
    p = figure(left=((9, 17), (10, 24)), right=((24, 19), (29, 14)), face='glad smile'); p.limb((29, 14), (26, 11), 1.4, 1.1, BODY); return done(swish(p, [(32, 9), (30, 6), (27, 5), (24, 6)], [(24, 6), (26, 4)], [(24, 6), (26, 8)]))
def laugh():
    p = figure(head=(16, 6), neck=(15, 13), left=((8, 19), (13, 22)), right=((23, 18), (18, 20)), over_head='lr', face='glad laugh'); return done(swish(p, [(24, 2), (27, 0)], [(25, 6), (28, 6)], [(6, 2), (3, 0)], [(5, 6), (2, 6)], col='#ffd83a'))
def jump():
    p = figure(head=(15, 5), left=((8, 8), (4, 3)), right=((22, 8), (26, 3)), knees=((8, 25), (22, 25)), feet=((10, 32), (20, 32)), hip=(15, 22), face='glad laugh'); return done(swish(p, [(7, 38), (7, 41)], [(12, 37), (12, 41)], [(18, 37), (18, 41)], [(23, 38), (23, 41)]))
def yawn():
    p = figure(head=(15, 6), left=((6, 10), (6, 3)), right=((23, 17), (18, 11)), over_head='r', face='shut open'); return done(p.art('zzzz\n..z.\n.z..\nzzzz', dict(z='#e8e0c0'), 27, 1).art('zzz\n.z.\nzzz', dict(z='#e8e0c0'), 24, 7))
def dance():
    p = figure(head=(17, 5), neck=(16, 12), hip=(14, 23), left=((7, 15), (3, 9)), right=((25, 13), (29, 19)), knees=((8, 28), (18, 31)), feet=((12, 35), (17, 39)), toes=(-2, 3), face='glad smile'); return done(p.art('..nn\n..nn\n..n.\n..n.\nnnn.\nnnn.', dict(n='#ffd83a'), 27, 2))
def clap():
    p = figure(left=((8, 19), (14, 16)), right=((22, 19), (16, 16)), over_head='lr', face='glad smile'); return done(swish(p, [(26, 9), (28, 7)], [(27, 13), (30, 13)], [(4, 9), (2, 7)], [(3, 13), (0, 13)], col='#ffd83a'))
def cry():
    p = figure(head=(15, 7), neck=(15, 13), left=((8, 18), (12, 8)), right=((22, 18), (18, 8)), over_head='lr', face='shut sad'); q = Pic(40, 48)
    for x, y in ((5, 5), (2, 10), (23, 5), (26, 10)): q.art('.u.\nuuU\nuUU\n.U.', dict(u='#c0e0ff', U='#5a9cf0'), x, y)
    return done(p.lay(q))


def wheel(p, x, y, r):
    a = p.m_oval(x - r, y - r, x + r, y + r) & ~p.m_oval(x - r + 2, y - r + 2, x + r - 2, y + r - 2); p.paint(a, '#24211d'); p.paint(p.m_oval(x - r + 1, y - r + 1, x + r - 1, y + r - 1) & ~p.m_oval(x - r + 2, y - r + 2, x + r - 2, y + r - 2), '#a8adb2')
    p.line([(x - r + 2, y), (x + r - 2, y)], '#6e7278'); p.line([(x, y - r + 2), (x, y + r - 2)], '#6e7278'); p.dots('#e6eaec', (x, y)); return p


def bell():
    """Hand on a great bicycle bell."""
    p = figure(head=(11, 6), neck=(11, 13), hip=(11, 24), left=((4, 19), (4, 26)), right=((19, 18), (23, 15)), knees=((8, 31), (14, 31)), feet=((7, 39), (15, 39)), face='glad smile')
    q = Pic(40, 48); q.box(17, 28, 32, 30, STEEL, deep=2); q.limb((25, 27), (25, 30), 1.6, 2, IRON); q.poly(curve((18, 26), (19, 20), (25, 17), (31, 20), (32, 26)), GOLD, deep=5); q.box(18, 25, 32, 26, GOLD[1]); q.ball(25, 17, 1.5, STEEL, over='#5e3f06')
    p.lay(q, over=INK); return done(swish(p, [(28, 12), (30, 10)], [(31, 15), (32, 14)], [(24, 11), (24, 8)], col='#ffd83a'))


def wheelie():
    """The whole rider and bicycle turned up about the back wheel."""
    t = math.radians(33); at = lambda x, y: (8 + x * math.cos(t) + y * math.sin(t), 34 - x * math.sin(t) + y * math.cos(t)); r, l = '#b82c1c', '#e8685a'
    p = Pic(40, 48); bb, seat, top, front = at(8, 0), at(4.5, -9), at(14.4, -9.5), at(18, 0)
    p.limb(at(4.5, -11), at(12, -9), 2.4, 1.9, BODY[:4]); p.limb(at(12, -9), at(8.5, -2.5), 1.8, 1.4, BODY[:4])
    wheel(p, 8, 34, 7); wheel(p, round(front[0]), round(front[1]), 7)
    for a, b in ((at(0, 0), bb), (at(0, 0), seat), (bb, seat), (bb, top), (seat, top), (at(14, -12), front)): p.line([a, b], r, w=2)
    p.line([seat, top], l); p.line([at(13.4, -12), at(16.4, -12.4)], '#33363b', w=2); p.line([at(2.4, -10.6), at(7, -10.4)], '#33363b', w=2)
    p.limb(at(4.5, -12), at(12.6, -7.4), 2.7, 2.1, BODY, over=SEAM); p.limb(at(12.6, -7.4), at(9.6, 1.6), 2, 1.5, BODY, over=SEAM); p.limb(at(9.4, 2.6), at(12.6, 2.6), 1.6, 1.3, BODY, over=SEAM)
    p.limb(at(11.4, -18.6), at(4.6, -13), 3.5, 3.1, BODY, over=SEAM); p.limb(at(12, -18), at(12.4, -13), 2, 1.7, BODY, over=SEAM); p.limb(at(12.4, -13), at(15.8, -13), 1.7, 1.6, BODY, over=SEAM)
    hx, hy = (round(v) for v in at(16.6, -23)); p.paint(p.m_oval(hx - 4, hy - 5, hx + 4, hy + 4), BODY, deep=5, over=SEAM); p.dots(SEAM, (hx + 2, hy - 1), (hx + 1, hy + 2), (hx + 2, hy + 2)); return done(p)


def salute():
    p = figure(left=((8, 18), (8, 25)), right=((25, 14), (19, 3)), over_head='r', knees=((12, 31), (18, 31)), feet=((12, 39), (18, 39)), face='flat'); return done(p)


NAMES = 'yes no bow angry think wave shrug cheer beckon laugh jump yawn dance clap cry bell wheelie salute'.split()
def pictures(): return {'emote_' + n: (globals()[n](), 36, 44) for n in NAMES}
