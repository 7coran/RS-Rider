import sys,json,re,os,numpy as np
sys.path.insert(0,'/home/user/rsr'); import conv,rig; from conv import *; from se import Model
from multiprocessing import Pool
I=json.load(open('chars.json')); G=float(sys.argv[1])
def slug(n): return 'rs_'+re.sub(r'[^a-z0-9]+','_',n.lower()).strip('_')
def one(c):
    r=rig.make(c['rig']); n=c['rig'].replace(' ','_'); d=dict(np.load(f'char/{n}.npz')); q=np.load(f'rig/{n}.npz'); s=slug(c['rig'])
    back=np.zeros(len(d['v']),int); back[q['used']]=np.arange(len(q['used'])); M=Model(); parts=[]
    # normals turn with the reference pose
    S=None
    for mi in np.unique(d['tm']):
        sel=np.nonzero(d['tm']==mi)[0]; k=corners(d,sel); mid=c['mats'][mi]; m=material(M,mid); v=back[k['vi']]; at=q['V'][v]
        T=k['tris']; f=np.cross(at[T[:,1]]-at[T[:,0]],at[T[:,2]]-at[T[:,0]]); 
        old=d['v'][k['vi']]; g=np.cross(old[T[:,1]]-old[T[:,0]],old[T[:,2]]-old[T[:,0]])
        # each corner's normal: turned by the turn between its old and new triangle's frame (its strongest bone's)
        parts.append((k,m,v,at,mid))
    rest=np.linalg.inv(d['rest']); 
    F=len(d['pose']); Smat=d['pose'].astype(float)@rest; sc=np.cbrt(np.abs(np.linalg.det(Smat[...,:3,:3]))); step=max(1,F//60); fr=np.arange(0,F,step)
    ref=int(fr[np.argmax((sc[fr]>.6).sum(1)*10+sc[fr].clip(0,1).mean(1))]); S0=Smat[ref][:,:3,:3]
    W=d['W']/np.maximum(d['W'].sum(1,keepdims=True),1e-9); out=[]
    for k,m,v,at,mid in parts:
        nn=np.einsum('vk,vkij,vj->vi',W[k['vi']],S0[d['J'][k['vi']]],k['normal']); note=NOTES[mid]
        col=k['col'] if note['vc'] else None
        if note['name'].startswith('NPC_colour') and col is not None: col=np.clip(col,0,1)**G
        out.append(dict(at=at,normal=nn,uv=k['uv'],tris=k['tris'],material=m,colour=col,joints=q['J'][v],weights=q['W'][v]))
    n_=len(q['par']); names=[f'b{i:02d}' for i in range(n_)]; mats=np.tile(np.eye(4),(n_,1,1)); mats[:,:3,3]=q['piv']
    M.skeleton([(names[i],None if q['par'][i]<0 else names[q['par'][i]],mats[i]) for i in range(n_)])
    # 24 a second to 30
    t=np.arange(int((F-1)*30/24)+1)*24/30; a=np.floor(t).astype(int).clip(0,F-1); b=np.minimum(a+1,F-1); w=(t-a)[:,None,None]
    R=q['R'][a]*(1-w[...,None])+q['R'][b]*w[...,None]; u,_,vt=np.linalg.svd(R); R=u@vt
    X=np.zeros((len(t),n_,4,4)); X[...,3,3]=1; X[...,:3,:3]=R; A=q['at'][a]*(1-w)+q['at'][b]*w; X[:,0,:3,3]=A[:,0]
    for j in range(1,n_): p=q['par'][j]; X[:,j,:3,3]=X[:,p,:3,3]+np.einsum('fij,j->fi',X[:,p,:3,:3],q['piv'][j]-q['piv'][p])
    M.clip('stand',30,X,loop=True); M.place(M.mesh(out),name=s); M.save(f'content/creatures/{s}/{s}.glb')
    r['model']='creatures/'+s; r['clip_s']=round((F-1)/24,2); return r
if __name__=='__main__':
    with Pool(3) as p: R=p.map(one,I['chars'],chunksize=4)
    json.dump(R,open('people.json','w')); R.sort(key=lambda r:-r['err_99'])
    print(len(R)); [print(r) for r in R[:8]]
