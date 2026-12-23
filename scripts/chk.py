import json,numpy as np
w=json.load(open('/home/user/rsr/gielinor.world.json')); deg={};N=w['nodes']
for r in w['roads']:
    p=np.array([N[r['from']]]+r['via']+[N[r['to']]]);v=np.diff(p[:,[0,2]],axis=0);l=np.linalg.norm(v,axis=1);u=v/l[:,None];t=np.degrees(np.arccos(np.clip((u[1:]*u[:-1]).sum(1),-1,1)));g=np.abs(np.diff(p[:,1]))/l
    for k in(r['from'],r['to']):deg[k]=deg.get(k,0)+1
    air=np.linalg.norm(p[0]-p[-1])
    if t.size and t.max()>70 or g.max()>.25 or l.sum()>1.9*air: print(r['from'],r['to'],round(l.sum()),'air',round(air),'turn',round(t.max()) if t.size else 0,'slope',round(g.max(),2))
print('dead ends',[k for k,v in deg.items() if v==1],len(w['spots']))
