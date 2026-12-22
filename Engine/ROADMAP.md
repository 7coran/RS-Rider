# To a version people can play

Order and proofs. The person's version of this, with every weak spot: https://claude.ai/artifact/1AiXWHEbDdcUaYdSMrapg9. A step is done when its proof has run, not when its code is in.
Target everywhere: 240 FPS in the slowest 1% at 1920x1080 on an RTX 4060 laptop. FPS comes only from "Measure our engine on the PC".

| | Step | Needs | Owners (threads) | Proof |
|---|---|---|---|---|
| 1 | The real world in the game | Finished city and undercroft baked and streamed (`Draw/Stream.cs`), kept sun maps redrawn only where something changed, gates and containers moved by the game | Lead the move to our engine; Speed up our engine's crowds; Run the game on our own engine | `city_flight` and `dungeon` rows on the finished levels at the target, no frame above 8 ms while flying at full speed |
| 2 | A full run through the dungeon | Real creatures, weapons and hands from packs; loot, bag, raid screens; exits; losing the kit | Run the game on our own engine; Build dungeon enemies and pathing; Bring the UI to triple-A quality; Make guns look and feel weighty | 100 scripted runs without a fault, then a run by coran |
| 3 | Friends together | Sign-in, saving, meeting, trading, coming back; what one player is sent stays under 64 KB/s in a big fight | Connect players through our own server; Build player accounts and saving | 200 scripted players for an hour against a server elsewhere, servers stopped on purpose: nothing lost or doubled |
| 4 | It can't fall over | Full lists thin out instead of throwing; the card is set up again after it is lost; a crash note; every buffer from a few large blocks | Lead the move to our engine | Eight hours with faults caused on purpose; memory level from the first hour to the last |
| 5 | The best light at 240 | The picked style; light at lower detail reused over time; NVIDIA's upscaler, our own for other cards | Make our engine look the best | The street in the picked style at the target, and no visible difference from the slow, exact picture (blind) |
| 6 | Pictures as sharp as they are seen | Done: `Draw/PictureStream.cs`, chosen by what the pixels ask for. Left: trying it on a painted level, and on the PC | Lead the move to our engine | The painted city within 6 GB on the card, no blurred surface half a second after a stop |
| 7 | Somebody else's PC | Installer, updates that fetch only what changed, crash reports, AMD and Intel, controllers | not given out yet | A friend installs it alone and plays an evening |

Steps 1 to 4 go on side by side now and don't wait for the art style. 5 and 6 start with the pick.

Rules that keep it moving:

- Main always builds and passes `check.sh`. Unfinished things are behind a switch that is off.
- A row in the measured set that gets more than 4% slower needs a reason before it goes in.
- What is slow, missing or broken in somebody else's part goes to its owner with the command that shows it.
