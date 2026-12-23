# what stands in a rider's way: every 0.25 m, is there scenery between 0.35 and 2.2 m over the ground?
import numpy as np,glob,json
from numba import njit
S=4; N=320*S; OX,OY=-141.,-100.
@njit(cache=True)
def height(P,z):
    for t in range(P.shape[0]):
        x=(P[t,:,0]-OX)*S;y=(P[t,:,1]-OY)*S
        det=(x[1]-x[0])*(y[2]-y[0])-(x[2]-x[0])*(y[1]-y[0])
        if abs(det)<1e-6: continue
        for j in range(max(0,int(y.min())),min(N,int(y.max())+2)):
            for i in range(max(0,int(x.min())),min(N,int(x.max())+2)):
                px=i+.5;py=j+.5
                b=((px-x[0])*(y[2]-y[0])-(x[2]-x[0])*(py-y[0]))/det; c=((x[1]-x[0])*(py-y[0])-(px-x[0])*(y[1]-y[0]))/det; a=1-b-c
                if min(a,b,c)<-.001: continue
                zz=a*P[t,0,2]+b*P[t,1,2]+c*P[t,2,2]
                if zz>z[j,i]: z[j,i]=zz
@njit(cache=True)
def hits(P,z,bl,top):
    for t in range(P.shape[0]):
        a,b,c=P[t,0],P[t,1],P[t,2]
        e=max(np.abs(b-a).max(),np.abs(c-a).max(),np.abs(c-b).max()); n=int(e*S*2)+1
        for u in range(n+1):
            for v in range(n+1-u):
                p=a+(b-a)*(u/n)+(c-a)*(v/n)
                i=int((p[0]-OX)*S);j=int((p[1]-OY)*S)
                if 0<=i<N and 0<=j<N:
                    h=p[2]-z[j,i]
                    if .35<h<2.2: bl[j,i]+=1
                    if h>top[j,i]: top[j,i]=h
z=np.full((N,N),-99.,'f4');bl=np.zeros((N,N),'i4');top=np.zeros((N,N),'f4')
for f in glob.glob('mesh/Ground_*L0.npz'):
    d=np.load(f);height(d['v'][d['lv'][d['tl']]],z)
for f in glob.glob('mesh/Water_*.npz'):
    d=np.load(f); w=np.full((N,N),-99.,'f4');height(d['v'][d['lv'][d['tl']]],w); np.save('/tmp/w_'+f[5:]+'.npy',w)
W=np.max([np.load(f) for f in glob.glob('/tmp/w_*.npy')],0)
for f in glob.glob('mesh/Varrock_*L0.npz'):
    d=np.load(f);hits(d['v'][d['lv'][d['tl']]],z,bl,top)
np.savez('area.npz',z=z,bl=bl,top=top,water=W)
print((z<-90).mean(),(bl>0).mean(),(W>z).mean(), z[z>-90].min(),z.max())
