import bpy,json,collections
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
R=lambda n:inv.get(n,n)
for a in list(bpy.data.actions)[:105]: print(R(a.name),list(a.frame_range),len(a.layers))
c=collections.Counter(tuple(i.size) for i in bpy.data.images); print(c.most_common(12))
print(collections.Counter(R(i.name).split('_')[0] for i in bpy.data.images), sum(i.packed_file.size for i in bpy.data.images if i.packed_file)/1e9,[i.name for i in bpy.data.images if not i.packed_file][:5])
def dump(nt,d=0):
    for n in nt.nodes:
        vals=[(R(s.name),[round(x,3) for x in s.default_value] if hasattr(s.default_value,'__len__') and not isinstance(s.default_value,str) else s.default_value) for s in n.inputs if hasattr(s,'default_value') and not s.is_linked]
        print(' '*d,n.bl_idname,R(n.name),getattr(n,'operation',''),getattr(n,'blend_type',''),getattr(getattr(n,'image',None),'name',''),getattr(n,'layer_name',getattr(n,'uv_map','')) , vals[:8])
    for l in nt.links: print(' '*d,R(l.from_node.name),'.',R(l.from_socket.name),'->',R(l.to_node.name),'.',R(l.to_socket.name))
sh=collections.defaultdict(list)
for m in bpy.data.materials:
    if m.node_tree: sh[tuple(sorted(n.bl_idname for n in m.node_tree.nodes))].append(m)
print(len(sh))
for k,v in sorted(sh.items(),key=lambda t:-len(t[1])):
    print('=====',len(v),[R(m.name) for m in v[:4]],v[0].blend_method,v[0].use_backface_culling); 
    if len(v)>5 or len(sh)<14: dump(v[0].node_tree)
for g in bpy.data.node_groups: print('GROUP',R(g.name),[R(m.name) for m in bpy.data.materials if m.node_tree and any(getattr(n,'node_tree',None)==g for n in m.node_tree.nodes)][:3]); dump(g,2)
