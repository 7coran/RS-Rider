const {chromium}=require('playwright'),fs=require('fs'),http=require('http'),path=require('path');
(async()=>{const [name,from,to,step]=[process.argv[2],+process.argv[3],+process.argv[4],+process.argv[5]], z=process.argv[6]?JSON.parse(process.argv[6]):null, out='/tmp/film/fr_'+name+(process.argv[7]||'');
const srv=http.createServer((q,s)=>{const f=path.join('/tmp/film',q.url.split('?')[0]);if(!fs.existsSync(f)){s.writeHead(404);return s.end()}s.writeHead(200,{'content-type':f.endsWith('.js')?'text/javascript':f.endsWith('.html')?'text/html':'application/octet-stream'});fs.createReadStream(f).pipe(s)}).listen(0);
const b=await chromium.launch({args:['--use-gl=angle','--use-angle=swiftshader','--enable-unsafe-swiftshader']});const p=await b.newPage({viewport:{width:960,height:1080}});p.on('console',m=>console.log(m.text()));p.on('pageerror',m=>console.log('ERR',m.message));
await p.addInitScript(`window.NAME='${name}'`);await p.goto(`http://localhost:${srv.address().port}/page.html`);await p.waitForFunction('window.ready',null,{timeout:60000});
const n=await p.evaluate('frames_');fs.mkdirSync(out,{recursive:true});const t=Date.now();let k=0;
for(let f=from;f<Math.min(to,n);f+=step){const d=await p.evaluate(([f,z])=>shot(f,z),[f,z]);fs.writeFileSync(`${out}/${String(f).padStart(4,'0')}.jpg`,Buffer.from(d.split(',')[1],'base64'));k++}
console.log(name,'frames',n,'ms each',(Date.now()-t)/k);await b.close();srv.close()})()
