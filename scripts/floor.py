import numpy as np,glob,json,sys
from block import height,N,S,OX,OY
from numba import njit
import conv
ms={m[0]:m[1] for m in json.load(open('meshes.json'))}; A=np.load('area.npz'); z=A['z'].copy()
# bridges and causeways: tile boxes x0,x1,y0,y1 where the deck is the floor
BR=[(3098,3112,3417,3424),(3148,3159,3360,3367),(3173,3180,3346,3357),(3127,3136,3513,3519),(3333,3352,3546,3553),(3364,3391,3606,3623)]
if len(sys.argv)>1: BR=eval(sys.argv[1])
box=np.zeros((N,N),bool)
for x0,x1,y0,y1 in BR: box[(y0-3328)*4:(y1-3328)*4,(x0-3072)*4:(x1-3072)*4]=True
@njit(cache=True)
def hits(P,z,bl):
    for t in range(P.shape[0]):
        a,b,c=P[t,0],P[t,1],P[t,2]; e=max(np.abs(b-a).max(),np.abs(c-a).max(),np.abs(c-b).max()); n=int(e*S*2)+1
        for u in range(n+1):
            for v in range(n+1-u):
                p=a+(b-a)*(u/n)+(c-a)*(v/n); i=int((p[0]-OX)*S);j=int((p[1]-OY)*S)
                if 0<=i<N and 0<=j<N and .35<p[2]-z[j,i]<2.2: bl[j,i]+=1
T=[]
for f in sorted(glob.glob('mesh/Varrock_*L0.npz')):
    d=np.load(f); m=ms[f[5:-4].replace('_L0',' L0').replace('Varrock_','Varrock ')]
    solid=np.array([not (conv.note(x).get('cut') and conv.note(x).get('green')) for x in m]); T.append(d['v'][d['lv'][d['tl'][solid[d['tm']]]]])
T=np.concatenate(T); up=np.full((N,N),-99.,'f4'); nz=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); flat=nz[:,2]>.8*np.linalg.norm(nz,axis=1)
Q=T[flat]; i=((Q[:,:,0].mean(1)-OX)*S).astype(int).clip(0,N-1); j=((Q[:,:,1].mean(1)-OY)*S).astype(int).clip(0,N-1); Q=Q[box[j,i]&(Q[:,:,2].max(1)<6)]
height(Q,up); fl=np.where(box&(up>z),up,z); bl=np.zeros((N,N),'i4'); hits(T,fl,bl); W=A['water']
np.savez('floor.npz',floor=fl,block=bl>0,wet=(W>fl+.05),box=box); print((bl>0).mean(),(W>fl+.05).mean())
for b in BR: s=fl[(b[2]-3328)*4+8:(b[3]-3328)*4-8:4,(b[0]-3072)*4::4]; print(b,np.round(np.median(s,0),1))
