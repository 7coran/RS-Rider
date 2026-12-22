import numpy as np
def load(n):
    r=np.fromfile(n+'.bin',dtype='<f4',offset=4).reshape(600,-1); i=np.fromfile(n+'.bin',dtype='<i4',offset=4).reshape(600,-1)
    p=r[:,1:].reshape(600,-1,5); w=i[:,1:].reshape(600,-1,5)[:,:,4]; return r[:,0],p[:,:,:3],w
L,o,wo=load('old'); L,n,wn=load('new')
def sp(p):
    v=np.linalg.norm((p[1:]-p[:-1])[:,:,[0,2]],axis=2)*60; bad=(p[1:,:,1]<-900)|(p[:-1,:,1]<-900); v[bad]=0; return v
so,sn=sp(o),sp(n); fly=(wo[1:]&2)>0
print('frames >26 m/s on foot: old',((so>26)&~fly).sum(),'new',((sn>26)&~fly).sum())
c=[]
for f in range(40,560):
    y=np.radians(L[f]); fw=np.array([np.sin(y),np.cos(y)])
    for e in np.where((so[f]>28)&(so[f]<120)&~fly[f])[0]:
        q=o[f,e,[0,2]]; d=np.linalg.norm(q)
        if 14<d<45 and q@fw>.93*d and sn[max(0,f-50):f+50,e].max()<24 and n[f,e,1]>-900 and np.linalg.norm(n[f,e]-o[f,e])<6: c.append((round(float(np.linalg.norm(o[f+8,e]-o[f-2,e])) if f<590 else 0,1),f,int(e),round(float(d))))
c.sort(reverse=True); seen=set()
for x in c:
    if x[2] in seen: continue
    seen.add(x[2]); print(x)
    if len(seen)>14: break
