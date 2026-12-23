import json,re,collections
rows=json.load(open('inv.json')); X,Y=3212.5,3427.5
g=collections.defaultdict(list)
for r in rows:
    m=re.match(r'NPC (.*?) \((.*?)\)(\.\d+)?$',r['name'])
    if m and r['type']=='ARMATURE': g[m[1]].append(r)
mesh={r['parent']:r for r in rows if r['type']=='MESH' and r['parent']}
o=open('/mnt/project-files/rs-rider/characters.txt','w')
p=lambda *a:print(*a,file=o)
p('RS RIDER: EVERY CHARACTER IN THE FILE (read from "Varrock and Wilderness" .blend, 2026-12-22)')
p(f'{len(g)} kinds, {sum(map(len,g.values()))} placed. Every one has a skeleton and exactly ONE clip, a standing idle loop. No walk, run, attack, hit or death for anybody.')
p('Bones have numbers, not names. Height is of the standing pose, in metres. Positions are game tiles (x east, y north; 1 tile = 1 m). y 3520 and up is Wilderness.')
p('Not in the file: any bicycle, rider or riding pose. No loose weapons or gear either: what people hold or wear is part of their body mesh.\n')
for k in sorted(g):
    v=g[k]; r=v[0]; m=mesh[r['name']]
    pos=' '.join(f"{int(q['loc'][0]+X+.01)},{int(q['loc'][1]+Y+.01)}" for q in v)
    p(f"{k}: {len(v)} placed | {m['hi'][2]-m['lo'][2]:.2f} m | {r['bones']} bones | {m['tris']} triangles | at {pos}")
