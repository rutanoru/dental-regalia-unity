const { chromium } = require('playwright'); const fs = require('fs');
(async () => { const b = await chromium.launch(), p = await b.newPage(); await p.goto('http://127.0.0.1:8792/index.html');
 await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 }); await p.evaluate(() => MV.ready); await p.waitForTimeout(1500);
 const T = JSON.parse(fs.readFileSync('spk_pre.json')), st = fs.readFileSync('audf/state_s18.json', 'utf8');
 const r = await p.evaluate(([T, st]) => { const out = [];
  const fk = f => !f ? null : typeof f === 'string' ? f : f[0] + '_' + f[1];
  for (const c of [{ n: 'ハル' }, { n: 'あやの' }, { n: 'かおに' }, { n: 'はるが' }, { n: 'ハル', nk: { puru: 'あおの', yata: 'くろに' } }]) {
   S = JSON.parse(st); S.name = c.n; S.nkNames = c.nk || {}; for (const id of ['puru', 'yata']) if (!S.mem[id]) S.mem[id] = { id, lv: 1 };
   out.push({ hero: c.n, nk: c.nk || null, mem: Object.keys(S.mem), rows: T.concat(['{H}', 'プルル', 'ヤタ', 'しらない の', 'あおの', 'くろに']).map(t => { const pg = fmt(t + '「あ」'); const q = window.parseSpeaker(pg); return [t, q.name || null, fk(q.face), q.text]; }) }); }
  return out; }, [T, st]);
 const L = r[0].rows, o = { texts: L.map(x => x[0]), sets: r.map(s => ({ hero: s.hero, nk: s.nk, mem: s.mem, n: s.rows.map(x => x[1]), f: s.rows.map(x => x[2]) })) };
 fs.writeFileSync('tk_speaker.json', JSON.stringify(o)); for (const s of o.sets) console.log(s.hero, s.nk, s.mem.length, '話し手', s.n.filter(Boolean).length, '地の文', s.n.filter(x => !x).length, '顔', s.f.filter(Boolean).length);
 console.log(r[1].rows.slice(-6)); console.log(r[4].rows.slice(-6)); console.log(JSON.stringify(L.filter(x => !x[1]).map(x => x[0])).slice(0, 1500)); await b.close(); })();
