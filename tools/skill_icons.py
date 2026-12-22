"""Draws the 23 skill signs and a few small ones as white shapes the style sheet colours: python tools/skill_icons.py Content/look/Art"""
import math, sys
from pathlib import Path
from PIL import Image, ImageDraw

S = 8  # drawn eight times as large on a grid of 64
class Pen:
    def __init__(self): self.im = Image.new("L", (64 * S, 64 * S), 0); self.d = ImageDraw.Draw(self.im)
    def p(self, pts): return [(x * S, y * S) for x, y in pts]
    def poly(self, *pts, v=255): self.d.polygon(self.p(pts), fill=v); return self
    def line(self, *pts, w=5, v=255):
        self.d.line(self.p(pts), fill=v, width=int(w * S), joint="curve")
        for x, y in (pts[0], pts[-1]): self.dot(x, y, w / 2, v)
        return self
    def dot(self, x, y, r, v=255): self.d.ellipse([(x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S], fill=v); return self
    def arc(self, x, y, r, a, b, w=5, v=255): self.line(*[(x + r * math.cos(math.radians(a + (b - a) * i / 40)), y + r * math.sin(math.radians(a + (b - a) * i / 40))) for i in range(41)], w=w, v=v); return self
    def box(self, x0, y0, x1, y1, r=0, v=255): self.d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], r * S, fill=v); return self

def curve(*p, n=16):
    out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        for k in range(n):
            t = k / n; out.append(tuple(0.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1)))
    return out + [p[-1]]

def sword(p, a, b, w=7):
    (x0, y0), (x1, y1) = a, b; l = math.hypot(x1 - x0, y1 - y0); u = ((x1 - x0) / l, (y1 - y0) / l); n = (-u[1], u[0])
    at = lambda s, t: (x0 + u[0] * s + n[0] * t, y0 + u[1] * s + n[1] * t)
    p.poly(at(15, -w / 2), at(l - 7, -w / 2), at(l, 0), at(l - 7, w / 2), at(15, w / 2)); p.line(at(13, -9), at(13, 9), w=4.5); p.line(at(2, 0), at(12, 0), w=5); p.dot(*at(1.5, 0), 3.6)

def attack(p): sword(p, (10, 54), (55, 9))
def strength(p):
    p.poly(*curve((9, 40), (10, 25), (14, 13), (22, 9), (28, 13), (27, 21), (20, 22), (19, 30), (26, 34), (36, 26), (48, 26), (56, 35), (55, 47), (45, 55), (26, 56), (13, 51), (9, 40)))
    p.arc(41, 41, 11, 200, 290, w=2.4, v=0)
def defence(p): p.poly(*curve((32, 5), (43, 11), (55, 12)), (54, 34), *curve((54, 34), (47, 49), (32, 60)), *curve((32, 60), (17, 49), (10, 34)), (9, 12), *curve((9, 12), (21, 11), (32, 5))); p.poly((32, 15), (46, 19), (45, 34), (32, 49), v=0)
def hitpoints(p): p.poly(*curve((32, 58), (12, 38), (6, 24), (12, 11), (24, 10), (32, 20), (40, 10), (52, 11), (58, 24), (52, 38), (32, 58)))
def ranged(p): p.arc(18, 32, 27, -72, 72, w=5); p.line((26, 6), (13, 32), (26, 58), w=1.8); p.line((8, 32), (52, 32), w=3.4); p.poly((61, 32), (49, 25), (49, 39)); p.poly((4, 26), (12, 32), (4, 38), (15, 38), (18, 32), (15, 26))
def magic(p):
    p.poly((32, 3), (45, 42), (19, 42)); p.poly((40, 30), (48, 34), (45, 42), (40, 42)); p.d.ellipse([5 * S, 40 * S, 59 * S, 57 * S], fill=255); p.d.arc([17 * S, 33 * S, 47 * S, 49 * S], 10, 170, fill=0, width=3 * S)
    for x, y in ((29, 24), (36, 33)): p.dot(x, y, 2.6, 0)
def prayer(p): p.box(27, 5, 37, 60, 3); p.box(13, 17, 51, 27, 3); p.arc(32, 22, 17, 0, 360, w=3); p.box(27, 5, 37, 60, 3)
def slayer(p):
    p.poly(*curve((32, 5), (50, 11), (56, 27), (49, 40), (44, 44)), (44, 57), (20, 57), (20, 44), *curve((20, 44), (15, 40), (8, 27), (14, 11), (32, 5)))
    p.dot(22, 29, 6.5, 0); p.dot(42, 29, 6.5, 0); p.poly((32, 35), (36, 43), (28, 43), v=0)
    for x in (27, 32, 37): p.box(x - .9, 48, x + .9, 58, 0, 0)
def agility(p):
    p.poly((20, 6), (36, 6), (36, 30), *curve((36, 30), (48, 38), (57, 43), (58, 53)), (10, 53), (14, 32)); p.box(9, 53, 59, 58, 1)
    for i in range(3): p.line((3 - i, 20 + i * 9), (14 - i * 1.5, 20 + i * 9), w=3)
    for i in range(3): p.line((31, 13 + i * 7), (37, 11 + i * 7), w=2, v=0)
