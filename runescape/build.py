"""python3 build.py  ->  dist/KICKR rides (the Gielinor rides add-on). Trainer, ride and rider code comes from ../general/layer."""
import pathlib, shutil
HERE = pathlib.Path(__file__).resolve().parent
SRC, LAYER, VENDOR = HERE / 'gielinor-rides-addon', HERE.parent / 'general/layer', HERE.parent / 'general/vendor'
OUT = HERE / 'dist/KICKR rides'
OUT.mkdir(parents=True, exist_ok=True)
three = 'const THREE = (() => { const exports = {}, module = {}, define = undefined;\n' + (VENDOR / 'three.r128.min.js').read_text(encoding='utf-8') + '\nreturn exports; })();\n'
parts = [LAYER / f for f in ('trainer.js', 'core.js', 'rider.js')] + [SRC / f for f in ('link.js', 'overlay.js', 'rides.js', 'ghost.js', 'pickups.js', 'pacer.js', 'climbs.js', 'chase.js', 'pad.js')]
(OUT / 'controller.js').write_text('(() => {\n' + three + '\n'.join(p.read_text(encoding='utf-8') for p in parts) + '})();\n', encoding='utf-8')
for f in ('manifest.json', 'background.js', 'store.js', 'test.html', 'README.txt'): shutil.copyfile(SRC / f, OUT / f)
print(OUT)
