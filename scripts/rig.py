# RuneScape-like loose bones -> one tree of at most 52 bones that our engine plays: python3 rig.py "Guard" ; writes rig/NAME.npz
import numpy as np,json,sys,os
from scipy.spatial import cKDTree
def rigid(P,Q):
    a,b=P.mean(0),Q.mean(0); u,_,vt=np.linalg.svd((P-a).T@(Q-b)); d=np.sign(np.linalg.det(vt.T@u.T)); R=vt.T@np.diag([1,1,d])@u.T; return R,b-R@a
def make(name,MOST=52,pose=None,stand=None):
    d=dict(np.load('char/'+name.replace(' ','_')+'.npz')); d['pose']=d['pose'] if pose is None else pose; used=np.unique(d['lv'][d['tl']]); W,J=d['W'][used].astype(float),d['J'][used]; W/=np.maximum(W.sum(1,keepdims=True),1e-9)
    v=(d['mw'][:3,:3]@d['v'][used].T).T+d['mw'][:3,3]; F,B=d['pose'].shape[:2]
    S=d['pose'].astype(float)@np.linalg.inv(d['rest'])                       # frames x bones x 4 x 4, model to posed model
    sc=np.cbrt(np.abs(np.linalg.det(S[...,:3,:3]))); step=max(1,F//(60 if pose is None else 160)); fr=np.arange(0,F,step); few=fr if stand is None else np.arange(0,stand,max(1,stand//60))
    ref=int(few[np.argmax((sc[few]>.6).sum(1)*10+sc[few].clip(0,1).mean(1))]); S0=S[ref]
    vh=np.c_[v,np.ones(len(v))]; V=np.einsum('vk,vkij,vj->vi',W,S0[J],vh)[:,:3]
    # each bone from the reference on, turned and moved only
    T=S@np.linalg.inv(np.where((np.abs(np.linalg.det(S0[:,:3,:3]))<1e-6)[:,None,None],np.eye(4),S0))
    u,_,vt=np.linalg.svd(T[...,:3,:3]); R=u@vt; bad=np.linalg.det(R)<0; ok=(sc>.6)&~bad
    main=J[np.arange(len(v)),W.argmax(1)]; have=[b for b in range(B) if (main==b).any()]
    c={b:np.average(V[main==b],0,W[main==b].max(1)) for b in have}
    # keep the place of the bone's middle right even where the bone was stretched
    t=np.zeros((F,B,3)); 
    for b in have: t[:,b]=np.einsum('fij,j->fi',T[:,b,:3,:3],c[b])+T[:,b,:3,3]-np.einsum('fij,j->fi',R[:,b],c[b])
    H=V[:,2].max()-V[:,2].min(); grp={b:[b] for b in have}; pts={b:V[main==b] for b in have}
    def mv(b,P,f): return np.einsum('fij,pj->fpi',R[f,b],P)+t[f,b][:,None]
    def cost(a,b):                                                           # b joins a
        P=pts[b][::max(1,len(pts[b])//40)]; g=fr[ok[fr,a]&ok[fr,b]]
        if not len(g): return 1.
        e=np.sqrt(((mv(a,P,g)-mv(b,P,g))**2).sum(-1).max(1).mean()); return e
    def gap(a,b): return cKDTree(pts[a]).query(pts[b][::max(1,len(pts[b])//60)])[0].min()
    ext=lambda b:np.linalg.norm(np.ptp(pts[b],axis=0))
    near={}
    for i,a in enumerate(have):
        for b in have[i+1:]:
            g=gap(a,b)
            if g<.05*H: near[(a,b)]=near[(b,a)]=g
    C={}
    for (a,b) in near: 
        if ext(a)>=ext(b): C[(a,b)]=cost(a,b)+.012*(ext(b)/H/.12)**2
    while True:
        if not C: break
        (a,b),e=min(C.items(),key=lambda x:x[1])
        if len(grp)<=MOST and e>.006: break
        grp[a]+=grp.pop(b); pts[a]=np.r_[pts[a],pts.pop(b)]
        nb={y for (x,y) in near if x==b and y!=a}|{y for (x,y) in near if x==a and y!=b}
        near={k:g for k,g in near.items() if b not in k}; C={k:x for k,x in C.items() if a not in k and b not in k}
        for y in nb:
            near[(a,y)]=near[(y,a)]=0
            p,q=(a,y) if ext(a)>=ext(y) else (y,a); C[(p,q)]=cost(p,q)+.012*(ext(q)/H/.12)**2
    K=list(grp); n=len(K); of={b:i for i,b in enumerate(K)}; to=np.array([next((of[k] for k in K if b in grp[k]),-1) for b in range(B)])
    for b in range(B):
        if to[b]<0: to[b]=0
    PR=np.stack([R[:,k] for k in K],1); PT=np.stack([t[:,k] for k in K],1); OK=np.stack([ok[:,k] for k in K],1)
    mid=np.array([pts[k].mean(0) for k in K]); size=np.array([len(pts[k]) for k in K]); hi=V[:,2].min()
    tgt=np.array([0,np.median(V[:,1]),hi+.56*H]); big=np.array([ext(k) for k in K]); root=int(np.argmin(np.linalg.norm((mid-tgt),axis=1)+np.where(big<.12*H,1,0)))
    E=np.full((n,n),9.); PV=np.zeros((n,n,3)); tr=[cKDTree(pts[k]) for k in K]
    for i in range(n):
        for j in range(i+1,n):
            q=pts[K[j]]; dd,ii=tr[i].query(q); m=np.argsort(dd)[:max(3,len(q)//12)]; g0=dd[m[0]]; m=m[dd[m]<g0+.03*H]; cc=(q[m].mean(0)+pts[K[i]][ii[m]].mean(0))/2
            g=fr[OK[fr,i]&OK[fr,j]]; 
            if len(g)<2: E[i,j]=E[j,i]=3+g0; PV[i,j]=PV[j,i]=cc; continue
            A=(PR[g,i]-PR[g,j]); bb=PT[g,j]-PT[g,i]; lam=.02*len(g)
            p=np.linalg.solve(np.einsum('fki,fkj->ij',A,A)+lam*np.eye(3),np.einsum('fki,fk->i',A,bb)+lam*cc)
            r=np.sqrt(((np.einsum('fij,j->fi',A,p)-bb)**2).sum(1).mean()); x=r+.25*np.linalg.norm(p-cc)+.8*g0+.03*np.linalg.norm(p-cc)
            E[i,j]=E[j,i]=x; PV[i,j]=PV[j,i]=p
    order=[root]; par=[-1]; piv=[mid[root]]; left=set(range(n))-{root}
    while left:
        _,i,j=min((E[i,j]+.01*np.linalg.norm(mid[i]-mid[root])*0,i,j) for i in order for j in left); order.append(j); par.append(order.index(i)); piv.append(PV[i,j]); left.discard(j)
    order=np.array(order); piv=np.array(piv); inv=np.argsort(order); RR=PR[:,order]; OKK=OK[:,order]
    # hold on to the last seen turn where a thing was hidden
    for b in range(1,n):
        if OKK[:,b].all() or not OKK[:,b].any(): continue
        seen=np.nonzero(OKK[:,b])[0]; L=np.einsum('fji,fjk->fik',RR[:,par[b]],RR[:,b])
        for f in np.nonzero(~OKK[:,b])[0]: RR[f,b]=RR[f,par[b]]@L[seen[np.argmin(abs(seen-f))]]
    rt=np.einsum('fij,j->fi',PR[:,root],piv[0])+PT[:,root]; at=np.zeros((F,n,3)); at[:,0]=rt
    for b in range(1,n): at[:,b]=at[:,par[b]]+np.einsum('fij,j->fi',RR[:,par[b]],piv[b]-piv[par[b]])
    # joints that turn only can't follow parts that also slid: aim every bone at where its own points and the joints beyond it really went
    if pose is not None:
        PTo=PT[:,order]; PRo=RR; kids=[[j for j in range(n) if par[j]==b] for b in range(n)]; many=np.array([len(pts[K[o]]) for o in order],float); below=many.copy()
        for j in range(n-1,0,-1): below[par[j]]+=below[j]
        # where a bone was hidden its place is its parent's, so it has nothing to say there
        goal=lambda b,P: np.einsum('fij,pj->fpi',PRo[:,b],P)+PTo[:,b][:,None]
        new=np.zeros_like(RR); at2=np.zeros_like(at)
        at2[:,0]=at[:,0]
        for b in range(n):
            if b: at2[:,b]=at2[:,par[b]]+np.einsum('fij,j->fi',new[:,par[b]],piv[b]-piv[par[b]])
            P=pts[K[order[b]]]; P=P[::max(1,len(P)//60)]; w=np.full(len(P),many[b]/len(P)); X=P-piv[b]; Y=goal(b,P)-at2[:,b][:,None]
            M_=np.einsum('p,pi,fpj->fij',w,X,Y)*OKK[:,b][:,None,None]
            # its own turn counts too, so that small and round parts don't spin
            M_+=np.swapaxes(PRo[:,b],1,2)*(many[b]*(.03*H)**2)
            for j in kids[b]:
                g=.5*(goal(b,piv[j][None])[:,0]+goal(j,piv[j][None])[:,0])-at2[:,b]; M_+=(below[j]*np.einsum('i,fj->fij',piv[j]-piv[b],g))*(OKK[:,b]&OKK[:,j])[:,None,None]
            u,_,vt=np.linalg.svd(M_); D_=np.linalg.det(np.einsum('fji,fkj->fik',vt,u)); vt=vt.copy(); vt[:,2]*=np.sign(D_)[:,None]; new[:,b]=np.einsum('fji,fkj->fik',vt,u)
        RR,at=new,at2
    # new weights and how far off the result is from the original movement
    NW=np.zeros((len(v),n)); 
    for k in range(4): np.add.at(NW,(np.arange(len(v)),inv[to[J[:,k]]]),W[:,k])
    G=fr[::max(1,len(fr)//(12 if pose is None else 50))]; true=np.einsum('vk,fvkij,vj->fvi',W,S[G][:,J],vh)[...,:3]
    got=np.zeros_like(true)
    for b in range(n): got+=NW[None,:,b,None]*(np.einsum('fij,vj->fvi',RR[G,b],V-piv[b])+at[G,b][:,None])
    vis=(sc[G][:,main]>.6); err=np.linalg.norm(true-got,axis=-1)[vis]
    os.makedirs('rig',exist_ok=True); top=np.argsort(-NW,1)[:,:4]
    np.savez('rig/'+name.replace(' ','_')+'.npz',V=V,used=used,J=top,W=np.take_along_axis(NW,top,1),par=par,piv=piv,R=RR,at=at,H=H,S0=S0[:,:3,:3])
    return dict(name=name,bones=len(have),kept=n,err_mean=float(err.mean()),worst=int(G[np.argmax((np.linalg.norm(true-got,axis=-1)*vis).max(1))]),err_99=float(np.quantile(err,.99)),H=float(H),root=piv[0].round(2).tolist())
if __name__=='__main__':
    for x in sys.argv[1:]: print(make(x),flush=True)
