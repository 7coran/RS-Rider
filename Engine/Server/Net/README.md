# Between the game and its server

`Host` is the server's side, `Link` a player's side. Both run the same rules (`Engine/Rules`): the player's game runs its own ticks at once,
the server runs them again with the input it is sent and decides. No drawing code, no window.

## A player's game

    using var link = new Link(new IPEndPoint(address, 7777), solids, ticket);   // or (wire, address, solids, serverName => new Papers(ticket, seal))
    // every picture
    link.Poll(now);                                                  // seconds, from any clock that only goes forward
    while (link.Due(now))
    {
        solids.Follow(link.Mine.Position, link.Mine.Motor.Velocity);
        link.Step(now, input, pictures, ref ev);                     // sixty a second; ev = what my own tick did: jumped, landed, fired
    }
    link.Show(now);                                                  // sets the moment this picture shows
    Draw me at link.Feet, with link.Mine for the rest;
    foreach (int id in link.InSight) if (link.Get(id, out var o)) ...// others: place, looks, what their hands do and since when, health
    while (link.Next(out var h)) ...                                 // shots leaving and ending, rounds, damage, healing, beams
    foreach (ref readonly var t in link.Things) if (t.Stands(link.Tick)) ... // traps, ropes, smoke, covers

- `while (link.NextThing(out var t))` gives placed things as they appear, once each. `link.Get(id, moment, out o)` is a body at another moment than the picture's.
- A game that counts its own ticks instead of calling `Due` must run its clock at `link.Pace` (about 1): that is how it stays the right bit ahead of the server.
  `Engine/Game/NetLink.cs` does it that way.
