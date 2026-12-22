# Guilds

The rules of guild houses, free of any engine. A home is what one person has, a guild house what a guild has; a full house takes about thirty people a year (`dotnet run -c Release --project Tests/Guild -- year`).

- `HouseRules` prices, people needed, what each tier gives. `ShareMeter` what a week of play is worth, for one account. `House` + `Chronicle` + `GuildWeek` members, ranks, building, the raising, the week's contract, the book.
- `SharedLocker` what everybody may take from. `Expedition` the way down for 18 to 36: three crews, twelve chambers, a giant. `Depths` its ground in plain boxes, `Server/Net/DepthsRun.cs` the run itself.
- `HouseAccount` a person's own week and home. It goes with the character.

## Who decides

One server holds a guild (`IGuildBooks`, kept by `Rules/Accounts/GuildBooks.cs`; `LocalBooks` keeps nothing, for tests). `Rules/Social/GuildHall*.cs` is the only place that changes a house in the game.
What a player asks for goes to the holding server as a letter, the answer comes back as one, also when it is the same server. So a guild works the same with its people on ten servers.

- What a letter asks is done completely before the reader returns; half done things would survive a crash.
- A thing goes into a letter in the tick it leaves its owner, and `Belongings.Traded()` is called for it.
- `Belongings.Did(deed)` is raised where something is earned (boss, chest, run, order, event, ore, task, race). It counts for the person's own home at once and goes to the guild every two minutes.
- Windows read `Circle`: `Guild`, `Week`, `Book`, `SharedLocker`, `Trip`, `Home`, and ask through its methods.

## Trying it

- `Sapien game OUT -headless -company -moments 1,3`: a made-up guild with people in it.
- `Sapien game OUT -headless -expedition 1 -moments 0.5,3,6`: one player alone in the way down of week 1.
- `dotnet run -c Release --project Tests/RuleRuns -- expedition 30 6`: thirty scripted players through six weeks' layouts.

## Listed by the house, not in the game yet

Training yard, choice of loan weapon, better free kit, quiet runs, the trader and travel points. Only the Locker rows, the shared Locker and the expedition do something today.
