import numpy as np
from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
def facing(V,tv,cut=None):
    """per triangle: 1 faces outward, -1 the piece is inside out (mirrored copies), 0 can't tell. Pieces are joined only over edges both sides agree on."""
    _,w=np.unique(np.ascontiguousarray(np.round(V*200).astype('i4')).view([('','i4')]*3).ravel(),return_inverse=True); t=w[tv].astype('i8'); N=int(w.max())+1; m=len(t)
    a=t[:,[0,1,2]].T.ravel(); b=t[:,[1,2,0]].T.ravel(); tri=np.tile(np.arange(m),3); f=a*N+b; r=b*N+a
    o=np.argsort(f,kind='stable'); fs=f[o]; i=np.searchsorted(fs,r); i[i==len(fs)]=0; hit=fs[i]==r
    k=connected_components(coo_matrix((np.ones(hit.sum(),'i1'),(tri[hit],tri[o][i[hit]])),(m,m)),directed=False)[1]
    p=V[tv].astype('f8'); n=np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0])/2; ar=np.linalg.norm(n,axis=1); c=p.mean(1); K=k.max()+1
    A=np.bincount(k,ar,K)+1e-12; mid=np.stack([np.bincount(k,ar*c[:,q],K)/A for q in range(3)],1)
    d=c-mid[k]; s=np.bincount(k,(d*n).sum(1),K)/(np.bincount(k,ar*np.linalg.norm(d,axis=1),K)+1e-12)
    return np.where(s>.12,1,np.where(s<-.12,-1,0))[k],s[k],ar
if __name__=='__main__':
    import time
    for sq in('50_53','50_55','49_53'):
        t=time.time();d=np.load(f'mesh/Varrock_{sq}_L0.npz');v=d['v'];tv=d['lv'][d['tl']];g,s,ar=facing(v,tv)
        print(sq,[(x,round(float((g==x).mean()),3),round(float(ar[g==x].sum()/ar.sum()),3)) for x in(1,-1,0)],round(time.time()-t,1))
        if sq=='50_53':
            c=v[tv].mean(1)
            for q in([-1.4,10.7,4.9],[5,10.8,4.1],[-4.3,10.5,4.3],[-.8,10.7,3]):
                i=np.argsort(((c-q)**2).sum(1))[:6];print(q,g[i],s[i].round(2))
