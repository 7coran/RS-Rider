#!/bin/bash
# Everything a change has to pass before it goes into engine-game, side by side: about a minute and a half with the first build, half a minute after that.
#   bash tools/check.sh            the build, the test projects and the made-up riders; the routes too when something about roads or speeds changed, the coach too when something of its own did
#   bash tools/check.sh -all       the routes and the coach in any case (about three minutes more on 4 cores)
#   bash tools/check.sh -only trips,rules
# Ends with 1 and the lines that went wrong. Whole logs lie in the folder it names. OUT=DIR puts the build elsewhere.
cd "$(dirname "$0")/.." || exit 1; root=$PWD
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
out=${OUT:-${TMPDIR:-/tmp}/rider-check-$(echo "$root" | md5sum | cut -c1-8)}; logs=$out/logs; mkdir -p "$logs"; rm -f "$logs"/*
ln -sfn "$root/Content" "$out/Content"; ln -sfn "$root/Tests" "$out/Tests"     # Tests/Rules looks for them in the folders above its own
all=; only=
while [ $# -gt 0 ]; do case $1 in -all) all=1;; -only) only=,$2,; shift;; *) sed -n 2,6p "$0"; exit 1;; esac; shift; done

began=$SECONDS
# one after another: they share the libraries they build
build() { dotnet build "$1" -c Release -o "$out/$2" -v q >"$logs/build-$2.log" 2>&1 || { echo "DOES NOT BUILD: $1"; grep -E 'error' "$logs/build-$2.log" | sort -u | head -20; exit 1; }; }
build Rider.csproj game; build Tests/Rules rules; build Tests/Bike bike; build Tests/Body body; build Tests/Fetch fetch; build Tests/Voice hears
echo "built in $((SECONDS - began)) s"

names="outings meanwhile arrive roam ramble presets extras fetch trips bike just travel feel steer body rules keys swap try sight voice hears auto pack side jump"
since=$(git merge-base HEAD origin/engine-game 2>/dev/null)
if [ -n "$all" ] || [ -z "$since" ] || [ -n "$(git diff --name-only "$since" -- Content/world 'Game/*Ro[au]*' 'Game/*Trip*' Game/Race.cs 'Game/*Rid*.cs' Game/Travel.cs Game/Wander.cs Game/Need.cs Game/Play.cs)" ]; then names="routes $names"; fi
# the coach's trial takes three minutes
if [ -n "$all" ] || [ -z "$since" ] || [ -n "$(git diff --name-only "$since" -- 'Game/Coach*' Game/Need.cs 'Content/**coach*' Bike/Training/Library.cs 'Rules/*Fight*' 'Rules/*Hunt*')" ]; then names="coach $names"; fi

one() {
  name=$1; began=$(date +%s%N); home=$(mktemp -d); export HOME=$home XDG_DATA_HOME=$home/data TMPDIR=$home
  case $name in
    rules) cd "$root/Tests/Rules" && "$out/rules/Rules.Tests";;
    bike) cd "$root/Tests/Bike" && "$out/bike/Bike";;
    fetch) cd "$root/Tests/Fetch" && "$out/fetch/Fetch";;
    hears) cd "$root/Tests/Voice" && "$out/hears/Voice" -models "$out/voice-files";;
    body) cd "$root/Tests/Body" && "$out/body/Body";;
    *) cd "$home" && "$out/game/Rider" "$name" -world gielinor;;
  esac >"$logs/$name.log" 2>&1
  code=$?; rm -rf "$home"; took=$((($(date +%s%N) - began) / 1000000000))
  if [ $code = 0 ]; then echo "ok      $name, $took s"
  else echo "WRONG   $name, $took s, ended with $code"; grep -vE '^ *ok ' "$logs/$name.log" | tail -12 | cut -c1-300 | sed 's/^/          /'; fi
  return $code
}
export -f one; export root out logs
run=; for n in $names; do if [ -z "$only" ] || [[ $only == *,$n,* ]]; then run="$run $n"; fi; done
echo $run | tr ' ' '\n' | xargs -P "$(nproc)" -I{} bash -c 'one {}'; bad=$?
echo "$([ $bad = 0 ] && echo "All fine" || echo "NOT fine") after $((SECONDS - began)) s. Logs: $logs"
exit $((bad != 0))
