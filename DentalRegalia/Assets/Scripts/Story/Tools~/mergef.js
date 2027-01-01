// 取り直した 記録(並びの 正しい もの)を 元の 記録へ。文と 枝の 条件が 同じなら 台本ごと、違えば 並びだけ(fol_clean.js)
const fs=require('fs'),{apply}=require('./fol_clean');const [,,oldF,outF,...news]=process.argv;const J=JSON.parse(fs.readFileSync(oldF)),log=[];
const walk=(L,f)=>{for(const o of L||[]){f(o);for(const b of [...(o.of&&!Array.isArray(o.of)?Object.values(o.of):[]),...(Array.isArray(o.branches)?o.branches:[]),o.els,o.ops,...(o.spots||[]).flatMap(q=>[q.first,q.again]),...(o.zones||[]).map(z=>z.ops)])if(Array.isArray(b))walk(b,f);}};
const info=L=>{const t=new Set(),c=new Set();walk(L,o=>{if(['say','narr','choice'].includes(o.op))t.add(o.op+(o.t||o.q));if(o.op==='case')c.add(o.flag);});return[t,c];};
for(const f of news){const C=JSON.parse(fs.readFileSync(f)).scripts;for(const id in C){const a=J.scripts[id];if(!a){console.log('元に 無い',id);continue;}
 const [t,c]=info(a.ops),[u,d]=info(C[id].ops);const mt=[...t].filter(x=>!u.has(x)),mc=[...c].filter(x=>!d.has(x)),nt=[...u].filter(x=>!t.has(x));
 if(JSON.stringify(a.ops)===JSON.stringify(C[id].ops)){console.log(id,'同じ');continue;}
 if(!mt.length&&(!mc.length||mc.every(x=>['s2_king','s2_nox'].includes(x)))){console.log(id,'入れ替え',mc.join(),nt.length?'文が 増えた '+nt.length:'');a.ops=C[id].ops;if(C[id].reads)a.reads=C[id].reads;}
 else{const r=apply(a.ops,C[id].ops,id,log);console.log(id,'並びだけ 欠ける文',mt.length,'欠ける条件',mc.join(),JSON.stringify(r));}}}
log.forEach(l=>console.log(l.slice(0,300)));fs.writeFileSync(outF,JSON.stringify(J));
