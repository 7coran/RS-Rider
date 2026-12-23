# The level `gielinor`: baked, for our engine

PRIVATE: coran's own use only. It may be in this private repository, on the branch `level` alone (coran, 22 December 2026). Never on another branch, in a public place, in a release, on rented machines or in anything handed to others.

- Put together: `pip install zstandard`, then `python3 join.py TO`. It joins the pieces (GitHub takes no file over 100 MB), checks their sums and gives `packs/`, `gielinor.light` (the bounced light, by `Rider settle`), `heads/` and the map.
  With `--source` also `content/`: the GLBs before baking. When the engine's bake recipe changes: `Sapien bake content packs` (12 minutes on 4 cores, 3 GB).
- This branch has no history in common with the game's. Every new version of the models adds its whole size to the repository: replace pieces only when they really changed.
- Look: `Sapien stream OUT -packs packs -level levels/gielinor -from 6.5,4.5,-4.6 -to 0.7,4.9,3.5`
- Light of the original: `SunWay=-0.661:0.545:-0.516`, warm sun (1, .84, .64), nearly no fog (haze 1900 m).
- Metres, x east, z north; x = tile x - 3213, z = tile y - 3428 at a tile's corner. One tile is one metre.
- Items: `sSQ_C_L` scenery by 64 m square SQ, piece C (16 m, 0 to 15) and floor L; `tSQ_C_L` its leaves and twigs with cut-out edges; `gSQ_0` ground, which also carries all collision (`COL_mesh_earth` the ground, `COL_mesh_stone` boxes of walls,
  trunks and furniture up to 2.2 m, open wherever a road runs); `wSQ` water. Scenery and water collide with nothing. Upper floors have no collision.
- `places` in the level: 270 of kind `person` (`data`: who, model `creatures/rs_NAME`, size; `yaw`), one of kind `road` per road node.
- `creatures/rs_NAME`: 75 characters, 30 more variants `rs_NAME_001`. Clips at 30 a second, 2,690 in all. 37 to 59 bones, one first bone. Made for `Animal(packs, name)` and `ShowAnimal`.
  `clips.json` lists every model's clips: seconds, loop, metres a loop covers, and the maker's name for it. Ask with `beast.Find(name)`; -1 means it has none.
  Everybody has `stand` (as placed in the level). Nearly all people: walk, run, attack, attack_2, hit, death, sit (on a chair), eat, stab, slash, parry, cast, ready, and gestures
  (angry, beckon, bow, cheer, clap, cry, dance, jump_for_joy, laugh, no, panic, shrug, think, wave, yawn, yes). Fighters also fight_ready, fight_walk, fight_run; creatures often appear, vanish, fidget.
- Missing: Guard, Guard_001 and Guard_002 have no run and no gestures; Shilop and Wilough no run; Hofuthand, Farid Morrisane and Sergeant-at-Arms only stand (the maker's general clips tear these eight apart: 240 clips
  left out, found by broken.py). Rats, unicorns and the stray dog have no death, the dog no attack; ghost, duck, chicken and hill giant no run. Nobody rides, speaks with the mouth or carries loot.
- Bodies differ from the maker's by about 3 mm (people) up to about 4 cm on average (rats, bear) when they move, because the maker's loose bones slide and ours only turn.
- Every triangle is there: 2.9 GB of shapes in full detail, 2.3 GB for everything seen from the square. The engine's 1.5 GB budget makes it coarser with distance.
- Pieces that the source holds inside out (mirrored copies) are drawn from both sides. The doors of the north and east gates are left out, because roads go through.
- The square tile x 3328 to 3391, y 3328 to 3391 is empty in the source.

Scripts in `scripts` (from the .blend on coran's PC to here): ex.py, exc2.py (extract), ground.py, block.py, floor.py, conv.py + facing.py, lvl.py, an/raw.py + clips.py + broken.py (the animated file), rig.py, people2.py 1.75, cmp.py (maker's movement beside ours), net.json + roads.py, lvl2.py, all.sh.
Roads: change `net.json` (tiles), run roads.py, lvl2.py, chk.py; the ride's file is `Content/world/gielinor.world.json` on the game's branch.
