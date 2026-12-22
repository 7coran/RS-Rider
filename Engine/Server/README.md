# The server

It runs the game's rules (`Engine/Rules`: movement, skills, loot, creature brains, hit history) for many players over
UDP, with scripted players behind a line that delays and loses packets. It began as a trial against Unity's networking; those numbers
are in the results page and the history of branch claude/project-thread-uvosuq.

    bash run.sh NAME zone|crowd PLAYERS THREADS DELAY_MS_EACH_WAY JITTER_MS LOSS_PERCENT [SECONDS]
    dotnet run -c Release -- selftest

- `Shared/`: the rules (`NetLabGame`), the map, the scripted players and the bad line.
- `Server.cs`: receiving, one tick, and who is told what. Each client gets differences from the last state it confirmed,
  the nearest first, at most 1090 bytes a tick; nobody hears of anyone beyond 110 m or in stealth; bag, health numbers and
  own movement state go to their owner only. A client that predicted right gets one bit instead of its own state.
- `Clients.cs`: whole clients that predict, replay after a correction and draw others from two confirmed moments.
- `Analyze.cs`: joins what clients saw with what was true. `agree`: the server and the shooter's screen name the same
  target; `ownCorrections`: the player was moved although nothing pushed them.
- `Solid.cs`, `Boxes.cs`: the test maps' solid world on Jolt; `Nav.cs`: Recast for paths.

Set `NETLAB_WHY=1` to have every correction and disagreement explained.

Known gaps: scripted players aim from the eye, a real camera behind the shoulder costs up to 1 KB/s more upstream.
No sessions, encryption, reconnecting or
anti-cheat beyond checking every request.

## Thousands of players (`Big/`)

    dotnet bin/Release/net10.0/NetLab.dll big -scene world|city|one -players 200,500,1000,2000 -threads 1,4 -whole 12 -seconds 5 -warm 5
    dotnet bin/Release/net10.0/NetLab.dll mesh -scene border|one -players 200 -strip 80 -fronts 1 [-moving 1 -march 1] [-kill SECONDS -stage 0|1|2 | -pause 1] [-late 0.05] [-careless 1]

Both run in made-up time: the server's work is real and timed, packets go through real sockets, and the clock moves on when a
tick is finished, so thousands of scripted players fit beside the server without stealing from it. Four in ten fly at up to
60 m/s (`PlayerSim.Fly`, a stand-in: the game has no flying yet). `-whole` clients predict, decode and draw everything; the rest
send real inputs and confirmations but do not decode.

- `BigServer`: one world on many threads. Each stage is split by character, never by area; what characters do to each other is
  written down and applied in one fixed order (`NetLabGame.Settle`).
- `Teller`: who hears what. Up to 96 characters one by one (near, crosshair, party, opponents), everybody else in shared packs of
  up to 56 neighbours, packed once with their speed and copied to all receivers. `BigClient` draws those a little late on the path between packs.
- `MeshCell`, `MeshFront`, `MeshBench`: two machines that share a border. Players stay connected to a front, which also keeps the last
  state of everybody. A character crosses after the front has its tick; the shooter's side decides hits from copies of the
  neighbour's strip and tells the owner; things of worth wait with the sender until the receiver's state is safe. `Audit` checks the books,
  and `-careless 1` breaks the rule on purpose to show that it notices.

Not covered: links between real machines (parcels are bytes, but carried in memory), a front that dies, more than two cells, real
flying, drawing thousands of characters on a PC.

### Distant crowds (`FarBody`, `-scene hub`)

    dotnet bin/Release/net10.0/NetLab.dll big -scene hub|one -players 2000 -threads 4 -whole 8 -seconds 6 -warm 6 [-wide 0 -look 0 -believe 0]

`hub` is a busy town: half stand about, some walk, two in ten spam skills, one in ten flies, nobody can be hurt. Three switches, all
on by default; with all three at 0 it is the way before (skill notes are always sent).

- `-wide`: when the shared packs do not fit, a second packet a tick with nothing but them (`Teller.MayWiden`, at most 128 KB/s).
- `-look`: people in view more often, people behind a steady trickle (`Teller.ByLook`). A pack is due by the time since this
  player last got it, so turning round makes the packs now in view due at once.
- `-believe`: late news is made good by a body that runs or flies after its place (`FarBody`): a player's speeds, no walls, a fade for leaps.
  The path keeps eight points, because a character drawn late can be behind more than the last two.

Skills go along in the packs: within 110 m who, what and when, beyond that the three commonest per pack with a count.
`-film FILE` writes what one player above the crowd is shown; both ways print the same number when the crowd was the same.
`film/` turns it into pictures (three.js and Playwright; paths in the scripts point at `/tmp/film`).

## Close to the processor (22 December)

2,000 players in one fight, four cloud cores (.NET 8, `big -scene one -players 2000 -threads 4`): 43 updates a second before, 69 after. The same
work in plain C# loops with the new layout: 54. Thread-milliseconds per tick, middle of three turns, before / new layout, plain / with vector instructions:

| Loop | Before | Plain | Vector |
|---|---|---|---|
| Choose who is told one by one | 15.7 | 15.1 | 3.8 |
| Write what is new about them | 20.7 | 10.8 | 10.2 |
| How much each is due | 7.0 | 6.9 | 5.5 |
| Tick off what arrived | 6.8 | 4.1 | 4.0 |
| Send | 7.7 | 4.8 | 4.7 |
| Receive | 4.0 | 2.0 | 2.0 |
| Sort by how overdue | 3.7 | 2.3 | 2.3 |

- `Big/Fast.cs`: the loops over the whole crowd, plain and AVX2, same bits. No fused multiply-add: it rounds differently.
- `Teller.News`: thousands confirm the same few ticks, so news about somebody is packed once and its bits copied (86% are copies).
- `Big/Post.cs`: `sendmmsg` and `recvmmsg` on Linux, one by one elsewhere.
- `Boxes.cs`: "is anything here at all" before asking Jolt; movement went from 4.1 to 2.0 ms a tick on four threads.
- Switches to compare: `-vector 0`, `-share 0`, `-batch 0`, `-ask 0`; `-check 1` prints a sum over every byte told (use `-whole 1`). `-p:Prof=1` builds with the stopwatches.
- Tried and left out: asking for memory ahead (moves the waiting, gains nothing), 64-bit bit copying (1%), C. The busiest loop in C with the same
  instructions is 13% faster, with AVX-512 47% (`NetLab loops libloops.so`, `Native/loops.c`), which is under 2% of a tick. What is left is mostly waiting for memory.
