#!/bin/sh
# Tries Engine/Draw/Nvidia.cs without an NVIDIA card: sh tools/nvidia/try.sh STREAMLINE GAME
# STREAMLINE: a copy of github.com/NVIDIA-RTX/Streamline (its headers are enough), GAME: the folder the game was built into. Needs g++ and libvulkan-dev.
# Afterwards the game started with -nvidia dlss,frames talks to the stand-in, which ends it with a line "STAND-IN" at the first thing that cannot be right.
set -e
mkdir -p "$2/nvidia"
g++ -std=c++17 -fvisibility=hidden -shared -fPIC -w -I"$1/include" "$(dirname "$0")/standin.cpp" -o "$2/nvidia/libsl.interposer.so" -ldl
