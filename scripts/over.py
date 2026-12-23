import json,numpy as np
r=json.load(open('/home/user/rsr/gielinor.world.json'));N=r['nodes'];D=[]
for x in r['roads']:
    p=np.array([N[x['from']]]+x['via']+[N[x['to']]])[:,[0,2]];s=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))];u=np.arange(0,s[-1],1);D.append((x['from'],x['to'],np.c_[np.interp(u,s,p[:,0]),np.interp(u,s,p[:,1])]))
for i in range(len(D)):
    for j in range(i):
        a,b=D[i][2],D[j][2];m=(np.linalg.norm(a[:,None]-b[None],axis=2).min(1)<1).sum()
        if m>6: print('side by side',D[i][:2],D[j][:2],m,'of',len(a),len(b))
g={}
for x in r['roads']:
    L=len(x['via']); l=sum(np.linalg.norm(np.subtract(a,b)) for a,b in zip([N[x['from']]]+x['via'],x['via']+[N[x['to']]]))
    for a,b in((x['from'],x['to']),(x['to'],x['from'])): g.setdefault(a,{})[b]=min(l,g.get(a,{}).get(b,1e9))
seen={'square'};q=['square']
while q:
    for k in g[q.pop()]: 
        if k not in seen: seen.add(k);q.append(k)
print('unreached',set(N)-seen,'loops',len(r['roads'])-len(N)+1,'nodes',len(N))
