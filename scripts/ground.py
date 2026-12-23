# bakes the three-layer ground of one piece into one picture laid from above: python3 ground.py 50_53 0 4096
import numpy as np,json,sys,io
from PIL import Image; from numba import njit
Image.MAX_IMAGE_PIXELS=None
@njit(cache=True,fastmath=True)
def samp(im,u,v):
    h,w=im.shape[:2]; x=u*w-.5; y=(1-v)*h-.5
    x0=int(np.floor(x)); y0=int(np.floor(y)); fx=x-x0; fy=y-y0
    a=min(max(x0,0),w-1);b=min(max(x0+1,0),w-1);c=min(max(y0,0),h-1);d=min(max(y0+1,0),h-1)
    return (im[c,a]*(1-fx)+im[c,b]*fx)*(1-fy)+(im[d,a]*(1-fx)+im[d,b]*fx)*fy
@njit(cache=True,fastmath=True)
def bake(P,U0,U1,U2,C,W,S,im,out,z,ox,oy,ppm):
    H,Wd=z.shape
    for t in range(P.shape[0]):
        x=(P[t,:,0]-ox)*ppm; y=(P[t,:,1]-oy)*ppm
        det=(x[1]-x[0])*(y[2]-y[0])-(x[2]-x[0])*(y[1]-y[0])
        if abs(det)<1e-6: continue
        for j in range(max(0,int(y.min())-1),min(H,int(y.max())+2)):
            for i in range(max(0,int(x.min())-1),min(Wd,int(x.max())+2)):
                px=i+.5;py=j+.5
                b=((px-x[0])*(y[2]-y[0])-(x[2]-x[0])*(py-y[0]))/det
                c=((x[1]-x[0])*(py-y[0])-(px-x[0])*(y[1]-y[0]))/det
                a=1-b-c; e=-.02
                if a<e or b<e or c<e: continue
                zz=a*P[t,0,2]+b*P[t,1,2]+c*P[t,2,2]
                if zz<=z[j,i]: continue
                z[j,i]=zz
                col=a*C[t,0]+b*C[t,1]+c*C[t,2]; w=a*W[t,0]+b*W[t,1]+c*W[t,2]; s=a*S[t,0]+b*S[t,1]+c*S[t,2]
                r=np.zeros(3); 
                for k,U in enumerate((U0,U1,U2)):
                    if w[k]<=.0005: continue
                    u=a*U[t,0]+b*U[t,1]+c*U[t,2]; q=samp(im,u[0],u[1])
                    for m in range(3): r[m]+=q[m]*(1+(col[m]-1)*s[k])*w[k]
                f=min(1.,max(0.,w[0]+w[1]+w[2]))
                for m in range(3): out[j,i,m]=col[m]*(1-f)+r[m]*f
def lin(a): a=a/255.; return np.where(a<=.04045,a/12.92,((a+.055)/1.055)**2.4).astype('f4')
def srgb(a): a=np.clip(a,0,1); return (np.where(a<=.0031308,a*12.92,1.055*a**(1/2.4)-.055)*255+.5).astype('u1')
if __name__=='__main__':
    sq,lv,res=sys.argv[1],sys.argv[2],int(sys.argv[3]); n=f'Ground {sq} L{lv}'
    d=np.load('mesh/'+n.replace(' ','_')+'.npz'); mats=json.load(open('mats.json')); ms={m[0]:m for m in json.load(open('meshes.json'))}
    mt=mats[ms[n][1][0]]; img=[x[1] for x in mt['Base Color'] if x[0]=='img'][0]
    im=lin(np.asarray(Image.open('img/'+img).convert('RGB')))
    tl=d['tl'];lv_=d['lv'];P=d['v'][lv_[tl]].astype('f8')
    A=lambda k:(d[k+'_POINT'][lv_] if k+'_POINT' in d else d[k+'_CORNER'])[tl][...,:3].astype('f4')
    a,b=map(int,sq.split('_')); ox,oy=(a-49)*64-77,(b-53)*64-36
    if '-i' in sys.argv: print(d.files,im.shape,'uv span/m',[np.abs(np.diff(d['uv_'+k][tl][:,:2],axis=1)).max((0,1)) for k in('UV0','UV1','UV2')],'w',A('c_Weights').reshape(-1,3).mean(0),A('c_UsesColour').mean((0,1)))
    out=np.zeros((res,res,3),'f4');z=np.full((res,res),-1e9,'f4')
    bake(P,*[d['uv_'+k][tl] for k in('UV0','UV1','UV2')],A('c_Col'),A('c_Weights'),A('c_UsesColour'),im,out,z,ox,oy,res/64)
    o=srgb(out)[::-1]; Image.fromarray(o).save(f'gr/{sq}_L{lv}.png'); np.save(f'gr/{sq}_L{lv}_z.npy',z[::res//256,::res//256])
    print(n,(z>-1e8).mean())
