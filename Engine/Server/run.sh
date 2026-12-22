#!/usr/bin/env bash
# One whole run: server, two processes of clients, then the comparison of what they saw and what was true.
# sh run.sh NAME SCENE PLAYERS THREADS DELAY_MS_EACH_WAY JITTER_MS LOSS_PERCENT [SECONDS]
set -e
cd "$(dirname "$0")"
N=$1 SCENE=$2 P=$3 T=$4 D=$5 J=$6 L=$7 S=${8:-60} OUT=${NETLAB_OUT:-out}/$1 B=bin/Release/net10.0/NetLab.dll PORT=$((7000 + RANDOM % 900))
rm -rf "$OUT"; H=$((P / 2)); C="-scene $SCENE -players $P -port $PORT -seconds $S -out $OUT"
dotnet $B server $C -threads $T > /dev/null & A=$!
sleep 6
dotnet $B clients $C -first 0 -count $H -delay $D -jitter $J -loss $L > /dev/null &
X=$!
dotnet $B clients $C -first $H -count $((P - H)) -delay $D -jitter $J -loss $L > /dev/null &
wait $A $X $!
dotnet $B analyze -out "$OUT" -players $P > /dev/null
echo "== $N"; cat "$OUT"/server.json "$OUT"/clients*.json "$OUT"/result.json
