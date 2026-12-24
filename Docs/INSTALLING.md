# Installing and updating

One program, `Fetch/Setup`, about 12 MB. Outside the game's folder it is "RS Rider Setup.exe" and installs; inside it is "RS Rider.exe" and starts the game and keeps it new.

## What a player sees

1. They download `RS Rider Setup.exe` and open it. Nobody paid for a signature, so Windows says "Windows protected your PC": *More info*, then *Run anyway* (seen on GitHub's Windows machine, 24 December 2026). Edge may say before that that the file isn't commonly downloaded: the three dots, *Keep*. Once, for the setup only; an update never asks again.
2. "Install RS Rider?" with the size of the download, the room it takes and the folder. No administrator. *Another folder* if the disk is full.
3. A bar with the time left. Cancel, a lost connection or a power cut cost nothing: it goes on where it was.
4. "RS Rider is ready". It is on the desktop, in the start menu and in Windows' list of programs.

**Smart App Control** (Windows 11 only, and only on some computers: Settings, Privacy & security, Windows Security, App & browser control) stops every unsigned program that Microsoft doesn't know. It stops ours too: tried on 24 December 2026 with Microsoft's own example of its rules (`tools/clean/guard.ps1`). There is no exception for a single program; the player would have to switch it off, or the setup would need a paid signature. Nothing here tries to get round it.

## How it keeps itself new

"RS Rider.exe" starts the game at once and looks for a newer version while it runs, at the lowest priority. Only files that changed are fetched. They are put in place when the game has ended, or at the next start, and never while somebody rides. The game says once in a ride that one is ready, and Options, Help, Version says how it stands (`Game/Newer.cs` reads `update.txt`, which the starter writes).

If the game falls over within two minutes, a newer version is fetched at once, as it may be the cure. If files are missing, the starter offers to fetch them. *Modify* in Windows' list of programs, or `"RS Rider.exe" -repair`, checks every file.

## What it never touches

Riders, rides, settings and logs in `%LOCALAPPDATA%\RS Rider`, backups in `Saved Games\RS Rider`, and in the game's folder anything it didn't bring itself. Removing the game leaves them all. An unpacked copy (`tools/windows.sh`) uses the same rider, so whoever installs the game rides on where they were; the two can't run at once.

## Making a version

```
LEVEL=DIR bash tools/release.sh OUT 2026.12.24 [OLD.list]
```

`OUT/give` is what goes into a release named exactly like the version, marked as the latest: the setup, `RS-Rider.list` and the parcels. Give it the list of the version before, then new parcels hold only what is new; the older releases must stay, since players still fetch the rest from them. The script publishes nothing.

The same folder on a stick installs without the internet.

The list names every file with its sum, and where its bytes lie in which parcel. Small files travel together, large ones alone. Packs and light travel "squeezed" (`Fetch/Squeeze.cs`: the same bytes said shorter, about half) and are written out byte for byte. A file is only put in place when its sum is right.

## Checking

- `dotnet run -c Release --project Tests/Fetch`: installing, updating, broken lines, lost power at every step, damaged files.
- The workflow "Installing on Windows" packs a version, installs it on a machine without .NET and goes through all of the above. "whole level" in the commit's message puts the real city in. `python3 tools/clean/pictures.py LOG OUT` takes the pictures of its windows out of the job's log.
