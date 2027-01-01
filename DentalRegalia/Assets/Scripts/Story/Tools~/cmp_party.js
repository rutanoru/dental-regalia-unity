// town3_s16(町を 出た 後)を 顔ぶれ・回想の 16 組で 実行し、文ごとの 仲間の 並びを TK の 記録と 比べる。node cmp_party.js <events> <state_s16.json> <rec_exit3.json>
const fs=require('fs');const [,,ev,stf,rec]=process.argv;const S=JSON.parse(fs.readFileSync(ev)).scripts;const St=JSON.parse(fs.readFileSync(stf));
const key=o=>(o.t||o.q||'').slice(0,40);
const rows=(L,rec,env)=>{const out=[];let f=null,on=rec;const go=L=>{for(const o of L||[]){if(o.op==='fol')f=o.list.map(z=>[z.id,z.x,z.y,z.dir].join()).join(' ');else if(o.op==='map')f='';else if(o.op==='say'||o.op==='narr')out.push([key(o),f]);
 else if(o.op==='flag')env.f[o.k]=o.v;else if(o.op==='choice'){out.push([key(o),f]);if(!rec)go((o.branches||[])[env.a.length?env.a.shift():0]);else if(o.branches)go(o.branches.find(b=>b&&b.length));}
 else if(!rec&&o.op==='case'){const q=o.flag,v=q[0]==='@'?String(env.p.has(q.slice(1))):(env.f[q]==null||env.f[q]===0||env.f[q]===false?'false':String(env.f[q]));go(o.of[v]||(v==='true'?o.of['1']:v!=='false'?o.of.true:null)||o.ops);}
 else if(!rec&&o.op==='if'){const c=c=>c==null||({and:()=>c.slice(1).every(cond),or:()=>c.slice(1).some(cond),not:()=>!cond(c[1]),has:()=>env.p.has(c[1]),val:()=>env.f[c[1]]===c[2],flag:()=>!!env.f[c[1]],f:()=>!!env.f[c[1]]}[c[0]]||(()=>{env.u.add(c[0]);return false;}))();const cond=c;go(cond(o.c)?o.ops:o.els);}
 }};go(L);return out;};
for(const r of JSON.parse(fs.readFileSync(rec))){const mk=()=>({f:Object.assign({},St.flags,{evd_ev_t3_scrap_iron:true,vxLuxMet:r.met||false,s2_recall:r.rc||false}),p:new Set([...St.party,...r.add]),a:[...r.ans],u:new Set()});const env=mk();
 const A=rows(r.pair.exit,true,mk());const B=rows(S.town3_s16.ops,false,env);const i0=r.pair.exit.findIndex(o=>o.op==='EXIT');const nb=rows(r.pair.exit.slice(0,i0),true,mk()).length;let j=0,n=0,bad=[],miss=0;
 for(let i=nb;i<A.length;i++){let k=j;while(k<B.length&&B[k][0]!==A[i][0])k++;if(k>=B.length){miss++;if(miss<3)bad.push('無 '+A[i][0].slice(0,20));continue;}j=k+1;n++;if((B[k][1]||'')!==(A[i][1]||''))bad.push(A[i][0].slice(0,16).replace(/\n/g,' ')+' TK '+A[i][1]+' 台本 '+B[k][1]);}
 console.log(r.add.join()||'-',r.met,r.rc,r.ans.length?'見ない':'見る','比べた',n,'対なし',miss,'違い',bad.length,[...env.u].join(),bad.slice(0,2).join(' // ').slice(0,330));}
