# every clip of the maker's animated characters as plain arrays: python3 raw.py FILE.blend ; writes an/clips/RIG.npz (bone matrices by frame, in the bone order of char/RIG.npz)
import bpy,sys,json,re,os,numpy as np,time
from scipy.spatial.transform import Rotation as Q
T0=time.time(); bpy.ops.wm.open_mainfile(filepath=sys.argv[1],use_scripts=False,load_ui=False)
R='/home/user/rsr/'; os.makedirs(R+'an/clips',exist_ok=True)
by={}
for a in bpy.data.actions: n,c=a.name.split(' | '); by.setdefault(n,[]).append((c,a))
W=dict(location=(0,3),rotation_quaternion=(3,4),scale=(7,3)); tot=0
for c in json.load(open(R+'chars.json'))['chars']:
    m=re.match(r'(.*?)(?:\.(\d+))?$',c['rig']); o=bpy.data.objects.get(f'{m[1]} {int(m[2] or 0)+1}') or bpy.data.objects[m[1]]
    d=np.load(R+'char/'+c['rig'].replace(' ','_')+'.npz'); rest=np.array([np.array(b.matrix_local) for b in o.data.bones]); names=[b.name for b in o.data.bones]
    # the same bones in both files, found by where they rest and what they move
    me=bpy.data.objects[o.name+' mesh'].data; V=np.empty(len(me.vertices)*3,'f'); me.vertices.foreach_get('co',V); assert np.abs(V-d['v'].ravel()).max()<1e-3,c['rig']
    old=[re.sub(r'^\d+_','',b) for b in c['bones']]; a1,b1=set(old)-set(names),set(names)-set(old); assert len(a1)==len(b1)<2,(c['rig'],a1,b1)
    if a1: old=[b1.copy().pop() if x in a1 else x for x in old]
    to={n:i for i,n in enumerate(old)}
    e=max(np.abs(rest[i]-d['rest'][to[n]]).max() for i,n in enumerate(names)); assert e<1e-3,(c['rig'],e)
    out={}
    for cn,a in by[o.name]:
        s,t=a.frame_range; F=int(round(t-s))+1; g=np.arange(F)+s; P=np.zeros((F,len(old),10)); P[...,3]=1; P[...,7:]=1
        for l in a.layers:
            for st in l.strips:
                for b in st.channelbags:
                    for f in b.fcurves:
                        q=re.match(r'pose\.bones\["(.*?)"\]\.(\w+)$',f.data_path); n=len(f.keyframe_points); k=np.empty(n*2,'f'); f.keyframe_points.foreach_get('co',k); P[:,to[q[1]],W[q[2]][0]+f.array_index]=np.interp(g,k[::2],k[1::2])
        M=np.zeros((F,len(old),4,4)); M[...,3,3]=1; q=P[...,3:7]; r=Q.from_quat(q.reshape(-1,4)[:,[1,2,3,0]]).as_matrix().reshape(F,-1,3,3); M[...,:3,:3]=r*P[...,None,7:]; M[...,:3,3]=P[...,:3]
        out[cn]=(d['rest']@M).astype('f'); tot+=F
        if a.use_cyclic: out['loop:'+cn]=np.array(1)
    np.savez(R+'an/clips/'+c['rig'].replace(' ','_')+'.npz',**out)
print('ok',tot,time.time()-T0)
