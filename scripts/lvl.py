# ground + water + level file
import json,glob,re,os,numpy as np,sys
sys.path.insert(0,'/home/user/rsr'); from se import Model,Level; import conv; from conv import corners
O='content/gielinor'; ms={m[0]:m for m in json.load(open('meshes.json'))}; L=Level('gielinor',square=64)
for f in sorted(glob.glob('mesh/Ground_*.npz')):
    sq,lv=f[12:17],f[19]; a,b=map(int,sq.split('_')); ox,oy=(a-49)*64-77,(b-53)*64-36; d=dict(np.load(f)); q=corners(d,np.arange(len(d['tl'])))
    uv=np.stack([(q['at'][:,0]-ox)/64,(q['at'][:,1]-oy)/64],1); M=Model(); m=M.material('Ground',kind='ground',rough=.95,colour_map=f'gr/{sq}_L{lv}.png')
    # welded again without the old uv
    nm=f'g{sq}_{lv}'; M.place(M.mesh([dict(at=q['at']-[ox+32,oy+32,0],normal=q['normal'],uv=uv,tris=q['tris'],material=m)])); M.save(f'{O}/{nm}/{nm}.glb')
    L.item('gielinor/'+nm,at=(ox+32,0,oy+32),name=f'Ground {sq} {lv}',kind='ground')
for f in sorted(glob.glob('mesh/Water_*.npz')):
    sq=f[11:16]; a,b=map(int,sq.split('_')); ox,oy=(a-49)*64-77,(b-53)*64-36; d=dict(np.load(f)); q=corners(d,np.arange(len(d['tl'])))
    M=Model(); m=M.material('Water',kind='water',colour=(.05,.16,.22),rough=.08); nm=f'w{sq}'; M.place(M.mesh([dict(at=q['at']-[ox+32,oy+32,0],normal=q['normal'],uv=q['at'][:,:2],tris=q['tris'],material=m)])); M.save(f'{O}/{nm}/{nm}.glb')
    L.item('gielinor/'+nm,at=(ox+32,0,oy+32),name='Water '+sq,kind='water',solid=False)
for f in sorted(glob.glob(O+'/[st]*/item.json')):
    r=json.load(open(f)); L.item(r['model'],at=r['at'],solid=False,kind='scenery',name=r['model'][9:])
json.dump(L.data,open('level_base.json','w')); L.save('content/levels/gielinor/gielinor.level.json'); print(len(L.data['items']))
