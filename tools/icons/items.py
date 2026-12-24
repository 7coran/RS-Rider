"""
Draws the inventory picture of every item and piece of gear: python tools/icons/items.py Content/look/osrs [--contact FILE.png]
Writes items.png, one sheet of 36 x 32 cells, and items.txt, a line a picture: ID LEFT TOP WIDTH HEIGHT. With --contact also a sheet four times as large to look at.
A new item needs a drawing in goods.py (eight tiers of a thing), gear.py, looks.py (capes, hats, bells, flags, finds) or pets.py; what is missing is told and nothing is written.
"""
import math, re, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent)); sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
import gear, goods, looks, pets
from render import H, W

COLUMNS = 20
RULES = Path(__file__).parents[2] / "Rules"

def wanted():
    """Every id the rules know, read off their source."""
    items, finds, skills = ((RULES / n).read_text(encoding="utf-8") for n in ("Items.cs", "Finds.cs", "Skills.cs")); make = items[items.index("Make()\n"):items.index("public static Item Of")]
    names = re.search(r"enum Skill[^{]*\{([^}]*)\}", skills)[1].replace(" ", "").split(",")
    ids = re.findall(r'new\("(\w+)", "', make) + [i + str(t) for i in re.findall(r'new\("(\w+)" \+ t', make) for t in range(4 if i == "scroll" else 8)] + re.findall(r'Look\("(\w+)"', make) + re.findall(r'new\("(find_\w+)"', finds)
    ids += ["trophy_" + p for p in re.findall(r'new\("(\w+)", "', (RULES / "Chess/Players.cs").read_text(encoding="utf-8"))]
    ids += [f"lamp{t}" for t in range(4)] + ["cape_" + s for s in names] + ["pet_" + s.lower() for s in names] + [f"pet_gate{b}" for b in range(1, 9)] + [f"coins_{n}" for n in (1, 2, 3, 4, 5, 25, 100, 250, 1000, 10000)]
    return ids + [f"gear_{k}_{t}" for k in [f"{s}_{y}" for s in ("weapon", "body", "helm") for y in ("melee", "ranged", "magic")] + ["frame", "wheels", "drivetrain"] for t in range(8)]

def contact(drawn, file, zoom=4, columns=16):
    cw, ch = W * zoom + 4, H * zoom + 16; im = Image.new("RGB", (columns * cw, math.ceil(len(drawn) / columns) * ch), (0x3e, 0x35, 0x29)); d = ImageDraw.Draw(im)
    for i, (id, a) in enumerate(drawn.items()): x, y = i % columns * cw, i // columns * ch; p = Image.fromarray(a).resize((W * zoom, H * zoom), 0); im.paste(p, (x, y), p); d.text((x + 3, y + H * zoom + 1), id, fill=(255, 152, 31))
    im.save(file)

if __name__ == "__main__":
    out = Path(sys.argv[1]); know = {**goods.ALL, **gear.ALL, **looks.ALL, **pets.ALL}; ids = wanted()
    if missing := [i for i in ids if i not in know]: sys.exit("no drawing for " + " ".join(missing))
    drawn = {i: know[i]() for i in ids}; sheet = np.zeros((math.ceil(len(ids) / COLUMNS) * H, COLUMNS * W, 4), np.uint8); lines = []
    for n, (i, a) in enumerate(drawn.items()): x, y = n % COLUMNS * W, n // COLUMNS * H; sheet[y:y + H, x:x + W] = a; lines.append(f"{i} {x} {y} {W} {H}")
    out.mkdir(parents=True, exist_ok=True); Image.fromarray(sheet).save(out / "items.png", optimize=True); (out / "items.txt").write_text("\n".join(lines) + "\n", encoding="utf-8"); print(len(ids), "pictures")
    if "--contact" in sys.argv: contact(drawn, sys.argv[sys.argv.index("--contact") + 1])
