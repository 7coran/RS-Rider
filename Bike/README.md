# The bike

Everything between the rider's legs and the game: trainers, sensors, controllers, riding, training. A library of its own (`Rider.Bike`, .NET 10) that knows nothing of the engine, the rules or the game.

```
dotnet run -c Release --project Tests/Bike [part of a name]     # all tests, ten seconds, no bike needed
dotnet build -c Release Bike/Windows                            # Bluetooth; builds on any system, runs on Windows 10 (2004) and later
Rider.Bike.Windows.exe                                          # tries a real bike in five minutes, without the game
Rider.Bike.Windows.exe -look | -sim                             # only says what Bluetooth sees | rides a make-believe trainer
```

## For the game

```csharp
var bike = new BikeLink(profile, settings, Radios.All());   // settings remember the paired devices: save them
bike.Start();                                               // its own thread, so a long frame never holds up the trainer
// every frame
BikeNow b = bike.Now;                                       // a copy: Effort, Cadence, Steer, Zone, Reserve, ...
bike.Ask(BikeAsk.Road(slope, surface, draft));              // or BikeAsk.Fixed(0.9f); must come at least twice a second
while (bike.TryPress(out var press)) { ... }                // clickers and controllers; the game puts its own keys in with bike.Press(...)
// every rules tick
speed = RideModel.Step(speed, dt, b.Watts, mass, ask, b.Brake);
feats.Step(dt, b);                                          // sprint, grind, coasting, even cadence, steadiness
// at the end: the trainer goes flat, then everything closes
await bike.DisposeAsync();
```

- Copy `Rider.Bike.Windows.dll`, `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` beside the game's program. Without them it runs, and says that there is no Bluetooth.
- **Balance on `Effort`, never on watts.** 1 is what this rider can hold for an hour. It starts from a gentle guess and learns from riding (`FtpLearner`); save `bike.Rider` with the character.
- On foot: `bike.Body = something` that is an `IBody` (`Body.cs`), such as jogging in front of a camera. `Now.OnFoot` and `Now.Knees` tell the game; a connected trainer stays light.
- Without a bike: `bike.Pretend = new SimRider("0.65 of FTP at 85 rpm for 60 s, then 1.2 for 15 s")` or `new KeyRider()`.
- What legs do is known late: `BikeNow.Delay` is the measured gap between two signals, and trainers smooth power on top. Give dodges and other quick answers at least 1.5 seconds, and a button.
- `RideModel`, `Feats`, `PaceRider` and `SimRider` have no clock and no chance in them: the same input gives the same result, so rules may replay them.
- Pairing screen: `Look(true)`, then `Suggestion` (one question: "Is this yours?") or `Around`, `Pair`, `Forget`; `Devices` has a line in plain words for each; `Trouble` is what is wrong with Bluetooth itself.

## Files

| | |
|---|---|
| `What.cs` | What the game reads and writes |
| `BikeLink.cs` | Puts it all together: devices, choosing between sources, pairing |
| `Guard.cs` | **The safety rules.** Nothing reaches a trainer without passing here |
| `Device.cs` | One device: connecting, finding out what it can do, reconnecting, telling it things, calibration |
| `Tongues/` | What only one maker's devices speak, a file each; `Tongue.cs` is where they plug in and has the list |
| `Signals/` | The bytes: sensors, trainers, controllers, and `Tape`, which writes them all down |
| `Network/`, `Ant/`, `Windows/` | Trainers on the network; ANT+ sticks; Bluetooth |
| `RideModel.cs`, `Feats.cs`, `Gears.cs` | Speed from power; what legs do, for skills and fights; gears for a bike with one cog |
| `Training/` | Zones, learning one-hour power, workouts, plans, tests, recording, activity files, records |
| `Guided.cs` | The guided test of a trainer nobody of us has: four minutes, told step by step, everything measured. A window steps it (`Step`), passes `Ask` on, and `Text()` is the file `trainer-test.txt` in the report. |
| `Company/` | Wind shadow, pace partners, ghosts, keeping friends together |
| `Sim/` | Make-believe riders and trainers with every mishap we could think of |

## Safety rules

Resistance rises at most 1.5% of slope or a quarter of one-hour power a second. It goes light when the rider stops, the signal is gone, the game is silent for two seconds, or the rider says stop
(`Stop()`, which wins over everything). Fixed power lets go before slow legs are ground to a halt, and comes back lighter. The rider's limits in watts, slope and pulse always hold; a lost heart strap does not lift the pulse limit.
When the connection itself breaks nobody can tell the trainer anything: what it does then is its own affair, and we start again from flat.
**Change `Guard.cs` only together with its tests.**

## Buttons and shifters

