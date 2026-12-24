# Working on RS Rider

For whoever wants to look inside, build it or change it. What the game is and how to play it: [the front page](../README.md).

**Not yet ridden on a real trainer or in front of a real camera.** Everything so far was tried with made-up riders.

## What is here

| Folder | What it is |
|---|---|
| `Game` | The game: roads, riding, screens, sounds, routes, training, made-up riders for tests |
| `Rules` | Skills, fights, gear, quests, diaries, farm, house: plain C# without engine or trainer |
| `Bike` | Trainers and sensors (Bluetooth, ANT+), safety, workouts, ride files. Its README says how the game talks to it |
| `Body` | Jogging: what a camera sees of somebody becomes steps, knees and leaning |
| `Content` | Quests (README there), diaries, riddles, routes, the road map, sounds, looks |
| `Engine` | Began as a copy of Sapien's engine and since 22 December goes its own way, tuned for this one small level. Take single things over from there by hand, never the whole folder |
| `tools` | Packing for Windows, making the sounds, reading off the map what lies under the wheels |
| `Tests` | `dotnet run -c Release` in `Rules`, `Bike` and `Body` |

The models of Varrock are on the branch `level` of this repository. Without them the game runs on plain shapes, so everything but the look can be worked on.

## Adding something without touching what others write in

Many people work on this game at once, so everything that all of them would have to touch finds itself. `Rider extras` lists it and fails when two want the same key, verb or place.

| You add | In a file of your own |
| --- | --- |
| a verb of the command line | `[Verb("film-photos")]` on a `static int Run(string[] args)` |
| keys, or anything that runs beside the ride | a class derived from `Extra` (`Game/Extras.cs`): its keys, `Opened`, `Frame`, `Rode` when a ride is over, `Close`. `S` is the running game. One that fails is left out and the ride goes on. `Game/RideKeys.cs` is an example |
| lines in the options | `[Section("Picture", 30, "Weather")]` on a `void X(int x)` in `Game/Old/OldScreen.Weather.cs`; nine lines at most, made with `Tick`, `Set`, `Pick` and `Go`. More of them on one page become names in its first line |
| a window | `[Sheet("album")]` on a `void X(int x, int y)` there, from `Sheet2` to `Cross`; `Screen.OpenSheet("album")` opens it, over the first page too |
| something to remember | `public sealed partial class Wants` in a file of your own, namespace `Rider.Game.Old`, with a value that suits whoever never sets it |
| words about it | a file of your own in `Docs/`, and nothing in this one; the front page (`README.md`) is for players |

The first page (`OldScreen.First.cs`), the names of the pages of the options and the order of a frame (`Rides.Window`, `View.Frame`) are the lead thread's: ask there.

## Build and look

Needs .NET 10. Without a window, on any Linux machine:

```
dotnet build -c Release -o /tmp/run/t
/tmp/run/t/Rider try -world gielinor -minutes 40        a made-up rider plays; ends with checks. -foot jogs, -sound counts sounds
/tmp/run/t/Rider swap [OUT -grey]                       bike and feet, and the keys beside them, changed in the middle of everything; with OUT, pictures at the three sizes
/tmp/run/t/Rider listen OUT.wav -world gielinor -at square -seconds 30       what a player would hear, as a file (Game/Listen.cs has the rest)
/tmp/run/t/Rider weight [DIR]                           how the bike answers legs, brakes, hills and keys, in numbers, and whether it does so at any number of frames; with DIR, every frame as a table
/tmp/run/t/Rider ride-sound OUT.wav [-still]            what is heard on a ride over every ground, with sprint, roll-out and brakes, as a file; -still leaves the city out. Loudness: Game/RideNoise.cs
/tmp/run/t/Rider sounds -world gielinor        meets every foe and does every job; fails when one of them is silent or a sound has no file
/tmp/run/t/Rider train                                  a workout, its ride file and its records
/tmp/run/t/Rider outing                                 bike, keyboard and feet in the statistics, each for itself, also after a crash
python3 -I tools/ridefiles/check.py FILE...               # activity files (.fit) read by Garmin's decoder and a second one, never by ours; `Rider outing -files DIR` makes some
/tmp/run/t/Rider routes                                 four made-up people ride every route
/tmp/run/t/Rider film OUT -grey -when ride,talk,page    pictures. With the models: -level DIR instead of -grey; -plain is the quick light
/tmp/run/t/Rider spots OUT -level DIR -what mine        every place with something to do, from above
```

