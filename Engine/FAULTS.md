# What to fix next

The one list of the engine's faults and weak spots, worst first: what a player would notice most, or what costs the most work. FPS on the PC comes later (coran, 22 December); nothing here waits for it.

- Found something? Add a row where it belongs: what is wrong, the command or place that shows it, who takes it. A fault in somebody else's part also goes to them in a message.
- Fixed and on main? Take the row out and put a line under "Fixed", with the PR.
- "Unproven" means nobody has seen it go wrong; the job is to find out.

Owners: **Lead** = Lead the move to our engine (level loading, simple shapes, bake, memory). **Crowds** = Speed up our engine's crowds (Renderer, people, effects, surface and light programs). **Look** = Make our engine look the best (rays, air, smoothing). **PC** = Measure our engine on the PC (what only a real card shows).

| | What is wrong | Where it shows | Owner |
|---|---|---|---|
| 1 | With 2,000 players the slowest frames are half as fast as the average | the set's crowd scenes | Crowds |
| 2 | Unproven: what a frame of finer light costs in the whole city, and what its trees weigh (4.2 million triangles in 14,800 places in front of the Minster) | `stream -fine -level levels/vespergate` | Look |
| 3 | Unproven: anything of the finished city, the dungeon and level loading on a real card: crashes, missing pictures, long frames in flight | `stream -fly`, the game in the city | PC |
| 4 | Unproven: a level with thousands of painted pictures; the city is still bare, so loading pictures by size has only run on small scenes | needs a level with stand-in pictures | Lead |
| 5 | Somebody of a detailed race standing within 3 m costs up to 695,000 triangles; dressed people from 3 to 7 m still 35,000 | `parade` | Lead (levels), Crowds (choice) |
| 5 | Armour's levels carry no measured error, so they switch by rule of thumb. Bare bodies are fine: about 76,000 triangles for a whole person, 250,000 with the face close up, never the 695,000 that are stored | `parade`; bodies: `show -model people/stormelf_f` | Lead (levels), Crowds (choice) |
| 6 | Without the finer light nothing smooths edges: roof tiles far away break into dots | the city from a tower | Look |
| 7 | The cathedral loads every part at the level its nearest part needs: about 540 MB at its door, where each part by itself would need 285, and 170 at 60 m. Cutting it into areas of 20 m saves only 5%, so it has to be done part by part. The distances at which its parts switch are right: twice as near still passes, four times as near looks clearly wrong | `stream -heaviest 10` in front of the Minster | Lead |
| 8 | At most 256 lamps burn in a picture; from a tower at night the city has more | the city at 22:00 from above | Look |
| 6 | Without the finer light nothing smooths edges: roof tiles far away break into dots. `game -fine` now works in the city and the dungeon too; it becomes the usual way there once the PC has measured it | the city from a tower | Look |
| 7 | The cathedral loads every part at the level its nearest part needs: 562 MB in front of its door | `stream -heaviest 10` in front of the Minster | Lead |
| 9 | After the card is lost the program starts itself again instead of carrying on | `game -lose-card 500` | Lead |
| 11 | Things close to the eye are clearly behind the best games in blind judging: small shade under goods, stone and wood alike | the High Street at night | Look; models: the slice |
| 12 | Haze and edge smoothing count frames, not time: at 100 FPS light lags and trails about 2.4 times as long as at 240 (`fog.comp` 0.09, `steady.comp` 0.95) | the finer light at less than 240 FPS | Look |
| 13 | About 2 ms of the finer light stay however small the picture is drawn: coloured sun and clouds 0.70, haze 0.37, smoothing 0.34, glow and finish 0.28, probes 0.24 (measured on the PC before commit 8e8139b34 made clouds and haze cheaper) | `style -bench -drawn 0.667`, columns `fine_` | Look |
| 14 | Clouds are drawn in full where hardly any sky is in sight, about 0.7 ms in the cathedral before that commit | `bench` nave with and without clouds | Look |
| 16 | Sun shadows in the plain street took 330 µs in version e0e78b89 against 222 some versions before; cause unknown | the set's street, `sun maps` | Crowds |
| 17 | Unproven: rooms in the city come in without a hitch when running in from the street | tavern `house 113`, from (14, 346) to (10, 336) | PC |

## Fixed

- The loader sent every small piece as a copy of its own and spent its time waiting for them. All shapes for the first place in the city, from nothing: 5.1 s instead of 17.0 on the cloud's machine, in the same picture.
- Parts of buildings without hand-made levels hardly ever left their finest level, because a slip on the baked shading's layout counted as metres: the largest guild house as a whole now sends 294,000 instead of 363,000 triangles. Shows once a model is baked again (`bake -again`); older packs keep working.
- Small things with many corners took over 20 seconds to bake: the raiders' cleaver and great axe now 6 to 7.
- Somebody close up never sends the 695,000 triangles that are stored: bare 76,000, the face near 250,000, in the paladin's armour 140,000 to 157,000. All armour and bodies have measured levels.
- 262 methods were still made ready in the first 20 seconds of a street fight, up to 19 ms in a frame: whatever is reached through an interface, and lists and spans of our own structs. Now 4, under 0.3 ms; `game -run-only -late` names them (PR 473).
- One ran through people and creatures and stood inside them (PR 473).
- Any change of the sun's direction drew all kept shadow pictures again: each now goes on until its shadows are a texel and a half off, and never two in one frame (`street -check-day`).
- At most 256 lamps burned in a picture; beyond 120 m the light of all of them now comes from a map (`LevelLamps.Far`, `FarLamps` in common.glsl).
- With a wall close behind, the player's own back filled the picture, about 1% of the frames of a dungeon run; the body is left out there and only its shadow stays (PR 470).
- "… in hand" stood across the name of the next find when a pile held two good things (PR 466).
- Dressed people never got lighter beyond 20 m: 2,000 of them sent 35 million triangles a frame, now 4.5, and what they hold no longer vanishes there. Needs `bake` for `people` again (PR 461).
- After a far jump the loader gave memory back one step every few frames; now as much as the next step needs at once.
- Pictures by need, tried with a stand-in level of 800 painted pictures: sharp near, the same again on return, also with 8 MB of room.
- The first shot, hit and the like stopped 5 to 8 ms to be compiled; a published program is now compiled in advance, 2 such frames over 4 ms in a minute instead of 3 to 5 (PR 456).
- The game stood still for 140 to 240 ms (in the cloud) while memory was cleaned: showing and hiding things in a level left 3 to 4 MB of garbage a second, and the first cleaning went through all that loading had left (PR 451).
- Rays took in far things as finely as near ones: 9.4 million triangles in 56,000 places for the whole city, now 4.2 million in 14,800.
- A level that fits whole was still taken coarser since PR 432.
- Quick turns made whole pictures of coloured sun in single frames, 1 to 2 million rays at once, wherever there is stained glass (PR 440).
- The city turned 4 times too coarse after crossing it, for want of one long gap in memory (PR 432).
- The loader stopped for good when a copy took over 10 seconds (PR 432).
- The city's crash in its first frames, on the cloud's software card only (PR 414).
