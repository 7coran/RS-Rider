# finds clips that tear the body apart in the maker's own file: share of edges far longer than when standing ; writes an/broken.json
import numpy as np,json
from multiprocessing import Pool
def one(n):
    n=n.replace(' ','_'); d=np.load(f'char/{n}.npz'); A=np.load(f'an/clips/{n}.npz'); W=d['W'].astype(float); W/=np.maximum(W.sum(1,keepdims=True),1e-9); J=d['J']; vh=np.c_[d['v']@d['mw'][:3,:3].T+d['mw'][:3,3],np.ones(len(W))]; ir=np.linalg.inv(d['rest'])
    t=d['lv'][d['tl']]; E=np.unique(np.sort(np.r_[t[:,:2],t[:,1:],t[:,[0,2]]],1),axis=0)
    def L(P): S=P.astype(float)@ir; x=sum(W[:,z,None]*np.einsum('vij,vj->vi',S[J[:,z]],vh)[:,:3] for z in range(4)); return np.linalg.norm(x[E[:,0]]-x[E[:,1]],axis=1),np.ptp(x,axis=0)
    st=d['pose']; l0=np.max([L(st[f])[0] for f in np.linspace(0,len(st)-1,5).astype(int)],0); H=L(st[0])[1][2]; r={}
    for k in A.files:
        if k.startswith('loop:'): continue
        P=A[k]; r[k]=max(float((l>2*l0+.06*H).mean()) for l in (L(P[f])[0] for f in np.linspace(0,len(P)-1,6).astype(int)))
    return n,r
if __name__=='__main__':
    I=json.load(open('chars.json'))
    with Pool(4) as p: R=dict(p.map(one,[c['rig'] for c in I['chars']]))
    json.dump(R,open('an/broken.json','w')); x=np.array([v for r in R.values() for v in r.values()]); print(len(x),np.histogram(x,[0,.001,.005,.01,.02,.04,.08,.2,1]))
    for n,r in R.items():
        b=[k for k,v in r.items() if v>.02]; m=[(k,round(v,3)) for k,v in r.items() if .004<v<=.02]
        if b or m: print(n,len(b),'of',len(r),'|',*[k for k in r if k not in b and not k.startswith(('EMOTE'))][:14] if b else '','| mild',m[:4])
