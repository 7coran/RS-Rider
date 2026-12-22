"""python3 build.py  ->  dist/ (two web pages and the browser add-on). Standard library only, no internet needed."""
import base64, pathlib, zipfile
ROOT = pathlib.Path(__file__).resolve().parent
OUT = ROOT / 'dist'
read = lambda *p: ROOT.joinpath(*p).read_text(encoding='utf-8')
three = read('vendor', 'three.r128.min.js').replace('</script', '<\\/script')


def font(weight):
    data = base64.b64encode((ROOT / f'vendor/josefin-sans-latin-{weight}-normal.woff2').read_bytes()).decode()
    return f'@font-face{{font-family:"Josefin Sans";font-weight:{weight};src:url(data:font/woff2;base64,{data})}}\n'


def page(name, title, about, css, body, code):
    text = (f'<!DOCTYPE html>\n<html lang="en"><head><meta charset="utf-8"><title>{title}</title>\n'
            f'<meta name="description" content="{about}">\n<meta name="viewport" content="width=device-width,initial-scale=1">\n'
            f'<style>\n{css}</style></head><body>\n{body}<script>{three}</script>\n<script>\n{code}</script>\n</body></html>\n')
    (OUT / name).write_text(text, encoding='utf-8')


def tarrowmere():
    code = ''.join(read('tarrowmere', f) for f in ('world.js', 'ride.js', 'scene.js', 'ui.js'))
    page('tarrowmere.html', 'Tarrowmere', 'Cycle around an original open island with a smart trainer, or with simulated pedalling.',
         font(500) + font(700) + read('tarrowmere', 'style.css'), read('tarrowmere', 'body.html'), code)


def layer():
    # Tarrowmere as a plug-in world: its own trainer code, rider and screens are left out.
    world = read('layer', 'tarrowmere-head.js') + read('tarrowmere', 'world.js') + read('tarrowmere', 'ride.js').split('// ---------- Trainer')[0] + read('tarrowmere', 'scene.js') + read('layer', 'tarrowmere-tail.js')
    code = ''.join(read('layer', f) for f in ('core.js', 'trainer.js', 'rider.js', 'field.js')) + world + read('layer', 'app.js')
    page('ride-layer.html', 'Ride layer', 'A cycling layer for any 3D world: trainer input, cameras, trails, triggers and ride history.',
         read('layer', 'app.css'), read('layer', 'app.html'), code)


def controller():
    code = '(() => {\n' + ''.join(read(*p) + '\n' for p in (('layer', 'trainer.js'), ('layer', 'core.js'), ('controller', 'pad.js'))) + '})();\n'
    with zipfile.ZipFile(OUT / 'trainer-gamepad.zip', 'w', zipfile.ZIP_DEFLATED) as z:
        def add(name, text):  # fixed date, so the same source always gives the same file
            info = zipfile.ZipInfo('trainer-gamepad/' + name, (2026, 1, 1, 0, 0, 0)); info.compress_type = zipfile.ZIP_DEFLATED; z.writestr(info, text)
        add('controller.js', code)
        for f in ('manifest.json', 'background.js', 'test.html'): add(f, read('controller', f))


if __name__ == '__main__':
    OUT.mkdir(exist_ok=True); tarrowmere(); layer(); controller()
    for f in sorted(OUT.glob('*.*')): print(f.name, f.stat().st_size)
