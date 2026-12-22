#!/bin/sh
# Everything that must hold before a merge into main: sh Engine/check.sh [DATA [PACKS]]     (no graphics card needed; without DATA the pictures are skipped)
# Logs and pictures stay in the folder it names at the end.
cd "$(dirname "$0")" || exit 1
OUT=$(mktemp -d); bad=0
run() { name=$1; shift; if "$@" > "$OUT/$name.log" 2>&1; then echo "ok      $name"; else echo "FAILED  $name"; tail -15 "$OUT/$name.log"; bad=1; touch "$OUT/failed"; fi; }
run build dotnet build Sapien.csproj -c Release -v q --nologo
[ $bad = 0 ] || exit 1
S=bin/Release/net10.0/Sapien
# Built one after the other, because they share projects; then run three at a time.
for t in Tests/*/*.csproj; do dotnet build -c Release -v q --nologo "$t" > "$OUT/tests_build.log" 2>&1 || { echo "FAILED  $t"; tail -15 "$OUT/tests_build.log"; exit 1; }; done
n=0
for t in Tests/*/*.csproj; do
  run "$(basename "$t" .csproj)" dotnet run -c Release --no-build --project "$t" &
  n=$((n + 1)); [ $((n % 3)) = 0 ] && wait
done
wait
if [ -n "$1" ]; then
  # hiding must not change a picture, and neither must keeping the sun's maps
  run hiding $S street "$OUT/hiding" -data "$1" -check -only everything_capped -moments 16 &
  wait      # three at once ran out of memory on a machine with 16 GB
  run flying $S street "$OUT/flying" -data "$1" -check-sun -fly -frames 12 &
  wait
  run kept_sun $S street "$OUT/kept_sun" -data "$1" -check-sun -dash -frames 12 &
  wait
  run own_hands $S hands "$OUT/own_hands" -data "$1" -check -size 960x540
fi
if [ -n "$2" ]; then
  # a level loaded round the camera must look like the whole of it
  for l in "$2"/levels/small*.pack; do n=$(basename "$l" .pack); run "level_$n" $S stream "$OUT/$n" -packs "$2" -level "levels/$n" -from "0,3,-110;700,60,-900" -to 40,25,0 -check; done
fi
[ -e "$OUT/failed" ] && bad=1
echo "Logs: $OUT"
[ $bad = 0 ] && echo "All good"
exit $bad
