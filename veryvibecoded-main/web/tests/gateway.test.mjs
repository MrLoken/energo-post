import {test,beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import ts from 'typescript';
const source=fs.readFileSync(new URL('../src/infrastructure/http/HttpEnergyGateway.ts',import.meta.url),'utf8');
const javascript=ts.transpileModule(source,{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.ES2022}}).outputText;
const {HttpEnergyGateway}=await import('data:text/javascript;base64,'+Buffer.from(javascript).toString('base64'));
let storage;
beforeEach(()=>{storage=new Map();globalThis.sessionStorage={getItem:k=>storage.get(k)??null,setItem:(k,v)=>storage.set(k,v),removeItem:k=>storage.delete(k)};});
const session=(suffix='first')=>({accessToken:'private-jwt-'+suffix,csrfToken:'csrf-'+suffix,expiresAt:'2099-01-01T00:00:00Z',user:{id:'user',displayName:'Test',email:'test@example.invalid'}});
const json=(value,status=200)=>new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}});
test('login keeps the JWT in memory and stores only CSRF for refresh after reload',async()=>{
 const calls=[];const gateway=new HttpEnergyGateway(async(url,init)=>{calls.push({url,init});return json(session());});
 await gateway.login('test@example.invalid','not-a-real-password');
 assert.equal(calls[0].url,'/api/v1/auth/login');assert.equal(calls[0].init.credentials,'same-origin');
 assert.equal(storage.get('energo-csrf'),'csrf-first');assert.equal([...storage.values()].some(v=>v.includes('private-jwt')),false);
});
test('401 refresh retries one command with the same idempotency key and correct month boundaries',async()=>{
 const commands=[];let refreshes=0;
 const gateway=new HttpEnergyGateway(async(url,init)=>{
  if(url.endsWith('/login'))return json(session());
  if(url.endsWith('/refresh')){refreshes++;return json(session('rotated'));}
  commands.push(init);return commands.length===1?json({code:'sessionExpired'},401):json({id:'job',state:'queued'},202);
 });
 await gateway.login('test@example.invalid','not-a-real-password');
 await gateway.execute('recalculate',{month:'2026-10',branchId:''});
 assert.equal(refreshes,1);assert.equal(commands.length,2);
 assert.equal(commands[0].headers['Idempotency-Key'],commands[1].headers['Idempotency-Key']);
 assert.equal(commands[1].headers.Authorization,'Bearer private-jwt-rotated');
 const body=JSON.parse(commands[1].body);
 assert.equal(body.period.from,'2026-09-30T21:00:00.000Z');assert.equal(body.period.to,'2026-10-31T21:00:00.000Z');
});
test('unsupported atomic CSV import never falls back to partially posting rows',async()=>{
 let requests=0;const gateway=new HttpEnergyGateway(async()=>{requests++;return json({});});
 await assert.rejects(()=>gateway.execute('readings',{rows:[{value:'100'},{value:'200'}]}),/импорт/);
 assert.equal(requests,0);
});
test('load follows the contract occupancy route and preserves published server totals',async()=>{
 const paths=[];
 const gateway=new HttpEnergyGateway(async(url)=>{
  const path=new URL(url,'http://localhost').pathname;paths.push(path);
  if(path.endsWith('/login'))return json(session());
  if(path.endsWith('/me'))return json({user:session().user,grants:[]});
  if(path==='/api/v1/jobs')return json({items:[{id:'job',state:'succeeded',createdAt:'2026-11-01T00:00:00Z'}],nextCursor:null});
  if(path==='/api/v1/jobs/job/result')return json({kind:'calculation',value:{rows:[{branchId:'branch',resourceId:'resource',period:{from:'2026-09-30T21:00:00Z',to:'2026-10-31T21:00:00Z'},consumption:{value:'12.5',quality:{coverage:'1',missingReasons:[]}},cost:{value:'75.25',quality:{coverage:'1',missingReasons:[]}},perVisitor:{value:'0.5',quality:{coverage:'1',missingReasons:[]}}}]}});
  const allowed=['branches','regions','resources','units','catalogs','installations','metering-points','readings','work-orders','tariffs','occupancy'];
  assert.ok(allowed.some(p=>path==='/api/v1/'+p),'Unexpected API route '+path);
  return json({items:[],nextCursor:null});
 });
 await gateway.login('test@example.invalid','not-a-real-password');const state=await gateway.load();
 assert.ok(paths.includes('/api/v1/occupancy'));assert.equal(state.monthly['2026-10'][0].cost,75.25);assert.equal(state.monthly['2026-10'][0].volume,12.5);
});
