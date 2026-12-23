# the maker's movement (top) beside ours (below): python3 cmp.py OUT.png NAME:clip@part ...
import sys,numpy as np,clips
from PIL import Image,ImageDraw
import json; BAD=json.load(open('an/broken.json'))
def pts(name,clip,part):
    n=name.replace(' ','_'); d=np.load(f'char/{n}.npz'); q=np.load(f'rig/{n}.npz'); A=np.load(f'an/clips/{n}.npz'); own=clips.choose([k for k in A.files if not k.startswith('loop:') and BAD[n][k]<.02])
    s=0
    for k,P in [('stand',d['pose'])]+[(k,A[x]) for k,x in own.items()]:
        if k==clip: break
        s+=len(P)
    f=int(part*(len(P)-1)); used=q['used']; W=d['W'][used].astype(float); W/=np.maximum(W.sum(1,keepdims=True),1e-9); J=d['J'][used]; mw=d['mw']; v=(mw[:3,:3]@d['v'][used].T).T+mw[:3,3]; vh=np.c_[v,np.ones(len(v))]
    S=P[f].astype(float)@np.linalg.inv(d['rest']); a=np.einsum('vk,vkij,vj->vi',W,S[J],vh)[:,:3]; R,at=q['R'][s+f],q['at'][s+f]
    b=sum(q['W'][:,z,None]*(np.einsum('vij,vj->vi',R[q['J'][:,z]],q['V']-q['piv'][q['J'][:,z]])+at[q['J'][:,z]]) for z in range(4))
    back=np.zeros(len(d['v']),int); back[used]=np.arange(len(used)); return a,b,back[d['lv'][d['tl']]],q['H']
def draw(v,t,H,c,size=300):
    y=np.radians(35); r=np.array([[np.cos(y),np.sin(y),0],[-np.sin(y),np.cos(y),0],[0,0,1]]); p=(v-c)@r.T; k=size/(max(H,1.2)*1.9); xy=np.c_[size/2+p[:,0]*k,size*.55-p[:,2]*k]; T=p[t]; n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); n/=np.linalg.norm(n,axis=1,keepdims=True)+1e-9
    im=Image.new('L',(size,size),255); D=ImageDraw.Draw(im); sh=(60+150*abs(n@np.array([.4,-.7,.6]))).clip(0,230).astype(int)
    for i in np.argsort(-T[:,:,1].mean(1)): D.polygon([tuple(xy[j]) for j in t[i]],fill=int(sh[i]))
    return im
L=sys.argv[2:]; o=Image.new('L',(300*len(L),600),255)
for i,x in enumerate(L):
    n,r=x.split(':'); c,p=r.split('@'); a,b,t,H=pts(n,c,float(p)); m=np.median(a,0); o.paste(draw(a,t,H,m),(300*i,0)); o.paste(draw(b,t,H,m),(300*i,300)); ImageDraw.Draw(o).text((300*i+5,5),x,fill=0)
o.save(sys.argv[1])