- `link.State` says Joining, Playing, Refused (see `Refusal`) or Lost.
- Before the world: `DeskCall` talks to the desk where characters are made and chosen (`Host.Desk.cs` is the server's side). Wishes and answers are bytes to both; what they mean is `Rules/Accounts/Desk.cs`.
- Fill `input` with move, yaw, pitch, `SetAimOrigin(camera)`, held buttons and `Target` (an `Other.Id`). The moment the others are seen at is added by itself.
- `pictures` is an `ISkillWorld` of the game's own: it is told at once what my skills do (my arrow leaves, my trap lands) and decides nothing.
  The server's word follows as a `Happening` with `By == link.Me`: use it for where the shot ended and whom it hurt, not to draw it twice.
- `link.UnderLine` gives the body under the crosshair as drawn. Set `link.ShapeOf` when creatures are built differently from people.
- Hitting works by what was on the shooter's screen, up to 250 ms back.
- `other.Race` and `other.Woman` say what a player is, once with their looks; the server sets them with `arrival.Worn.Kind = Worn.Person(race, woman)` or `Host.Dress`.
  My own are in `Private.Kind`.
- `Outfit.Read(other)` gives the armour set on each part of a player's body, their looks and level; the server fills it from what they own. The game has it as `BodyNews.Wears`.
- A player whose internet address changes plays on: after 0.4 s without an answer their packets say whose body they steer (`Protocol.Moved`), and the server follows once one fits their key
  (`Host.Follow`). About half a second is lost. Only IPv4 so far.
- `Host.SecretBelow`: on ground below that height (the dungeon) a player is told of others only when they could see or hear them, or in a moment from around the next corner,
  so that no changed program shows anybody through walls (`Host.Secret.cs`). Party members and own beasts are always told of.
- `link.Owned(ref goods)` gives all this player owns (`Loot.Goods`) once each time it changed. `Host` sends `body.Goods` by itself, to its owner alone.
- `link.Raided(ref goods, ref scene)` gives this player's raid (`RaidGoods`) and how the run stands in the dungeon they are in or within 60 m of the gate of (`RaidScene`).
  `Host` sends both by itself when `body.Goods.Raid` is set.
- A dungeon's creatures are bodies like others; `FoeWire` packs the rest of a `FoeState` into `Worn` for `Host.Dress` and reads it out of an `Other`, and does the same
  for a `FoeEvent` and a `Happening` of the kind `What.Game`, which a server tells with `Host.Say` from inside `Host.Move`.
- `link.Heard(ref doings)` gives what this player is told of races and events (`Courses.Doings`), the same way: `Host` sends `body.Doings`.
- `link.NextAlarm(out a)` gives every alarm for the city's people, the same for everybody and in the same order; after joining also those of the last two minutes.
  The server makes them where somebody is hurt when `host.FrightReach` is set, or by `host.Frighten`.
- `Private` holds my health, Rhythm, hits, and four numbers of the game's own (`Host.Tell`).

## The server

    using var host = new Host(ManyWire.Open(7777), solids, threads) { Admit = arrival => { arrival.Kit = ...; arrival.Place = ...; return true; } };
    host.Move = tick => ...;                                         // creatures: set body.Place, body.Yaw; host.Dress for looks and what they do
    host.Run(stop);

- `host.Fight` is the fight: add creatures there, set `Scale` for levels and gear, `Peace` for a city.
- `host.Also` hears everything the fight tells, noises and summons too.
- `arrival.TakeOver = body` lets a newcomer steer a body that stands there already. `Refusal.None` with a no means "not yet": they ask again four times a second.
- `host.Stays` decides whether a body stays when its line goes dead, `host.Drop` takes it out later, `host.SendOn(body, address, ticket)` sends a player to another server.
  `Worn.Shape` is a player's own proportions, `Worn.Kind` their race and sex. Who comes in with what is kept by `Accounts.Roster`: `Docs/ACCOUNTS.md`.
- A dead player stays dead until `host.Revive`. A kit may change at any time: write to `body.Seat.Kit`, the player is told by itself.

## Letters

- `host.Write(body, bytes)` and `host.Heard = (body, bytes) => ...` on the server, `link.Write(bytes)` and `link.Read(out bytes)` in the player's game: letters of 1 to 900 bytes
  beside the ticks, for chat, invitations and lists. Each comes once, whole and in order, also when the player crosses to another server meanwhile. `Write` says false when
  too much waits. A player may say 3 KB a second (`LettersASecond`); who says more only slows down their own letters. What a letter means is the game's business.

## Several servers, one world

- `host.Share(which, of)` before anybody comes in (the host made with room for its own people, its creatures and the copies of both neighbours'), then `host.Beside(line, beyond, door)`: `line` is a `TcpBetween` with a secret both servers were given, `beyond` says how many
  metres behind the border a place is (below 0: ours), `door` is where the neighbour's players knock. Both servers need the same level and rules.
- Everybody belongs to the server on whose land they stand. The neighbour has a copy (`Body.Abroad` is not null) of whoever may be seen from its side: at every tick within 130 m of
  the border, every sixth tick farther off. **The game must leave copies alone**: no steps, no goods, no saving. It may hurt, heal, shove and slow them: that is found out and
  done where they belong, a tick later. `CopyCame` and `CopyLeft` tell of them.
- Both do the same tick at the same moment. At its end each writes the other a letter, waits up to 4 ms for the other's, and tells players only then; the earlier clock waits for the
  later one. When a letter is late, copies run on.
- Within 100 m of the border a player's game gets the neighbour's address and a key, and says what it presses there too. 3 m behind the border the player goes over at the end of a tick, with
  everything: state, kit, what they have not confirmed, letters, and whatever `host.Packs` gives (`host.Unpacks` takes it on the other side). `host.MayGo` may say no, for a trade under way.
  Their number, their body and the ticks stay the same.
- When the line between the servers breaks, everybody stays where they are and plays on; copies go after 5 seconds. When it is back, all is told anew.
- Summoned creatures cross with their summoner. Not yet: a creature hit from the other side has the plain volumes of its shape, not of its pose; the city's people hear alarms of both servers, but
  not surely in the same order.
- **More than two** stand in a row, each strip 300 m wide or more (nobody is seen past a whole strip, and people on the ground are shown up to 300 m away), `Beside` called once for each neighbour. Every body has one number in the whole world (65,535 of them, shared out by `Share`); a server gives
  whoever it knows a spot in its own tables (`Host.Spots.cs`), so what a player costs depends on who is there and not on the size of the world. Things that stand (walls, traps) still share 4,096 numbers.
  A number that went on over a second border is given back the way it came (`Host.Parted`, `Got`, `Freed`, `Holds`); one that a crashed server had sent on stays unused until its owner restarts.
  `Tests.Net border row` flies people over four servers and lets them come and go while lines break;
  `Tests.Net border many 10000 16` has thousands on many servers and says what each would do with one core.
- The clocks are pulled together as soon as letters come, not only once the neighbour counts as up: two servers that start a moment apart would otherwise stay apart for good (`border meets`).
- **In the game**: `Sapien host ... -border X,Z,X,Z -half left|right -beside IP:PORT -line IP:PORT`, the same 32 bytes (base64) in SAPIEN_LINK_SECRET for both. `Realm.Beside(Host)` hands over belongings, the
  dungeon's kit and the saved character; events, targets and the dungeon belong to the server on whose land they stand. Played by `ONLY=border sh Engine/Tests/Accounts/live.sh DATA`.
- More than two in the game: `-border` with all borders from left to right, a slash between them, `-land K` instead of `-half`, and `-beside LEFT/RIGHT -line LEFT/RIGHT` for a strip with two neighbours.
  Played with three by `ONLY=row sh Engine/Tests/Accounts/live.sh DATA`. Between two borders a player has one door open at a time, the nearer one's.
- **Land cut in two directions** (`Plot.cs`): a server is neighbour to all whose land touches its own, corners too, and whoever flies over a point where four meet goes straight to the right one.
  Three things are different from a row. Somebody may go from one neighbour to another while a third looks on: the copy passes from the one to the other (`Neighbour.Adopt`, `LetGo`) and nobody sees them vanish.
  Only the neighbour who has somebody now may shut the door it asked for. And who was taken back when a line broke is given up as soon as any neighbour is sure of them.
  `Tests.Net border corner` flies and fights over such a point, then breaks lines; in the game `-across X,Z/X,Z` besides `-border`, played by `ONLY=corner sh Engine/Tests/Accounts/live.sh DATA`.
- What the game has to say to servers that are not next door goes through `Host.Spread` (to one of the row, or to all) and `Host.Learned`: passed on from one to
  the next (each word has a number, so it goes round no circle), in order, lost if a line on the way breaks. So whoever uses it compares sums now and then and asks again.
  - `Rules/Social/Crowd.Abroad.cs`: every server knows who is in the world. A party is decided by the server where it was made (its number says which) and holds wherever
    its people stand; a bad line makes nobody an enemy. Whispers, the zone, the guild's talk, invitations to a party and names reach everybody.
  - `Rules/Courses/RaceGround.Abroad.cs`: a race goes on over a border. A course is kept by the server where it was finished; the others show it if its start is on or near their land.
  - Somebody on another server can be asked into a guild; their yes goes to the house as a letter, whoever holds it, also when the one who asked has left.
  - A relay is handed to somebody on the other side too. Whoever hands it on runs on until it is known that it was taken, so no run is lost with a word.

**A crowd at a corner** (`Tests.Net border many 2000 corner 60 4`): 2,040 players fighting within 60 m of the point where four lands meet: 57 to 59 updates a second on each server with
one core, 13 Mbit/s between two servers, nobody lost and no late words.

Measured with everybody fighting, each server's thread timed alone on a cloud core of 2.1 GHz (22 December): 5,040 players on 8 servers 39 to 47 updates a second with one core each,
10,040 on 16 servers 36 to 46: twice the world at the same cost for each server. 60 updates take about two such cores a server. 9 Mbit/s between two neighbours, 61 to 64 KB/s to a player.
This is the network and the fight; loot, creatures and saving come on top. The machines were pretended: no real network was between the servers.

## What travels

- Up: the last four ticks of input, what has arrived, and a hash of the player's own state. Down: one packet a tick of at most 1,090 bytes.
- `PlayerState`, `PlayerKit`, `Private` and `Thing` go word by word (`Plain`): a new field there needs no code here, only `Protocol.Version` + 1.
  Plain numbers only, timers as the tick they end on.
- What a player owns is too big for one packet: `Parcel.cs` sends what changed in parts of 256 bytes, one change at a time.
- `Look` is what everybody may see of a body. Something new for others to see goes in there, and in `Other`. Never put anything private in it.
- Up to 96 people within 110 m are told one by one (`Circle`): the near ones, those under the crosshair, the party and enemies first, and the
  nearest at the full rate. Six times a second everybody is put in packs with their neighbours, packed once for all (`Host.Packs.cs`); a player gets the packs
  that matter to them, up to 300 m away on the ground and 1,000 m in the air (`Seen.Flying`), in a second packet when a crowd needs it.
- Somebody told by pack has `Other.Coarse`: draw them simply. Between two packs they run a smooth way that meets the late news (`Far.cs`), and
  `Other.Visible` fades them in and out. Hits are still decided by the real place.
- Anything lost is told again until it is confirmed; what happened is dropped after a second.
- A server that needs more than nine tenths of its time tells every player every second tick (`Host.InTurns`), until it has room again. The world and the input
  stay at sixty a second.
- A player's clock is told how early its input comes. After the server stood still a player's game is far ahead: it waits, instead of doing things that no longer count.
- Everything after the first knock is encrypted (`Greeting.cs`, `Cipher.cs`: a fresh P-256 key each time, then AES-256-GCM a packet, `Gcm.cs`: half a microsecond each). A recording of the line is
  worth nothing later, and a packet that was changed, made up or sent again is dropped.
- `Papers` are a ticket and its seal. The ticket is sent, the seal only proven: in `Host.Admit`, find the seal that belongs to `arrival.Ticket`, ask
  `arrival.Proves(seal)`, and count a ticket as used only after a yes. The key then has the seal in it, so a false server is not understood. Without a seal
  (friends' games) a player is safe from listeners, and from a false host as far as the host has a lasting `Key` and the game remembers `Link.ServerName`.

## Checks

`dotnet run -c Release --project Engine/Tests/Net`: players on a good and a bad line, in made-up time, against the truth on the server; strangers and
damaged packets; once over real UDP; and a crowded fight that must go the same with and without the quick search for who is hit (`Tests.Net same`).

`Tests.Net crowd PEOPLE [THREADS] [SECONDS] [spread]` measures the server with thousands in one place who all shoot and cast. On four slow cloud cores:
200 players 170 to 240 updates a second and 63 KB/s to each, 1,000 players about 80 and 102 KB/s, 2,000 players 57 to 66 and 107 KB/s, or
58 to 63 and 55 KB/s when told in turns (`turns`).

`Tests.Net chaos SECONDS SEED` lets people come and go on a line that breaks and stops, then looks whether everybody is where the server says. A short one is among the checks.

`Tests.Net wires` measures what a packet costs with the plain wire and with `ManyWire`, which hands Linux many at a time.

A server on Linux and a game on Windows may round sines differently in the last bit; the player is then put right by less than a millimetre.

`EventGround`: events in the open. Creatures come with those who help and go when it is over; they pay nothing themselves, the medal does.

### What a crowded tick costs

What two thousand players know of each other does not fit near a core, so most of the time goes by waiting for memory, not by working. What helped, in case something is added here:
- `Host.Bring` has the processor fetch what is known of the next players while this one is served.
- A packet remembers whom it told of as 128 bits (`Packet.Bodies`), and its lists are touched only when they hold something (`Packet.Extras`).
- Something that is the same for everybody is packed once and its bits copied: rows (`WriteRow`), packs, things that stand about (`PackThing`).
- `Fight.Each` runs what touches one body and nothing else on all threads. Never use it for anything that may hurt, move or reward somebody else.
  Mind caches and searches that keep notes (`Errands.Metres` has a lock for that).
- `IZiplineSet.Next` skips the ropes that are far away; looking at each cost half of everybody's movement.

`perf` finds the next one: `DOTNET_PerfMapEnabled=1 DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 perf record --call-graph fp dotnet Tests.Net.dll crowd 2000 4 6`.
