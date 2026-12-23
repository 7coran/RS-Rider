# reads the big Blender file once and leaves plain arrays, pictures and material notes behind
import bpy,json,re,os,numpy as np,pickle,time
T=time.time()
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
R=lambda n:inv.get(n,n)
def arrays(me):
    a={}; n=len(me.vertices); x=np.empty(n*3,'f'); me.vertices.foreach_get('co',x); a['v']=x.reshape(-1,3)
    me.calc_loop_triangles(); t=len(me.loop_triangles)
    for k,attr,w,ty in(('tl','loops',3,'i'),('tm','material_index',1,'i')):
        x=np.empty(t*w,ty); me.loop_triangles.foreach_get(attr,x); a[k]=x.reshape(-1,w) if w>1 else x
    x=np.empty(len(me.loops),'i'); me.loops.foreach_get('vertex_index',x); a['lv']=x
    x=np.empty(len(me.loops)*3,'f'); me.corner_normals.foreach_get('vector',x); a['ln']=x.reshape(-1,3).astype('f2')
    for u in me.uv_layers:
        x=np.empty(len(me.loops)*2,'f'); u.uv.foreach_get('vector',x); a['uv_'+R(u.name)]=x.reshape(-1,2)
    for c in me.color_attributes:
        x=np.empty(len(c.data)*4,'f'); c.data.foreach_get('color',x); a['c_'+R(c.name)+'_'+c.domain]=x.reshape(-1,4).astype('f2')
    return a

import os; os.makedirs('char',exist_ok=True)
sc=bpy.context.scene; fps=sc.render.fps; place=[]; done={}
for o in bpy.data.objects:
    if o.type!='ARMATURE': continue
    ch=[c for c in o.children if c.type=='MESH']; act=[s for t in o.animation_data.nla_tracks for s in t.strips][0]
    nm=R(o.data.name)[4:]; key=(o.data.name,tuple(c.data.name for c in ch),act.action.name)
    place.append((R(o.name),nm,[list(r) for r in o.matrix_world],R(act.action.name)))
    if key not in done: done[key]=(o,ch[0],act.action,act.action_slot,nm,[act.frame_start,act.frame_end,act.scale,act.repeat,act.action_frame_start,act.action_frame_end],act.blend_type)
print('kinds',len(done),len(set(d[4] for d in done.values())))
keep={x.name for d in done.values() for x in d[:2]}
for o in list(bpy.data.objects):
    if o.name not in keep: bpy.data.objects.remove(o)
info=[];pose={}
for o,c,act,slot,nm,strip,bl in done.values():
    a=arrays(c.data); a['mw']=np.array(o.matrix_world.inverted()@c.matrix_world)
    bones=[b.name for b in o.data.bones]; gi={g.index:bones.index(g.name) for g in c.vertex_groups if g.name in bones}
    W=np.zeros((len(c.data.vertices),4),'f');J=np.zeros((len(c.data.vertices),4),'i')
    for v in c.data.vertices:
        g=sorted(((x.weight,gi[x.group]) for x in v.groups if x.group in gi and x.weight>0),reverse=True)[:4]
        for i,(w,bb) in enumerate(g): W[v.index,i]=w;J[v.index,i]=bb
    a['W'],a['J']=W,J; a['rest']=np.array([np.array(b.matrix_local) for b in o.data.bones]); a['parent']=np.array([bones.index(b.parent.name) if b.parent else -1 for b in o.data.bones])
    pose[nm]=(o,a,[],act.frame_range[1])
    info.append(dict(rig=nm,mats=[m.name for m in c.data.materials],frames=list(act.frame_range),strip=strip,bones=[R(b) for b in bones],mods=[m.type for m in c.modifiers]))
    ad=o.animation_data
    for t in list(ad.nla_tracks): ad.nla_tracks.remove(t)
    ad.action=act; ad.action_slot=slot
for f in range(int(max(p[3] for p in pose.values()))+1):
    sc.frame_set(f)
    for o,a,fr,end in pose.values():
        if f<=end: fr.append(np.array([x for b in o.pose.bones for r in b.matrix for x in r],'f').reshape(-1,4,4))
for nm,(o,a,fr,e) in pose.items(): a['pose']=np.array(fr); np.savez('char/'+nm.replace(' ','_')+'.npz',**a)
json.dump(dict(chars=info,place=place,fps=fps),open('chars.json','w')); print('done',time.time()-T)
