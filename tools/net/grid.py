"""What stands where in the private Varrock level, on a grid of 25 cm, for roads.py.

    python tools/net/grid.py CONTENT Content/world/gielinor.world.json GRID.npz

CONTENT is the unpacked level before baking (GLBs; private, never in git). Prints how far the ground lies from the
heights of the roads there are: some centimetres, or something is mirrored."""
import numpy as np,json,struct,glob,sys,re
from numba import njit
from multiprocessing import Pool
S=4;N=1280;OX,OZ=-141.,-100.; R=sys.argv[1].rstrip('/')+'/'
CT={5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'}
def load(n):
    b=open(f'{R}{n}/{n.split("/")[-1]}.glb','rb').read(); l=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+l]); B=b[20+l+8:]
    def acc(i):
        a=j['accessors'][i]; v=j['bufferViews'][a['bufferView']]; k={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}[a['type']]; o=v.get('byteOffset',0)+a.get('byteOffset',0); d=CT[a['componentType']]; st=v.get('byteStride',0); sz=np.dtype(d).itemsize*k
        if st and st!=sz: return np.stack([np.frombuffer(B,d,k,o+q*st) for q in range(a['count'])])
        return np.frombuffer(B,d,a['count']*k,o).reshape(-1,k)
    out={}
    for nd in j['nodes']:
        if 'mesh' not in nd: continue
        T=[acc(p['attributes']['POSITION'])[acc(p['indices']).ravel()].reshape(-1,3,3) for p in j['meshes'][nd['mesh']]['primitives']]
        out.setdefault(nd.get('name') or '',[]).extend(T)
    return {k:np.concatenate(v).astype('f8') for k,v in out.items()}
@njit(cache=True)
def height(T,z):
    for t in range(len(T)):
        x=(T[t,:,0]-OX)*S; y=(T[t,:,2]-OZ)*S; det=(x[1]-x[0])*(y[2]-y[0])-(x[2]-x[0])*(y[1]-y[0])
        if abs(det)<1e-9: continue
        for j in range(max(0,int(y.min())-1),min(N,int(y.max())+2)):
            for i in range(max(0,int(x.min())-1),min(N,int(x.max())+2)):
                b=((i+.5-x[0])*(y[2]-y[0])-(x[2]-x[0])*(j+.5-y[0]))/det; c=((x[1]-x[0])*(j+.5-y[0])-(i+.5-x[0])*(y[1]-y[0]))/det; a=1-b-c
                if a<-.01 or b<-.01 or c<-.01: continue
                q=a*T[t,0,1]+b*T[t,1,1]+c*T[t,2,1]
                if q>z[j,i]: z[j,i]=q
@njit(cache=True)
def hits(T,z,bl,lo,hi):
    for t in range(len(T)):
        a,b,c=T[t,0],T[t,1],T[t,2]
        if min(a[1],b[1],c[1])>40: continue
        e=max(np.abs(b-a).max(),np.abs(c-a).max(),np.abs(c-b).max()); n=int(e*S*1.5)+1
        for u in range(n+1):
            for v in range(n+1-u):
                p=a+(b-a)*(u/n)+(c-a)*(v/n); i=int((p[0]-OX)*S);j=int((p[2]-OZ)*S)
                if 0<=i<N and 0<=j<N and lo<p[1]-z[j,i]<hi: bl[j,i]+=1
if __name__=='__main__':
    L=json.load(open(R+'levels/gielinor/gielinor.level.json')); it=L['items']; at=lambda i:np.array(i['at']); by=lambda c:[i for i in it if i['model'].split('/')[1][0]==c]
    earth=np.full((N,N),-99.); 
    G=by('g')
    first=load(G[0]['model']); print({k:(v.reshape(-1,3).min(0).round(1),v.reshape(-1,3).max(0).round(1)) for k,v in first.items()},G[0]['at'])
    FL=np.array([1,1,-1.])
    for i in G:
        for k,v in load(i['model']).items():
            if 'earth' in k: height(v*FL+at(i),earth)
    w=json.load(open(sys.argv[2])); P=np.array([p for r in w['roads'] for p in r['via']]); h=earth[((P[:,2]-OZ)*S).astype(int),((P[:,0]-OX)*S).astype(int)]
    print('height against roads',np.nanpercentile(np.abs(h-P[:,1]),[50,90,99]),(earth<-90).mean())
    water=np.full((N,N),-99.)
    for i in by('w'):
        for v in load(i['model']).values(): height(v*FL+at(i),water)
    solid=np.zeros((N,N),'i4'); low=solid.copy(); roof=solid.copy(); leaf=solid.copy(); crowns=np.zeros((8,N,N),'i4')
    def over(v):                                # half a metre each from 1.25 m up, for where the eye can be
        for k in range(8): hits(v,earth,crowns[k],1.25+k*.5,1.75+k*.5)
    for i in by('s'):
        for v in load(i['model']).values(): v=v*FL+at(i); hits(v,earth,solid,.3,2.2); hits(v,earth,low,.12,.3); hits(v,earth,roof,2.2,9.); over(v)
    for i in by('t'):
        for v in load(i['model']).values(): v=v*FL+at(i); hits(v,earth,leaf,.2,1.6); over(v)
    np.savez(sys.argv[3],earth=earth,water=water,solid=solid,low=low,roof=roof,leaf=leaf,crowns=crowns>0)
    print([(x>0).mean() for x in(solid,low,roof,leaf)],(water>earth+.05).mean())
