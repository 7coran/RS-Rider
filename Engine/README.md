# Sapien's own engine

Plain C# (.NET 10) and Vulkan 1.3. One program, `Sapien`, with a mode for everything: play, serve, bake, check, pictures, bench.
The Unity project in `Assets/` stays untouched as what we port from. Models, levels, animations and materials: [FORMAT.md](FORMAT.md). What comes in which order, and what proves it done: [ROADMAP.md](ROADMAP.md). What is wrong and who fixes it: [FAULTS.md](FAULTS.md).

## Folders and who owns them

An owner decides what goes in. Anybody may fix a bug anywhere; big changes to a folder go through its owner.

| Folder | What | Owner (thread) |
|---|---|---|
| `Core/` | Packed files, loading while you move, log, crash note. Depends on nothing | Lead the move to our engine |
| `Bake/` | `content/` to packed files: levels of detail, clusters, packed textures | Lead the move to our engine |
| `App/`, `check.sh` | `Program.cs` with the modes, the checks | Lead the move to our engine |
| `Draw/`, `Draw/shaders/` | The card, one frame, choosing what is seen, shadows, bodies, crowds | Build our own engine to compare |
| `Draw/Light/`, with its shaders | Light, materials, sky, fog, effects, smooth edges, tone | Make our engine look the best |
| `Rules/` | Movement, skills, loot, creatures, dungeon, accounts. No drawing, no window; game and server use the same | Run the game on our own engine |
| `Rules/Dungeon/`, `Foes/` | The undercroft's creatures: minds, ways, attacks and what a shot at them hits (`FoeStage`, `FoeState`, `FoeShape`); how they move on screen (`FoeFigure`) | Build dungeon enemies and pathing |
| `Rules/Accounts/`, `Server/Accounts/`, `Server/SignIn/` | Who somebody is, and keeping what they have: `Docs/ACCOUNTS.md` | Build player accounts and saving |
| `Rules/Twists/` | Rules from other games, each with its own switch: read its README before adding one | Add fun mechanics from other games |
| `Rules/Courses/`, `Rules/Events/` | Races players lay out, and events anybody can join (the giant, rocks with ore) | Add fun mechanics from other games |
| `Game/` | Input, camera, player and effects on screen | Run the game on our own engine |
| `Interface/`, `Draw/Flats.cs`, `Game/PlayScreens.cs` | The interface: style sheets, layout, letters, mouse and typing, and every screen. `Interface/README.md` | Bring the UI to triple-A quality |
| `FirstPerson/` | Weapons and hands: poses without drawing, and a small drawing part | Make guns look and feel weighty |
| `World/` | Collision (Jolt), ground, named places. No drawing code | Make the city walkable in game |
| `Motion/` | How everybody moves: one skeleton, clips, each race's own way, hands on weapons, body sliders. `Motion/README.md`. Depends on nothing | Animate every race in our engine |
| `Sound/` | Loading, mixing, distance, walls, echo. No drawing code | Improve the game's sound |
| `Server/` | Server, network, scripted players. `Server/Net/` joins the game to it: `Host`, `Link` | Connect players through our own server |
| `Tests/` | One small program a library, `Tests/NAME/NAME.csproj`, that ends with an error when something is wrong; `check.sh` runs them all | each library's owner |
| `Trials/`, `Play/` | Test scenes, measurements and the first playable trial. The game never needs anything in here; `Play/` goes away when `Game/` replaces it | whoever needs one |

Arrows go one way: `Core` <- `World`, `Bake`, `Motion` <- `Rules` <- `Sound`, `Server`, `Game` <- the program. Nothing but `Draw`, `Game` and the program knows of the card.
The game uses `Server/Net/` (its README shows how), which runs `Rules/` and nothing else. The rest of `Server/` measures thousands of scripted players,
with its own copy of shots and damage (`Shared/`) until its fast loops move into `Net/`.

## Working together

- **`main` is the shared branch.** Merge it into yours before you start and at least once an hour, and merge yours into main as soon as a piece works,
  several times a day. Unfinished things go in behind a switch that is off.
- Before every merge into main: `sh Engine/check.sh`, with DATA when drawing changed. It must pass.
- Then `sh Engine/tools/ready.sh`, and merge the pull request at once: it merges main in and builds the two together, which no pull request does for us.
- New things in new files. In `Renderer.cs`, `common.glsl`, `Program.cs` and `Sapien.csproj` add at the end of a list and keep edits few: everybody touches them.
- A struct shared with shaders is changed in C# and `common.glsl` in the same commit, field by field.
- `System.Numerics` vectors, metres, y up, z ahead, nullable on. No stand-ins for Unity's types in new code.
- Ready-made libraries first (Jolt, SDL3, meshoptimizer, Recast, zstd). Our own only where it is clearly faster or nothing fits.
- In a frame: no memory taken, no waiting for a file or the card, and no exception for something that can happen in play (a full list, a missing file, a lost card).

