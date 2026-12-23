# scenery of one square and floor -> GLBs in 16 m pieces: python3 conv.py 50_53 0
import sys,json,os,io,hashlib,numpy as np
from PIL import Image; from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
sys.path.insert(0,'/home/user/rsr'); from se import Model
from facing import facing
MATS=json.load(open('mats.json')); IM=json.load(open('images.json')); OUT='content/gielinor'
os.makedirs('pic',exist_ok=True)
def load(i): return Image.open('img/'+i)
def put(name,make):
    f=f'pic/{name}.png'
    if not os.path.exists(f):
        t=f'{f}.{os.getpid()}.png'; make().save(t); os.replace(t,f)
    return f
def first(m,k): return next((x[1] for x in m.get(k,[]) if x[0]=='img'),None)
def note(mid):
    m=MATS[mid]; c=first(m,'Base Color'); r=dict(name=m['name'],vc=any(x[0]=='col' for x in m.get('Base Color',[])),colour=c)
    if 'noprincipled' in m: r['kind']='water'; return r
    r['cut']=False
    if c:
        a=load(c).convert('RGBA'); A=np.asarray(a); al=A[...,3]; th=255*m.get('cut',.5) if m.get('cut') else 100
        r['cut']=bool((al<th).mean()>.002)
        s=A[al>=th][:,:3].astype(float).mean(0) if (al>=th).any() else np.zeros(3)
        r['green']=bool(s[1]>s[0]*.98 and s[1]>s[2]*1.1); r['cm']=put(c+('_c' if r['cut'] else '_o'),(lambda:bleed(a,max(th,1))) if r['cut'] else (lambda:a.convert('RGB')))
    s=first(m,'Roughness')
    if s:
        def mk():
            q=np.asarray(load(s).convert('RGB')).astype(float); o=np.empty_like(q); o[...,0]=255;o[...,1]=255*(.3+.7*q[...,1]/255);o[...,2]=q[...,2]; return Image.fromarray(o.round().astype('u1'))
        r['pm']=put(s+'_p',mk)
    n=first(m,'Normal')
    if n: r['nm']=put(n+'_n',lambda:load(n).convert('RGB'))
    g=first(m,'Emission Color')
    if g: r['gm']=put(g+'_g',lambda:load(g).convert('RGB'))
    return r
def bleed(a,th):
    """under the holes the colour of the nearest solid spot: from afar the soft rim would show pale"""
    from scipy.ndimage import distance_transform_edt as edt
    q=np.asarray(a).copy(); on=q[...,3]>=th
    if on.any(): i=edt(~on,return_distances=False,return_indices=True); q[...,:3]=q[tuple(i)][...,:3]
    return Image.fromarray(q)
NOTES={}
def material(M,mid,both=False):
    if mid not in NOTES: NOTES[mid]=note(mid)
    r=NOTES[mid]
    if r.get('kind')=='water': return M.material('Water',kind='water',colour=(.05,.16,.22),rough=.08)
    kw={}
    if r.get('gm'): kw=dict(glow=(1,1,1),glow_map=r['gm'],glow_power=GLOW)
    return M.material(r['name']+('_both' if both and not r['cut'] else ''),kind='foliage' if r['cut'] and r.get('green') else 'plain',rough=.85,colour_map=r.get('cm'),packed_map=r.get('pm'),normal_map=r.get('nm'),both_sides=r['cut'] or both,cut_out=r['cut'],**kw)
GLOW=2.0
def corners(d,sel):
    """triangles of sel -> welded corners"""
    tl=d['tl'][sel].ravel(); vi=d['lv'][tl]; uv=next((d[k] for k in d if k.startswith('uv_')),None)
    n=d['ln'][tl].astype('f4'); u=uv[tl] if uv is not None else np.zeros((len(tl),2),'f4')
    ck=next((k for k in d if k.startswith('c_Col')),None); c=None
    if ck: c=(d[ck][vi] if ck.endswith('POINT') else d[ck][tl])[:,:3].astype('f4')
    key=np.concatenate([vi[:,None],np.round(n*500).astype('i4'),np.round(u*8192).astype('i4')],1).astype('i4')
    _,f,b=np.unique(np.ascontiguousarray(key).view([('',key.dtype)]*6).ravel(),return_index=True,return_inverse=True)
    return dict(vi=vi[f],at=d['v'][vi[f]],normal=n[f],uv=u[f],col=c[f] if c is not None else None,tris=b.reshape(-1,3))
