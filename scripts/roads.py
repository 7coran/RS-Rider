import numpy as np,json,heapq
from PIL import Image,ImageDraw
from scipy.ndimage import distance_transform_edt as edt,gaussian_filter,median_filter
Image.MAX_IMAGE_PIXELS=None
Q=np.load('floor.npz'); fl,bl,wet,box=Q['floor'],Q['block'],Q['wet'],Q['box']; N=1280
hole=fl<-90; fill=fl.copy()
from scipy.ndimage import distance_transform_edt
ind=distance_transform_edt(hole,return_distances=False,return_indices=True); fill=fl[tuple(ind)]
gx=np.maximum(np.abs(np.diff(fill,axis=0,append=fill[-1:])),np.abs(np.diff(fill,axis=1,append=fill[:,-1:])))
bad=bl|wet|(gx>.45); clear=edt(~bad)/4
rgb=np.zeros((N,N,3),'f4')
for a in range(48,53):
    for b in range(52,57):
        if (a,b)==(52,52): continue
        g=np.asarray(Image.open(f'gr/{a}_{b}_L0.png').resize((256,256),Image.BOX)).astype('f4')[::-1]; rgb[(b-52)*256:(b-51)*256,(a-48)*256:(a-47)*256]=g
green=(rgb[...,1]>rgb[...,0]*1.12); lava=(rgb[...,0]>110)&(rgb[...,1]<40); bad|=lava; clear=edt(~bad)/4
CARVE=[('lum',3097,3421,3113,3421),('manor',3146,3364,3162,3364),('south',3177,3343,3177,3361),('edge',3124,3516,3139,3516),('north',3246,3497,3246,3508),('palace',3213,3435.5,3213,3442),('palace2',3213,3455,3213,3461),('n1',3247.3,3485.5,3247.3,3493.3),('n2',3245.9,3493.3,3247.3,3493.3),('n3',3245.9,3493.3,3245.9,3498),('east',3268,3429,3278,3429),('gap',3242.3,3519,3242.3,3526),('gap2',3211.5,3519,3211.5,3526),('fort',3287,3572,3287,3582)]
from scipy.ndimage import median_filter as mf
for n,x0,y0,x1,y1 in CARVE:
    k=np.arange(0,max(abs(x1-x0),abs(y1-y0)),.125); L=k[-1]; hs=[]
    pts=[(y0+(y1-y0)*t/L,x0+(x1-x0)*t/L) for t in k]; h=mf(np.array([fill[int((y-3328)*4),int((x-3072)*4)] for y,x in pts]),17,mode='nearest'); 
    # no steps: 1 in 4 at most
    for r in (range(1,len(h)),range(len(h)-2,-1,-1)):
        for i in r: q=h[i-1] if r.step>0 else h[i+1]; h[i]=max(h[i],q-.03)
    for (y,x),z in zip(pts,h):
        j,i=int((y-3328)*4),int((x-3072)*4)
        for o in range(-4,5):
            c=(j+o,i) if y0==y1 else (j,i+o); fill[c]=z; clear[c]=max(clear[c],1.5-abs(o)*.2)
shut=bad.copy()
for n,x0,y0,x1,y1 in CARVE:   # a carved way is open 1 m to each side
    shut[int((min(y0,y1)-3328)*4)-3:int((max(y0,y1)-3328)*4)+4,int((min(x0,x1)-3072)*4)-3:int((max(x0,x1)-3072)*4)+4]=False
cost=np.where(clear<.7,1e3 if False else np.inf,1+1.6*green+np.clip(2.6-clear,0,3)**2*1.5)
def cell(t): return int((t[1]-3328)*4+2),int((t[0]-3072)*4+2)
def snap(t,r=6):
    j,i=cell(t); w=r*4; J,I=np.mgrid[max(0,j-w):min(N,j+w),max(0,i-w):min(N,i+w)]; c=clear[J,I]; s=np.hypot(J-j,I-i)/4-1.2*np.minimum(c,2.5)+np.where(c<1.3,99,0); k=np.argmin(s); return J.ravel()[k],I.ravel()[k]