The level is found by `-level DIR`, in `game/World` beside the program, or in `%LOCALAPPDATA%\RS Rider\World`. It holds `packs/` and `gielinor.level.json`.

For Windows: `sh tools/windows.sh OUTDIR` writes the folder `RS Rider` with everything but the models. `tools/readme.txt` is what the player reads. A whole version with its setup program and its updates: `tools/release.sh`, see [INSTALLING.md](INSTALLING.md).

## Light and speed

The level is small, so its bounced light is worked out ahead instead of being traced in every frame. That takes away the ray trees, the light probes and their noise, and leaves room on the card for the whole level at full detail.

```
/tmp/run/t/Rider settle -level DIR                      works the light out for the four hours of the day, about ten minutes, into DIR/gielinor.light
/tmp/run/t/Rider views OUT -level DIR -only square,gate -light still,fine,plain       ten places for comparing pictures
/tmp/run/t/Rider pace OUT.csv -level DIR -light still,fine       rides through the whole level without a window and writes the FPS
```

- `settle` needs `libembree-dev` (Linux). Run it again after a change to the level, or to an hour's sun or sky in `Hours` (`Game/RouteDolls.cs`).
- Only two hours of that light lie on the card at a time; the next is read from the disk when the hour turns.
- `Rider lanterns Content/world/gielinor.lanterns.json -level DIR` finds the level's street lanterns, `Rider roofs Content/world/gielinor.roofs -level DIR` what keeps the rain off, `Rider trees Content/world/gielinor.trees -level DIR` where each tree stands, `Rider shore Content/world/gielinor.shore -level DIR` where the water ends and what its bed looks like, `Rider grass Content/world/gielinor.grass -level DIR` where short grass and pebbles are, and `Rider shades Content/world/gielinor.shades -level DIR` (after `lanterns`, a quarter of a minute, needs Embree as `settle` does) what stands in the way of the lanterns. Run them again after a change to the level.
- Seasons: `still@autumn`, `still@snow-winter`, and half way `still+Season=0:0.5:0` (spring:autumn:winter); `still-season` leaves them out, `still-snow` only the lying snow. Which pictures turn, fall or stay green: `Game/Growing.cs`; the colours: `season.glsl`, whose `SeasonGrass` is there for anything else that is grass. Bare trees are not drawn less brightly but not at all (`Fallen` in `common.glsl`).
- An hour and rain in pictures: `views OUT -light still@night,still@rain,still@dusk-rain`. `flash` among the words is a lightning right ahead (`still@storm-flash`). What falls and blows through the air: `Game/Falling.cs`, timed and checked by `Rider weather`; what each weather does to light and fog: `Game/WeatherLook.cs`. What glows after dark: `Game/AfterDark.cs`; what the wind moves: `Game/Growing.cs`.
- Beyond its edges the level stands again, turned over, three times outwards (`Town.Again`); it takes no memory.
- Without `gielinor.light` the game traces its light as before (`fine`), and without a card that can trace, or with `-plain`, it takes the quick light.
- Any command with `-no-rays`, `-no-mesh` or `-memory 4` (GB) draws as on an older card. The light worked out ahead needs none of these; without it (`-light fine`) a card has to have rays. `Gpu.Lacks` says what a card can't do.
- `views -only "fork8>lake"` stands near the end of a road and looks on, for the edges of the map.
- `-light still,still-calm,still-side` switches single ways of working, to see in `pace` what each costs or saves with one build: `soft` (edges of shadows), `river` (mirror and ripples), `rides` (bikes and carts smooth), `drift` (the clouds' picture made seldom and carried by the wind), `beyond` (the land beyond the edges), `wind` (leaves and grass), `shore` (the water's shallows, foam and wet banks), `mist` (mist in hollows and over water, sunbeams, fireflies) and `grass` (short blades and pebbles near the camera) are on and go off; `side` (steps side by side), `calm` (flat places ask once for four pixels) and `bones` (read once a pixel) are off and go on: the last two cost time on a 4060. Several: `still-calm-soft`. The list is `Ways` in `Engine/Draw/Light/Fine.cs`.
- `-light still+Exposure=1.2+Haze=1` tries other weather; the names are the fields of `Mood` in `Engine/Draw/Light/Fine.cs`. With `-ask FILE` the program stays and takes more pictures as lines are added to the file.
- Every pixel is drawn, and FPS are counted that way. With "Every pixel" switched off in the settings, a screen with more than 1080 lines gets only as many as 1920x1080 has (`View.Share`), and the frames before fill in the rest; the interface keeps all of its own. `-drawn 0.67` was visibly rougher. `views -size 800x450 -closer 3.2 -ride 8 -drawn 0.75` photographs the middle of such a picture while riding.
- NVIDIA's helpers are off unless asked for, and FPS are counted without them: `-nvidia dlss` lets DLSS put the picture together (from two thirds of the width; `-drawn 1` draws all and only smooths), `-nvidia frames` shows a made-up frame after each drawn one, `-nvidia dlss,frames` does both. It works for the game itself, `views` and `pace` (made-up frames only in the window). It takes an RTX card and, in a folder `nvidia` beside the game, these files out of `bin/x64` of the release 2.14.16 at github.com/NVIDIA-RTX/Streamline: `sl.interposer`, `sl.common`, `sl.dlss`, `sl.dlss_g`, `sl.reflex`, `sl.pcl`, `nvngx_dlss`, `nvngx_dlssg`, `NvLowLatencyVk` (all `.dll`). If one is missing, the game says so and goes on without. Another release has other shapes: check `Engine/Draw/Nvidia.cs` with `tools/nvidia/try.sh` first.
- The sun's maps are kept from frame to frame and must keep their size: the view widens with speed. `pace` and `views` print how many pieces were drawn into them; while nothing changes, "still" is close to 0. `pace -count 40 -size 320x180` counts it on a slow card, `views -swell 0.05` widens the view.
- What stands between the camera and the rider: leaves and twigs are left out (`clusters.comp`), and in narrow places the camera goes round to the free side (`View.Clear`).

