#!/bin/sh
# Takes our engine from a Sapien checkout, as it is at one commit: sh tools/take_engine.sh ../sapien [COMMIT]
# Engine/ here is a copy. Nobody edits it: mend the engine in Sapien, then take it again. What only RS Rider needs lives in Game/.
set -e
from=$1; at=$(git -C "$from" rev-parse "${2:-HEAD}")
cd "$(dirname "$0")/.."
rm -rf Engine.new && mkdir Engine.new
git -C "$from" archive "$at" Engine ':!Engine/Tests' ':!Engine/-help' | tar x -C Engine.new --strip-components=1
rm -rf Engine && mv Engine.new Engine
echo "$at" > Engine/TAKEN_FROM
echo "Engine is Sapien's at $at"
