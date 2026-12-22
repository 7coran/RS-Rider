# Motion: how everybody moves

    var animator = new Animator(Clips.Read(bytes));                    // one for each thread; Data/people.clips
    var body = new Body(skeleton.WithWorn(), sliders);                 // one for each race and slider setting, shared
    var actor = new Actor(body, seed);                                 // one for each person near the camera
    animator.Pose(actor, state, dt);                                   // each frame: turns and places of all bones
    actor.Body.Write(actor.Turns, actor.Joints, rows);                 // three rows a bone, from the made mesh to the person's own axes
    var gun = actor.Held(1);                                           // grip, z along barrel or blade; draw it at Body.HeldSize

The game fills `State` (`Doing.cs`) from what it knows and nothing else: place, speed, yaw, pitch, the `Is` flags, what each hand holds and does.
It costs about 3 millionths of a second a person on the processor and takes no memory while running.

**On the screen** use `Draw/People` instead of the above: `Race(packs, "redorc_m", "gear/paladin/torso")` or `Creature(packs, name)` for bodies, `Ready`,
then `Dress(i, model, sliders)` once and `Show(i, state)` each frame, `Update(eye, dt)` after the last. The nearest 200 within 30 m are posed by the processor
with everything above; everybody else by the card (`Far.cs`, `people.comp`) from half a megabyte of poses a body, with the same `State`. People pass
from one to the other unseen. Creatures posed elsewhere hand in their rows: `Show(i, rows, at, yaw)`. A field of them, to look at or to measure:
`Sapien parade OUT -data DATA -count 2000 -moments 1.3` (or `-film 5`, or `-measure`); its options are in `Trials/Parade.cs`.
`Sapien moves OUT -data DATA -race redorc_m,redorc_f` plays every movement of somebody with a rifle by the game's own rules, close by and at normal speed (`Trials/MoveFilm.cs`: `-list`, `-only run,stop`).
`-doing reel -count 7 -wide 7 -race a,b,c -film 12` takes a row of people through everything one after the other.

- **One skeleton** (`Bones.cs`): 21 bones in a fixed order for every race; tails, wings, jaws, ears, plates and flaps come after, found by name
  (`Tail1..4`, `Wing.L/R`, `Wing2/3`, `Jaw`, `Ear.L/R`, `Fingers/Fingers2/Thumb.L/R`, `Plate.<limb>`, `FlapF/B`; the last two are added while loading). Resting axes: y along the bone, z ahead.
- **One set of clips** made on the human. `Fit.cs` carries them to any body: feet follow the human's path at the leg's size and roll over the ball
  without sliding, arms stay out of the trunk, a sword's hilt stays in the fist.
- **Each race's own way** is one line of numbers in `Styles.cs`: stoop, sway, bounce, stride, arms.
- **Weapons** (`Hold.cs`): the gun or bow is put where it aims first, then the arms reach for it; `Body.Fists` and `HeldSize` fit it to the size of the hands. `State.Reload` (0 none, up to 1)
  is the whole change of a magazine. The finished models come from the packs `held/rifle`, `held/pistol`, `held/bow` (`People.Ready(material, packs)`).
- **On the spot** (`Plant.cs`): feet stay where they stand while he turns, the body twists over them, and they step after it one at a time.
- **Sideways** (`Animator.Aside`, `Face`): there are no side steps. The legs run the way he goes, the hips turn half of it, knees and feet about two thirds, the trunk
  stays with the aim; from about 110 degrees on he runs backward.
- **Two hands on a gun** keep the shoulders from swinging with the steps (`GunSteady`); a grenade is a captured throw with the free hand (`Throw`, clip `toss`), held
  back for as long as he holds on to it.
- **Blows** (`Animator.Moves.cs`): `State.HitFrom` picks the side he flinches from and the way he falls; falls, heavy hits, hard landings and getting up are cut from captures by
  `Blender/felknight/moves/blows.py`. `State.Jumps` gives the second jump its kick and the third its somersault.
- **From one kind of movement into another** (`Animator.Changes.cs`): the new one starts at once and whole, the last pose is laid over it and fades. A weapon is
  swapped low at the side. The tests hold the hardest jerk of any joint; add new kinds of movement to `Changes` in `Tests/Motion/Checks.cs`.
- **Sliders** (`Sliders.cs`): seven signed bytes; the size of a bone is never handed to its children.
- **Ground** (`Ground.cs`): give `Animator.Ground` (or `People.Ground`) and feet stand on slopes and stairs, hips follow. Films: scenes `walk-up`, `run-stairs`, ...
- **Work** (`Working.cs`): sitting, sleeping in a bed, reading, hammering, selling, digging and so on are loops made from angles; set `State.Work` on somebody who stands. Near and far people show the same. Scenes `work-Sit`, `work-Hammer`, ... in the tests.
- **Feathered wings** (`Wings.cs`, 22 bones, any body whose pieces bring `Wing`, `Wing2`, `Wing3` and `Fan1..8`): folded, half open in a run, a beat on a rise, spread in a fall. How they open is
  `Data/wings.bytes`, made by `Blender/races/wing_table.py wing_clips.glb OUT`. Wings without fans keep the simple chain in `Worn.cs`.
- **Wall runs** are the run itself, tilted until the feet are on the wall.
- What has no clip (ropes, slides, flips, rails, climbing, wind-ups, most skills) is posed in `ByCode.cs`. A `Trick` is a movement of a moment: roll, dash jump,
  push off a ledge, kick off a head, thrown by a blast, a blow coming down. `Game/PersonState` sees them in the movement itself, so nothing is sent for them.

`dotnet run -c Release --project Engine/Tests/Motion` checks every race at both ends of the sliders: feet slide less than 8 %, stay on the ground, no
joint breaks, no memory taken. The same program films any body or armour GLB without a graphics card; its first lines say how.
A new race: a line in `Styles.cs` and its rig in `Tests/Motion/Data/races.json`, then run the checks and look at the film.
