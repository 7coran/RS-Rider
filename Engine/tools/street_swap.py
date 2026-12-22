"""Puts some newly made meshes into the style street without making the rest again: python street_swap.py KIT DATA
KIT/town.bytes: what `ONLY=barrel,sack python Docs/Trials/pc/scene/town_export.py CITY KIT` wrote; DATA/style/town.bytes keeps everything else."""
import os
from style_kit import DATA, KIT, read, write

new, path = read(f'{KIT}/town.bytes'), f'{DATA}/style/town.bytes'
all_ = read(path)
for name, levels in new.items(): print(name, [len(l[4]) for l in all_.get(name, [])], '->', [len(l[4]) for l in levels])
write(path + '.new', {**all_, **new}); os.replace(path + '.new', path)