def thieving(p): p.poly(*curve((4, 24), (18, 18), (32, 22), (46, 18), (60, 24), (57, 38), (45, 45), (32, 37), (19, 45), (7, 38), (4, 24))); p.poly(*curve((13, 29), (20, 26), (27, 32), (20, 36), (13, 29)), v=0); p.poly(*curve((51, 29), (44, 26), (37, 32), (44, 36), (51, 29)), v=0)
def pick(p, x=0): p.line((14, 56), (42, 20), w=6)
def mining(p): pick(p); p.poly(*curve((9, 17), (26, 8), (44, 14), (56, 31), (60, 47)), *curve((60, 47), (50, 32), (38, 23), (25, 18), (9, 17)))
def smithing(p): p.poly((4, 20), (18, 20), (18, 16), (59, 16), (59, 26), *curve((59, 26), (46, 30), (41, 39)), (48, 48), (52, 56), (14, 56), (18, 48), (26, 39), *curve((26, 39), (20, 33), (4, 20)))
def woodcutting(p): p.line((16, 58), (40, 12), w=6); p.poly(*curve((33, 8), (46, 9), (58, 20), (59, 35)), *curve((59, 35), (48, 33), (40, 34), (30, 27)))
def crafting(p): p.line((46, 12), (18, 44), w=4); p.poly((49, 5), (55, 12), (45, 20), (40, 15)); p.poly((20, 40), (15, 49), (9, 53), (14, 46)); p.arc(38, 44, 13, -20, 240, w=3.6)
def cooking(p): p.box(10, 28, 54, 54, 9); p.box(6, 23, 58, 30, 3); p.box(27, 16, 37, 24, 3); p.line((3, 37), (11, 37), w=4); p.line((53, 37), (61, 37), w=4); p.line(*curve((20, 14), (17, 9), (21, 4)), w=2.6); p.line(*curve((45, 14), (42, 9), (46, 4)), w=2.6)
def runecraft(p):
    p.poly(*[(32 + 27 * math.cos(math.radians(a)), 32 + 27 * math.sin(math.radians(a))) for a in range(22, 382, 45)])
    p.line((32, 15), (32, 49), w=4, v=0); p.line((32, 17), (44, 28), (32, 36), w=4, v=0); p.line((32, 36), (20, 45), w=4, v=0)
def fishing(p): p.poly(*curve((3, 32), (16, 18), (34, 19), (48, 31)), (61, 19), (57, 32), (61, 46), (48, 34), *curve((48, 34), (34, 45), (16, 45), (3, 32))); p.dot(15, 29, 3, 0); p.arc(16, 32, 11, -48, 48, w=2.2, v=0)
def firemaking(p): p.poly(*curve((33, 3), (39, 16), (51, 28), (54, 43), (46, 56), (32, 60), (18, 56), (10, 43), (15, 28), (22, 32), (24, 19), (33, 3))); p.poly(*curve((33, 31), (40, 42), (40, 51), (32, 56), (24, 51), (25, 42), (33, 31)), v=0)
def fletching(p):
    for k in (0, 1): f = (lambda x: x) if k == 0 else (lambda x: 64 - x); p.line((f(12), 54), (f(48), 14), w=3.6); p.poly((f(56), 6), (f(52), 20), (f(43), 11)); p.poly((f(5), 53), (f(14), 44), (f(20), 50), (f(11), 60))
def herblore(p): p.poly((25, 6), (39, 6), (39, 24), *curve((39, 24), (54, 42), (50, 56), (32, 59), (14, 56), (10, 42), (25, 24))); p.box(21, 4, 43, 10, 2); p.poly((18, 37), (46, 37), *curve((46, 37), (47, 49), (32, 53), (17, 49), (18, 37)), v=0); p.dot(28, 45, 3.4); p.dot(37, 42, 2.6)
def farming(p):
    p.line(*curve((32, 60), (31, 44), (33, 26)), w=4.4); p.poly(*curve((32, 42), (16, 41), (6, 25), (22, 24), (32, 42))); p.poly(*curve((33, 30), (38, 12), (58, 6), (55, 24), (33, 30)))
def hunter(p):
    p.poly(*curve((32, 30), (45, 36), (50, 50), (40, 57), (32, 54), (24, 57), (14, 50), (19, 36), (32, 30)))
    for x, y, r in ((12, 28, 6), (24, 15, 6.6), (40, 15, 6.6), (52, 28, 6)): p.dot(x, y, r)
def construction(p): p.poly((32, 5), (61, 31), (53, 31), (53, 58), (11, 58), (11, 31), (3, 31)); p.box(26, 38, 38, 59, 0, 0); p.box(44, 9, 50, 22)
def bag(p): p.box(12, 22, 52, 58, 9); p.arc(32, 22, 11, 180, 360, w=5); p.box(12, 36, 52, 39, 0, 0); p.box(27, 33, 37, 43, 2); 
def food(p): p.poly(*curve((9, 32), (16, 17), (32, 12), (48, 17), (55, 32))); p.box(7, 34, 57, 41, 3); p.poly((10, 44), (54, 44), *curve((54, 44), (47, 54), (17, 54), (10, 44)))
def me(p): p.poly((32, 2), (60, 60), (32, 47), (4, 60), v=255)

def main(to):
    to = Path(to); to.mkdir(parents=True, exist_ok=True)
    for name, f in list(globals().items()):
        if callable(f) and name not in ("main", "curve", "sword", "pick", "Pen", "Path"):
            p = Pen(); f(p); a = p.im.resize((128, 128), Image.LANCZOS); im = Image.new("RGBA", (128, 128), (255, 255, 255, 0)); im.putalpha(a); im.save(to / f"S_{name.capitalize()}.png")
main(sys.argv[1])
