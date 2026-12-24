#!/bin/sh
# Plays the game by lines (Game/Driven.cs says which): drive.sh FILE 'go 5' 'press Adventure' ...   sends them, waits for the last, and prints what happened meanwhile.
# Start the game first, on a virtual screen if there is no other:  Rider ride -drive FILE -save DIR/rider.save -window -silent -grey -world gielinor -free
f=$1; shift; was=$(wc -l < "$f.out"); for l; do printf '%s\n' "$l" >> "$f"; done
n=$(wc -l < "$f"); i=0; until grep -q "^done $n\$" "$f.out"; do sleep 0.1; i=$((i + 1)); [ $i -gt ${WAIT:-900} ] && { echo "NO ANSWER"; break; }; done; tail -n +$((was + 1)) "$f.out" | grep -v '^done '
