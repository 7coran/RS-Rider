#!/bin/bash
# A whole version, ready to be given away: bash tools/release.sh OUT VERSION [OLD.list]        for instance ... /tmp/release 2026.12.24
# LEVEL=DIR is the city put together (branch `level`, join.py); LEVEL=none leaves it out, for tests. OLD.list is the list of the version before, so that players fetch only what is new.
# OUT/RS Rider       the game in one folder, as it lies on a player's computer
# OUT/give           "RS Rider Setup.exe", RS-Rider.list and the parcels: all of it into one release called VERSION (or all of it into one folder on a stick, which needs no internet)
# Before it is out, the same VERSION can be made once more with its own list as OLD.list: only what changed since is packed, beside the parcels it has (copy those into OUT/give).
# It publishes nothing. About ten minutes on four cores.
set -e
cd "$(dirname "$0")/.."; out=$1; version=$2; old=$3; [ -n "$version" ] && { [ "$LEVEL" = none ] || [ -f "$LEVEL/gielinor.level.json" ]; } || { sed -n 2,8p "$0"; exit 1; }
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1; mkdir -p "$out"; out=$(cd "$out" && pwd); old=${old:+$(realpath "$old")}
sh tools/windows.sh "$out"; game="$out/RS Rider"
dotnet publish Fetch/Setup/Setup.csproj -c Release -v q -o "$out/setup"; cp "$out/setup/RS Rider.exe" "$game/RS Rider.exe"; rm -rf "$out/setup"
echo "$version $(git rev-parse --short HEAD)" > "$game/game/version.txt"
[ "$LEVEL" = none ] || mkdir -p "$game/game/World"; [ "$LEVEL" = none ] || for f in packs heads clips.json map.png map.txt gielinor.level.json gielinor.light; do cp -r "$LEVEL/$f" "$game/game/World/"; done
# nothing of the people who made it: names of their folders and computers
if grep -rlaiE '[/\\](Users|home)[/\\](7cora|coran)|DESKTOP-[A-Z0-9]{7}' "$game" | grep .; then echo "These name somebody's computer"; exit 1; fi
rm -rf "$out/give"; dotnet run -c Release --project Fetch/Pack -- "$game" "$out/give" -version "$version" ${old:+-before "$old"}
[ -d "$out/give/$version" ] && mv "$out/give/$version"/* "$out/give/" && rmdir "$out/give/$version"; cp "$game/RS Rider.exe" "$out/give/RS Rider Setup.exe"; ls -la "$out/give"; du -sh "$game" "$out/give"
