const assert = require('node:assert/strict');
const fs = require('node:fs');
const tools = require('../tools/glossary-editor/glossary-editor.js');
let checks=0;
function check(value,message){assert.ok(value,message);checks++;}
function reject(fn){assert.throws(fn);checks++;}
const doc=tools.parse('\uFEFF# user note\r\n#@maxcharacters=700\nGroundZero\t中心区\n#~\traid\t战局\n');
check(doc.rows.length===2&&!doc.rows[1].enabled,'disabled rows preserved');
check(doc.maxcharacters===700&&doc.comments[0]==='# user note','comments/settings preserved');
check(tools.serialize(tools.parse(tools.serialize(doc)))===tools.serialize(doc),'stable roundtrip');
check(tools.preview(doc,'GroundZero raid',8000).includes('中心区')&&!tools.preview(doc,'raid',8000),'only active match');
doc.rows[1].enabled=true; check(tools.preview(doc,'raid',8000).includes('战局'),'reactivation');
check(!tools.preview(doc,'raider',8000),'boundaries');
check(!tools.preview(doc,'GroundZero',100),'job budget includes overhead');
doc.enabled=false; check(!tools.preview(doc,'raid',8000),'disabled glossary'); doc.enabled=true;
doc.maxentries=1;check(tools.preview(doc,'GroundZero raid',8000).includes('中心区')&&!tools.preview(doc,'GroundZero raid',8000).includes('战局'),'longest match first');
for(const text of ['#~\tbad','#~\t\t空','raid\t战局\nRAID\t重复','#@enabled=wat','#@maxcharacters=2001','#@maxentries=65','#@unknown=0','GroundZero 中心区','#'+'中'.repeat(100000)])reject(()=>tools.parse(text));
doc.rows=[]; check(tools.parse(tools.serialize(doc)).rows.length===0,'empty glossary kept');
doc.rows=[{source:'#hidden',target:'注释',enabled:true}];reject(()=>tools.serialize(doc));
doc.rows=[{source:'bad\tcell',target:'坏',enabled:false}];reject(()=>tools.serialize(doc));
doc.rows=Array.from({length:2001},(_,i)=>({source:'row'+i,target:'条目',enabled:false}));reject(()=>tools.serialize(doc));
const alias=tools.parse('Ground Zero\t中心区\nraid\t战局\nA+B\t原样');
check(tools.preview(alias,'GROUND_ZERO raid A+B',8000).includes('中心区'),'space alias');
check(tools.preview(alias,'A+B',8000).includes('原样'),'regex escaped');
check(!tools.preview(alias,'GroundZero',8000),'compact alias must be explicit');
const html=fs.readFileSync(require('node:path').join(__dirname,'../tools/glossary-editor/index.html'),'utf8');
check(html.includes("connect-src 'none'"),'network disabled by CSP');
console.log('PASS: '+checks+' offline glossary checks');
