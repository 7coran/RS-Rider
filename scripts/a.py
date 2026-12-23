import json,collections,re
rows=json.load(open('inv.json'))
print("squares")
for r in rows:
    if r['type']=='MESH' and r['col'][0] in('Ground','Level 0 - street','Level 1 - upper floors','Level 2 - roofs','Level 3 - roofs','Water'):
        print(r['name'],r['tris'],len(r['mats']),[round(v,1) for v in r['lo']+r['hi']])
print("cams",[(r['name'],[round(v) for v in r['loc']]) for r in rows if r['type']=='CAMERA'])
print("horizon",collections.Counter(r['data'] for r in rows if r['col']==['Horizon']))
g=collections.defaultdict(list)
for r in rows:
    m=re.match(r'NPC (.*?) \((.*?)\)(\.\d+)?$',r['name'])
    if m and r['type']=='ARMATURE': g[m[1]].append((m[2],r))
mesh={r['parent']:r for r in rows if r['type']=='MESH' and r['parent']}
for k,v in g.items():
    r=v[0][1]; m=mesh.get(r['name'])
    print(k,len(v),v[0][0],'bones',r['bones'],'nla',len(r['nla']),'h',round(m['hi'][2]-m['lo'][2],2) if m else None,'tris',m and m['tris'],'scale',r['scale'][0], m and (len(m['mats']),m['groups']))
