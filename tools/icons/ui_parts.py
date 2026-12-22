"""Empty worn slots, the splats and signs of a fight, and the small parts of the windows."""
from ui_pen import *
from ui_magic import ward
from ui_skills import paw
from ui_small import art
from ui_emotes import wheel

SLOT, SLOTD, SLOTL = '#5a4e3c', '#2e2820', '#6c5f4a'   # the picture, its lower right rim, a touch of light


def slot(q):
    """Any drawing as a flat shape pressed in the slot's own brown; what was ink stays a gap."""
    p = Pic(); ink = (q.c.sum(-1) < 4) & q.a; m = q.a & ~ink; p.paint(m, SLOT); up = m & ~shift_mask(m, 1, 1); p.paint(up, SLOTL)
    q.clear(q.a); p.a |= ink; p.c[ink] = rgb(SLOTD); s = shift_mask(p.a, 1, 1) & ~p.a; p.c[s] = rgb(SLOTD); p.a |= s; return p


def shift_mask(m, dx, dy): o = np.zeros_like(m); o[dy:, dx:] = m[:m.shape[0] - dy, :m.shape[1] - dx]; return o


def slot_head():
    p = Pic(); p.poly(curve((1, 13), (2, 6), (10, 1), (18, 4), (21, 11)) + [(18, 14), (3, 15)], SLOT); p.line([(1, 16), (17, 15), (21, 12)], SLOT, w=2)
    for x in (6, 11, 16): p.line([(x, 4), (x - 1, 11)], INK, w=2)
    return slot(p)
def slot_cape(): p = Pic(); p.poly([(7, 1), (14, 1), (17, 9), (20, 20), (15, 21), (10, 19), (6, 21), (1, 20), (4, 9)], SLOT); p.line([(8, 6), (6, 18)], INK); p.line([(13, 6), (14, 18)], INK); p.box(8, 0, 13, 2, SLOT); return slot(p)
def slot_neck():
    p = Pic(); p.line(curve((1, 0), (3, 5), (10, 9), (11, 9), (18, 5), (20, 0)), SLOT, w=2); q = Pic()
    q.poly(curve((3, 18), (5, 15), (6, 10), (10.5, 7.6), (15, 10), (16, 15), (18, 18)), SLOT); q.box(3, 17, 18, 18, SLOT); q.box(9, 5, 12, 8, SLOT); q.ball(10.5, 20, 1.6, SLOT); q.line([(5, 16), (16, 16)], INK); p.lay(q, over=INK); return slot(p)
def slot_ammo():
    p = Pic()
    for x in (3, 10, 17): p.box(x, 4, x + 1, 20, SLOT); p.poly([(x - 2, 5), (x, 0), (x + 1, 0), (x + 3, 5)], SLOT); p.poly([(x - 2, 15), (x, 14), (x + 1, 14), (x + 3, 15), (x + 3, 21), (x + .5, 19), (x - 2, 21)], SLOT)
    return slot(p)
def slot_weapon(): p = Pic(); p.rod(18, -4, 20, [SLOT] * 5); p.poly([(3, 9), (5, 8), (13, 16), (12, 18)], SLOT); p.rod(20, -18, -8, [SLOT] * 3); p.rod(20, -3, 17, [INK]); return slot(p)
def slot_body(): p = Pic(); p.poly([(6, 1), (8, 3), (13, 3), (15, 1), (18, 2), (21, 9), (17, 11), (16, 9), (16, 20), (5, 20), (5, 9), (4, 11), (0, 9), (3, 2)], SLOT); p.line([(10, 4), (10, 12)], INK); p.line([(6, 17), (15, 17)], INK); return slot(p)
def slot_flag(): p = Pic(); p.box(3, 1, 4, 21, SLOT); p.poly([(6, 2), (12, 3), (20, 2), (18, 7), (20, 12), (12, 13), (6, 12)], SLOT); p.ball(3.5, 0.5, 1.4, SLOT); return slot(p)
def slot_frame():
    p = Pic(); k = dict(w=2)
    for a, b in (((1, 17), (9, 17)), ((9, 17), (6, 6)), ((1, 17), (6, 6)), ((7, 7), (16, 7)), ((9, 17), (17, 8)), ((16, 4), (21, 17))): p.line([a, b], SLOT, **k)
    p.box(3, 3, 9, 4, SLOT); p.line([(14, 3), (18, 3), (20, 5)], SLOT, **k); return slot(p)
def slot_wheels():
    p = Pic(); p.paint(p.m_oval(0, 0, 21, 21) & ~p.m_oval(3, 3, 18, 18), SLOT); p.ball(10.5, 10.5, 2, SLOT)
    for i in range(8): a = math.radians(i * 45 + 22.5); p.line([(10.5, 10.5), (round(10.5 + 8 * math.cos(a)), round(10.5 + 8 * math.sin(a)))], SLOT)
    return slot(p)
