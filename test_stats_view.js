// Run with node test_stats_view.js. Exercise the public snapshot hook and one OBS frame.
const assert = require('assert/strict'), vm = require('vm'), fs = require('fs');
const source = fs.readFileSync(require.resolve('./view.js'), 'utf8');
function draw(stats, snapshot={}, width=s=>s.length*6, drive, mode={}, view='kps') {
  const ops = { fills: [], strokes: [] }, noop = () => {};
  let group; ops.groups=[]; ops.transforms=[]; ops.rects=[];
  const ctx = {rect:noop,clip:noop,strokeRect:noop,set fillStyle(color){this.color=color; group=[];ops.groups.push(group);},beginPath:noop, arcTo:noop, closePath:noop, moveTo:noop, lineTo:noop, fill:noop, stroke:noop, fillRect(...bounds){ops.rects.push(bounds);}, createLinearGradient:()=>({addColorStop:noop}), setTransform:noop, clearRect:noop, save:noop, restore:noop, scale:noop,
    translate(x,y){ ops.origin=x;ops.transforms.push([x,y]); }, measureText(s){return {width:width(s)};},
    fillText(s,x){ops.fills.push([s,x,this.color]);group.push([s,x,this.color]);},strokeText(s){ops.strokes.push(s);} };
  const canvas = () => ({style:{}, getContext:()=>ctx});
  const el = {keys:canvas(), stats:canvas(), stage:{style:{},setAttribute:noop}}; Object.defineProperty(ops,'el',{value:el});let frame;
  const win = {addEventListener:noop}; const config = {defaultMode:'4k',modes:{'4k':{visible:true,keys:['D'],...mode}},stats};
  class Request {open(){} send(){this.readyState=4;this.status=200;this.responseText=JSON.stringify(config);this.onreadystatechange();}}
  let now=100;
  vm.runInNewContext(source,{console,document:{getElementById:id=>el[id]},location:{protocol:'file:',search:'?view='+view},window:win,
    performance:{now:()=>now},XMLHttpRequest:Request,requestAnimationFrame:fn=>{frame=fn;}});
  win.__KPSOverlay.onSnapshot({mode:'4k',epoch:1,kps:7,peak:10,total:'90071992547409937',session:42,avg:2,now:100,...snapshot}); frame(100);
  ops.size=[el.stats.width,el.stats.height];
  if (drive) drive((ms,snap)=>{now=ms;if(snap)win.__KPSOverlay.onSnapshot(snap);frame(ms);},ops);
  return ops;
}
const rows = op => op.groups.map(g=>[g.map(r=>r[0]).join(""),g[0][1],g[0][2]]);
assert.deepEqual(rows(draw({showPeak:false})).map(r=>r[0]),['KPS 7','90071992547409937']);
const styled={kpsColorEnabled:false,align:'right',itemGap:7,strokeWidth:0,color:'#abc',accent:'#def',items:[{type:'avg',label:'AVG',color:'#123'},{type:'text',label:'•'},{type:'session',enabled:false},{type:'kps',label:''},{type:'session',label:''}]};
const row=draw(styled);assert.deepEqual(rows(row),[['AVG 2.0',0,'#123'],['•',55,'#abc'],['7',74,'#def'],['42',87,'#abc']]);assert.equal(row.origin,175);assert.deepEqual(row.strokes,[]);
assert.deepEqual(draw({items:[]}).fills,[]);assert.deepEqual(draw({visible:false}).fills,[]);
const flex=draw({layout:'column',kpsColors:[{min:0,color:'#111'},{min:5,color:'#222'},{min:10,color:'#333'}],items:[{type:'mode',label:'MODE'},{type:'kps',label:'KPS',labelPos:'suffix'},{type:'total',label:'',thousands:true}]});
assert.deepEqual(rows(flex).map(r=>r[0]),['MODE 4K','7 KPS','90,071,992,547,409,937']);
assert.equal(rows(flex)[1][2],'#222'); // Legacy: an omitted switch still uses the tier.
const tiers = {accent:'#abc', kpsColors:[{min:0,color:'#123'}], items:[{type:'kps'}]};
assert.equal(rows(draw({...tiers,kpsColorEnabled:false}))[0][2],'#abc');
assert.equal(rows(draw({...tiers,kpsColorEnabled:true}))[0][2],'#123');
const tierAt = (kps, kpsColors) => rows(draw({...tiers,kpsColors},{kps}))[0][2];
const ranged = [{min:5,max:10,color:'#456'},{min:2,max:12,color:'#123'}];
assert.deepEqual([1,2,5,10,11,12,13].map(kps => tierAt(kps,ranged)),
  ['#abc','#123','#456','#456','#123','#123','#abc']);
assert.equal(tierAt(13,[...ranged,{min:0,color:'#789'}]),'#789');
assert.equal(tierAt(1000,[{min:20,max:null,color:'#789'}]),'#789');
assert.equal(tierAt(1000,[{min:20,max:999,color:'#789'}]),'#abc');
console.log('PASS stats legacy flags, precise total, item order / labels / colors, spacing, alignment, stroke, visibility, suffix, thousands, kpsColors and column layout');

