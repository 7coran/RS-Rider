#!/bin/sh
# A second opinion on activity files, optional: fit-file-parser (JavaScript) and muktihari/fit (Go).
# The first refuses a wrong check sum; the second does not look at it, but refuses a file that is cut off.
# Needs node, npm and go. The first run fetches both to $READERS, outside the repository.
#   sh tools/ridefiles/second.sh FILE...
set -eu
R=${READERS:-/tmp/ridereaders}; mkdir -p "$R"
[ -d "$R/node_modules/fit-file-parser" ] || npm install --silent --no-audit --no-fund --prefix "$R" fit-file-parser@7.2.0
[ -x "$R/fitprint" ] || GOBIN="$R" go install github.com/muktihari/fit/cmd/fitprint@v0.28.8
bad=0
for f in "$@"; do
  node --input-type=commonjs - "$R" "$f" <<'JS' || bad=1
const [dir, file] = process.argv.slice(2), lib = require(dir + '/node_modules/fit-file-parser');
new (lib.default ?? lib)({ force: false, mode: 'list', lengthUnit: 'm', speedUnit: 'm/s' }).parse(require('fs').readFileSync(file), (error, d) => {
  const s = d?.sessions?.[0], r = d?.records ?? [];
  if (error || !s || !r.length) { console.log(`${file}: fit-file-parser: REFUSED: ${error ?? 'no session or no records'}`); process.exitCode = 1; return; }
  console.log(`${file}: fit-file-parser: ${s.sport}, ${s.sub_sport}, ${r.length} records, ${d.laps.length} laps, ${d.events.length} events, ${s.total_distance} m, ` +
    `timer ${s.total_timer_time} s of ${s.total_elapsed_time} s, power ${s.avg_power} to ${s.max_power}, heart ${s.avg_heart_rate} to ${s.max_heart_rate}, ` +
    `${r.filter(x => x.position_lat != null).length} places`);
});
JS
  T=$(mktemp -d); cp "$f" "$T/ride.fit"
  if "$R/fitprint" "$T/ride.fit" > "$T/log" 2>&1 && ! grep -q "decode" "$T/log"; then  # it exits 0 on faults
    echo "$f: muktihari/fit: $(grep -c '^record (' "$T/ride-fitprint.txt") records, $(grep -c '^lap (' "$T/ride-fitprint.txt") laps, $(grep -c '^event (' "$T/ride-fitprint.txt") events, $(grep -c '^session (' "$T/ride-fitprint.txt") session"
  else echo "$f: muktihari/fit: REFUSED: $(tail -n 1 "$T/log")"; bad=1; fi
  rm -r "$T"
done
exit $bad