| | |
|---|---|
| Zwift Click, Click V2, Ride, Play | Play with old firmware too, whose messages are encrypted. The left half of Click V2 (and a Ride with firmware from 1.3) only works after it met the Zwift app that day; the right half works alone, and is restarted when nothing was pressed for 50 seconds, or it would fall asleep |
| Shimano Di2 | Buttons that the rider gave D-Fly channels in E-TUBE: 1 and 4 easier, 2 and 3 harder |
| CYCPLUS BC2, ThinkRider VS200, Magene Onelap Key | Up is harder, down is easier |
| Elite Square | All twenty; the thumb buttons steer, the brake levers brake |
| OpenBikeControl | Whatever speaks the open standard |

Not in: SRAM AXS (has to be paired, and then no longer shifts the bike), JetBlack's remote (nobody has published how it talks).

## Trainers

Two languages in `Device.cs`: Bluetooth's fitness machine standard, which nearly every trainer since about 2020 speaks, and Wahoo's own for KICKRs with older firmware. The fourth KICKR (sold 2018 to 2020) speaks the standard from firmware 3.5.1
(June 2021) and tells cadence and allows three connections at once from 3.4.69. It has no network connection.
Smart bikes speak the standard too (KICKR BIKE, Stages, Wattbike Atom, Tacx NEO Bike from firmware 4.5); `Tongues/` adds the KICKR BIKE's gear and buttons, Echelon's cadence, and Keiser's M3i, which takes no connection and is overheard (`Signals/Callers.cs`).
Treadmills and rowers are never told anything. A bike that refuses every order keeps telling its power and is asked again two minutes later.
Older ones that speak neither have a file each in `Tongues/`; one that also speaks the standard or Wahoo's is always told that way:

| | Slope | Fixed power | How sure |
|---|---|---|---|
| `Tacx.cs`: Neo, Flux, Vortex, Bushido, Genius, Satori | yes | yes | the maker's own description, messages from real trainers, four programs that agree |
| `EliteBrake.cs`: the service with `347b0010` | yes | yes | **one program only** (qdomyos-zwift). Its slope is unclear there; read as ANT+'s, whose numbers all the rest are. Flat is the same either way |
| `CycleOps.cs`: Magnus, Phantom, PowerBeam | no: sources disagree and riders found it not to work | yes, one order in three seconds | the layout is confirmed by an H3's answer; power by a Phantom's rider |
| `Kinetic.cs`: Smart Control | yes | yes | the maker's own published code, also used by GoldenCheetah |

The Hammer H1 has CycleOps' control but only obeys Wahoo's, which it has too, so that one is used. Kinetic's inRide sensor has no brake and is not in: its power has to be guessed from the roller.
The pairing screen offers older trainers by itself only when their name has one of the `Brands` in it and they say that they measure power; the others stand in the list.
ANT+ needs a USB stick and the driver Windows fetches for it; it is tested on a make-believe stick only. Bluetooth devices are offered first.
`Radios.All(FOLDER)` keeps what the devices said and were told in this ride and the one before (`bike.txt`, `bike before.txt`); the game keeps them in `%LOCALAPPDATA%\RS Rider\Bike`. `Rider look` says what Bluetooth sees; `Rider film-bike OUT` films the first ride with a trainer.

## Fans, climb units, steering

| | |
|---|---|
| Wahoo KICKR HEADWIND, Elite Aria | `BikeSettings.Fan` and `FanMost`. Blows only while there is speed or work. A press on the fan itself takes it from the game until it is connected anew. Says only its name when it is looked for, hence `AllTongues.Kind` |
| Wahoo KICKR CLIMB | Needs nothing from us and is not paired here: it is paired with the KICKR (middle button for two seconds) and follows the slope the KICKR is told, in either language. Its lock must be open. No slope is sent while the trainer holds a power, so it does not follow the road then |
| Elite Sterzo Smart, Rizer | Right is positive, straight on within 2 degrees, all the way at 30. The plate's question is answered by a sum, `Sterzo.Answer`, not by a table |
| Elite Rizer's lift | Tilts by the slope the pedals feel, -10 to 20%, flat whenever they are light. Known from a single source, so the first to be doubted |

**Somebody with a real trainer:** Options, Help, "Test your trainer" (`Game/Old/OldScreen.Test.cs`), then "Save a report" and send the zip from the desktop. `Rider film-test OUT -grey [-ui 0|1|2]` goes through it with a made-up one and checks the zip.
Hills there never pass 6%, held power never passes half of FTP, and the game stands still meanwhile.

**Nothing here has met a real trainer yet.** Messages were written from the standard and from what others found out about Wahoo's and Zwift's devices; no code was taken from anybody.
