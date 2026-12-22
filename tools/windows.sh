#!/bin/sh
# The game for Windows in one folder, without the level (that is private and travels by itself): sh tools/windows.sh OUTDIR
set -e
cd "$(dirname "$0")/.."; out="$1/RS Rider"; rm -rf "$out"; mkdir -p "$out"
dotnet publish Rider.csproj -c Release -r win-x64 --self-contained -v q -o "$out/game"
dotnet publish Bike/Windows -c Release -v q -o "$1/bike-windows"
for f in Rider.Bike.Windows.dll Microsoft.Windows.SDK.NET.dll WinRT.Runtime.dll; do cp "$1/bike-windows/$f" "$out/game/"; done
rm -rf "$1/bike-windows"; find "$out" -name "*.pdb" -delete
printf '@echo off\r\nstart "" "%%~dp0game\\Rider.exe"\r\n' > "$out/RS Rider.cmd"
printf '@echo off\r\nstart "" "%%~dp0game\\Rider.exe" -window\r\n' > "$out/RS Rider in a window.cmd"
sed 's/$/\r/' tools/readme.txt > "$out/Read me.txt"
du -sh "$out"