## Build, run, check

    apt install dotnet-sdk-10.0 glslang-tools mesa-vulkan-drivers     # cloud; draws without a graphics card, about a second a picture
    sh Engine/tools/get_data.sh DATA                                  # test scenes, once
    dotnet build -c Release Engine/Sapien.csproj
    Engine/bin/Release/net10.0/Sapien street OUT -data DATA -pictures -moments 9,38
    Engine/bin/Release/net10.0/Sapien bake CONTENT PACKS -only city/tavern      # GLB to packed files
    Engine/bin/Release/net10.0/Sapien show OUT -packs PACKS -model city/tavern  # pictures of it
    Engine/bin/Release/net10.0/Sapien stream OUT -packs PACKS -level levels/NAME -from 0,3,-110 -to 40,25,0   # a level as it loads round the camera; -check compares with loading it whole
    sh Engine/check.sh [DATA [PACKS]]                                 # seconds without DATA, some minutes with it; PACKS: also every level in it called small*

- FPS from the cloud means nothing. There: compare pictures and count triangles. FPS comes from "Measure our engine on the PC": hand it a pushed
  commit, what changed and what should be faster (`/mnt/project-files/engine-1222/engine-set/README.md`). A row more than 4% slower needs a reason
  before it goes to main.
- `Sapien play` opens a window. On coran's PC only when coran asks. Every other mode opens none and is silent.
- For Windows: `dotnet publish Engine/Sapien.csproj -c Release -r win-x64 --self-contained`.
- After changing a shader: `-validate` runs the Vulkan checking layer (`apt install vulkan-validationlayers`).

## How a frame goes

Bones; choose objects, then clusters of about a hundred triangles, on the card (`objects.comp`, `clusters.comp`); draw triangle numbers only;
depth pyramid; test again what was hidden last frame; the sun's maps; lamps per tile; corner shading; colour every pixel once (`resolve.comp`); effects; tone; interface.
Bodies: the program writes only where each one stands and the moment of its clips (`Moving`); `bodies.comp` and the pose shader do the rest, so a body costs
the processor next to nothing. Last frame's bones and places stay on the card (`f.bonesBefore`, `f.movingBefore`, equal to now's after `Renderer.Cut()`).
Leaves, hair and sheets seen from both sides carry the object flag `Scene.Holes` (set by `Scene.Place` from the material) and go through lists and shaders of their own
(`holes.*`), so everything whole is drawn without asking its picture. `tools/trees.py` makes the scripted trees.
Players and people go another way: `Draw/People.cs`. Within 20 m the program works out every bone (`Motion/Animator.cs`: feet on the ground, hands on weapons,
fingers, tails, aim); farther off it sends one small record a person and `people.comp` blends movements worked out once for each race (`Motion/Far.cs`). A
person's parts lie together in the list of objects, finest level first, weapons last; from the third level on, all parts without pictures are one shape.
What people have on comes while the game runs: `Draw/Wardrobe.cs`, `People.Wear(i, clothes)`. `Clothes` is a set for each slot (helm to cape) and a number for hair, beard and
horns. A thread of its own reads, fits, joins and sends the shapes into room set aside for them (600 MB in the game); until something has come people stay as they were, and
whoever is dressed alike shares it. From a few metres on an outfit is one shape. When the room runs short everybody is taken coarser, never undressed. `Game/Looks.cs` says who
wears what; `-wear gear/paladin` puts a set on everybody, and `Sapien parade OUT -data DATA -outfits paladin,none -hairs` shows a crowd in mixed clothes.
Lamps: `tiles.comp` lists them for each square of the picture, `lampgrid.comp` for each 4 m of the world round the eye; whatever is not a pixel (rays, haze) asks `LampsNear(at)`.
The sun may wander: each kept map of its shadows is drawn again when it is a texel and a half off, one a frame (`Renderer.Keep`; `street OUT -check-day` shows it).
`street OUT -work -people 2000 -every 1` writes what a frame asks for along the run (triangles, clusters for each look, sun pieces, memory), on any machine; `parade` prints the same for its moment.
Bodies step down to about 250 triangles and an outfit to a triangle a pixel (`Wardrobe.Fetch`, `Joined.Lighter`, which first drops what nobody can see from outside).
Measured runs write `slow_<step>_us` beside `<step>_us`: what the step took in the slowest hundredth of the frames (`Draw/SlowFrames.cs`); look there first when the slowest 1% is low.
The style street's programs hold one style only (`STYLE` in `townpaint.glsl`, from `Scene.StyleNumber`): a scene can't change to another style, only to another time of day.
The programs that colour pixels hold only what a scene can show (`Scene.Surfaces`): give a new big kind of surface a bit there, or it is never drawn. `Frame` in C# is packed by four and
the card's is not: keep every address in it at a multiple of eight with a pad, or it is read from the wrong place.
Skill effects: `Draw/Effects.cs`. An effect is a few layers of particles in a table; a cast is one small record, and `effects.comp` works every particle out from
the time alone, leaves out what is off the picture or hidden, and thins what is far or paints too much (`Effects.Budget`). `sparksort.comp` puts them in order together
with the program's own sparks, which need no order any more. `Trials/CardSkills.cs` shows how to make and cast some; `-cpu-effects` compares.
Dungeon creatures: `Foes/` poses them, `Game/FoeBodies.cs` draws them in the game. `Sapien foes OUT -packs PACKS -kind bruiser -doing "at ease,goes,blow 0" -moments 0.5,1` photographs any of them doing anything.
The sun has four maps (`Renderer.Maps`): two follow what the camera sees, two lie round it out to 400 and 1,600 m (`Scene.SunReach`) and hold only what
stands still. They keep the city from frame to frame (`Way.KeepSun`); only what moves is drawn again,
and only where its shadow falls on something in the picture: the maps are drawn after the camera's depth, and `shade.comp` marks where shade is asked for. Call
`Renderer.Change(...)` for one still thing that opens, breaks or
moves, `SunChanged(lo, hi)` for a box in which much came or went (only that part of the kept maps is drawn again), `SunChanged()` for everything. The street test uses both, and coarser bodies far off; `-earlier` turns them off, `-people 2000`
fills the street, `-trees PACKS` sets trees beside its lamps, and the row `fly` crosses the city at 120 m a second.