## Rules that hold everywhere

- Everything is balanced on effort, which is power against what this rider can hold for an hour. Never on watts.
- Nothing reaches a trainer without `Bike/Guard.cs`. It goes flat when the game stops.
- Nobody is asked for more than 40 hard seconds at a time, high knees last at most 20, and resting is never blamed.
- Trainers tell the game what legs do more than a second late, so every dodge has a long warning.
- Camera pictures are never stored and never leave the computer. Ride files stay on it too.

## Routes

`Content/world/NAME.routes` (the format is explained at its top) holds the named routes of the world file with the same name. A route names places and is laid on the roads by itself, so it survives a new road map as long as the names stay.

- `Rider routes [part of an id]`: on the bike and on foot, and leave, stop, lose the signal and come back. `-table` prints what each route asks and pays.
- Long routes change from lap to lap: the laps go other ways (`loop NAME places`, used as `@NAME`), the hours pass (`hours dawn day dusk`), and from 6 km on every lap may have a wind of its own, rain or a market day, always the same for the same route and lap, so that times stay comparable. `-table` complains when a lap repeats more than 70% of the one before.
- Races are routes with a line `race N`: N others out of `Content/world/racers.txt`, each with a strength and a temper (`Game/Race.cs`). The field is set by the effort that gold asks for, so somebody who rides for gold wins about half of the time; winning makes the next field a little stronger, coming in late a little weaker. `Rider routes race_ -field` rides them on paper and says who wins how often.
- What next (`Game/Deeds.cs`): `play.QuickDeeds()` is four to six good things to do for this rider now, never one that is locked, each begun with one press; the first page and the window "What next?" (N, or Back on the bike, `OldScreen.Next.cs`) show them. They run as a quick trip (`Trip.Errand`): the rider's own trip lies aside meanwhile and comes back. `Rider trips` begins every one of them for four riders and sees it through. Whoever is led somewhere is offered nothing else on the way, unless they stand still for three seconds. `Rider film-next OUT -grey -world gielinor [-keys]` films and writes down everything a new rider reads in the first ten minutes.
- Trips (`Game/Trip.cs`): several stops in a row (`Stop`: a spot, a place, a route, a quest, or whatever the goal says) with how long each lasts. The trip rides there, works, banks full bags, and goes on without a hand; whoever takes another way or does something else finds it waiting, and after 45 quiet seconds it goes on. It lies beside the save as `SAVE.trip`. `Rider trips [-foot] [-tell]` plays them and everything that may come between. The window: `Plan1` in `Game/Old/OldScreen.Trips.cs`, two presses of the routes button on the bars.
- The roads of Varrock come from `tools/net`: `grid.py` reads out of the level what stands where, `roads.py GRID.npz [PICTURE.png]` finds the ways between the places of `gielinor.net.json` and writes them into the world file. It says which wishes are walled off. Places a route or a spot names are `pinned`.
- `Rider steps OUT [-body rider_m,local_man] [-do all|walk|jog|knees|sprint|stop|start] [-fps 60] [-film]`: how somebody walks and jogs, without the level: fails when their feet slide, fall twice, or are heard at another moment than seen.
- `Rider heads -level DIR` and `Rider chart -level DIR`: the talking heads and the picture of the land for the maps, photographed in the level itself into `DIR/heads` and `DIR/map.png`. Without them the chatbox shows words alone and the maps are drawn. `Content/world/heads.txt` says where each head lies in its picture.
- Rides for other programs: every ride is kept as an activity file, and what was run or walked as one of its own (`Bike/Training/FitFile.cs`, `Game/Training.cs`). `Training.SaveFiles(outing)` copies them to Documents, "RS Rider rides", for uploading by hand, `HasFile` says whether there is any, `RideFiles.Show` opens the folder. In the game: Options, Game, "Ride files" (`Game/Old/OldScreen.RideFiles.cs`), tried by `Rider film-files OUT -grey`. They name no place on earth: the city is on no map, and the usual sea coordinates are Zwift's island.
- Statistics are one window (`Game/Old/OldScreen.Statistics.cs`): key T, the summary tab, or `AllStatistics(page)` over the first page. Now, History, Progress, Records, Lifetime, and `Sums()` for the summary when somebody leaves. `Game/Ledger.cs` keeps the running outing (bike, foot and keyboard apart, and what it earned), `Bike/Training/Outing.cs` the file `outings.jsonl` beside the rides, `Statistics.cs` answers the questions. A number no sensor told is left out. `Rider film-statistics OUT -grey [-new] [-ui 0|1|2]` rides, goes through all pages with the bars alone and fails when a button does nothing.
- Connecting: the only trainer around, or by far the nearest, connects by itself after two seconds (`Begin.Guess`); "Not mine" lets it go and from then on the game asks. What can be set about the bike is in `Game/Old/OldScreen.Bike.cs`: `BikeOptions(x)` is the page, `BikeFeel(x)` its nine lines on how riding feels, with a reset (`BikeSettings.Plain`). `SimRider.Tour()` as `BikeLink.Pretend` tries them without a bike.
- All options are in one window (`Game/Old/OldScreen.Options.cs`), opened from the settings tab or over the first page (`AllOptions()`); it is laid out in letters of twice the size for the saddle, and at a desk the same layout is painted half as large (`Canvas.Half`, `SizeWindow`; `Wants.Letters` sets which, films take `-letters 1` for large and `-letters 2` for the desk). Look at a new window with both, and never put a letter size of its own into it. `Rider film-options OUT -grey` films every page and goes through it with the bars alone; it fails when something doesn't answer.
- The game fills the screen; `-window` or the settings keep it in a window. The interface is painted on 540 lines or a few more, so that each of its pixels is a whole number of the screen's.
- `Rider film-route OUT ID -at list,5,40,end [-foot] [-twice]`: pictures of one route; `-twice` rides against a ghost; `bag`, `coins` and `mud` in the list are the first of them on the way, `times` and `trip` the windows.

