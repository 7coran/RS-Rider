# reads the big Blender file once and leaves plain arrays, pictures and material notes behind
import bpy,json,re,os,numpy as np,pickle,time
T=time.time()
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
R=lambda n:inv.get(n,n)
for d in('mesh','img','char'): os.makedirs(d,exist_ok=True)
imgs={}
for i in bpy.data.images:
    if i.packed_file:
        open(f'img/{i.name}','wb').write(i.packed_file.data); imgs[i.name]=[R(i.name),list(i.size),i.colorspace_settings.name]
json.dump(imgs,open('images.json','w'))
def src(nt,node,sock):
    s=[x for x in node.inputs if R(x.name)==sock and x.is_linked]
    return s[0].links[0].from_node if s else None
mats={}
for m in bpy.data.materials:
    if not m.node_tree: continue
    nt=m.node_tree; p=[n for n in nt.nodes if n.bl_idname=='ShaderNodeBsdfPrincipled']
    r={'name':R(m.name)}; mats[m.name]=r
    if not p: r['noprincipled']=[n.bl_idname for n in nt.nodes]; continue
    p=p[0]; val=lambda k:[x for x in p.inputs if R(x.name)==k][0].default_value
    r['rough']=val('Roughness'); r['metal']=val('Metallic'); r['base']=list(val('Base Color')); r['emit']=list(val('Emission Color')); r['emits']=val('Emission Strength'); r['alpha']=val('Alpha'); r['trans']=val('Transmission Weight')
    def walk(n,out):
        if n is None: return
        if n.bl_idname=='ShaderNodeTexImage': out.append(('img',n.image.name if n.image else None,n.extension,n.interpolation)); return
        if n.bl_idname=='ShaderNodeVertexColor': out.append(('col',R(n.layer_name))); return
        out.append((n.bl_idname,)); 
        for s in n.inputs:
            for l in s.links: walk(l.from_node,out)
    for k in('Base Color','Roughness','Metallic','Normal','Emission Color','Emission Strength'):
        o=[];walk(src(nt,p,k),o); r[k]=o
    r['ms']=[]
    for n in nt.nodes:
        if n.bl_idname=='ShaderNodeMixShader': 
            o=[];walk(n.inputs[0].links[0].from_node if n.inputs[0].links else None,o); r['ms'].append(o)
        if n.bl_idname=='ShaderNodeMath' and n.operation=='GREATER_THAN': r['cut']=n.inputs[1].default_value
    if len(nt.nodes)<9 or r['name'] in('Water','RS3_colour','NPC_colour.001'): r['nodes']=[(n.bl_idname) for n in nt.nodes]
glow=[g for g in bpy.data.node_groups if 'Glow' in R(g.name)][0]; print('glow',[n.outputs[0].default_value for n in glow.nodes if n.bl_idname=='ShaderNodeValue'])
json.dump(mats,open('mats.json','w'))
sun=[o for o in bpy.data.objects if o.type=='LIGHT'][0]; print('sun',sun.data.energy,list(sun.data.color),list(sun.rotation_euler),sun.data.angle,'exp',bpy.context.scene.view_settings.exposure,bpy.context.scene.view_settings.view_transform)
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
names=[]
for o in bpy.data.objects:
    n=R(o.name)
    if o.type=='MESH' and not n.startswith('NPC') and not re.match(r'Horizon (live|dead)? ?tree',n):
        a=arrays(o.data); np.savez('mesh/'+n.replace(' ','_')+'.npz',**a); names.append((n,[m.name for m in o.data.materials],[list(r) for r in o.matrix_world]))
for me in bpy.data.meshes:
    if R(me.name).startswith(('Horizon live','Horizon dead')): np.savez('mesh/'+R(me.name).replace(' ','_')+'.npz',**arrays(me)); names.append((R(me.name),[m.name for m in me.materials],None))
json.dump(names,open('meshes.json','w'))
print('meshes',time.time()-T,flush=True)
json.dump([(R(o.data.name),[list(r) for r in o.matrix_world]) for o in bpy.data.objects if R(o.name).startswith('Horizon tree')],open('horizon_trees.json','w'))
# characters: one of each mesh+rig, clip sampled 30 a second
sc=bpy.context.scene; fps=sc.render.fps; done={}; place=[]
for o in bpy.data.objects:
    if o.type!='ARMATURE': continue
    ch=[c for c in o.children if c.type=='MESH']; key=tuple(sorted(c.data.name for c in ch))
    st=[s for t in o.animation_data.nla_tracks for s in t.strips]
    place.append((R(o.name),R(o.data.name),[list(r) for r in o.matrix_world],'|'.join(map(R,key)),R(st[0].action.name)))
    k2=(o.data.name,key,st[0].action.name)
    if k2 in done: continue
    done[k2]=1; c=ch[0]; a=arrays(c.data); a['mw']=np.array(o.matrix_world.inverted()@c.matrix_world)
    bones=[b.name for b in o.data.bones]; gi={g.index:bones.index(g.name) for g in c.vertex_groups if g.name in bones}
    W=np.zeros((len(c.data.vertices),4),'f');J=np.zeros((len(c.data.vertices),4),'i')
    for v in c.data.vertices:
        g=sorted(((x.weight,gi[x.group]) for x in v.groups if x.group in gi and x.weight>0),reverse=True)[:4]
        for i,(w,b) in enumerate(g): W[v.index,i]=w;J[v.index,i]=b
    a['W'],a['J']=W,J; a['rest']=np.array([np.array(b.matrix_local) for b in o.data.bones]); a['parent']=np.array([bones.index(b.parent.name) if b.parent else -1 for b in o.data.bones])
    s0,s1=st[0].action.frame_range; strip=st[0]
    fr=[]
    base=strip.frame_start
    for f in range(int(s0),int(s1)+1):
        sc.frame_set(int(f)); 
        fr.append([np.array(b.matrix) for b in o.pose.bones])
    a['pose']=np.array(fr,'f'); nm=R(o.data.name)[4:]
    np.savez('char/'+nm.replace(' ','_')+'.npz',**a)
    done[k2]=dict(rig=nm,mats=[m.name for m in c.data.materials],frames=[s0,s1],strip=[strip.frame_start,strip.frame_end,strip.scale,strip.repeat],bones=[R(b) for b in bones],mods=[m.type for m in c.modifiers],smooth=0)
json.dump(dict(chars=list(done.values()),place=place,fps=fps),open('chars.json','w')); print('chars',len(done),time.time()-T)
