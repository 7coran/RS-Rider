# The rider's backups

Nobody loses their rider. All of it is `Rules/Keepsafe.cs`; the page is `Game/Old/OldScreen.Safe.cs` (the button "Your rider" on the first page, and Options, Game, Your rider).

- **What belongs to a rider:** `rider.save` with everything that lies beside it as `rider.save.NAME`, `person.json`, `jog.json` and the folder `Rides`, all in `%LOCALAPPDATA%\RS Rider`. A new file is in every backup by itself when it is called `rider.save.NAME` (3 to 12 small letters); anything else has to be added to `Place` and `Here`.
- **When:** at each start before anything is written, every 20 minutes of riding, and at the end. They lie in `Backups`: the last six, one a day for two weeks, one a week for ten, the last three from before another rider came in, and the furthest. A second copy with all ride files goes to `Saved Games\RS Rider`.
- **Mending:** `Keepsafe.Open` runs before anything reads the save. Damaged or missing files come back from the newest whole one, the damaged ones go to `Backups\Damaged`, and the first page says so. A file that another program holds is not damaged: the game waits ten seconds and then stops without touching it. A save from a newer version stops an older game (`NewerSave`).
- **Moving:** `NAME.rider` is one file with all of it, and the same thing as a backup. Opened with the game, or chosen on the page, it is checked, laid ready (`Backups\coming.next`) and comes in at the next start. Whoever played here before is kept first. How the picture is set stays with the computer.
- **Riders are told apart** by `Hero.Id`. An earlier day of the same rider leaves all rides where they are; somebody else brings their own.
- Setup, updates and uninstalling touch none of this.

Checks: `dotnet run -c Release -- keeping` in `Tests/Rules` (damage, killed programs, two riders, hostile files, a year of backups), `Rider film-safe OUT -grey [-ui 0|1|2]` for the page.