def slot_drivetrain():
    p = Pic(); y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; r = np.hypot(x - 8, y - 9); a = np.arctan2(y - 9, x - 8)
    p.paint((r < 8.6 + .9 * np.sign(np.sin(a * 14))) & (r > 5.4) | (r < 2.4), SLOT)
    for i in range(5): t = math.radians(i * 72 - 90); p.line([(8, 9), (8 + 6 * math.cos(t), 9 + 6 * math.sin(t))], SLOT)
    q = Pic(); q.line([(8, 9), (17, 17)], SLOT, w=3); q.box(15, 18, 21, 20, SLOT); p.lay(q, over=INK); return slot(p)
def slot_pet(): return slot(paw(Pic(), 0, 0, 1.05, SLOT))


# --- the fight ------------------------------------------------------------------------------------------------------

def splat(col, rim, spikes=9, seed=0):
    """A splash with a calm middle for the number."""
    p = Pic(); y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; dx, dy = (x - 11.5) / 11.9, (y - 11) / 11.4; r = np.hypot(dx, dy); a = np.arctan2(dy, dx)
    edge = .84 + .13 * np.sin(a * spikes + seed) + .05 * np.sin(a * (spikes * 2 + 1) + seed * 3); m = r < edge
    p.paint(m, rim[0]); q = r < edge - .13; p.paint(q, rim[1]); s = r < edge - .24; p.tone(s, .55 - (dx + dy) * .34, col); return p


def splat_hit(): return splat(ramp('#8e0c06', '#c0180e', '#dc3020', n=3), ('#3c0402', '#74100a'))
def splat_miss(): return splat(ramp('#123a8e', '#1c54c0', '#3878dc', n=3), ('#081640', '#10307c'), 7, 1)
def splat_max(): return splat(ramp('#c81408', '#f02a18', '#ff6040', n=3), ('#240000', '#ffc42a'), 11, 2)
def splat_heal(): return splat(ramp('#4c1478', '#742ab0', '#9c50d8', n=3), ('#200638', '#461070'), 7, 2.5)


def skull():
    return art('''
....wwwwwWW....
..wwwwwwwwWWW..
.wwwwwwwwwWWWa.
.wwwwwwwwWWWWa.
wwwwwwwwwWWWWWa
wwKKKKwwKKKKWWa
wwKKKKwwKKKKWWa
wwKKKKwwKKKKWWa
wwwKKwwwWKKWWWa
.wwwwwKKWWWWWa.
.aawwwKKWWWaaa.
...wwwwWWWWa...
...wKwKWKWKa...
...wKwKWKWKa...
....wwwWWWa....
''').edge()


def overhead_melee():
    a = Pic(); a.rod(20, -5, 13, ['#ffffff', '#9aa4ae', '#5c666e']); a.line([(4, 11), (9, 16)], GOLD[3]); a.line([(4, 12), (8, 16)], GOLD[1]); a.rod(20, -11, -7, ['#a87842', '#5a3618'])
    p = Pic(); p.lay(shift(a.mirror(), -18, 0)); p.lay(a, over=INK); return ward(shift(p, 0, -1), 22, 22).edge()
def overhead_missiles():
    q = Pic(); q.rod(21, -8, 8, ['#8a5a28', '#5a3618']); q.poly([(17, 4), (11, 5), (16, 10)], STEEL, 'slope')
    for i in range(2): q.line([(4 + i * 2, 14 - i), (6 + i * 2, 16 - i)], RED[3]); q.line([(7 + i * 2, 17 - i), (8 + i * 2, 18 - i)], RED[1])
    return ward(q, 22, 22).edge()
def overhead_magic():
    q = Pic(); q.poly([(6, 14), (8, 8), (10, 4), (14, 3), (14, 6), (15, 14)], BLUE, deep=4); q.oval(3, 12, 18, 16, BLUE, deep=2, over=BLUE[0]); q.line([(7, 13), (14, 13)], GOLD[3]); q.dots('#fff6b0', (11, 8), (10, 9), (11, 9), (12, 9), (11, 10)); return ward(q, 22, 22).edge()


# --- windows --------------------------------------------------------------------------------------------------------

BROWN = ramp('#2e2519', '#5e4f38', '#8f7c5a')