## Just ride, and left and right

- `Game/JustRide.cs`: the door beside the adventure. `Play.JustRide()`, `Adventure()` and `Change()` (G, and a button on the bars) go through it at any moment without a stop. While `JustRiding`, nobody wants anything: no quests, offers, foes or chat. Talks, trips and finds wait and are told when the adventure goes on; a route that is under way goes on in both. Contracts and quests don't count meanwhile, experience does, quietly.
- Riding itself teaches by how it is ridden (`Rules/Road.cs`, the one place for its numbers): every metre Agility, climbing Strength, steady riding Hitpoints, a tempo held for a minute Defence, sprints Attack. Beside Agility that is about 40% of what a job teaches while just riding, and a third of that in the adventure. A level shows for five seconds under the figures, and the card at the end names every skill.
- `Game/Wander.cs` is the way nobody has to choose: without end, through town and Wilderness, no block twice in a row, never into a dead end, with hills made up on the way (`Riding.Drift` is its next turn). A hand steers elsewhere and it goes on from there. The display is `Game/Old/OldScreen.Ride.cs`; `Play.QuickRides()` are the suggestions of the first page.
- One lean, side step or key is one sign further to that side at the junction ahead, and held it goes on to the next (`Riding.Choose`). What is lit is what will be ridden. On a route it has to be held for 0.9 s. Standing still, holding it turns round. A hand that answers a question, goes through a window or gets out of the way of a blow chooses no road.
- Who takes the turns (`Game/Travel.cs`): in the adventure the rider, with the way to the goal in green on the signs and straight on without a hand (`Riding.Own`, `Riding.Best`). With auto-travel (V, a button, the options; off by default) the game does, and experience, coins and rare finds are 10% less meanwhile (`Adventure.Share`), never kilometres or times. Trips always travel by themselves for the same price. Just riding, routes, races and mouse and keyboard cost nothing. Riders of trials and pictures are `Guided`: led at no cost. `Rider travel [-foot]` compares somebody who steers, somebody who never does, and auto-travel.
- Steering strength is a setting for bike, foot and keys (`Play.SteerBike`, `SteerFoot`, `SteerKeys`), counted in one place, `Leads1`.
- `Rider just [-foot] [-tell]` rides for hours without a hand and goes through the doors in the middle of everything; `Rider steer [-tell]` takes every road at every junction by keyboard, walking, jogging and leaning on a bike; `Rider film-just OUT [-only ride,hand,...]` photographs the display.