if __name__=='__main__':
    sq,lv=sys.argv[1],sys.argv[2]; n=f'Varrock {sq} L{lv}'; ms={m[0]:m for m in json.load(open('meshes.json'))}[n][1]
    d=dict(np.load('mesh/'+n.replace(' ','_')+'.npz')); a,b=map(int,sq.split('_')); ox,oy=(a-49)*64-77,(b-53)*64-36
    V=d['v']; tv=d['lv'][d['tl']]
    _,w=np.unique(np.ascontiguousarray(np.round(V*200).astype('i4')).view([('','i4')]*3).ravel(),return_inverse=True)
    t=w[tv]; N=w.max()+1; k=connected_components(coo_matrix((np.ones(len(t)*2),(np.r_[t[:,0],t[:,1]],np.r_[t[:,1],t[:,2]])),(N,N)),directed=False)[1][t[:,0]]
    # two gates are shut in the source and a road goes through: their doors are left out
    door={('50_54','0'):(31,35,73.6,74.1,5.8),('51_53','0'):(60.2,61.3,-1.1,3.6,5.9)}.get((sq,lv))
    if door:
        p=V[tv]; nm=np.array([MATS[x]['name'] for x in ms])[d['tm']]; g=np.isin(nm,['RS3_28150','RS3_40659','RS3_28391'])&(p[:,:,0]>door[0]).all(1)&(p[:,:,0]<door[1]).all(1)&(p[:,:,1]>door[2]).all(1)&(p[:,:,1]<door[3]).all(1)&(p[:,:,2]<door[4]).all(1)
        q=p[g].reshape(-1,3); print('gate doors left out',sq,g.sum(),q.min(0),q.max(0)); d['tl']=d['tl'][~g]; d['tm']=d['tm'][~g]; tv=tv[~g]; k=k[~g]
    SURE=facing(V,tv)[1]>.3    # mirrored copies are inside out in the source: what isn't clearly outward is drawn from both sides
    lo=np.full((k.max()+1,2),1e9);hi=-lo
    for q in range(3): np.minimum.at(lo,k,V[tv[:,q],:2]);np.maximum.at(hi,k,V[tv[:,q],:2])
    mid=(lo+hi)/2; cell=(np.clip((mid[:,0]-ox)//16,0,3)+4*np.clip((mid[:,1]-oy)//16,0,3)).astype(int)[k]
    for c in range(16):
        S=np.nonzero(cell==c)[0]
        if not len(S): continue
        cx,cy=ox+16*(c%4)+8,oy+16*(c//4)+8
        for mi in ms: material(Model(),mi)
        # leaves, grass and twigs are a model of their own: the engine thins them out with distance, while solid things get one simple shape
        for kind in 'st':
            M=Model(); parts=[]
            for mi,both in [(x,y) for x in np.unique(d['tm'][S]) for y in(False,True)]:
                if (kind=='t')!=bool(NOTES[ms[mi]].get('cut')): continue
                z=S[(d['tm'][S]==mi)&(SURE[S]!=both)]
                if not len(z): continue
                q=corners(d,z); m=material(M,ms[mi],both)
                parts.append(dict(at=q['at']-[cx,cy,0],normal=q['normal'],uv=q['uv'],tris=q['tris'],material=m,colour=q['col'] if NOTES[ms[mi]]['vc'] else None))
            if not parts: continue
            nm=f'{kind}{sq}_{c}_{lv}'; M.place(M.mesh(parts)); os.makedirs(f'{OUT}/{nm}',exist_ok=True); M.save(f'{OUT}/{nm}/{nm}.glb')
            json.dump(dict(model='gielinor/'+nm,at=[cx,0,cy],level=int(lv),tris=sum(len(p['tris']) for p in parts)),open(f'{OUT}/{nm}/item.json','w'))
    print(n,len(S),flush=True)