used=np.zeros((N,N),bool)      # where a road already runs the next one costs little, so that they share the way instead of running side by side
def path(a,b):
    D={a:0.};P={};h=[(0,a)];SHARE=.85; beside=edt(~used)<7 if used.any() else used
    while h:
        _,u=heapq.heappop(h)
        if u==b: break
        for dj in(-2,0,2):
            for di in(-2,0,2):
                if not(dj or di): continue
                v=(u[0]+dj,u[1]+di)
                if not(0<=v[0]<N and 0<=v[1]<N): continue
                c=cost[v]
                if c==np.inf: continue
                l=np.hypot(dj,di)/4; d=D[u]+l*(SHARE if used[v] and used[u] else (1.7 if beside[v] else 1)*c*(1+30*max(0,abs(flo[v]-flo[u])/l-.12)))
                if d<D.get(v,1e18): D[v]=d;P[v]=u;heapq.heappush(h,(d+SHARE*np.hypot(v[0]-b[0],v[1]-b[1])/4,v))
    else: return None
    r=[b]
    while r[-1]!=a: r.append(P[r[-1]])
    for c in r: used[c]=True
    return r[::-1]
flo=gaussian_filter(fill,3)
R=json.load(open('net.json')); nodes={k:tuple(int(x)//2*2 for x in y) for k,y in {k:snap(v[:2],v[3] if len(v)>3 else 6) for k,v in R['nodes'].items()}.items()}
def eng(p): j,i=p; return [round(float((i+.5)/4-141),2),round(float(flo[int(round(min(j,N-1))),int(round(min(i,N-1)))]),2),round(float((j+.5)/4-100),2)]
def room(P):
    """metres to the first obstacle left and right of every point of a road, at most 4; the least of the 2 m before and after it, so nothing between two points is missed"""
    P=np.array(P)[:,[0,2]]; a=np.gradient(P,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]+1e-9; got=[]
    for side in(1,-1):
        o=np.stack([-a[:,1],a[:,0]],1)*side; far=np.full(len(P),4.)
        for along in np.arange(-2,2.01,.25):
            for r in np.arange(4,-.01,-.125):
                q=P+a*along+o*r; j=np.clip((q[:,1]+100)*4,0,N-1).astype(int); i=np.clip((q[:,0]+141)*4,0,N-1).astype(int); far=np.where(shut[j,i],np.minimum(far,max(0,r-.125)),far)
        got.append([round(float(x),2) for x in far])
    return got
import sys; DEBUG="-d" in sys.argv; out=[]; fail=[]
# all ways together are one net of cells; it is cut into roads at the named places and wherever ways part
G={}
for a,b,*w in sorted(R['roads'],key=lambda r:np.hypot(*np.subtract(nodes[r[0]],nodes[r[1]]))):
    p=path(nodes[a],nodes[b])
    if p is None: fail.append((a,b)); continue
    if DEBUG: print(a,b,round(sum(np.hypot(*np.subtract(u,v)) for u,v in zip(p[:-1],p[1:]))/4))
    for u,v in zip(p[:-1],p[1:]): G.setdefault(u,set()).add(v); G.setdefault(v,set()).add(u)
name={v:k for k,v in nodes.items()}
def chains():
    got=[];seen=set()
    stop=lambda c:c in name or len(G[c])!=2
    for c in list(G):
        if not stop(c): continue
        for n in G[c]:
            if (c,n) in seen: continue
            q=[c,n]
            while not stop(q[-1]): q.append(next(x for x in G[q[-1]] if x!=q[-2]))
            seen|={(q[0],q[1]),(q[-1],q[-2])}; got.append(q)
    return got
length=lambda q:sum(np.hypot(*np.subtract(u,v)) for u,v in zip(q[:-1],q[1:]))/4
C=chains()
while True:        # two ways between the same places that hardly differ, stubs, and forks a few metres apart become one
    C.sort(key=length); done=True
    for i,q in enumerate(C):
        a,b=q[0],q[-1]
        if a==b or any({a,b}=={x[0],x[-1]} and length(q)<length(x)*1.35+4 and length(x)<25 for x in C[i+1:]):
            k=i if a==b else next(j for j in range(i+1,len(C)) if {a,b}=={C[j][0],C[j][-1]} and length(q)<length(C[j])*1.35+4 and length(C[j])<25)
            C.pop(k); done=False; break
        if length(q)<7 and not(a in name and b in name):
            if b in name: a,b=b,a; q=q[::-1]
            C.pop(i); C=[(q[:-1] if x[0]==b else [])+x+(q[-2::-1] if x[-1]==b else []) for x in C]; done=False; break
        n=[x for x in C if a in(x[0],x[-1])]
        if a not in name and len(n)==1: C.pop(i); done=False; break
        for e in(a,b):
            n=[x for x in C if e in(x[0],x[-1])]
            if e not in name and len(n)==2 and n[0] is not n[1]:
                x,y=n; x=x if x[-1]==e else x[::-1]; y=y if y[0]==e else y[::-1]; C=[z for z in C if z is not n[0] and z is not n[1]]+[x+y[1:]]; done=False; break
        if not done: break
    if done: break
for q in C:
    for e in(q[0],q[-1]):
        if e not in name: name[e]=f"fork{sum(k.startswith('fork') for k in nodes)+1}"; nodes[name[e]]=e
for q0 in C:
    a,b=name[q0[0]],name[q0[-1]]; p=np.array(q0,float)
    q=p.copy()
    for _ in range(30):
        m=q.copy(); m[1:-1]=(q[:-2]+2*q[1:-1]+q[2:])/4; c0=clear[tuple(q.round().astype(int).T)]; c1=clear[tuple(m.round().astype(int).T)]; k=(c1>=np.minimum(c0,1.6)); q[k]=m[k]
    s=np.r_[0,np.cumsum(np.linalg.norm(np.diff(q,axis=0),axis=1))/4]; n=max(1,int(round(s[-1]/4))); u=np.linspace(0,s[-1],n+1)[1:-1]; via=[eng((np.interp(x,s,q[:,0]),np.interp(x,s,q[:,1]))) for x in u]
    cl=clear[tuple(q.round().astype(int).T)]; wide=round(float(np.clip(2*np.quantile(cl,.1)-.8,1.2,7)),1)
    left,right=room([eng(nodes[a]),*via,eng(nodes[b])]) if via else ([1.,1.],[1.,1.])
    out.append({'from':a,'to':b,'wide':wide,'via':via,'left':left,'right':right,'_len':s[-1],'_min':float(cl.min())})
if DEBUG: json.dump([[name.get(q[0]),name.get(q[-1]),length(q)] for q in C],open("/tmp/ch.json","w"))
print('no way:',fail); print('total',round(sum(r['_len'] for r in out)),'m; narrow:',[(r['from'],r['to'],round(r['_min'],2),r['wide']) for r in out if r['_min']<1.2])
json.dump(dict(nodes={k:eng(v) for k,v in nodes.items()},roads=out),open('routed.json','w'))
im=Image.open('map.png').convert('RGB').resize((1600,1600)); d=ImageDraw.Draw(im); f=lambda e:((e[0]+141)*5,1600-(e[2]+100)*5)
for r in out: d.line([f(eng(nodes[r['from']]))]+[f(v) for v in r['via']]+[f(eng(nodes[r['to']]))],fill=(255,0,255),width=5)
for k,v in nodes.items(): x,y=f(eng(v)); d.ellipse([x-7,y-7,x+7,y+7],fill='cyan')
im.save('/tmp/roads.jpg')