assert.deepEqual(flex.strokes,flex.fills.map(r=>r[0]));
assert.ok(flex.transforms.every((r,i,a)=>!i || r[1]>a[i-1][1]));
const proportional = s=>Array.from(s,c=>c==='1'?3:c>='0'&&c<='9'?8:6).reduce((a,b)=>a+b,0);
for (const labelPos of ['prefix','suffix']) {
  const frames=[0,1,8,12].map(kps=>draw({align:'center',items:[{type:'kps',label:'KPS',labelPos},{type:'peak',label:'MAX'},{type:'avg',label:'AVG'}]}, {kps},proportional));
  const anchors = f=>[f.origin,f.groups[0].find(r=>r[0].includes('KPS'))[1],...f.groups.slice(1).flat().map(r=>r[1])];
  for (const f of frames) assert.deepEqual(anchors(f),anchors(frames[0]));
  assert.equal(frames[1].groups[0].find(r=>r[0]==='1')[1]-frames[2].groups[0].find(r=>r[0]==='8')[1],2.5);
}
console.log('PASS proportional digits: row, KPS label, peak and avg have zero drift');

assert.deepEqual(draw({}).size,[280,36]);
assert.deepEqual(draw({}),draw({showGraph:false,showKeyBoxes:false}));
const timeItems={items:['elapsed','hold','lastHold'].map(type=>({type}))};
const timed=snap=>draw(timeItems,snap,proportional);
const times=timed({elapsedMs:83000,avgHoldMs:42,lastHoldMs:38});
assert.deepEqual(rows(times).map(r=>r[0]),['TIME 01:23','HOLD 42ms','TAP 38ms']);
assert.equal(rows(timed({elapsedMs:3600000}))[0][0],'TIME 1:00:00');
for(const ms of [1,11,888]) {
  const other=timed({elapsedMs:11000,avgHoldMs:ms,lastHoldMs:ms});
  assert.equal(other.origin,times.origin);
  assert.deepEqual(rows(other).map(r=>r[1]),rows(times).map(r=>r[1]));
  assert.deepEqual(other.fills.filter(r=>r[0]==='ms'),times.fills.filter(r=>r[0]==='ms'));
}
const extended=draw({showGraph:true,showKeyBoxes:true,graphSeconds:15},{counts:[23],down:[100]},undefined,(tick,ops)=>{
  ops.fills.length=0; tick(1100,{mode:'4k',epoch:1,seq:0,kps:0,session:0});
  assert.ok(ops.fills.some(([s])=>s==='7')); // Prior second survives a beatmap transition.
  ops.fills.length=0; tick(16100);
  assert.ok(ops.fills.some(([s])=>s==='1')); // Empty graph uses a scale of one.
  assert.ok(!ops.fills.some(([s])=>s==='7'));
});
assert.deepEqual(extended.size,[280,132]);
const graphics=draw({showGraph:true,showKeyBoxes:true,items:[]},{counts:[23],down:[100]});
for(const text of ['D','23','5m','7']) assert.ok(graphics.fills.some(r=>r[0]===text));
assert.deepEqual(draw({showGraph:true,graphHeight:999}).size,[280,236]);
assert.deepEqual(draw({showKeyBoxes:true}).size,[280,76]);
console.log('PASS default dimensions/output, elapsed and hold formatting, proportional anchors, compact keys, rolling and idle graph');

