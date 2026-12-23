import numpy as np
from PIL import Image
# straight look along north through a gate: how far till something solid, per height
def look(name,x0,x1,y0,y1,z0,z1,n=110):
    a,b=int(x0//64),int(y0//64); T=[]
    for L in(0,1):
        try:d=np.load(f'mesh/Varrock_{a}_{b}_L{L}.npz')
        except: continue
        T.append(d['v'][d['lv'][d['tl']]])
    p=np.concatenate(T); x0-=3212.5+.5-.5;x1-=3212.5;Y0=y0-3427.5;Y1=y1-3427.5   # engine metres
    k=(p[:,:,0].max(1)>x0)&(p[:,:,0].min(1)<x1)&(p[:,:,1].max(1)>Y0)&(p[:,:,1].min(1)<Y1)&(p[:,:,2].max(1)>z0)&(p[:,:,2].min(1)<z1);p=p[k];print(name,len(p))
    W=n;H=int(n*(z1-z0)/(x1-x0));best=np.full((H,W),9e9);sx=(x1-x0)/W
    for t in p:
        q=np.c_[(t[:,0]-x0)/sx,(z1-t[:,2])/sx];lo=np.maximum(np.floor(q.min(0)),0).astype(int);hi=np.minimum(np.ceil(q.max(0)),[W-1,H-1]).astype(int)
        if (hi<lo).any():continue
        X,Y=np.meshgrid(np.arange(lo[0],hi[0]+1)+.5,np.arange(lo[1],hi[1]+1)+.5);D=(q[1,0]-q[0,0])*(q[2,1]-q[0,1])-(q[2,0]-q[0,0])*(q[1,1]-q[0,1])
        if abs(D)<1e-9:continue
        u=((X-q[0,0])*(q[2,1]-q[0,1])-(q[2,0]-q[0,0])*(Y-q[0,1]))/D;v=((q[1,0]-q[0,0])*(Y-q[0,1])-(X-q[0,0])*(q[1,1]-q[0,1]))/D;ok=(u>=0)&(v>=0)&(u+v<=1)
        y=t[0,1]+u*(t[1,1]-t[0,1])+v*(t[2,1]-t[0,1]);ok&=(y>Y0)&(y<Y1);S=best[lo[1]:hi[1]+1,lo[0]:hi[0]+1];S[ok]=np.minimum(S[ok],y[ok])
    g=np.where(best>1e9,255,np.clip((best-Y0)/(Y1-Y0)*200,0,200)).astype('u1');return Image.fromarray(g).resize((480,480*H//W),0)
P=[look('palace outer',3208,3218,3434,3444,1,7),look('palace inner',3208,3218,3452,3462,1,8),look('fort north',3281,3294,3572,3582,3,12),look('north gate',3241,3251,3499,3508,1,9)]
c=Image.new('L',(1920,420));[c.paste(i,(480*k,0)) for k,i in enumerate(P)];c.save('/tmp/gates.png')
