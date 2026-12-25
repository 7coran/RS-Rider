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
| `Gait/Beat.cs`, `Gait/Whole.cs` | steps from head and shoulders when the legs are out of the picture; hips put where they must be |
| `Gait/Work.cs` | work, effort, what is kept of a player, getting fitter |
| `Leaner.cs`, `LeanTry.cs`, `Gait/BikeLean.cs` | steering by leaning while the bike gives the watts, see below |
| `Eyes/Gaze.cs` | the camera's own thread, for both |
| `Gait/Tread.cs`, `tread.bin` | steps from the legs, by a small trained net; `Steps` measures how high they came |
| `Gait/Lean.cs`, `Gait/Hands.cs` | steering by a side step or leaning; one hand up is Ok, both are Back |
| `Setup.cs` | the one screen before the first run, and `Care`: easy start, water, breaks |
| `RunModel.cs` | speed on foot |
| `Gait/Pace.cs` | whether somebody walks or jogs |
| `Sim/MadeUp.cs` | a made-up person for tests and pictures |

**Privacy.** A picture is held in one buffer in memory and written over by the next. No code here writes or sends one; the screen gets joints only. The camera is off until the player says yes, which is asked once after every start of the game, also of whoever was measured another day; it goes off again with J, on the way back to the bike and after three seconds of pedalling. And `Watching` is true for as long as it is on. `jog.json` keeps a handful of numbers.

The game's pages can't reach a picture at all: its bytes are internal to this project, and what comes out is joints, so the most a page can draw is the stick figure.

**At a desk** (25 December: a streamer, head and shoulders only, a microphone in front). What failed was the watching, not the counting: as soon as a shoulder left the picture the player counted as gone, and coming back took up to 2.5 seconds. Now the head alone holds them (`Watcher.Head`), and a missing shoulder hangs where it hung before (`Whole`). The 21 clips of running on the spot (565 steps) cut to a webcam at a desk, shoulders 42 % of the width: 361 steps before, 547 now; the same, darker and with a microphone and its arm painted in: 280, 529; shoulders 55 %: 61, 538. False turns there 2.6, 6.4 and 4.9 a minute, cut at the chest 3.7. 38 clips of other exercises: only jumping counts. Not tried: somebody who stays seated and lifts their feet. Little of that reaches the head, so stand up.

**Black pictures** (25 December, the first report from a real player). When another program takes a camera, SDL's camera part goes on giving pictures, black through and through, and never says so (`ZombieAcquireFrame` in its SDL_camera.c). `AnyCamera` takes a picture without a single lit spot, or the very same one for four seconds, for none and tries the next way.

**A camera somebody else has.** Windows lends a camera to one program at a time. `AnyCamera` tries in turn the camera itself, OBS's virtual camera (`ObsCamera`; "Start Virtual Camera" in OBS) and looking along at a camera that a call or a browser leads (`Windows/SharedCamera`, Windows 10 2004 and later). "OBS" can also be picked as the camera. None of it has met a real camera yet.

**What the player can set.** Options, On foot: which camera, measure again, mirrored, raised hands as buttons; and under "How it feels" (`Gait/Feel.cs`, kept in `jog.json`) how easily steps count, what the movement is worth, where quick feet and high knees begin, what steers, how soon and how strongly, and whether walking and jogging change over by doing it. Untouched, everything is as measured above.
**Try it out**, on the first page and in the options, has the same lines beside a small road. The player shows it themselves when the bike or camera is on; otherwise somebody made up goes through a round of 55 seconds. It runs on its own link and its own `Jogger` (`Game/Bench.cs`), so nothing there moves the hero. `Rider bench` checks without a window that every line changes what is seen.

**Effort.** Work in watts a kilogram is reckoned from step rate, lift and bounce, then compared with the player's own: the jog at which they can still chat is 0.65, their own short sprint, or a walker's briskest steps, is 1.6. So it is equally hard for a runner, for somebody who marches with sore knees, and on a bike. Without a measured sprint a usual one is assumed.

