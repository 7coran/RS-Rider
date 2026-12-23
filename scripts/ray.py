import numpy as np,json,sys,glob
MS={m[0]:m[1] for m in json.load(open('meshes.json'))};M=json.load(open('mats.json'))
e=np.array([6.5,-4.6,4.475]);to=np.array([.69,3.53,4.86]);f=to-e;f/=np.linalg.norm(f);r=np.cross(f,[0,0,1]);r/=np.linalg.norm(r);u=np.cross(r,f);k=np.tan(np.radians(30))
D={}
for sq in('50_53','49_53','50_54','49_54'):
  for L in(0,1):
    D[sq,L]=d=np.load(f'mesh/Varrock_{sq}_L{L}.npz');D[sq,L]=(d['v'][d['lv'][d['tl']]].astype('f4'),d['tm'])
for px,py in[tuple(map(int,a.split(',')))for a in sys.argv[1:]]:
    d=f+r*(px-640)/360*k+u*(360-py)/360*k;H=[]
    for(sq,L),(p,tm) in D.items():
        a=p[:,0]-e;e1=p[:,1]-p[:,0];e2=p[:,2]-p[:,0];h=np.cross(d,e2);det=(e1*h).sum(1);det[det==0]=1e-20;U=(a*-h).sum(1)/-1/det*-1
        s=-a;U=(s*h).sum(1)/det;q=np.cross(s,e1);V=(q*d).sum(1)/det;T=(e2*q).sum(1)/det
        for i in np.nonzero((U>=0)&(V>=0)&(U+V<=1)&(T>.1))[0]:H.append((round(float(T[i]),2),'front' if det[i]>0 else 'BACK',sq,L,M[MS[f'Varrock {sq} L{L}'][tm[i]]]['name'],[round(float(x),1) for x in e+d*T[i]]))
    print(px,py);[print('  ',h) for h in sorted(H)[:7]]
