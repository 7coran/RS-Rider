"""python3 pictures.py LOG OUT: the pictures that see.ps1 wrote into a log of GitHub's machine."""
import base64, os, re, sys
os.makedirs(sys.argv[2], exist_ok=True)
for name, data in re.findall(r"PIC (\S+) (\S+)", open(sys.argv[1], encoding="utf-8", errors="replace").read()):
    open(os.path.join(sys.argv[2], name + ".jpg"), "wb").write(base64.b64decode(data)); print(name)
