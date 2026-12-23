# how far each clip's points are from the maker's: python3 errs.py NAME...
import sys,re,numpy as np,json,clips
import json; BAD=json.load(open('an/broken.json'))
def per(name):
    n=name.replace(' ','_'); d=np.load(f'char/{n}.npz'); q=np.load(f'rig/{n}.npz'); A=np.load(f'an/clips/{n}.npz'); own=clips.choose([k for k in A.files if not k.startswith('loop:') and BAD[n][k]<.02])
    runs=[('stand',d['pose'])]+[(k,A[x]) for k,x in own.items()]; used=q['used']; W=d['W'][used].astype(float); W/=np.maximum(W.sum(1,keepdims=True),1e-9); J=d['J'][used]; mw=d['mw']; v=(mw[:3,:3]@d['v'][used].T).T+mw[:3,3]; vh=np.c_[v,np.ones(len(v))]; ir=np.linalg.inv(d['rest'])
    s=0; res=[]; main=J[np.arange(len(v)),W.argmax(1)]
    for k,P in runs:
        F=len(P); g=np.unique(np.linspace(0,F-1,7).astype(int)); S=P[g].astype(float)@ir; sc=np.cbrt(abs(np.linalg.det(S[...,:3,:3])))[:,main]
        true=sum(W[None,:,z,None]*np.einsum('fvij,vj->fvi',S[:,J[:,z]],vh)[...,:3] for z in range(4)); R,at=q['R'][s+g],q['at'][s+g]
        got=sum(q['W'][None,:,z,None]*(np.einsum('fvij,vj->fvi',R[:,q['J'][:,z]],q['V']-q['piv'][q['J'][:,z]])+at[:,q['J'][:,z]]) for z in range(4))
        e=np.linalg.norm(true-got,axis=-1); vis=sc>.6; res.append((k,round(float(e[vis].mean()),3) if vis.any() else -1,round(float(np.quantile(e[vis],.95)),3) if vis.any() else -1,round(float((~vis).mean()),2),round(float(np.median(sc)),2))); s+=F
    return res
if __name__=='__main__':
    for n in sys.argv[1:]: print(n); print('  ',*[r for r in per(n)])
