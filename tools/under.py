"""What lies under the wheels, read off the level's own picture from above: python3 tools/under.py LEVELDIR [gielinor]. Needs numpy and pillow.

Writes Content/world/NAME.under for Game/RideNoise.cs: a line for each road of NAME.world.json in the same order, a letter for each metre:
c cobbles and slabs, d earth and gravel, g grass, w wood. Run it again when roads or the ground change. LEVELDIR/map.png comes from `Rider chart`.
"""
import json, sys
from collections import Counter
from pathlib import Path
import numpy as np
from PIL import Image

level, name = Path(sys.argv[1]), sys.argv[2] if len(sys.argv) > 2 else "gielinor"
world = Path(__file__).parent.parent / "Content/world"
w = json.loads((world / f"{name}.world.json").read_text()); x0, z0, dots = map(float, (level / "map.txt").read_text().split())
picture = np.asarray(Image.open(level / "map.png").convert("RGB")).astype(float)


def colour(p, r=2):
    x, y = int((p[0] - x0) * dots), int((p[1] - z0) * dots); return np.median(picture[max(0, y - r):y + r + 1, max(0, x - r):x + r + 1].reshape(-1, 3), 0)


def water(c): return c[2] > c[0] + 40 and c[1] > c[0] + 30


def kind(p, side):
    r, g, b = colour(p)
    # with the river on both sides it is a bridge: brown ones are planks, grey ones stone
    if any(water(colour(p + side * m)) for m in (2.5, 3.5, 4.5)) and any(water(colour(p - side * m)) for m in (2.5, 3.5, 4.5)): return "w" if r > b + 18 else "c"
    if p[1] >= w["wild"]["from"]: return "g" if g > r + 6 and g > b + 25 else "d"
    # streets and the slabs of the Exchange are greyer than earth
    return "g" if g >= r - 1 and b < 0.76 * g else "c" if b > 0.745 * r or b > 0.70 * r and g > 0.90 * r else "d"


lines = []
for road in w["roads"]:
    p = np.array([w["nodes"][road["from"]], *road["via"], w["nodes"][road["to"]]])[:, [0, 2]]; far = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]; n = max(1, round(far[-1])); raw = []
    for i in range(n):
        a = (i + 0.5) / n * far[-1]; at = lambda m: np.array([np.interp(m, far, p[:, 0]), np.interp(m, far, p[:, 1])]); way = at(a + 1) - at(a - 1); way /= max(np.hypot(*way), 1e-6)
        raw.append(kind(at(a), np.array([way[1], -way[0]])))
    # a tree over the road or a single stone changes nothing; planks are never voted away
    lines.append("".join(raw[i] if raw[i] == "w" else Counter(raw[max(0, i - 3):i + 4]).most_common(1)[0][0] for i in range(n)))
(world / f"{name}.under").write_text("\n".join(lines) + "\n")
print(Counter("".join(lines)))
for road, line in zip(w["roads"], lines):
    if "w" in line: print(road["from"], road["to"], line)
