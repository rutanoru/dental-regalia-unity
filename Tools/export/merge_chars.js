// export_maps.js --part=i/n の 歩行シートの表(.work/chars_part*.json)を chars/index.json に まとめる
'use strict';
const fs = require('fs'), path = require('path');
const { OUT, writeJSON } = require('./lib');
const W = path.join(__dirname, '.work');
const parts = fs.readdirSync(W).filter(f => /^chars_part\d+\.json$/.test(f));
const ciPath = path.join(OUT, 'chars/index.json');
const ci = fs.existsSync(ciPath) ? JSON.parse(fs.readFileSync(ciPath, 'utf8')) : { note: '', chars: {} };
let added = 0, clash = 0;
for (const f of parts) {
  const p = JSON.parse(fs.readFileSync(path.join(W, f), 'utf8'));
  if (p.note) ci.note = p.note;
  for (const [k, v] of Object.entries(p.chars)) {
    const c = ci.chars[k];
    if (!c) { ci.chars[k] = v; added++; continue; }
    if (c.hash && v.hash && c.hash !== v.hash) { clash++; console.log('同じ鍵で 中身が ちがう:', k, f); continue; }
    c.usedIn = [...new Set((c.usedIn || []).concat(v.usedIn || []))];
    if (!c.hash && v.hash) c.hash = v.hash;
  }
  fs.unlinkSync(path.join(W, f));
}
writeJSON('chars/index.json', ci);
console.log(`chars: parts ${parts.length}・追加 ${added}・衝突 ${clash}・合計 ${Object.keys(ci.chars).length}`);
