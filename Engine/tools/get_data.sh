#!/bin/sh
# Unpacks the test scenes (cathedral nave, planned city, armoured body) into a new folder of your own: sh get_data.sh DATA
# The joined archives stay in DATA/archives (450 MB); nothing reads them afterwards.
set -e
to=$1; from=/mnt/project-files/engine-1222/own-engine; z="$to/archives"
mkdir -p "$z/out"
cat $from/pc/maps.zip.part* > "$z/maps.zip"; cat $from/pc/rest.zip.part* > "$z/rest.zip"; cat $from/pc3/city.zip.part* > "$z/city.zip"
for name in maps rest city; do unzip -qo "$z/$name.zip" -d "$z/out"; done
# some hold everything in data/, some do not
for folder in "$z/out/data" "$z/out"; do for part in kit maps city firstperson letters.bin; do if [ -e "$folder/$part" ]; then cp -r "$folder/$part" "$to/"; fi; done; done
cp $from/street/data/more_levels.bytes "$to/kit/char_bone_new_one/"
cp $from/street/letters.bin "$to/"
# the first person models as they are in the repository now, with the maps packed for them
unzip -qo $from/firstperson/maps.zip -d "$to"
cp "$(dirname "$0")"/../../Assets/_Project/Art/ViewModel/Resources/ViewModel/*.bytes "$to/firstperson/"
du -sh "$to"
