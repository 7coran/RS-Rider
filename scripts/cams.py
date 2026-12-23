import bpy,json,math
from mathutils import Vector
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
o={}
for c in bpy.data.objects:
    if c.type=='CAMERA':
        m=c.matrix_world; p=m.translation; f=p+m.to_3x3()@Vector((0,0,-10)); o[inv.get(c.name,c.name)]=[[p.x,p.z,p.y],[f.x,f.z,f.y],math.degrees(c.data.angle)]
json.dump(o,open('cams.json','w'),indent=1); print(o)
