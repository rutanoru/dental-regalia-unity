// サイドストーリー・手記・夜話・旅の記録・エピローグ → Assets/Resources/Story/side.json
'use strict';
const fs = require('fs');
const { out, bad } = JSON.parse(fs.readFileSync(__dirname + '/ss_code.json', 'utf8'));
const place = JSON.parse(fs.readFileSync(__dirname + '/ss_place.json', 'utf8'));
const sh = fs.readFileSync('/home/user/work/dr_tk2/js/shinen.js', 'utf8');
const lit = (k) => { const i = sh.indexOf('const ' + k + ' = '); const a = sh.indexOf('=', i) + 1; const e = sh.indexOf(';\n', a); return eval('(' + sh.slice(a, e) + ')'); };
const CH = fs.readdirSync('/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/TK/chars').filter(f => f.endsWith('.bytes')).map(f => f.slice(0, -6));
const noSheet = new Set();
for (const k in place) { const p = place[k]; if (!p) continue; p.sprite = 'chars/' + (CH.includes(p.kind) ? p.kind : (noSheet.add(p.kind), 'npc1')); }
const o = {
  note: 'TK sidestory.js(サイドストーリー・カリオスの手記・宿の夜話・旅の記録・エピローグ)を ss_compile.js で 機械的に 文の木へ 直した もの。立ち位置は TK の extraEvents を 一人ずつ 動かした 結果。',
  src: 'sidestory.js / shinen.js:96-110,651-670(DRS)',
  npc: out.npc, night: out.night, fn: out.fn, data: Object.assign(out.data, { INS: lit('INS'), SONG1: lit('SONG1'), SONG2: lit('SONG2') }), place, noSheet: [...noSheet], bad
};
const OUT = '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/side.json';
fs.writeFileSync(OUT, JSON.stringify(o));
console.log('side.json', fs.statSync(OUT).size, 'noSheet', [...noSheet].join(','), 'INS', o.data.INS.length);
