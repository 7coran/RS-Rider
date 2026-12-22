# The world people stand in

Plain C#, no drawing code, used by the game and the server. Collision is Jolt inside; nobody outside this folder sees it.

    using var level = new Level("Vespergate.level");       // names, places, people, spawns, travel: always in memory
    var solids = new LevelSolids(level);                   // collision, by district
    solids.LoadAll();                                      // a server
    solids.LoadAt(spawn, 160);                             // a player arriving somewhere: waits
    solids.Follow(position, velocity);                     // a player, every tick: loads ahead, drops behind
    if (solids.Ready(position, 3)) Move(...);              // else hold the body still, it would fall through

Movement, shots and sound use `ISolids` (`Solids.cs`): `Cast`, `Ray`, `Overlap`, `Ready`. Any number of threads may ask at once,
nothing is allocated, and answers do not depend on the order districts were loaded in, so client and server agree.
`Touch.Surface` says what something is made of.

One level is one file (`Level.cs`): a head that stays in memory, then districts of 128 m, each packed by itself.
`Level.Read` unpacks one district (heights, surfaces, pieces) for anybody else who wants it, such as drawing far or grey land.
Metres, x east, y up, z north, yaw clockwise from north, triangles clockwise from outside and solid from their front only.
A building's picture carries the same name and frame as its entry in `Head.Buildings`.

A level without a ready-made file gets one from its models: `LevelBuilder.Add(name, kind, shapes, placed)` for each model with its
`COL_` shapes, then `Write`. Shapes are triangles with a `Surface`, in the model's own space.

From a `NAME.level.json` (`Engine/FORMAT.md`): `FromModels.Build(text, shapes, path, "gate", "breaks")`. It hands back the items of the kinds
you name, because they open or break, and leaves out `"solid": false`. `FromPacks.Shapes(PACKS)` gives it the shapes of baked models. For the game and its servers in one step:

    Engine/bin/Release/net10.0/Sapien level CONTENT/levels/undercroft/undercroft.level.json PACKS DATA     # writes DATA/levels/undercroft.level
    Engine/bin/Release/net10.0/Sapien game OUT -data DATA -level undercroft -at Library -arrangement 3

**Rooms that differ from run to run.** `Building.When` and `Place.When` say "Library:2": only while the Library stands in its second
arrangement. Give this run's choice to `new LevelSolids(level, chosen: ...)` before anybody enters; `level.Arranged(3)` puts every room in its
third. Without a choice everything is in its first.

**What travels by the clock alone**, such as the city's carts and boats: a `ClockSolids` knows where each thing stands on any tick, so ticks can be
played again. It gives the still world plus whatever is near one body (`With`) and says how far a deck takes whoever stands on it (`Under`).

**What changes while people are inside**, such as doors, gates, lifts and walls that break: `new MovingSolids(solids)` lies over the still
world, answers for both and is an `ISolids` itself. `Add` a thing with its shapes, then `Move` it (hinge at its origin) or `Set` it there or gone.

Checks: `dotnet run -c Release --project Engine/Tests/World`, on made-up levels, or with a level file behind `--` to measure a real one. It fails when
an answer allocates, when load order changes an answer, or when the ground is missing under somebody flying.
`Tests/CityWalk/run.sh` cuts the city into its level file (`OUTDIR/packed.level`) and walks all of it with the game's own movement.
