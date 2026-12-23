# collision into the ground files, people and places into the level, and the ride's world file
import json,re,glob,numpy as np
exec(open('lvl.py').read().split("for f in sorted(glob.glob('mesh/Ground")[0])
F=np.load('floor.npz'); BL,FL=F['block'],F['floor']; L.data=json.load(open('level_base.json')); L.data['items']=[i for i in L.data['items']]
from scipy.ndimage import distance_transform_edt as edt
_g=np.ones(BL.shape,bool)     # open where a road runs
for x in json.load(open('routed.json'))['roads']:
    q=np.array(x['via'])
    if len(q)<2: continue
    for a,b in zip(q[:-1],q[1:]):
        for t in np.linspace(0,1,24): c=a+(b-a)*t; _g[int((c[2]+100)*4),int((c[0]+141)*4)]=False
BL=BL&(edt(_g)>4)
def boxes(m):
    m=m.copy(); out=[]
    for j in range(m.shape[0]):
        i=0
        while i<m.shape[1]:
            if not m[j,i]: i+=1; continue
            e=i
            while e<m.shape[1] and m[j,e]: e+=1
            k=j+1
            while k<m.shape[0] and m[k,i:e].all(): k+=1
            m[j:k,i:e]=False; out.append((i,j,e,k)); i=e
    return out
tot=0
for f in sorted(glob.glob('mesh/Ground_*L0.npz')):
    sq=f[12:17]; a,b=map(int,sq.split('_')); ox,oy=(a-49)*64-77,(b-53)*64-36; d=dict(np.load(f)); q=corners(d,np.arange(len(d['tl']))); at=q['at']-[ox+32,oy+32,0]
    uv=np.stack([(q['at'][:,0]-ox)/64,(q['at'][:,1]-oy)/64],1); M=Model(); m=M.material('Ground',kind='ground',rough=.95,colour_map=f'gr/{sq}_L0.png'); g=[dict(at=at,normal=q['normal'],uv=uv,tris=q['tris'],material=m)]
    M.place(M.mesh(g)); c=M.material('hit'); M.place(M.mesh([dict(at=at,normal=q['normal'],tris=q['tris'],material=c)]),name='COL_mesh_earth')
    J,I=(b-52)*256,(a-48)*256; P=[];T=[]
    for i,j,e,k in boxes(BL[J:J+256,I:I+256]):
        z=FL[J+j:J+k,I+i:I+e]; z=z[z>-90]; z0=float(z.min()) if z.size else 0; z1=(float(z.max()) if z.size else 2)+2.2; x0,x1,y0,y1=i/4-32,e/4-32,j/4-32,k/4-32; o=len(P)*8
        P.append([(x0,y0,z0),(x1,y0,z0),(x1,y1,z0),(x0,y1,z0),(x0,y0,z1),(x1,y0,z1),(x1,y1,z1),(x0,y1,z1)]); T+=[[o+v for v in t] for t in((0,1,5),(0,5,4),(1,2,6),(1,6,5),(2,3,7),(2,7,6),(3,0,4),(3,4,7),(4,5,6),(4,6,7))]
    tot+=len(P)
    if P: M.place(M.mesh([dict(at=np.array(P).reshape(-1,3),tris=T,material=c)]),name='COL_mesh_stone')
    M.save(f'{O}/g{sq}_0/g{sq}_0.glb')
print('boxes',tot)
C=json.load(open('chars.json')); slug=lambda n:'rs_'+re.sub(r'[^a-z0-9]+','_',n.lower()).strip('_')
for nm,rig,mw,act in C['place']:
    mw=np.array(mw); s=np.linalg.norm(mw[:3,0]); fw=mw[:3,:3]@[0,-1,0]; yaw=float(np.degrees(np.arctan2(fw[0],fw[1]))); who=re.match(r'NPC (.*?) \(',nm)[1]
    L.place(nm[4:],'person',at=(mw[0,3],mw[2,3],mw[1,3]),radius=.6,yaw=round(yaw,1),data=dict(who=who,model='creatures/'+slug(rig),size=round(float(s),4)))
