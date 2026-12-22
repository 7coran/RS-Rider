# Jogging in front of a camera

`Rider.Body` watches a player run or march on the spot and fills the bike's own socket (`IBody` in `Bike/Body.cs`), so every activity of the game works on foot. `Game/OnFoot.cs` is all the game adds: the J key, the setup page, the red dot.

```
using var jogger = new Jogger(JogStore.Load(file), link.Press);
jogger.Watch(() => new SdlCamera(), folderWithTheNets);   // only after the player's yes
link.Body = jogger;                                        // link.Body = null and jogger.Stop() end it
```

| File | What it does |
|---|---|
| `Eyes/SdlCamera.cs` | the computer's camera, through SDL |
| `Eyes/Watcher.cs` | follows one person, stays with them when others walk by, says why it can't see |
| `Eyes/PoseNet.cs` | the two nets: RTMPose-s (17 joints) and RTMDet-nano (who is there), on the processor |
| `Gait/Steps.cs` | counts steps from how far one leg is above the other |
| `Gait/Work.cs` | work, effort, what is kept of a player, getting fitter |
| `Leaner.cs`, `LeanTry.cs`, `Gait/BikeLean.cs` | steering by leaning while the bike gives the watts, see below |
| `Eyes/Gaze.cs` | the camera's own thread, for both |
| `Gait/Lean.cs`, `Gait/Hands.cs` | steering by a side step or leaning; one hand up is Ok, both are Back |
| `Setup.cs` | the one screen before the first run, and `Care`: easy start, water, breaks |
| `RunModel.cs` | speed on foot |
| `Sim/MadeUp.cs` | a made-up person for tests and pictures |

**Privacy.** A picture is held in one buffer in memory and written over by the next. No code here writes or sends one; the screen gets joints only. The camera is off until the player says yes, and `Watching` is true for as long as it is on. `jog.json` keeps a handful of numbers.

**Effort.** Work in watts a kilogram is reckoned from step rate, lift and bounce, then compared with the player's own: the jog at which they can still chat is 0.65, their own short sprint is 1.6. So it is equally hard for a runner, for somebody who marches with sore knees, and on a bike. Without a measured sprint a usual one is assumed.

**Leaning on the bike.** `BikeLink.Lean = leaner` gives the game `Steer` and nothing else; watts, cadence and the ride never wait for it. L or the switch "Steer by leaning (camera)" in the settings; off at every start. Where the camera stands isn't known, so the rider shows one lean to each side first (13 seconds) and whatever moves the same way later is a lean. All is averaged over one turn of the pedals, which takes the rocking out. Anything that moves another way (standing, a bottle, sitting up) or a hand off the bars steers nothing. The middle drifts along; after a long stand the old one comes back by itself.
Made-up riders, 60 to 110 rpm (`Tests/Body lean [hours each]`): from in front, low, high or 30 degrees aside all wanted turns were caught, 0.8 s after the lean began, with no wrong ones; 60 degrees aside 98 % and 1.7 wrong an hour; straight from the side 93 % and 0.7. No cadence, 15 pictures a second, a poor view, much rocking: at least 99.8 %, at most 0.3 wrong an hour. Real riders will be messier. Only a real camera can show how far people lean of their own accord, how the bars and a laptop hide the shoulders, and whether 0.8 s feels right.

**Why these nets.** Seven trackers on eight clips of real workouts, against RTMPose-x as the measure (ms a picture on two threads of a 2.1 GHz server core; share of pictures with the right leg up; steps found in poor light):
RTMPose-s 12 ms, 99.5 %; RTMPose-m 32 ms, 99.7 %; DWPose-t 14 ms, 88 %; DWPose-s 16 ms, 97 %; MoveNet Lightning 9 ms, 99.1 % but loses half the steps in the dark; MoveNet Thunder 20 ms, 100 %, the same; BlazePose full 18 ms, 89 %. Only timed: RTMO-t 57 ms, YOLO26n 63 ms, RTMO-s 132 ms, all too dear because they look at the whole picture.

**Known limits.** Feet that hardly leave the floor (under about three centimetres) are not steps. A room so dark that a person can hardly be made out loses steps: with films darkened by hand, two clips of eight lost a third or more (30 to 21, 32 to 9), the others up to a fifth. Skipping with both feet together, squats and jumping jacks are not steps either. Never tried yet: a real camera on a real PC, see `SdlCamera`.

**Try-out.** `Rider ride -free -note FILE` writes one line a second: FPS, pictures, steps, effort. Numbers only.

Tests: `dotnet run -c Release --project Tests/Body`; `... cameras` lists the cameras and turns none on. The workflow "Body on Windows" runs both there. With films of your own: `... films OUT FILE@from+seconds`, then `... tracks OUT/*.bin`.
