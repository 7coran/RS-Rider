: > conv2.log
ls mesh/Varrock_*L*.npz | sed 's/.*Varrock_\(.*\)_L\(.\).npz/\1 \2/' | xargs -r -P3 -L1 python3 conv.py >> conv2.log 2>&1
echo CONVERTED >> conv2.log
python3 lvl.py && python3 lvl2.py
/home/user/rs-rider/Engine/bin/Release/net10.0/Sapien bake content packs > bake3.log 2>&1