def stone(w, h, c=BROWN):
    """A raised square of stone, w by h with its ink."""
    p = Pic(); p.box(0, 0, w - 1, h - 1, INK); p.box(1, 1, w - 2, h - 2, c[2]); p.box(1, 1, w - 2, 1, c[4]); p.box(1, 1, 1, h - 2, c[4]); p.box(2, h - 2, w - 2, h - 2, c[0]); p.box(w - 2, 2, w - 2, h - 2, c[0]); p.dots(c[3], (w - 2, 1), (1, h - 2))
    y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; p.paint(p.m_box(2, 2, w - 3, h - 3) & ((x * 5 + y * 3 + (x * y) // 3) % 7 == 0), c[3]); p.paint(p.m_box(2, 2, w - 3, h - 3) & ((x * 3 + y * 7 + x * y // 5) % 11 == 0), c[1]); return p


def signed(p, text, col, light=None, x=0, y=0):
    q = Pic().art(text, dict(x=col), x, y)
    if light: p.lay(q.recolour(lambda c: c * 0 + np.array(rgb(light))), 1, 1)
    return p.lay(q)


UP = '.....xx.....\n....xxxx....\n...xxxxxx...\n..xxxxxxxx..\n.xxxxxxxxxx.'
SIDE = '....x\n...xx\n..xxx\n.xxxx\nxxxxx\nxxxxx\n.xxxx\n..xxx\n...xx\n....x'
def turned(t): return '\n'.join(t.split('\n')[::-1])
def scroll_up(): return signed(stone(16, 16), UP, '#1a130a', BROWN[4], 2, 5)
def scroll_down(): return signed(stone(16, 16), turned(UP), '#1a130a', BROWN[4], 2, 5)
def arrow_left(): return signed(stone(16, 16), SIDE, '#1a130a', BROWN[4], 5, 3)
def arrow_right(): return signed(stone(16, 16), '\n'.join(r[::-1] for r in SIDE.split('\n')), '#1a130a', BROWN[4], 6, 3)
PLUS = '...xx...\n...xx...\n...xx...\nxxxxxxxx\nxxxxxxxx\n...xx...\n...xx...\n...xx...'
def button_plus(): return signed(stone(16, 16), PLUS, '#ff981f', '#1a130a', 4, 4)
def button_minus(): return signed(stone(16, 16), 'xxxxxxxx\nxxxxxxxx', '#ff981f', '#1a130a', 4, 7)


def tick(): p = Pic(); p.poly([(0, 7), (3, 5), (5, 8), (11, 0), (13, 2), (6, 12), (4, 12)], ramp('#0e5a08', '#28b41c', '#a0ff70'), deep=2); return p.edge()
def cross(): p = Pic(); p.poly([(0, 2), (2, 0), (6, 4), (10, 0), (12, 2), (8, 6), (12, 10), (10, 12), (6, 8), (2, 12), (0, 10), (4, 6)], ramp('#6a0804', '#d8241a', '#ff8a70'), deep=2); return p.edge()
def star(a, b, c): p = Pic(); p.star(6, 6.4, 6.9, 3.1, 5, a, b); p.ball(6, 6, 1.2, c); return p.edge()
def medal(c, digit):
    p = Pic(); p.poly([(1, 0), (5, 0), (8, 5), (5, 6)], '#a82018'); p.poly([(7, 0), (11, 0), (7, 6), (4, 5)], '#e8685a'); p.oval(2, 4, 10, 12, c, deep=3, over=INK); p.oval(3, 5, 9, 11, c[3]); p.art(digit, dict(x=c[0]), 5, 6); return p.edge()


X = 'xx.......xx\nxxx.....xxx\n.xxx...xxx.\n..xxx.xxx..\n...xxxxx...\n....xxx....\n...xxxxx...\n..xxx.xxx..\n.xxx...xxx.\nxxx.....xxx\nxx.......xx'
def close(): return signed(stone(21, 21), X, '#1c140a', BROWN[4], 5, 5)
def close_lit(): return signed(stone(21, 21, ramp('#3c3020', '#7a6848', '#b8a276')), X, '#e8301c', '#2a0a04', 5, 5)


def search():
    p = Pic(); p.line([(8, 8), (12, 12)], '#7a4e20', w=3); p.line([(8, 8), (11, 11)], '#b98644'); p.oval(0, 0, 9, 9, STEEL, deep=2); p.oval(2, 2, 7, 7, ramp('#5a8cac', '#a8d0e4', '#f4fcff'), deep=4, over='#33363b'); return p.edge()


def speaker():
    p = Pic(); p.box(0, 6, 4, 12, STEEL, deep=3); p.poly([(5, 6), (10, 1), (11, 1), (11, 17), (10, 17), (5, 12)], STEEL, deep=4, over='#33363b'); return p
def sound_on():
    p = speaker(); q = Pic()
    for r in (3.4, 6.2): y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; d = np.hypot(x - 11, y - 9); q.paint((d > r - .9) & (d <= r + .4) & (np.abs(y - 9) <= (x - 11) * 1.1), '#ffd83a')
    return p.lay(q).edge()
def sound_off(): p = speaker(); q = Pic(); q.art('x...x\nxx.xx\n.xxx.\nxx.xx\nx...x', dict(x='#e8301c'), 13, 7); return p.lay(q).edge()


def icon_bike():
    p = Pic(); wheel(p, 4, 13, 4); wheel(p, 17, 13, 4); r, l = '#b82c1c', '#e8685a'
    for a, b in (((4, 13), (10, 13)), ((10, 13), (7, 5)), ((4, 13), (7, 6)), ((10, 13), (15, 6)), ((14, 3), (17, 13))): p.line([a, b], r)
    p.line([(7, 6), (15, 6)], l); p.line([(8, 7), (14, 7)], r); p.line([(4, 3), (9, 3)], '#4a2c10', w=2); p.line([(14, 2), (17, 2)], '#d0d4d8'); p.line([(18, 3), (18, 5)], '#d0d4d8'); p.dots('#d0d4d8', (17, 6)); p.dots('#ffe873', (10, 13), (11, 13)); return p.edge()


def icon_foot():
    p = Pic(); c = ramp('#1a2858', '#4262b4', '#9ab6ee')
    p.poly(curve((1, 3), (5, 2), (8, 4), (9, 7), (13, 9), (17, 11), (17, 14)) + [(0, 14), (0, 8)], c, deep=4); p.poly([(0, 13), (17, 13), (17, 16), (1, 16)], WHITE, deep=2); p.line([(1, 17), (16, 17)], '#33363b')
    for i in range(3): p.line([(8 + i * 2, 5 + i), (6 + i * 2, 8 + i)], '#ffffff')
    p.line([(2, 11), (5, 8)], '#ffd83a', w=2); p.oval(1, 2, 6, 4, c[0]); return p.edge()


def icon_keys():
    """Four arrow keys."""
    p = Pic(); c = ramp('#54503f', '#c4bea6', '#f4f0e0')
    for x, y, s in ((7, 0, '..x..\n.xxx.'), (0, 7, '..x\n.xx\n..x'), (7, 7, '.xxx.\n..x..'), (14, 7, 'x..\nxx.\nx..')):
        q = Pic(); q.box(x, y, x + 5, y + 6, c[1]); q.box(x, y, x + 5, y + 4, c[3]); q.box(x, y, x + 5, y, c[4]); q.box(x + 5, y + 1, x + 5, y + 5, c[1]); p.lay(q, over=INK); p.art(s, dict(x='#1a1712'), x + (0 if len(s) > 10 else 1), y + (1 if x != 7 else 2))
    return p.edge()


def chat_report():
    p = Pic(); p.poly([(3, 0), (7, 0), (6, 8), (4, 8)], RED, deep=2); p.ball(5, 11.5, 1.8, RED); return p.edge()


def pictures():
    out = {n: (f, 24, 24) for n, f in globals().items() if n.startswith('slot_')}
    out |= {n: (globals()[n], 24, 23) for n in ('splat_hit', 'splat_miss', 'splat_max', 'splat_heal')}
    out |= {n: (globals()[n], 25, 25) for n in ('overhead_melee', 'overhead_missiles', 'overhead_magic')}
    out |= {n: (globals()[n], 16, 16) for n in ('button_plus', 'button_minus', 'arrow_left', 'arrow_right', 'scroll_up', 'scroll_down', 'tick', 'cross', 'search', 'chat_report')}
    out |= dict(skull=(skull, 17, 17), close=(close, 21, 21), close_lit=(close_lit, 21, 21), sound_on=(sound_on, 20, 20), sound_off=(sound_off, 20, 20), icon_bike=(icon_bike, 24, 20), icon_foot=(icon_foot, 20, 20), icon_keys=(icon_keys, 22, 16))
    out = {n: (f(), w, h) for n, (f, w, h) in out.items()}
    out['star_gold'] = star('#ffe873', '#c08a18', '#fff8c8'), 16, 16; out['star_grey'] = star('#8c867a', '#524d44', '#a8a294'), 16, 16
    digits = 'xxx\n..x\n.xx\n..x\nxxx', 'xxx\n..x\nxxx\nx..\nxxx', '.x.\nxx.\n.x.\n.x.\nxxx'
    for n, c, d in zip(('bronze', 'silver', 'gold'), (ramp('#4a2408', '#a8642c', '#e8aa70'), ramp('#3a3e44', '#a4acb4', '#ffffff'), GOLD), digits): out['medal_' + n] = medal(c, d), 15, 15
    return out
