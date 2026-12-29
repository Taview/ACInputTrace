// Run with Node.js from the repository root. Tests application state and pure
// analysis in a DOM/canvas stub; not a browser rendering or FPS benchmark.
const {readFileSync}=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const html=readFileSync('src/telemetry_viewer.html','utf8');
const code=html.match(/<script>\s*'use strict';([\s\S]*?)<\/script>/)[1];
class E {
 constructor(){this.children=[];this.style={};this.dataset={};this.textContent='';this.value='';this.checked=false;this.hidden=false;this.classList={add(){},toggle(){}}}
 append(...els){this.children.push(...els)} appendChild(e){this.children.push(e)} prepend(e){this.children.unshift(e)} replaceChildren(...els){this.children=els}
 addEventListener(){} getBoundingClientRect(){return {width:1100,height:550,left:0,top:0}}
 getContext(){return new Proxy({}, {get:(o,k)=>o[k]??(()=>{}),set:(o,k,v)=>(o[k]=v,true)})}
 get selectedOptions(){return [this.children.find(e=>String(e.value)===String(this.value))].filter(Boolean)}
}
class Path2D {moveTo(){} lineTo(){} closePath(){} addPath(){}}
const els=new Map;for(const m of html.matchAll(/id="([^"]+)"/g))els.set(m[1],new E());
els.get('data').textContent='null';els.get('sync').value='distance';els.get('showInvalid').checked=true;els.get('rate').value=1;els.get('headingVectors').checked=true;
const context=vm.createContext({console,Path2D,document:{getElementById:id=>els.get(id),createElement:()=>new E(),addEventListener(){}},devicePixelRatio:1,ResizeObserver:class{observe(){}},requestAnimationFrame:()=>{},assert});
vm.runInContext(code,context);
// A shallow sustained deflection between strong bends must be detected and
// numbered in progress order instead of disappearing below the primary threshold.
vm.runInContext(`
 let x=0,z=0,a=0;const points=[];
 for(let i=0;i<2000;i++){
   let k=i>=250&&i<300?.025:i>=800&&i<1000?.0018:i>=1350&&i<1410?.025:0;
   a+=k;x+=Math.cos(a);z+=Math.sin(a);points.push([x,z]);
 }
 let detected=detectCorners(points,2000);
 assert.ok(detected.some(c=>c[3]*2000>=800&&c[3]*2000<=1000), 'shallow kink missing');
 assert.ok(detected.every((c,i)=>c[0]==='C'+(i+1)&&(i===0||c[3]>detected[i-1][3])));
 `,context);
const track=Array.from({length:600},(_,i)=>{let a=i/600*Math.PI*2;return [i/600,95*Math.cos(a),95*Math.sin(a),5,5]});
const prefix='20261230_010000_test_car_test_track',id=prefix+'_s0';
const file=(name,text)=>({name,text:async()=>text});
const makeLap=(n,t,measured)=>['lap,time,track_position,x,z,speed,brake,throttle,steering,gear,rpm'+(measured?',look_x,look_z,velocity_x,velocity_z':''),
 ...track.map((r,i)=>[n,i/599*t,r[0],r[1],r[2],100,i>100&&i<200?60:0,70,10,3,2000,...(measured?[0,1,1,10]:[])].join(','))].join('\n');
context.testFiles=[file(id+'_track_geometry.csv','progress,x,z,side_x_m,side_y_m\n'+track.map(r=>r.join(',')).join('\n')),file(id+'_lap_001.csv',makeLap(1,23,true)),file(id+'_lap_002.csv',makeLap(2,20,false)),file(id+'_lap_003.csv',makeLap(3,19,false)),file(prefix+'_results.csv','session,lap,lap_time,valid,complete,samples\n0,1,00:00:23.000,1,1,600\n0,2,00:00:20.000,1,1,600\n0,3,00:00:19.000,0,1,600'),file(id+'_session.csv','recorded_at,session,car_id,track_id,layout,track_length_m\n20261230_010000,0,test_car,test_track,gp,600')];
(async()=>{
 const r=await vm.runInContext('importFiles(testFiles)',context);assert.equal(r.added,1);
 vm.runInContext(`
 assert.equal(lapIds.length,3); assert.equal(selected,2);assert.equal(zones.length,2);
 selectZone(1);assert.equal(fastestSection(1).id,2);assert.equal($('cornerRows').children.length,3);
 selectLap(1);assert.equal(zoneIndex,1);assert.ok($('slip').textContent!=='—');
 assert.ok(Math.abs(slipAngle({hx:0,hz:1,vx:1,vz:10})+5.710593)<.00001);
 assert.ok(Number.isNaN(slipAngle({hx:0,hz:1,vx:0,vz:0})));
 assert.ok(Number.isNaN(slipAngle({hx:NaN,hz:NaN,vx:1,vz:10})));
 assert.equal($('peakSlip').disabled,false);$('peakSlip').onclick();assert.equal($('follow').checked,true);assert.equal(position,peakEvent.sample.t);
 assert.equal($('orientationAngle').textContent,'-5.7°');assert.equal($('orientationInset').hidden,false);
 $('headingVectors').checked=false;render();assert.equal($('orientationInset').hidden,true);$('headingVectors').checked=true;render();
 assert.ok($('seek').max>=$('seek').min);assert.ok(getSection(1,1).time>getSection(2,1).time);
 $('showInvalid').checked=false;updateAnalysis();assert.equal($('cornerRows').children.length,2);
 $('bestCorner').onclick();assert.equal(ghost,2);selectLap(2);assert.equal($('slip').textContent,'—');assert.equal($('peakSlip').disabled,true);assert.equal($('orientationAngle').textContent,'—');
 assert.equal(raw.length,600);assert.ok(raw.name.includes('test_car'));
 `,context);
 console.log('Session replay tests passed');
})().catch(e=>{console.error(e);process.exitCode=1});
