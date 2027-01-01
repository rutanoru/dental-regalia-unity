// 歩行シートの表(chars/index.json)のうち、地図の書き出しでは取り直されない物(物語・追加の人物だけが使う・元の鍵が古いまま残った物)を、
// いまの TK の描き方でもう一度取り、ちがう物だけ差し替える。 node refresh_chars.js(調べるだけ) / node refresh_chars.js --write(--all で地図の人物も、--only=名前,名前 で その人物だけ)
// 足もとの余白(data/feet.json)も差し替えた物だけ直す。ほかの行には触らない。
'use strict';
const fs = require('fs'), path = require('path'), crypto = require('crypto'); const { execFileSync } = require('child_process');
const { launch, OUT } = require('./lib'); const md5 = s => crypto.createHash('md5').update(s).digest('hex');
const ART = path.join(__dirname, 'art/TK/chars'), idxF = path.join(OUT, 'chars/index.json'), feetF = path.join(OUT, 'data/feet.json');
(async () => {
  const idx = JSON.parse(fs.readFileSync(idxF, 'utf8')), used = new Set();
  for (const d of fs.readdirSync(path.join(__dirname, '.work/maps'))) for (const m of fs.readFileSync(path.join(__dirname, '.work/maps', d, 'map.json'), 'utf8').matchAll(/"chars\/([^"]+)"/g)) used.add(m[1]);
  const L = Object.entries(idx.chars).filter(([k, v]) => (process.argv.includes('--all') || !used.has(k)) && v.src && v.src.type && !v.src.mist && !v.src.kid && !v.prop).map(([k, v]) => [k, v.src]);
  const { b, p, errs } = await launch(); await p.addScriptTag({ path: path.join(__dirname, 'inject.js') }); await p.waitForTimeout(4000);
  const r = await p.evaluate(L => { if (typeof setMap === 'function') { S.step = 18; setMap('U4', 18, 20, 'down'); } const o = {}; for (const [k, s] of L) try { const e = EXP.eventSheet({ x: 0, y: 0, dir: 'down', spr: s }); o[k] = e ? { url: e.canvas.toDataURL('image/png'), fw: e.fw, fh: e.fh } : { err: 'null' }; } catch (e) { o[k] = { err: String(e) }; } return o; }, L);
  await b.close(); let n = 0; const ch = [];
  const cmp = `import sys;from PIL import Image,ImageChops\na,b=[Image.open(f).convert('RGBA') for f in sys.argv[1:3]]\nprint(-1 if a.size!=b.size else sum(ImageChops.difference(a.convert('RGBa').convert('RGB'),b.convert('RGBa').convert('RGB')).convert('L').histogram()[24:]))`;
  for (const [k, v] of Object.entries(r)) {
    if (v.err) { console.log('取れない', k, v.err); continue; } const old = path.join(ART, k + '.png'), t = '/tmp/_rc.png'; fs.writeFileSync(t, Buffer.from(v.url.split(',')[1], 'base64'));
    const d = fs.existsSync(old) ? +execFileSync('python3', ['-I', '-c', cmp, old, t]) : -2; if (Math.abs(d) < 1 || (d > 0 && d < 60)) { n++; continue; }
    const only = (process.argv.find(x => x.startsWith('--only=')) || '').slice(7).split(',').filter(Boolean); if (only.length && !only.includes(k)) continue;
    ch.push(k); console.log('ちがう', k, `${idx.chars[k].fw}x${idx.chars[k].fh} -> ${v.fw}x${v.fh}`, 'px', d);
    if (process.argv.includes('--write')) { fs.copyFileSync(t, path.join(OUT, 'chars', k + '.png')); Object.assign(idx.chars[k], { fw: v.fw, fh: v.fh }); if (idx.chars[k].hash) idx.chars[k].hash = md5(v.url.split(',')[1]); }
  }
  if (process.argv.includes('--write') && ch.length) {
    fs.writeFileSync(idxF, JSON.stringify(idx, null, 1)); const feet = JSON.parse(fs.readFileSync(feetF, 'utf8'));
    const py = `import json,sys\nfrom PIL import Image\nout={}\nfor k,fw,fh in json.loads(sys.argv[1]):\n  a=Image.open(sys.argv[2]+'/'+k+'.png').convert('RGBA').split()[3].point(lambda v:255 if v>127 else 0); v=[]\n  for r in range(4):\n    for c in range(3):\n      b=a.crop((c*fw,r*fh,c*fw+fw,r*fh+fh)).getbbox()\n      if b: v.append(fh-b[3])\n  v.sort(); out[k]=v[len(v)//2] if v else 0\nprint(json.dumps(out))`;
    Object.assign(feet, JSON.parse(execFileSync('python3', ['-I', '-c', py, JSON.stringify(ch.map(k => [k, idx.chars[k].fw, idx.chars[k].fh])), path.join(OUT, 'chars')]).toString())); fs.writeFileSync(feetF, JSON.stringify(feet));
  }
  console.log('調べた', L.length, '同じ', n, 'ちがう', ch.length, '表の数', Object.keys(idx.chars).length, errs.slice(0, 2).join());
})();
