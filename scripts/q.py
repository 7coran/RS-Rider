import bpy,json
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
for m in bpy.data.materials:
    if m.node_tree and inv[m.name].startswith(('NPC_colour','RS3_colour')): print(inv[m.name],[(n.bl_idname,[(s.default_value if not hasattr(s.default_value,'__len__') else list(s.default_value)) for s in n.inputs if hasattr(s,'default_value')]) for n in m.node_tree.nodes if n.bl_idname in('ShaderNodeGamma','ShaderNodeMath')])
for g in bpy.data.node_groups: print(inv[g.name],[n.outputs[0].default_value for n in g.nodes if n.bl_idname=='ShaderNodeValue'])
s=[o for o in bpy.data.objects if o.type=='LIGHT'][0]; print('sun',s.data.energy,list(s.data.color),list(s.rotation_euler),s.data.angle); v=bpy.context.scene.view_settings; print(v.exposure,v.view_transform,v.look)
print([(n.bl_idname,getattr(n,'sun_elevation',None),getattr(n,'sun_rotation',None),[getattr(x,'default_value',None) if not hasattr(getattr(x,'default_value',None),'__len__') else 0 for x in n.inputs]) for n in bpy.context.scene.world.node_tree.nodes])
