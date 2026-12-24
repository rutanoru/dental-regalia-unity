// 物語の 舞台に 立つ 人物(TK の actor())の うち、町の書き出しにも export_extra_chars.js にも 無い 歩行シートを TK の描画から取る。
//   node export_actor_sheets.js   (World 担当。台本の actor 命令の spr と 同じ物を EXP.eventSheet で描く)
// 出力: Resources/TK/chars/<key>.png(あとで pack_textures.py で .bytes に)、chars/index.json と data/feet.json に 書き足す(既にある項目は消さない)。
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { boot, OUT } = require('./lib');
// key → TK の spr(story_events.json の actor 命令の spr と 同じ)
const SHEETS = {
  mon_jelly: { type: 'mon', fam: 'jelly', pal: 0, scale: 4 },        // npc2.js:144 マーシャを 囲む 魔物
  vx_kneel: { type: 'vx', helm: false, mist: false, kneel: true },   // nakama.js 黒槍のヴァイス(兜を とって ひざまずく)
  npc2: { type: 'person', kind: 'npc2' },                            // 演出台本 ev_t0_epilogue_song
  vx_helm: { type: 'vx', helm: true, mist: false },                  // nakama.js:3029 ガイウスの 影
  ura_king: { type: 'ura', kind: 'king', ghost: 2 },                 // nakama.js:3105 聖王の 影
};
// 台本の 人物の 命令が 使う spr で シートの 無い 物(build_story.js が 書く missing_sheets.json)も 足す。名前は 種類_名前_変わり目
const MISS = process.argv[2] ? JSON.parse(fs.readFileSync(process.argv[2], 'utf8')) : [];
const IDX0 = JSON.parse(fs.readFileSync(path.join(OUT, 'chars', 'index.json'), 'utf8')).chars;
function keyOf(spr) {
  const name = spr.k || spr.id || spr.kind || spr.fam || 'x';
  const base = spr.type + '_' + name + (spr.k && spr.id ? '_' + spr.id : '');
  const extra = Object.keys(spr).filter(k => !['type', 'k', 'id', 'kind', 'fam', 'idle'].includes(k)).sort().map(k => spr[k] === true ? k : k + (Array.isArray(spr[k]) ? '' : String(spr[k]))).join('_');
  return (extra ? base + '_' + extra : base).replace(/[^A-Za-z0-9_]/g, '');
}
// 既に ある 名前(町の 書き出し・前の 書き出し)は 使わない(上書きしない)
for (const spr of MISS) { let k = keyOf(spr); while ((SHEETS[k] && JSON.stringify(SHEETS[k]) !== JSON.stringify(spr)) || (IDX0[k] && !SHEETS[k])) k += '_v'; SHEETS[k] = spr; }
(async () => {
  const want = SHEETS;
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.addScriptTag({ path: path.join(__dirname, 'inject.js') });
  const res = await p.evaluate((W) => {
    const out = {};
    for (const [k, spr] of Object.entries(W)) {
      const s = EXP.eventSheet({ x: 0, y: 0, dir: 'down', spr });
      out[k] = s ? { url: s.canvas.toDataURL('image/png'), fw: s.fw, fh: s.fh } : { err: 'null' };
    }
    return out;
  }, want);
  await b.close();
  const charsDir = path.join(OUT, 'chars'); const idxF = path.join(charsDir, 'index.json');
  const idx = JSON.parse(fs.readFileSync(idxF, 'utf8'));
  const feetF = path.join(OUT, 'data', 'feet.json'); const feet = JSON.parse(fs.readFileSync(feetF, 'utf8'));
  const n0 = Object.keys(idx.chars).length, f0 = Object.keys(feet).length;
  const fails = [];
  for (const [k, r] of Object.entries(res)) {
    if (r.err) { fails.push(k + ': ' + r.err); continue; }
    fs.writeFileSync(path.join(charsDir, k + '.png'), Buffer.from(r.url.split(',')[1], 'base64'));
    idx.chars[k] = { file: 'chars/' + k, fw: r.fw, fh: r.fh, cols: 3, rows: 4, src: SHEETS[k], usedIn: ['story'] };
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
    console.log('index', n0, '->', Object.keys(idx.chars).length, ' feet', f0, '->', Object.keys(feet).length);
    console.log('feet', JSON.stringify(pads));
  }
  if (fails.length) { console.log('FAIL', fails.join(' / ')); process.exitCode = 1; }
})();
