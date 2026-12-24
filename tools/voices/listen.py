"""A whole quest in one file to listen to, line after line.   python listen.py QUEST OUT.mp3 [m|f] [DAYS]"""
import subprocess, sys
import cast, make
from lines import everything, name

quest, out = sys.argv[1:3]
her, days = (sys.argv[3] if len(sys.argv) > 3 else 'm'), (sys.argv[4] if len(sys.argv) > 4 else '3')
files, last, silent = [], '', 0
for who, says, step in everything()[quest]:
    says = says.replace('{gap}', days).replace('{away}', days)
    p = make.SPEECH / (name(f'You/{her}' if who == 'You' else who, says) + '.ogg')
    if cast.silent(says):
        continue
    if not p.exists():
        silent += 1
        continue
    files += [(p, 1.4 if last and step != last else 0.45)]
    last = step
args, graph = [], ''
for i, (p, gap) in enumerate(files):
    args += ['-i', str(p)]
    graph += f'[{i}]adelay={int(gap * 1000)}[a{i}];'
graph += ''.join(f'[a{i}]' for i in range(len(files))) + f'concat=n={len(files)}:v=0:a=1'
subprocess.run(['ffmpeg', '-v', 'error', '-y', *args, '-filter_complex', graph, '-q:a', '2', out], check=True)
print(len(files), 'lines', silent, 'missing')
