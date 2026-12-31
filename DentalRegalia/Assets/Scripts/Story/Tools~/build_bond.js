// 絆(仲間の 魔物 8体 × 10段階)を Assets/Resources/Story/bond.json に。文は TK の 実行時の 値(dump_bond.js)
'use strict';
const fs = require('fs');
const TK = '/home/user/work/dr_tk2/js/nakama.js';
const d = JSON.parse(fs.readFileSync(__dirname + '/bond_dump.json', 'utf8'));
const src = fs.readFileSync(TK, 'utf8');
const at = src.indexOf("// ---- 進みぐあい(4〜10段階の 型も 読む) ----");
const lit = (name) => { const i = src.indexOf('const ' + name + ' = ', at); const a = src.indexOf('=', i) + 1; const e = src.indexOf(';\n', a); return eval('(' + src.slice(a, e) + ')'); };
const skills = {};
for (const [k, v] of Object.entries(d.SKILLS)) skills[k] = { name: v.name, spell: false };
for (const [k, v] of Object.entries(d.SPELLS)) skills[k] = { name: v.name, spell: true };
const out = {
  note: 'TK nk_data.js NKD.BOND(1〜3段階)+ nakama.js:678 X(4〜10段階)を TK 実行時に 取り出した もの。関数の 文は has(x) の 真偽 2通り {has,yes,no}。名前は もとの 名前(つけた 名前は 実行時に 置きかえ)。',
  src: 'nk_data.js:624 / nakama.js:643,678,1109,1117-1192',
  max: d.MAX, order: ['puru', 'yata', 'grin', 'pokkle', 'iwao', 'kohaku', 'ciel', 'lux'],
  bond: d.BOND, talk: d.TALK, skills,
  townName: lit('TOWN_NAME'), dunName: lit('DUN_NAME'), famName: lit('FAM_NAME'), statName: lit('STATN'),
  tut: '(仲間の 魔物とは「絆」を 深められる。メニューの「きずな」で 話を 聞いてみよう。\n望みを かなえると、その 仲間と {H}に 新しい 力が 宿る)'
};
const OUT = '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/bond.json';
fs.writeFileSync(OUT, JSON.stringify(out, null, 1));
console.log('bond.json', fs.statSync(OUT).size, Object.keys(out.famName).length, out.townName.length);
