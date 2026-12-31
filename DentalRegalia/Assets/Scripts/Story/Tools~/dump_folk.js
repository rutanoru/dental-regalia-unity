// 町・部屋・迷宮の 人や 物の 言葉:差しかえ(STORY2.fix)の 前の 文 ↔ 書き出し(drmp)に 入って いる 文 の 組を 取る → folk_raw.json
'use strict';
const fs = require('fs'), path = require('path'); const { chromium } = require('playwright');
const EX = '/home/user/dental-regalia-unity/Tools/export/', U = process.env.TK_URL || 'http://127.0.0.1:8792/index.html';
const FIRST = [0, 1, 3, 5, 7, 9, 12, 14];
(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await b.newPage({ viewport: { width: 1000, height: 760 } }); p.on('pageerror', e => errs.push(e.stack));
  await p.route('**/js/nakama.js*', async rt => { const r = await rt.fetch(); let t = await r.text();
    for (const [a, c] of require('./fix_patch').list) { if (t.split(a).length !== 2) throw new Error('patch ' + a); t = t.replace(a, () => c); }
    t = t.replace('Object.assign(window.STORY2, { clinic, FUDA })', 'Object.assign(window.STORY2, { clinic, FUDA, clinicRoom })').replace("BEAT('学院の 門まで 降りると、', silent);", x => x + ' window.__miraRoom = miraRoom;');
    await rt.fulfill({ response: r, body: t }); });
  await p.goto(U); await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 }); await p.evaluate(() => MV.ready);
  await p.waitForTimeout(800); await p.keyboard.press('Shift'); await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 }); await p.waitForTimeout(300);
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('ミオ'); S.flags.prologue = true; S.flags.kinri = true; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); });
  await p.evaluate(() => { STORY2.recallRoom(); STORY2.clinicRoom(); __miraRoom(); });
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) { let s = fs.readFileSync(EX + f, 'utf8');
    if (f === 'inject_maps.js') { const a = '  async function exportMap('; if (s.split(a).length !== 2) throw new Error('inject_maps'); s = s.replace(a, '  window.__FK = { recordEvent, probeTiles, useState };\n' + a); }
    await p.addScriptTag({ content: s }); }
  console.log('sim', JSON.stringify((await p.evaluate(() => SIM.run())).slice(-2)));
  const snaps = await p.evaluate(() => Object.keys(XREC.SC.snaps)); console.log(snaps.join());
  const idx = JSON.parse(fs.readFileSync('/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/TK/maps/index.json')); const maps = (Array.isArray(idx) ? idx : idx.maps || Object.values(idx)).map(m => ({ id: m.id, region: m.region }));
  const out = {}; const only = process.argv.slice(2);
  for (const m of maps) {
    if (only.length ? !only.includes(m.id) : /^K/.test(m.id)) continue;
    let first = 0; if (/^U|^D9_/.test(m.id)) first = 18; else if (/^D8_/.test(m.id)) first = 17; else if (m.region >= 0 && m.region <= 7) first = FIRST[m.region];
    const r = await p.evaluate(async ([id, first]) => { const o = [];
      for (let q = first; q <= 18; q++) { if (q === 11) continue; __FK.useState(String(q)); S.step = q; setMap(id, 0, 0, 'down'); const m = CUR, list = EVS.slice();
        for (const e of list) { if (e.gone || e.temp) continue; if (e.cond) { let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) continue; }
          window.__FIXRAW = new Set(); const r = await __FK.recordEvent(e); const raw = [...__FIXRAW]; window.__FIXRAW = null; if (r.lines && r.lines.length) o.push([q, r.lines, raw]); EVS = list; CUR = m; }
        window.__FIXRAW = new Set(); let n0 = new Set(); for (const t of await __FK.probeTiles(m)) { const raw = [...__FIXRAW].filter(x => !n0.has(x)); if (t.rec && t.rec.lines && t.rec.lines.length) o.push([q, t.rec.lines, [...__FIXRAW]]); } window.__FIXRAW = null; }
      for (const k in MAPS) { const x = MAPS[k]; if (x && x !== CUR) { x.canvas = null; x.canvasU = null; x.animDraw = null; } } return o; }, [m.id, first]);
    for (const [q, L, raw] of r) { const k = L.join('\f'); const e = out[k] = out[k] || { raw, at: [] }; if (e.at.length < 3) e.at.push(m.id + '@' + q); }
    console.log(m.id, r.length, Object.keys(out).length);
  }
  fs.writeFileSync('folk_raw.json', JSON.stringify(out, null, 1)); console.log('done', Object.keys(out).length, errs.slice(0, 3)); await b.close();
})().catch(e => { console.error(e); process.exit(1); });