// Exercise the real close and reconnect handlers without an OBS installation.
{
  const noop=()=>{}, canvas=()=>({style:{}, getContext:()=>({})});
  const el={keys:canvas(),stats:canvas()}, win={addEventListener:noop};
  let ws, reconnect, hide, requests=0;
  class Socket { constructor(){ws=this;} }
  class Config {
    open(){}
    send(){
      ++requests;
      this.responseText=JSON.stringify({defaultMode:'4k',modes:{'4k':{keys:['D']}}});
      this.status=200;this.readyState=4;this.onreadystatechange();
    }
  }
  vm.runInNewContext(source,{window:win,document:{getElementById:id=>el[id]},console,
    location:{protocol:'http:',host:'localhost',search:''},WebSocket:Socket,
    XMLHttpRequest:Config,performance:{now:()=>100},requestAnimationFrame:noop,
    setInterval:noop,clearTimeout:noop,setTimeout:(fn,ms)=>ms===1200?(hide=fn,2):(reconnect=fn,1)});
  const send=()=>{ws.onopen();ws.onmessage({data:JSON.stringify({mode:'4k',configVersion:1,
    now:100,seq:1,epoch:1,kps:7,down:[99],counts:[1],events:[[1,0,1,99]]})});};
  send();
  const state=win.__KPSOverlay.state;
  win.__KPSOverlay.getConfig().gameBindings={'7k':{template:'4k',keys:['S','D','F','Space','J','K','L']}};
  win.__KPSOverlay.onSnapshot({mode:'4k',gameMode:'7k',epoch:2});
  assert.equal(state.layout.n,7);
  win.__KPSOverlay.onSnapshot({mode:'',gameMode:'6k',epoch:3});
  assert.equal(state.layout,null);
  send();
  assert.equal(state.snap.kps,7); assert.equal(state.bars.length,1);
  el.stats.style.display='block';
  ws.onclose();
  assert.equal(el.stats.style.display,'block');
  hide();
  assert.equal(state.snap,null); assert.equal(state.bars.length,0);
  assert.equal(el.keys.style.display,'none'); assert.equal(el.stats.style.display,'none');
  reconnect();send();
  assert.ok(state.layout && state.resized && state.connected);
  assert.equal(requests,2); assert.equal(state.bars.length,1);
  console.log('PASS disconnect clears stale frames; reconnect rebuilds from a fresh snapshot');
  const sync = (now,seq,down,events=[])=>ws.onmessage({data:JSON.stringify({
    mode:'4k',configVersion:1,epoch:1,now,seq,down:[down],events,counts:[1]})});
  const active = () => state.bars.filter(b=>b.end == null);
  sync(6100,1,99); // still held, past the event retention window
  assert.equal(active().length,1); assert.equal(active()[0].start,99);
  sync(6200,2,null); // missed break frame
  assert.equal(active().length,0);
  sync(6300,3,6290,[[3,0,1,6290]]);
  assert.equal(active().length,1); assert.equal(active()[0].start,6290);
  sync(6500,5,6490,[[5,0,1,6490]]); // intervening break missing
  assert.equal(active().length,1); assert.equal(active()[0].start,6490);
  sync(6550,6,null,[[6,0,0,6540]]);
  assert.equal(active().length,0);
  console.log('PASS OBS closes orphaned bars and preserves the next tap');
}

{
  const held = {mode:'4k',epoch:1,seq:1,down:[100],events:[[1,0,1,100]]};
  draw({}, held, undefined, (frame, ops) => {
    const top = () => ops.rects[ops.rects.length-1][1];
    frame(150);
    assert.equal(top(), 250);
    frame(160, {...held,now:120}); // a cached snapshot arrives late
    assert.equal(top(), 240);
    frame(176, {...held,now:196}); // a fresher clock sample arrives
    assert.equal(top(), 224); // no position jump on arrival
    frame(196);
    assert.equal(top(), 203); // the next frame corrects at most 5% of elapsed time
  }, {gap:0,height:300,speed:1000,showKeys:false,showLabels:false,counter:false}, 'keys');
  console.log('PASS delayed OBS snapshots neither reverse nor jump the key trails');
}

const scene = (mode, view='all', stats={}) => draw(stats,{},undefined,null,mode,view).el;
const base = scene({});
assert.equal(base.keys.style.top,'0px');
assert.equal(base.keys.style.left, Math.floor((base.stats.width-base.keys.width)/2)+'px');
assert.equal(base.stats.style.top, (base.keys.height+12)+'px');
assert.equal(base.stage.style.height,(base.keys.height+12+base.stats.height)+'px');
const zero=scene({obsScene:{layout:'manual',width:640,height:480},align:'right'});
for (const layer of [zero.keys,zero.stats]) {
  assert.equal(layer.style.left,'0px'); assert.equal(layer.style.top,'0px');
}
assert.equal(zero.stage.style.width,'640px');
const side=scene({obsScene:{layout:'right',gap:17}});
assert.equal(side.stats.style.left,(side.keys.width+17)+'px');
assert.equal(side.stats.style.top,Math.floor((side.keys.height-side.stats.height)/2)+'px');
const placed=scene({obsScene:{layout:'manual',keysX:49,statsY:329}});
assert.equal(placed.keys.style.left,'49px'); assert.equal(placed.stats.style.top,'329px');
const custom=scene({obsStatsWidth:401,obsStatsHeight:218},'kps');
assert.equal(custom.stage.style.width,'401px'); assert.equal(custom.stage.style.height,'218px');
const keysOnly=scene({obsKeysHeight:431},'keys');
assert.equal(keysOnly.stage.style.height,'431px');
assert.equal(keysOnly.keys.style.top,'auto');
assert.equal(keysOnly.keys.style.bottom,'0px');
assert.equal(keysOnly.keys.style.transform,'translate(-50%,0%) translate(0px,0px)');
const tallerKeys=scene({obsKeysHeight:431,height:400},'keys');
assert.equal(tallerKeys.keys.style.bottom,keysOnly.keys.style.bottom);
assert.ok(tallerKeys.keys.height>keysOnly.keys.height);
assert.equal(scene({y:30,canvasHeight:500}).keys.style.top,'130px');
assert.equal(rows(draw({items:[{type:'kps'}]},{kps:24}))[0][2],'#FBBF24');
assert.equal(draw({},{down:[null]},undefined,null,{labelMode:'pressed',counter:false},'keys').fills.length,0);
assert.equal(draw({},{down:[100]},undefined,null,{labelMode:'pressed',counter:false},'keys').fills[0][0],'D');
console.log('PASS OBS viewport sizes, common origin, stacking, spacing, legacy conversion and default tiers');