**Leaning on the bike.** `BikeLink.Lean = leaner` gives the game `Steer` and nothing else; watts, cadence and the ride never wait for it. L or the switch "Steer by leaning (camera)" in the settings; off at every start. Where the camera stands isn't known, so the rider shows one lean to each side first (13 seconds) and whatever moves the same way later is a lean. All is averaged over one turn of the pedals, which takes the rocking out. Anything that moves another way (standing, a bottle, sitting up) or a hand off the bars steers nothing. The middle drifts along; after a long stand the old one comes back by itself.
Made-up riders, 60 to 110 rpm (`Tests/Body lean [hours each]`): from in front, low, high or 30 degrees aside all wanted turns were caught, 0.8 s after the lean began, with no wrong ones; 60 degrees aside 98 % and 1.7 wrong an hour; straight from the side 93 % and 0.7. No cadence, 15 pictures a second, a poor view, much rocking: at least 99.8 %, at most 0.3 wrong an hour. Real riders will be messier. Only a real camera can show how far people lean of their own accord, how the bars and a laptop hide the shoulders, and whether 0.8 s feels right.

**Why these nets.** Seven trackers on eight clips of real workouts, against RTMPose-x as the measure (ms a picture on two threads of a 2.1 GHz server core; share of pictures with the right leg up; steps found in poor light):
RTMPose-s 12 ms, 99.5 %; RTMPose-m 32 ms, 99.7 %; DWPose-t 14 ms, 88 %; DWPose-s 16 ms, 97 %; MoveNet Lightning 9 ms, 99.1 % but loses half the steps in the dark; MoveNet Thunder 20 ms, 100 %, the same; BlazePose full 18 ms, 89 %. Only timed: RTMO-t 57 ms, YOLO26n 63 ms, RTMO-s 132 ms, all too dear because they look at the whole picture.

**Walk and jog.** Two ways of going, each with its own easy pace and own sprint in `jog.json` (`Marks`). K, the button under the runner, or simply doing it for four seconds changes over (`Pace`; never while something is asked of the legs). A way never measured is reckoned from the other, and the first quarter minute that nothing is asked for makes it the player's own. An easy walk is an effort of 0.65 like an easy jog, so skills, fights and quests go as well; only the character gets about at 0.65 of the speed (`RunModel.Walk`), and routes keep times for walks apart. Bands are met with twice a jogger's leeway, and the marks for quick feet and high knees lie closer to the easy pace, since walking has less room above it.
Made-up people (`Tests/Body play`), share of the time that counts, all skills together: cyclist 84, joggers 77 to 84, marcher 78, walker 81, very slow walker 65. Before: 65, 76 and 57 for the walkers.
Border between the two, from recorded people: a quiet walk 71 to 128 steps with 2 to 5 % of the trunk's length of bounce, a jog 103 to 212 with 4 to 14 %.

**Quick feet, high knees.** The rules have one mark for each, 170 steps a minute and a lift of 0.55, right for somebody who jogs. `Own` (in `Gait/Work.cs`) stretches what is reported so that the mark becomes clearly quicker or higher than this player's own easy pace from the setup: about 113 steps for somebody who walks at 100. Below the easy pace nothing changes, and it never gets harder unless the player picks "Hard" for it. `Jogger.Pace` has the true steps, for showing.
Made-up people do every skill and see only their bar (`Tests/Body play`), beside a cyclist with the same reactions. Share of the time that counts, all skills together, before and after: cyclist 84 % both times, joggers 79 to 81, marcher 54 to 68, walker of 100 steps 38 to 73, very slow walker 42 to 55. High knees alone: joggers 56 to 72, marcher 34 to 45, walker 5 to 56. Quick feet: joggers 78 to 82, marcher 6 to 74, walker 3 to 58. Weak still: quick feet for whoever hardly lifts them. These people are guesses: compare before with after, not with real legs.

**Dark rooms.** A dark piece of the picture is lifted by a curve and each spot is the mean of nine before the nets look; costs 3 ms a picture and only when it is dark. Nineteen clips of real workouts darkened by hand, 565 steps when light: dim 471 found before, 522 now; very dark 352 before, 477 now. No more false steps in 26 clips of other exercises. Tried and worse: a plain factor, the curve without the mean.

**Steps by the legs** (`Tread`, 24 December). A net of 18,020 numbers sees knees and ankles against each other, how body and hips move, and which of them show; it says whether steps are taken, how quickly, and where in the step the legs are, so no step counts twice. About 9 millionths of a second a picture for all of `Steps`. Recorded people it was never shown, drawn as joints with a tracker's trembling, before and now:

