// ghost and goblin chase rules, without a browser. Expect only "ok".
const fs=require('fs'),K=__dirname+'/../';global.location={search:''};
const src=[['../../general/layer/','core.js'],['','link.js'],['','rides.js'],['','ghost.js']].map(a=>fs.readFileSync(K+a.join(''),'utf8')).join('\n')+fs.readFileSync(K+'chase.js','utf8').split('class RaceOverlay')[0];
eval(src+';Object.assign(globalThis,{RouteRide,RIDES,Ghost,Chase,Race,TrailPos,trailAt})');const ok=(n,c,v='')=>console.log(c?'ok  ':'FAIL',n,v);
const ride=(ghosts,watts,{chase=0,source='trainer',scale=1,push=1.3,rnd}={})=>{const r=new RouteRide(),rt=RIDES['osrs.world'].routes[0];r.mass=85;r.pace=1/scale;r.setTrail(rt);const t=r.trail,R=new Race(r,{scale,ghost:1,chase},ghosts);if(rnd)R.chase.random=rnd;r.x=t.X[0];r.z=t.Z[0];r.heading=Math.atan2(t.X[1]-t.X[0],-(t.Z[1]-t.Z[0]));r.on={i:0,dir:1};const s={name:rt.name,source};R.start(s,0);let prog=0,off=0,ev=[],gaps=[];
for(let i=0;i<60*2000&&prog<t.n-4;i++){r.watts=typeof watts==='function'?watts(r.time):watts;if(R.chase.on)r.watts*=push;r.step(1/60);if(r.on&&r.on.dir>0&&r.on.i>=prog&&r.on.i-prog<40)prog=r.on.i;const e=R.update(1/60,prog,r.speed<.15&&!r.watts);if(e)ev.push([e,Math.round(r.time)]);off=Math.max(off,Math.abs(R.pos.i-r.on?.i||0));if(R.ghost)gaps.push(R.ghost.gap(R.pos.i,r.time))}
return{time:r.time,res:R.finish(r.time),ev,off,gaps,s,R,t}};
const G={};let a=ride(G,160);ok('first ride becomes the best',a.res.first&&Object.keys(G).length===1,a.time.toFixed(1)+' s');ok('place on the trail agrees with the route place',a.off<4,a.off.toFixed(1));
let b=ride(G,160);const m=Math.max(...b.gaps.map(Math.abs));ok('same ride again stays level with the ghost',m<.6&&Math.abs(b.res.by)<.2,'largest gap '+m.toFixed(2)+' s');
let c=ride(G,140);ok('easier ride: behind, best kept',c.res.by>1&&c.gaps.at(-1)>1&&Math.abs(c.gaps.at(-1)-c.res.by)<.7&&Math.abs(Object.values(G)[0].total-a.time)<.1,c.res.by.toFixed(1)+' s, shown '+c.gaps.at(-1).toFixed(1));
let d=ride(G,200);ok('harder ride: ahead, best replaced',d.res.by<-1&&d.gaps.at(-1)<-1&&Object.values(G)[0].total<a.time,d.res.by.toFixed(1)+' s');
ride(G,300,{source:'test'});ok('test rides never touch the real best',Math.abs(G[Ghost.key(a.s.name,1,'trainer')].total-d.time)<.1&&Object.keys(G).length===2);ride(G,200,{scale:4});ok('each map scale has its own best',Object.keys(G).length===3);
const g=new Ghost(Object.values(G)[0]);let back=0;for(let s=0;s<g.best.total;s+=.5)back=Math.max(back,Math.abs(g.when(g.where(s))-s));ok('ghost place and time agree',back<.11,back.toFixed(3));
ok('damaged saves are dropped',Object.keys(Ghost.check({a:{n:5,total:3,t:[0,2,1]},b:null,c:{n:5,total:3,t:[0,1]},d:{n:9,total:'x',t:[0]}})).join()==='c'&&Object.keys(Ghost.check(null)).length===0);
for(const w of[90,160,300]){const e=ride({},w,{chase:1,push:1.25});ok('chase caught at a quarter more, usual '+w+' W',e.ev[0]?.[0]==='start'&&e.ev[1]?.[0]==='caught',JSON.stringify(e.ev))}
let e=ride({},160,{chase:1,push:1});ok('no extra effort: it gets away',e.ev[1]?.[0]==='away'&&e.s.caught===0&&e.s.met===1,JSON.stringify(e.ev));
e=ride({},160,{chase:1,scale:4,rnd:()=>0});ok('long ride: more than one chase, 3 minutes apart',e.ev.filter(q=>q[0]==='start').length>1&&e.ev.every((q,i)=>q[0]!=='start'||!i||q[1]-e.ev[i-1][1]>=170),JSON.stringify(e.ev));
const C=new Chase();const S={watts:150,idle:false,off:0,left:500};for(let i=0;i<2400;i++)C.update(1/60,S);let on=C.on,z;for(let i=0;i<900;i++)z=C.update(1/60,{...S,watts:0,idle:true})||z;ok('stopping ends a chase, and none starts while stopped',on&&z==='away'&&!C.on);
