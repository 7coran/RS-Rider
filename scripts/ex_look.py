import json,collections
m=json.load(open('mats.json')); print(len(m))
for v in list(m.values()):
    if v['name'] in('Water','RS3_colour','NPC_colour.001','Horizon Ground','RS3_28228','RS3_19512','Horizon RS3_28329','RS3_45899','RS3_23884','RS3_40594','NPC_45630') or v['name']=='Ground_197': print(v)
print(collections.Counter(v.get('cut') for v in m.values()))
im=json.load(open('images.json'))
c=[v for v in im.values() if max(v[1])>=1024]; print(c)
