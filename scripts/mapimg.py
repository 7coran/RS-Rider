import numpy as np,json,glob,re
from PIL import Image,ImageDraw,ImageFont
Image.MAX_IMAGE_PIXELS=None
K=8; im=Image.new('RGB',(320*K,320*K),(60,0,60))
for a in range(48,53):
    for b in range(52,57):
        if (a,b)==(52,52): continue
        g=Image.open(f'gr/{a}_{b}_L0.png').resize((64*K,64*K),Image.BOX); im.paste(g,((a-48)*64*K,(56-b)*64*K))
A=np.load('area.npz'); 
def up(x): return np.repeat(np.repeat(x[::-1],2,0),2,1)
px=np.asarray(im).astype('f4')*1.5; bl=up(A['bl']>0); t=up(A['top']); w=up(A['water']>A['z'])
px[w]=px[w]*.4+np.array([40,110,190])*.6
sh=np.clip(t/10,0,1)[...,None]; px=np.where(bl[...,None],px*.35+np.array([255,215,150])*(.25+.6*sh),px)
im=Image.fromarray(np.clip(px,0,255).astype('u1')); d=ImageDraw.Draw(im); F=ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf',17)
for g in range(0,320,32):
    d.line([(g*K,0),(g*K,320*K)],fill=(255,255,255,)if g%64==0 else (150,150,150)); d.line([(0,(320-g)*K),(320*K,(320-g)*K)],fill=(255,255,255)if g%64==0 else (150,150,150))
    d.text((g*K+3,2),str(3072+g),fill='yellow',font=F); d.text((2,(320-g)*K-20),str(3328+g),fill='yellow',font=F)
seen=set()
for r in json.load(open('inv.json')):
    m=re.match(r'NPC (.*?) \(',r['name'])
    if r['type']!='ARMATURE' or not m: continue
    x=(r['loc'][0]+3212.5-3072)*K;y=(320-(r['loc'][1]+3427.5-3328))*K; d.ellipse([x-5,y-5,x+5,y+5],fill='red'); k=(m[1],int(x/160),int(y/160))
    if k in seen: continue
    seen.add(k); d.text((x+6,y-9),m[1],fill='white',font=F,stroke_width=2,stroke_fill='black')
im.save('map.png'); 
for i in range(2):
    for j in range(2): im.crop((i*1280,j*1280,i*1280+1280,j*1280+1280)).save(f'/tmp/m{j}{i}.jpg',quality=88)
