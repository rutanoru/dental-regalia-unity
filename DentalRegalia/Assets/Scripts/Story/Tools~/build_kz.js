// 交流(KZ)を Assets/Resources/Story/kz.json に。文と 段は TK 実行後の KZ.CH(dump_kz.js)。
'use strict';
const fs = require('fs');
const d = JSON.parse(fs.readFileSync(__dirname + '/kz_dump.json', 'utf8'));
const src = fs.readFileSync('/home/user/work/dr_tk2/js/nakama.js', 'utf8');
const at = src.indexOf("const KZ = window.KZ = { CH: {} };");
const lit = (name) => { const i = src.indexOf('const ' + name + ' = ', at); const a = src.indexOf('=', i) + 1; const e = src.indexOf(';\n', a); return eval('(' + src.slice(a, e) + ')'); };
const out = {
  note: 'TK nakama.js:1197-1445 交流(KZ)の 仕組みと、8-2 以降の KZ.def の 中身を TK 実行後に 取り出した もの。関数は 条件 {c:has|fl|flag|step} か、評価済みの 文 {v} / {has,yes,no} / {kzflag,v:[..]} / {bondLv,min,yes,no} に 直してある。',
  src: 'nakama.js:1197-1445(仕組み)/ 1447〜(中身)',
  order: d.order, ch: d.CH, skills: d.skills,
  town: lit('TOWN'), reg: lit('REG'), dun: lit('DUN'), famName: lit('FAMN'), statName: lit('STATN')
};
const OUT = '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/kz.json';
fs.writeFileSync(OUT, JSON.stringify(out, null, 1));
console.log('kz.json', fs.statSync(OUT).size, out.town.length, out.reg.length, out.dun.length, Object.keys(out.famName).length);