| | steps found | too many a minute | sure after |
|---|---|---|---|
| walk on the spot | 85, 99 % | 23, 0 | 1.4, 0.3 s |
| ordinary low walk | 64, 91 % | 4, 1 | 1.7, 0.4 s |
| jog on the spot | 86, 94 % | 3, 2 | 0.8, 0.3 s |
| the same three, feet out of the picture | 92, 75, 82 to 98, 94, 92 % | 1, 10, 7 to 0, 2, 1 | 1.3 to 1.6, 0.3 s |

233 people who stand and gesture: 2 steps, and with the feet out of the picture 188 before, 3 now. 181 who squat, bow, jump or kick: 54, 29; feet out of the picture 553, 137. Films of real people running on the spot: 565 of 620 both times, 62 of the missing are one clip of quick feet that hardly leave the floor; other exercises 110, 70. With the legs hidden, `Tall` stops the count when head and shoulders go up or down by 35 cm within a second: squats, bows and stretches 27, 14 false steps when cut at the waist, for 6 of 484 true ones lost at the chest.
Tried and dropped: the repeating pattern of the legs, an oscillator that follows them (soonest, but 630 to 890 false steps while standing), their turning points, and believing head and shoulders as soon as the legs stir.

**A lifted arm** (`Arms`, 24 December). Left arm left, right arm right, for as long as it is up, more the higher it is; it speaks before the body does. The hand has to be above the shoulder and half a trunk away from it, or over the head, for a quarter of a second. Under way on the open road a hand over the head turns; standing, in a fight or where the game asks something it is the yes of `Hands`. Both up are Back and turn nobody. Films: not once in 210 s of running, twice in 1,370 s of recorded walking and jogging (people who really held an arm out); other exercises 8 times in 260 s.

**Turning on foot** (`Lean`, 24 December). Two things steer: moving away quickly from where the player was a second ago, and moving further than four times their own sway of late. The least is 11 cm or 7 degrees. Recorded walkers with side steps and leans added: turned by mistake 5.7 times a minute before, 0.2 now (8 and 1 % of the time); side steps from 15 cm and leans from 10 degrees seen 9 times in 10 or more, after 0.2 to 0.3 s. Smaller ones are mostly left alone now, slow ones (about a second) are seen later. On films of people running on the spot, who never meant to turn, 19 a minute became 6. Tried and dropped: the mean over a whole stride (half a stride late), a trained net (as quiet, sees less), twisting the shoulders (three in four seen, but five false turns a minute on films).

**Legs out of the picture.** Feet that show are believed, also when they stand still. Otherwise knees count as long as they keep up, and `Beat` listens to head and shoulders: they rise with every step and sway over and back with every second one. It needs about two seconds to be sure, and forgets within one. Measured on: 21 clips of real people running on the spot, cut off by hand (565 steps in the whole picture), and recorded motion of real people drawn as joints with a tracker's trembling (31 quiet walks on the spot, 519 steps; 491 clips of people who stand and gesture, about an hour in all).
Steps found before and now, clips cut off at the shins 529, 554; thighs 327, 437; hips 452, 428; waist 132, 432; chest 7, 374 (much of the rest is the two seconds at the start of each ten second clip). Quiet walks: knees shown 447, 506; hips 322, 461; chest 4, 470. Taken for walking by mistake: 3 % of the time that people gesture, mostly dancing, flapping and swaying; jumping jacks and rope skipping count with the legs hidden, and that is meant to be.
How high the knees come can't be seen then: the player's own easy lift counts, more of it when the body bobs more than of late, or the knee itself when it comes up into the picture. That part is a guess.

**Known limits.** Feet that hardly leave the floor (under about three centimetres) are not steps. A slow walk (75 steps) counts from about four centimetres on. In the dark some steps are still lost, see above. Skipping with both feet together, squats and jumping jacks are not steps either; puddle jumps and mountain climbers are taken for steps. Never tried yet: a real camera on a real PC, see `SdlCamera`.

**Try-out.** `Rider ride -free -note FILE` writes one line a second: FPS, pictures, steps, effort. Without it the game's log has a line a minute, and "Save a report" takes that along. Numbers only.

Tests: `dotnet run -c Release --project Tests/Body`; `... cameras` lists the cameras and turns none on. The workflow "Body on Windows" runs both there. With films of your own: `... films OUT FILE@from+seconds`, then `... tracks OUT/*.bin`.
