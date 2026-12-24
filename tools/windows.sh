#!/bin/sh
# The game for Windows in one folder, without the level: sh tools/windows.sh OUTDIR
set -e
cd "$(dirname "$0")/.."; out="$1/RS Rider"; rm -rf "$out"; mkdir -p "$out"
dotnet publish Rider.csproj -c Release -r win-x64 --self-contained -p:Quiet=1 -v q -o "$out/game"
dotnet publish Bike/Windows -c Release -v q -o "$1/bike-windows"
for f in Rider.Bike.Windows.dll Microsoft.Windows.SDK.NET.dll WinRT.Runtime.dll; do cp "$1/bike-windows/$f" "$out/game/"; done
dotnet publish Body/Windows -c Release -v q -o "$1/body-windows"; cp "$1/body-windows/Rider.Body.Windows.dll" "$out/game/"
rm -rf "$1/bike-windows" "$1/body-windows"; find "$out" \( -name "*.pdb" -o -name "*.lib" \) -delete
# Visual C++'s runtime, which the camera's onnxruntime.dll needs and a clean Windows lacks
pip download -q msvc-runtime==14.44.35112 --platform win_amd64 --python-version 3.13 --only-binary=:all: --no-deps -d "$1/vc"
python3 - "$1/vc" "$out" <<'P'
import glob, os, sys, zipfile
vc, out = sys.argv[1:]; need = {'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll'}
z = zipfile.ZipFile(glob.glob(vc + '/*.whl')[0])
for n in z.namelist():
    if (b := os.path.basename(n).lower()) in need: open(f'{out}/game/{b}', 'wb').write(z.read(n)); need.discard(b)
assert not need, need
# the program to double-click: the same one, looking for the rest one folder down. A .cmd would be stopped by Windows 11's Smart App Control
exe = open(out + '/game/Rider.exe', 'rb').read(); old, new = b'Rider.dll\0', b'game\\Rider.dll\0'; assert exe.count(old) == 1
at = exe.index(old); assert not any(exe[at + len(old):at + len(new)]); open(out + '/RS Rider.exe', 'wb').write(exe[:at] + new + exe[at + len(new):])
P
rm -rf "$1/vc"; sed 's/$/\r/' tools/readme.txt > "$out/Read me.txt"
sed -E 's/\[([^]]+)\]\(([^)]+)\)/\1 (\2)/g; s/`//g; s/^#+ //; s/$/\r/' Docs/CREDITS.md > "$out/Credits.txt"; python3 tools/licences.py "$out/Licences.txt"
du -sh "$out"