Levels load round the camera (`Draw/Stream.cs`): `var scene = Scene.Empty(PACKS)`, whatever else the scene needs, then `scene.Stream = new(gpu, scene, PACKS, "levels/NAME", BYTES)`
before the renderer is made. A thread of its own reads, unpacks and copies on the card's copy queue; a frame only switches what has arrived, a few numbers each.
Far things stand as one simple shape until their parts are there, and nothing disappears before its replacement has arrived. BYTES is the most memory it may use for shapes: with too little it
takes coarser levels and never fails. Between the parts and that shape large buildings have finer simple shapes (`ModelNote.Middle`), which come and go with the distance like every step, so that only the roughest, 1,000 triangles at most, is always here;
leaves thin out by themselves (`Shapes.Thinner`). `-heaviest 20` names the models that send the most triangles from a place: look there first when a view is slow. `stream OUT ... -check` compares with loading everything, and must find no difference. An object that can get a different place in the lists
from run to run carries its own number for faces in the same place (`Scene.Turn`).
Several levels at once, each with its place in the world, and items that come and go while one plays (`Stream.Part`): `Arrange` for another arrangement, `Show` for one item, `ShowLevel` for all. `Sapien stream ... -arrangement 3 -check` proves it to the last bit.

When something goes wrong in play: a list on the card that is too short keeps what fits, and the next frames take coarser shapes until it all fits again (`Renderer.Eased`); in every other mode
it is an error (`Renderer.Strict`; `-soft` and `-small-room N` try the game's way in a test). A lost card ends the program, which leaves a note and starts itself again (`Core/CrashNote.cs`;
`-lose-card N` tries it). New memory holds anything at first: `-dirty` fills it with rubbish, so that what is read before it is written shows in a test. Notes, the log and the log before it are in OUT/logs, on the player's computer only.

Pictures of baked models come at the size the screen needs (`Draw/PictureStream.cs`): all of them up to 64 pixels at the start, finer ones as the shader's votes ask for them,
within `Renderer.PictureRoom` bytes (1.5 GB wherever a level is loaded round the camera; `-pictures-mb N` sets it anywhere, 0 loads everything whole). Materials are changed on the
card when a finer picture has arrived, so a new kind of shader for baked materials has to call `MadeSeen` (`made.glsl`), or its pictures stay at 64.
