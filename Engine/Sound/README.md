# Sound

One `SoundEngine` for the whole game, on one thread. Sounds are played by name; how loud, how far and how important each is stands in `Rules/SoundSheet.cs`, never at the call.

    var sound = new SoundEngine(contentFolder + "/sound", Walls.In(solids)); // or any ray: the first solid thing along a line, with its material
    sound.LoadAll();                                              // on other threads; what is not ready yet stays silent
    if (wanted) sound.Open();                                     // silent until here. False: no sound device, the game goes on

    // every frame
    sound.Frame(ear, forward, right, dt);
    bodies.Frame(); foreach (body in sight) bodies.See(in seen, dt);  // BodySounds: steps, landings, jumps, wall runs, wings, pain, dying
    sound.Bed("RoomDeep", 1f); sound.Hold("SpellBeam", point);        // loops last as long as they are asked for every frame

    // when something happens
    sound.At("HitBone", point); sound.Own("Hit"); sound.By(mine, "Swing", point); sound.Shot(GunVoice.Rifle, muzzle);

What a thing sounds like is decided here, not in the game. The game only tells what happened, once, where it shows it:

| Tell | what |
|---|---|
| `BodySounds` | every body in sight, every frame (`Walls.GroundOf(surface)` is what it stands on) |
| `FightSounds` | `Gun` every round, `Dry`, `Hands` (names from the first person poses), `Started`, `Cue` (`ISkillWorld.Cue`), `Launched`, `Stopped`, `Bolt`, `Thing`, `Blow`, `Marked`, `Confirmed`; for the prize rifle `Gun(..., voice: GunVoice.Prize)`, `Stuck(slugs, at)`, `Tolled(slugs, at)` |
| `FoeSounds` | the undercroft's creatures: `Says` when a bark changes, `Does`, `Winds` when a great blow begins (stop its voice when it is broken off), `Move` every frame; `Load()` with the level |
| `StreetSounds` | a street its people have left: wind, a loose shutter, the bell; `Fought()` at every shot. `GameSounds` makes it for the level named HighStreet, and hangs the bell on its place "Cathedral" |
| `RoomBeds` | the room the player is in and which of its arrangements this run has (from 1), every frame. Load `RoomSounds.Names` with the level |
| `CityBeds` | the city's trades, river, bells and air by the hour, worked out from the level file, and from the places of its people and animals (`CitySpots.cs`) and its carts and boats (`CityTraffic`) when given: `await CityBeds.Load(sound, level, cityData)`, then `Frame(serverSeconds, dt)`. The hour is `Sapien.City.CityClock`'s |
| `TownSteps` | a town's crowd, softer than any player and first to go when too much sounds: `See` returns true when a step falls, then `Step` with the floor |

`At` and `Own` return a `Voice` that can be moved or stopped. Things that make one plain sound need no table: `At("Gate", p)`, `Bats`, `Chains`, `Bones`,
`LampOut`, `LampLit`, `Winch`, `LiftBell`, `Toll`; `Bed("Tide", 1)` while the water rises; interface: `Own("Open")`, `Close`, `Pick`, `Place`, `Refused`, ...

- Names are files, or takes of one (`Swing1`, `Swing2`, no gaps), in the folders of `content/sound`: `world`, `guns`, `city`, `races`, `rooms`, `creatures`, `interface`.
  They are made by `Blender/sound` (`build.py`); copy what it makes there. The city's, the races', the rooms' and the creatures' are loaded where they are needed: `Load(names)`.
- Music: `sound.Music("CityDay", 0.5f)` every frame, null for none. Files `music/NAME.ogg`, 48 kHz, going round, read from disk while they play (`Music.cs`). `inStep: true` changes
  between two equally long versions of one piece (day, night) at the same beat.
- `Mixer.cs` turns up to 60 voices into two channels: no locks, no memory, no clock, so the same orders give the same samples. Shots far off are late and
  use the recording made far off. In a crowd the whole steps back a little (`Ride`), and nothing passes the ceiling (`Peak`).
- `Space.cs` is Valve's Steam Audio: measured ears for the first 16 voices, and one echo from 1,536 rays that bounce through the level around the listener, on
  a thread of its own, anew after every half metre. Without its library, or with `UseSteamAudio = false`, `Head.cs` and `Echo.cs` do the same more simply.
- `WallAnswer.cs`: in the open every large wall gives a shot back from its own side, as late as the way there and back takes; between houses on both sides
  the tail is a street's (`Between`). Under a roof neither: there `TailIn` is the room. Files: `Blender/sound/street.py`; the rest of that fight: `fight.py`.
- `Speakers`: headphones (default) or loudspeakers. Belongs in the settings screen.
- Fairness: a race changes the colour of a step or a cry, never how loud it is or how far it carries (`Rules/RaceSounds.cs`).
- Test: `dotnet run -c Release --project Engine/Tests/Sound`. Scenes to listen to: add `-- scenes OUTDIR [around|rooms|races|crowd|street-guns|street-hits|street-skills|street-bruiser|street-prize|street-fight]`.
  `-- city packed.level` also checks every named place of the real city (`Tests/CityWalk/run.sh` packs it); run it after the city plan changes. Never play them on coran's PC.
