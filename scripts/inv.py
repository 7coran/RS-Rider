import bpy,json,re,sys,collections
from mathutils import Vector
bpy.ops.wm.open_mainfile(filepath=sys.argv[1],use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
R=lambda n:inv.get(n,n)
print('unmapped',[o.name for o in bpy.data.objects if o.name not in inv][:20])
print('texts',[(R(t.name),len(t.as_string())) for t in bpy.data.texts],'libs',len(bpy.data.libraries))
for k in('objects','meshes','materials','images','armatures','actions','collections','cameras','lights','node_groups','worlds'): print(k,len(getattr(bpy.data,k)))
sc=bpy.context.scene; print('unit',sc.unit_settings.scale_length,sc.unit_settings.system,sc.frame_start,sc.frame_end,sc.render.fps,sc.render.engine,dict(sc))
rows=[]
for o in bpy.data.objects:
    bb=[o.matrix_world@Vector(c) for c in o.bound_box]
    lo=[min(b[i] for b in bb) for i in range(3)];hi=[max(b[i] for b in bb) for i in range(3)]
    r=dict(name=R(o.name),id=o.name,type=o.type,loc=list(o.matrix_world.translation),scale=list(o.scale),lo=lo,hi=hi,parent=R(o.parent.name) if o.parent else None,col=[R(c.name) for c in o.users_collection],data=R(o.data.name) if o.data else None,hide=o.hide_render,mods=[m.type for m in o.modifiers],props={k:str(v)[:80] for k,v in o.items()})
    if o.type=='MESH':
        me=o.data; r.update(v=len(me.vertices),tris=sum(1 for _ in me.loop_triangles) if me.loop_triangles else len(me.loops)-2*len(me.polygons),mats=[R(m.name) if m else None for m in me.materials],groups=len(o.vertex_groups),uv=[R(u.name) for u in me.uv_layers],attr=[(R(a.name),a.domain,a.data_type) for a in me.attributes if a.name not in('position',)][:12])
    if o.type=='ARMATURE':
        r['bones']=len(o.data.bones); a=o.animation_data; r['action']=R(a.action.name) if a and a.action else None
        r['range']=list(a.action.frame_range) if a and a.action else None
        r['nla']=[s.action.name for t in a.nla_tracks for s in t.strips] if a else []
    rows.append(r)
json.dump(rows,open('/home/user/rsr/inv.json','w'))
print(collections.Counter((r['type'],tuple(r['col'])) for r in rows))
for n in('Ground 49_53 L0','Varrock 49_53 L0','Water 48_52','Sun','NPC Guard (3084,3518)','NPC King Roald (3220,3471)','Rig Guard','Horizon Terrain'):
    for r in rows:
        if r['name']==n: print(str(r)[:1500])