r=json.load(open('routed.json')); net=json.load(open('net.json'))
for k,v in r['nodes'].items(): L.place(net['nodes'][k][2] if k in net['nodes'] else 'Fork','road',at=v,radius=5,data={'id':k})
L.save('content/levels/gielinor/gielinor.level.json')
near=lambda who:next((p for p in L.data['places'] if p.get('data',{}).get('who')==who),None)
def spot(i,kind,what,node,say,reach=12): return dict(id=i,kind=kind,what=what,node=node,reach=reach,say=say)
W=dict(name='gielinor',about='The real map. Metres, x east, z north, Varrock Square near 0,0. Made by the models thread from the ground itself: every road keeps clear of walls, trees and water.',nodes=r['nodes'],signs={k:net['nodes'][k][2] if k in net['nodes'] else 'Fork' for k in r['nodes']},
 roads=[{k:v for k,v in x.items() if k[0]!='_'} for x in r['roads']],
 spots=[spot('cook','talk','Cook','palace','Talk to the palace cook',14),spot('stove','job','cook','cooks','Cook',14),spot('bank_w','bank','','bank_west','Use the bank'),spot('bank_e','bank','','bank_east','Use the bank'),spot('rats','foe','rat','meadow','Fight a giant rat',30),spot('imps','foe','imp','rat_hill','Fight an imp',20),spot('muggers','foe','thug','alley','Fight a mugger'),spot('guards','foe','guard','south_gate','Fight a guard'),spot('wizards','foe','dark_wizard','stones','Fight a dark wizard'),spot('ore','job','mine','mine_east','Mine',22),spot('ore_w','job','mine','mine_west','Mine',15),spot('trees','job','chop','woods','Chop wood'),spot('anvil','job','smelt','smithy','Smith'),spot('altar','job','bury','church','Pray'),spot('stalls','job','steal','square','Steal',14),spot('contracts','contract','Bounty clerk','edgeville','Take a contract'),spot('toll','foe','gate1','ditch','Fight the Toll Collector',14),spot('barbarians','foe','barbarian','barbarians','Fight a barbarian',14),spot('unicorn','foe','unicorn','unicorn_meadow','Fight a unicorn',15),spot('bones','foe','skeleton','graveyard','Fight a skeleton',20),spot('bears','foe','bear','bears','Fight a grizzly bear',20),spot('black_unicorns','foe','black_unicorn','unicorns','Fight a black unicorn',20),spot('muggers_w','foe','thug','ruins','Fight a mugger',20),spot('ghosts','foe','ghost','lake','Fight a ghost',15),spot('giants','foe','hill_giant','giants','Fight a hill giant',20)],
 wild={'from':92.5,'step':2.3},start='square')
FOLK=dict(romeo='Romeo',benny='Benny',baraek='Baraek',roald='King Roald',reldo='Reldo',rovin='Captain Rovin',treznor='Treznor',lawrence='Father Lawrence',prysin='Sir Prysin',barter='Bob Barter',matt='Murky Matt',gertrude='Gertrude',gunthor='Gunthor the Brave',banker='Banker',apothecary='Apothecary',aubury='Aubury',thessalia='Thessalia',aris='Aris',horvik='Horvik',charlie='Charlie the Tramp',harlow='Dr Harlow',katrine='Katrine',mage='Mage of Zamorak',curator='Curator Haig Halen',
 clerk='Information clerk',tea='Tea seller',crier='Town crier',duck='Duck',dog='Stray dog',farmer='Master Farmer',zaff='Zaff',lowe='Lowe',jack='Hooknosed Jack',chef='Head chef',guildmaster='Guildmaster',chicken='Chicken',sawyer='Sawmill operator',barman='Bartender',woman='Woman',caleb='Caleb',sergeant='Sergeant-at-Arms',brugsen='Brugsen Bursen',knight='Black Knight',outlaw='Outlaw',cleaner='Cleaner',warrior='Warrior woman',zombie='Zombie',shilop='Shilop')
AS=dict(rovin='Rovin',roald='Roald',treznor='Treznor',lawrence='Lawrence',prysin='Prysin',barter='Barter',matt='Matt',gunthor='Gunthor',charlie='Charlie',harlow='Harlow',mage='Mage',curator='Curator',clerk='Clerk',tea='Tea',crier='Crier',dog='Dog',farmer='Farmer',jack='Jack',chef='Chef',sawyer='Sawyer',barman='Barman',sergeant='Sergeant',brugsen='Brugsen',knight='Knight',warrior='Warrior')
SAY=dict(banker='the banker',apothecary='the apothecary',mage='the Zamorak mage',curator='the curator',gunthor='Gunthor',clerk='the complaints clerk',man='the man by the fountain',tea='the tea seller',crier='the town crier',duck='the duck',dog='the dog',farmer='the farmer',chef='the head chef',guildmaster='the guildmaster',chicken='the champion',sawyer='the sawmill operator',barman='the barman',woman='the book club',sergeant='the sergeant',knight='the black knight',outlaw='the outlaws',cleaner='the cleaner',warrior='the palace warrior',zombie='the zombie')
W['spots']=[x for x in W['spots'] if x['node'] in W['nodes']]
pts=np.array([p for x in r['roads'] for p in x['via']]+list(r['nodes'].values()))
for i,who in FOLK.items():
    dist=lambda at: np.hypot(*(pts[:,[0,2]]-[at[0],at[2]]).T)
    d,k=min((float(dist(p['at']).min()),k) for k,p in enumerate(L.data['places']) if p.get('data',{}).get('who')==who); p=L.data['places'][k]; at=np.array(p['at']); q=pts[dist(at).argmin()]
    if d>9: v=at-q; at=q+v*min(1,3/np.linalg.norm(v)); at[1]=q[1]; print('nearer to the road:',who,round(d))      # nobody can be reached from further off
    p['data']['spot']=i
    W['spots'].append(dict(id=i,kind='talk',what=AS.get(i,who),at=[round(float(v),2) for v in at],reach=14,say='Talk to '+SAY.get(i,who)))
for i,what,node,dx,dz,say in(('man','Man','square',-4.5,-4,'the man by the fountain'),('colin','Colin','west_gate',-3,3,'Colin')):
    n=W['nodes'][node]; W['spots'].append(dict(id=i,kind='talk',what=what,at=[round(n[0]+dx,2),n[1],round(n[2]+dz,2)],reach=14,say='Talk to '+say))
L.save('content/levels/gielinor/gielinor.level.json')
json.dump(W,open('gielinor.world.json','w'),indent=1); print(len(W['roads']),len(L.data['places']))
