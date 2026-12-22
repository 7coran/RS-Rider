import numpy as np, json
src=open('pick.py').read(); exec(src.split("L,o,wo=")[0]); L,o,wo=load('old'); _,n,wn=load('new')
exec("def sp(p):"+src.split("def sp(p):")[1].split("so,sn=")[0]); so,sn=sp(o),sp(n); fly=(wo[1:]&2)>0
B=json.load(open('new.bin.boxes')); B=np.array([b for b in B if b[3]<100])
def blocked(p):
    a=np.array([0,10.6,0.]); q=p+[0,1,0]
    for t in np.linspace(.05,.97,60):
        x=a+(q-a)*t; d=x-B[:,:3]; y=np.radians(B[:,7]); lx=d[:,0]*np.cos(y)-d[:,2]*np.sin(y); lz=d[:,0]*np.sin(y)+d[:,2]*np.cos(y)
        if ((abs(lx)<B[:,3]+.1)&(abs(d[:,1])<B[:,4])&(abs(lz)<B[:,5]+.1)).any(): return True
    return False
c=[]
for f in range(42,545):
    for e in np.where((so[f]>28)&(so[f]<150)&~fly[f])[0]:
        w=slice(f-40,f+50); 
        if o[w,e,1].min()<-900 or n[w,e,1].min()<-900: continue
        q=o[f,e]; d=np.linalg.norm(q[[0,2]])
        if not 12<d<50 or sn[w,e].max()>22: continue
        a=np.concatenate([o[w,e],n[w,e]]); ext=max(np.ptp(a[:,0]),np.ptp(a[:,2]))
        if ext>14 : continue
        c.append((float(np.linalg.norm(o[f+6,e]-o[f-1,e])),f,int(e),d,ext))
c.sort(reverse=True); seen=set(); k=0
for g,f,e,d,ext in c:
    if e in seen: continue
    if any(blocked(p[x,e].astype(float)) for p in (o,n) for x in range(f-40,f+50,10)): continue
    seen.add(e); w=slice(f-40,f+50); a=np.concatenate([o[w,e],n[w,e]]); m=(a.min(0)+a.max(0))/2; dd=np.linalg.norm(m-[0,10.6,0])
    z=dict(x=float(m[0]),y=float(m[1]+1),z=float(m[2]),fov=float(np.clip(np.degrees(2*np.arctan((ext*.5+1.6)/dd)),6,45)),e=e,**{'from':f-40}); print(k,round(g,1),f,e,round(d),round(ext,1),z['fov']); open(f'z{k}.json','w').write(json.dumps(z)); open(f'z{k}.f','w').write(f"{f-40} {f+50}"); k+=1
    if k==6: break
