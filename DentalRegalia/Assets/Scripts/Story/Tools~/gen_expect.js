// TK を 動かして 記録した 状態(rec_main.log の「->」行・state_ura.json・rec_extra.json の STORY)から、
// Unity の 試験が 比べる 期待値(C#)を 作る。
const fs=require('fs');
const log=fs.readFileSync('rec_main.log','utf8').split('\n');
const rt=require('./rec_extra.json').info.STORY;
const DROP=new Set(['ss','qx']);   // kinri は 記録で「序章は 済み(いいえ)」に した 印。Unity でも 選択で 立つ
const rows=[];let cur=null;
for(const l of log){const m=l.match(/^(\w+): ops=/);if(m)cur=m[1];const s=l.match(/^  -> (.*)$/);if(s&&cur){const o=JSON.parse(s[1]);rows.push({id:cur,step:o.step,party:o.party,flags:o.flags.filter(f=>!DROP.has(f)),keys:o.keys});}}
const ura=require('./state_ura.json');
rows.push({id:'ura_U5_king',step:ura.step,party:ura.party,flags:Object.keys(ura.flags).filter(k=>ura.flags[k]&&typeof ura.flags[k]!=='object'&&!DROP.has(k)),keys:ura.keys});
// 加入の レベル(TK joinParty の 実際の 値)
const rec=require('./rec_main.json');const joins=[];
let rc=false;/* 回想の 中の 加入は 仮の もの */const walk=(ops,id)=>{for(const o of ops){if(o.op==='recall')rc=!!o.on;if(o.op==='join'&&!rc)joins.push([id,o.id,o.gotLv||o.lv]);if(o.branches)o.branches.forEach(b=>walk(b,id));if(o.of){for(const k in o.of)walk(o.of[k],id);walk(o.ops||[],id);}if(o.op==='if'){walk(o.ops||[],id);walk(o.els||[],id);}}};
for(const id in rec.scripts)walk(rec.scripts[id].ops,id);{const seen=new Set();for(let i=joins.length-1;i>=0;i--){const k=joins[i].join('/');if(seen.has(k))joins.splice(i,1);else seen.add(k);}}
const q=s=>JSON.stringify(s);
// 幼いころの 序章(rec_kid.json の log)
const nkr=require('./rec_nk.json');const kid=require('./rec_kid.json');const krows=[];{let c=null;for(const l of kid.log){const m=l.match(/^(\w+): ops=/);if(m)c=m[1];const s2=l.match(/^  -> (.*)$/);if(s2&&c){const o=JSON.parse(s2[1]);krows.push({id:c,party:o.party,lv:o.lv,flags:o.flags.filter(f=>!DROP.has(f)),map:o.map});}}}
const arr=a=>'new[]{'+a.map(q).join(',')+'}';
let cs=`// 自動生成(TK を Playwright で 実際に 動かした 記録から。手で 直さない)
// 生成: Assets/Scripts/Story/Tools~/gen_expect.js  元: TK rec_main.log / state_ura.json / rec_extra.json の STORY
namespace DentalRegalia.Story.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryTkExpect
    {
        public sealed class Row { public string script; public int step; public string[] party, flags, keys; }
        /// <summary>台本の 後の TK の 状態(S.step / S.party の 順 / 真の 旗 / だいじなもの)。kinri・ss・qx は TK だけの 旗なので 除く。</summary>
        public static readonly Row[] AfterScript = {
${rows.map(r=>`            new Row{ script=${q(r.id)}, step=${r.step}, party=${arr(r.party)}, flags=${arr(r.flags)}, keys=${arr(r.keys)} },`).join('\n')}
        };
        public sealed class KidRow { public string script, map; public string[] party, flags; public int[] lv; }
        /// <summary>幼いころの 序章:台本の 後の TK の 状態(仲間と Lv、旗、居場所)。</summary>
        public static readonly KidRow[] AfterKid = {
${krows.map(r=>`            new KidRow{ script=${q(r.id)}, map=${q(r.map)}, party=${arr(r.party)}, lv=new int[]{${r.lv.join(',')}}, flags=${arr(r.flags)} },`).join('\n')}
        };
        public sealed class NkRow { public string script, map, eqW, eqS, eqH, eqA; public int x, y, lv; public string[] party, flags; }
        /// <summary>闇に 堕ちた 仲間:TK の 記録(場所、勝って 加わった 後の 仲間の 並び・その 魔物の Lv と 装備・旗)。基の 状態は 新しい ゲーム(kinri・prologue)、ガンツ版は joinParty('ganz',16) の 後。</summary>
        public static readonly NkRow[] Nk = {
${Object.values(nkr.scripts).map(r=>`            new NkRow{ script=${q(r.id)}, map=${q(r.map)}, x=${r.x}, y=${r.y}, lv=${r.after.lv}, eqW=${q(r.after.eq.w||null)}, eqS=${q(r.after.eq.s||null)}, eqH=${q(r.after.eq.h||null)}, eqA=${q(r.after.eq.a||null)}, party=${arr(r.after.party)}, flags=${arr(r.after.flags.filter(f=>!DROP.has(f)))} },`).join('\n')}
        };
        /// <summary>TK STORY.STEPS[step].goal(実行時。main.js:9 fixDir の 後)。</summary>
        public static readonly string[] Goals = ${arr(rt.STEPS.map(s=>s.goal))};
        public static readonly string[] Chapters = ${arr(rt.STEPS.map(s=>s.ch))};
        /// <summary>加入(台本, 仲間, TK で 実際に 入った レベル)。</summary>
        public static readonly string[][] Joins = {
${joins.map(j=>'            new[]{'+j.map(x=>q(String(x))).join(',')+'},').join('\n')}
        };
    }
}
`;
fs.writeFileSync(process.argv[2],cs);console.log(rows.length,'rows',joins.length,'joins');
