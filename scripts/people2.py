import sys,json,re,os,numpy as np
sys.path.insert(0,'/home/user/rsr'); import conv,rig,clips; from conv import *; from se import Model
from multiprocessing import Pool
I=json.load(open('chars.json')); G=float(sys.argv[1]); BAD=json.load(open('an/broken.json'))
def slug(n): return 'rs_'+re.sub(r'[^a-z0-9]+','_',n.lower()).strip('_')
def one(c):
    n=c['rig'].replace(' ','_'); d=dict(np.load(f'char/{n}.npz')); A=np.load(f'an/clips/{n}.npz'); own=clips.choose([k for k in A.files if not k.startswith('loop:') and BAD[n][k]<.02])
    # standing as it was, then every clip after it: one set of joints that suits them all
    runs=[('stand','(as placed)',d['pose'])]+[(k,x,A[x]) for k,x in own.items()]; ends=np.cumsum([len(x[2]) for x in runs]); d['pose']=np.concatenate([x[2] for x in runs]); r=rig.make(c['rig'],pose=d['pose'],stand=ends[0])
    q=np.load(f'rig/{n}.npz'); s=slug(c['rig'])
    back=np.zeros(len(d['v']),int); back[q['used']]=np.arange(len(q['used'])); M=Model(); parts=[]
    # normals turn with the reference pose
    S=None
    for mi in np.unique(d['tm']):
        sel=np.nonzero(d['tm']==mi)[0]; k=corners(d,sel); mid=c['mats'][mi]; m=material(M,mid); v=back[k['vi']]; at=q['V'][v]
        T=k['tris']; f=np.cross(at[T[:,1]]-at[T[:,0]],at[T[:,2]]-at[T[:,0]]); 
        old=d['v'][k['vi']]; g=np.cross(old[T[:,1]]-old[T[:,0]],old[T[:,2]]-old[T[:,0]])
        # each corner's normal: turned by the turn between its old and new triangle's frame (its strongest bone's)
        parts.append((k,m,v,at,mid))
    S0=q['S0']
    W=d['W']/np.maximum(d['W'].sum(1,keepdims=True),1e-9); out=[]
    for k,m,v,at,mid in parts:
        nn=np.einsum('vk,vkij,vj->vi',W[k['vi']],S0[d['J'][k['vi']]],k['normal']); note=NOTES[mid]
        col=k['col'] if note['vc'] else None
        if note['name'].startswith('NPC_colour') and col is not None: col=np.clip(col,0,1)**G
        out.append(dict(at=at,normal=nn,uv=k['uv'],tris=k['tris'],material=m,colour=col,joints=q['J'][v],weights=q['W'][v]))
    n_=len(q['par']); names=[f'b{i:02d}' for i in range(n_)]; mats=np.tile(np.eye(4),(n_,1,1)); mats[:,:3,3]=q['piv']
    M.skeleton([(names[i],None if q['par'][i]<0 else names[q['par'][i]],mats[i]) for i in range(n_)])
    qR,qa,made=q['R'],q['at'],[]
    low=q['V'][:,2].min(); foot=low+.06*q['H']; vis=np.arange(len(q['V']))
    for (k,src,_),e in zip(runs,ends):
        s0=e-len(_); F=len(_); R0,A0=qR[s0:e],qa[s0:e,0].copy(); loop=k in clips.LOOPS or ('loop:'+src in A.files and k in clips.LOOPS); metres=0.
        t=np.arange(max(1,int(round((F-1)*30/24)))+1)*24/30; t=np.minimum(t,F-1); a=np.floor(t).astype(int).clip(0,F-1); b=np.minimum(a+1,F-1); w=(t-a)[:,None,None]
        R=R0[a]*(1-w[...,None])+R0[b]*w[...,None]; u,_s,vt=np.linalg.svd(R); u[...,:,2]*=np.sign(np.linalg.det(u@vt))[...,None]; R=u@vt
        Z=A0[a]*(1-w[:,0])+A0[b]*w[:,0]; cut=1.
        if loop and len(t)>8:
            # a loop ends as it began: stop where the maker's clip comes round by itself, and lead the last frames there
            far=np.abs(R-R[0]).mean((1,2,3))+np.abs(Z-Z[0]).mean(1)/q['H']; stp=np.median(np.abs(R[1:]-R[:-1]).mean((1,2,3)))
            if far[-1]>1.5*stp:
                h=int(len(t)*.45); g=h+int(np.argmin(far[h:]))
                if far[g]<.6*far[-1]: cut=g/(len(t)-1); R,Z,t=R[:g+1],Z[:g+1],t[:g+1]; far=far[:g+1]
            if far[-1]>.2*stp:
                m_=max(4,min(10,len(t)//4)); y=np.linspace(0,1,m_+1)[1:]; y=y*y*(3-2*y); u,_s,vt=np.linalg.svd(R[-m_:]*(1-y)[:,None,None,None]+R[0]*y[:,None,None,None]); u[...,:,2]*=np.sign(np.linalg.det(u@vt))[...,None]; R[-m_:]=u@vt; Z[-m_:]=Z[-m_:]*(1-y)[:,None]+Z[0]*y[:,None]
        X=np.zeros((len(t),n_,4,4)); X[...,3,3]=1; X[...,:3,:3]=R; X[:,0,:3,3]=Z
        for j in range(1,n_): p=q['par'][j]; X[:,j,:3,3]=X[:,p,:3,3]+np.einsum('fij,j->fi',X[:,p,:3,:3],q['piv'][j]-q['piv'][p])
        if k in('walk','run','fight_walk','fight_run'):
            f=np.arange(0,F); at=np.zeros((F,n_,3)); at[:,0]=qa[s0:e,0]
            for j in range(1,n_): p=q['par'][j]; at[:,j]=at[:,p]+np.einsum('fij,j->fi',R0[:,p],q['piv'][j]-q['piv'][p])
            P=np.zeros((F,len(q['V']),3))
            for z in range(4): P+=q['W'][None,:,z,None]*(np.einsum('fvij,vj->fvi',R0[:,q['J'][:,z]],q['V']-q['piv'][q['J'][:,z]])+at[:,q['J'][:,z]])
            fl=np.quantile(P[...,2],.002); on=(P[:-1,:,2]<fl+.035*q['H'])&(P[1:,:,2]<fl+.035*q['H']); v_=(P[1:]-P[:-1])[...,:2]
            sp=[np.median(np.linalg.norm(v_[g][on[g]],axis=1)) for g in range(F-1) if on[g].sum()>3]
            metres=float(np.median(sp)*(F-1)) if len(sp)>3 else 0.
            drift=np.linalg.norm(qa[s0+F-1,0,:2]-qa[s0,0,:2])
            pace=metres/((F-1)/24)
            made_pace=dict(walk=.8,run=2.2,fight_walk=.8,fight_run=2.2)[k]*q['H']/1.6
            if pace<.35*made_pace: metres=made_pace*(F-1)/24
        metres*=cut; gap=float(np.abs(X[0]-X[-1]).max()); ex={} if not metres else dict(metres=round(metres,3))
        made.append((k,src,round((len(X)-1)/30,2),round(metres,2),round(metres/max((len(X)-1)/30,.01),2),round(gap,2),loop))
        M.clip(k,30,X,loop=loop,**ex)
    r['clips']=made; 
    # the moving people's shader takes a glow for the whole surface, and the imp's is one eye: it goes
    for m in M.g['materials']:
        for k in('emissiveTexture','emissiveFactor'): m.pop(k,None)
        m.get('extensions',{}).pop('KHR_materials_emissive_strength',None)
        if not m.get('extensions',1): m.pop('extensions')
    M.place(M.mesh(out),name=s); M.save(f'content/creatures/{s}/{s}.glb')
    r['model']='creatures/'+s; return r
if __name__=='__main__':
    with Pool(3) as p: R=p.map(one,[c for c in I['chars'] if len(sys.argv)<3 or c['rig'] in sys.argv[2].split(',')],chunksize=2)
    json.dump(R,open('people2.json' if len(sys.argv)<3 else 'people_try.json','w')); R.sort(key=lambda r:-r['err_99'])
    print(len(R)); [print(r) for r in R[:8]]
