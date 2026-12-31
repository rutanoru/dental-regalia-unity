// 町の書き出しに出てこない(物語・追加の人物・クエストだけで使う)歩行シートを TK の描画から取る。
//   node export_extra_chars.js [kind ...]   (省略時は EXTRA の全部)
// 出力: Resources/TK/chars/<kind>.png(あとで pack_textures.py で .bytes に)、chars/index.json と data/feet.json に追記。
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { boot, OUT } = require('./lib');
// TK の人物の kind(drawEvent の spr {type:'person', kind})
const EXTRA = [
  'verum', 'karios',                                     // 宰相ヴェルム(nakama.js NAME_KIND)・カリオストロ
  'elder', 'oldwoman', 'woman2', 'npc3',                 // sidestory.js の kt(ツクール版の歩行キャラ)
  // nakama.js 3722 の 町の人(MV_CHAR NC_mob)。物語・クエストの look で使う
  'm_boy', 'm_oldwoman', 'm_guard', 'm_poorG', 'm_smith', 's_spear', 's_knight', 's_gknight',
  'd_spear', 'd_sword', 'd_officer', 'd_general', 'j_samurai', 'j_banner', 'j_general',
  'uraW:dr', 'uraW:kr2',                                 // 人の姿に戻ったドリュアス・カリオストロの二つめの姿(spr {type:'uraW', k})
];
const sprOf = n => n.startsWith('uraW:') ? { type: 'uraW', k: n.slice(5) } : { type: 'person', kind: n }, keyOf = n => n.replace(':', '_');
(async () => {
  const want = process.argv.slice(2).length ? process.argv.slice(2) : EXTRA;
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.addScriptTag({ path: path.join(__dirname, 'inject.js') });
  await p.waitForTimeout(4000);
  const res = await p.evaluate((names) => {
    const out = {}; const none = EXP.eventSheet({ x: 0, y: 0, dir: 'down', spr: { type: 'person', kind: '__none__' } });
    const nu = none ? none.canvas.toDataURL() : '';
    for (const [k, spr] of names) {
      const s = EXP.eventSheet({ x: 0, y: 0, dir: 'down', spr });
      if (!s) { out[k] = { err: 'null' }; continue; }
      const url = s.canvas.toDataURL('image/png');
      out[k] = url === nu ? { err: 'unknown kind' } : { url, fw: s.fw, fh: s.fh };
    }
    return out;
  }, want.map(n => [keyOf(n), sprOf(n)]));
  await b.close();
  const charsDir = path.join(OUT, 'chars'); const idxF = path.join(charsDir, 'index.json');
  const idx = JSON.parse(fs.readFileSync(idxF, 'utf8'));
  const feetF = path.join(OUT, 'data', 'feet.json'); const feet = JSON.parse(fs.readFileSync(feetF, 'utf8'));
  const fails = [];
  for (const [k, r] of Object.entries(res)) {
    if (r.err) { fails.push(k + ': ' + r.err); continue; }
    fs.writeFileSync(path.join(charsDir, k + '.png'), Buffer.from(r.url.split(',')[1], 'base64'));
    idx.chars[k] = { file: 'chars/' + k, fw: r.fw, fh: r.fh, cols: 3, rows: 4, src: sprOf(k.replace(/^uraW_/, 'uraW:')), usedIn: ['story'] };
    console.log('ok', k, r.fw + 'x' + r.fh);
  }
  fs.writeFileSync(idxF, JSON.stringify(idx, null, 1));
  // 足もとの余白(feet.json: コマの下端から 絵の下端までの px。全コマの 中央値)
  const { execFileSync } = require('child_process');
  const ok = Object.keys(res).filter(k => !res[k].err);
  if (ok.length) {
    const py = `import json,sys\nfrom PIL import Image\nout={}\nfor k,fw,fh in json.loads(sys.argv[1]):\n  a=Image.open(sys.argv[2]+'/'+k+'.png').convert('RGBA').split()[3]; v=[]\n  for r in range(4):\n    for c in range(3):\n      bb=a.crop((c*fw,r*fh,c*fw+fw,r*fh+fh)).getbbox()\n      if bb: v.append(fh-bb[3])\n  v.sort(); out[k]=v[len(v)//2] if v else 0\nprint(json.dumps(out))`;
    const pads = JSON.parse(execFileSync('python3', ['-I', '-c', py, JSON.stringify(ok.map(k => [k, res[k].fw, res[k].fh])), charsDir]).toString());
    Object.assign(feet, pads); fs.writeFileSync(feetF, JSON.stringify(feet));
    console.log('feet', JSON.stringify(pads));
  }
  if (fails.length) { console.log('FAIL', fails.join(' / ')); process.exitCode = 1; }
})();