## Sound

- `Game/Noise.cs` is the mix: how loud each kind is (`Wants`, Options > Sound), what steps back under a voice, warnings, and the news of the rules. `Game/RideNoise.cs` is the bike, the wind and the own feet.
- `Game/DeedNoise.cs` is fights, creatures, work and small news: a new foe gets a line in `Beings`, a new job one in `Crafts` (strokes fall with the pedals). Its files, `Content/sound/deeds`, are made by `python3 tools/deeds_sound.py [NAME]` out of the CC0 recordings in `tools/deeds_sources.tsv`; never edit them by hand. `Rider listen OUT.wav -foe black_dragon! -style melee -level 90 -lasts 9` or `-job smelt2` begins one at once.
- The quests' voices: `tools/voices/README.md`; `Game/Speech.cs` says each line as it comes up.
- Speech: `noise.Say(LINE)` says `Content/sound/speech/**/LINE.ogg` (any sample rate), `Talk.Coach` for the coach, `Ready` reads ahead, `Speaking` is true meanwhile. Music goes to 35 %, the town to 50 %; warnings never step back.
- Places: `Content/world/NAME.sounds` lists what sounds where, how loud and at which hour, one line each; the format is explained at its top. `Game/WorldNoise.cs` plays it, looking around four times a second: at most eleven loops, one single sound at a time. `Rider listen OUT.wav -world gielinor -at north_gate -by ditch,ash_mid -hour night -just -music 0` rides past places at an hour.
- `tools/places_sound.py [part of a name]` makes `Content/sound/places` from CC0 recordings (`tools/places_sources.tsv`, `-fetch` gets them), from arithmetic, and from files made for Sapien; `-check` measures length, loudness and the seams of loops. No sound of another game is ever used.
- Weather: `Game/WeatherNoise.cs` plays rain, storm wind and thunder as `play.Sky` has them, and says how much of the birds, crickets and people is left in this weather and season. Wheels and feet on wet and snow: `RideNoise`, `StepSound`. Files: `python3 tools/weather_sound.py`. `Rider listen OUT.wav -weather Storm -season Winter` tries it.
- Music: `Content/world/NAME.music` says which piece plays where, in which part of the Wilderness, on the first page, in a race, against a boss, and which short piece tells of a level or a quest. `Game/Jukebox.cs` chooses (a piece is heard for a minute before a place changes it) and is the Music tab (M): Auto, Manual, Loop, unlocked by going there. The recordings are Jagex's and lie in `Music`, which the build copies beside the program; `python3 tools/music.py Music` fetches and measures what the list names and isn't there yet. Players' own music (ogg, mp3, wav) goes into `%LOCALAPPDATA%/RS Rider/Music`; a folder in it called menu, race, boss, varrock, wilderness or like a place's sign plays there. Without any folder there is no music and the game's own level and quest sounds are heard. `Rider listen OUT.wav -tracks DIR -by palace,exchange` or `-route race_town` tells what began where; `Rider film OUT -tracks DIR -when tab-music` shows the tab.
- Never play sound on somebody's computer to try it: `Rider listen` writes a file, `Rider try -sound` counts.

## What was here before

The browser add-ons and Tarrowmere are on the branch `browser-add-ons`.

Not made or endorsed by Wahoo, Zwift or Jagex.
