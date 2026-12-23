import bpy,json,sys,re
which=sys.argv[1]
bpy.ops.wm.open_mainfile(filepath='vw.blend',use_scripts=False,load_ui=False)
inv={v:k for k,v in json.load(open('/tmp/names.json')).items()}
R=lambda n:inv.get(n,n)
s=bpy.context.scene; s.render.engine='CYCLES'; c=s.cycles; c.device='CPU'; c.samples=12; c.use_denoising=True; c.max_bounces=2
s.render.image_settings.file_format='JPEG'; s.render.resolution_percentage=100
keep={'sq':['49_53','50_53','50_54','49_54'],'wild':['50_55','50_54'],}.get(which)
if which.startswith('t'): keep=[which[1:]]
for o in list(bpy.data.objects):
    n=R(o.name); m=re.search(r'(\d\d)_(\d\d)',n)
    if o.type in('CAMERA','LIGHT'): continue
    if m and not n.startswith('Horizon'): ok=m[1]+'_'+m[2] in keep
    elif n.startswith('NPC') and not which.startswith('t'): ok=True
    else: ok=False
    if not ok: bpy.data.objects.remove(o)
bpy.data.orphans_purge(do_recursive=True)
if which.startswith('t'):
    a,b=map(int,which[1:].split('_')); cd=bpy.data.cameras.new('t'); cd.type='ORTHO'; cd.ortho_scale=64; cd.clip_end=900
    o=bpy.data.objects.new('t',cd); s.collection.objects.link(o); o.location=((a-49)*64-77+32,(b-53)*64-36+32,300); s.camera=o
    s.render.resolution_x=s.render.resolution_y=400; c.samples=6
else:
    k={'sq':'Cam 2 - Varrock Square','wild':'Cam 5 - Wilderness border'}[which]; s.camera=[o for o in bpy.data.objects if R(o.name)==k][0]
    s.render.resolution_x,s.render.resolution_y=1280,720
s.render.filepath='/home/user/rsr/orig_'+which+'.jpg'; bpy.ops.render.render(write_still=True)
