const { chromium } = require('playwright'); const fs = require('fs');
(async () => { const b = await chromium.launch(), p = await b.newPage(); await p.goto('http://127.0.0.1:8792/index.html');
 await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 }); await p.evaluate(() => MV.ready); await p.waitForTimeout(1500);
 const st = fs.readFileSync('audf/state_s18.json', 'utf8');
 const r = await p.evaluate(async st => { rmAllWins(); S = JSON.parse(st); S.name = 'ハル'; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); BUSY = 0;
  const mk = Object.entries(MV_CHAR).filter(([k, c]) => /^SF_Actor[123]$/.test(c[0])).map(([k, c]) => [k, c[0] + '_' + c[1]]);
  const fk = f => !f ? null : typeof f === 'string' ? f : f[0] + '_' + f[1]; const out = [];
  const seqs = [['兵士', '旅の 男', '別の 人', '学生', '国王'], ['旅の 男', '別の 人', '旅の 男', '非番の 兵士', '見張りの 騎士', '近衛騎士'], ['マーシャ', '旅の 男'], ['ハル', '旅の 男'], ['ルクス', '旅の 男'], ['国王', '旅の 男']];
  for (const k of mk.map(x => x[0]).concat(['zzz'])) for (const q of seqs) { let f = null; const [x, y] = frontPos(); const e = { x, y, npc: true, spr: { kind: k, type: 'person' }, act: async () => { f = q.map(n => fk(window.parseSpeaker(n + '「あ」').face)); } };
   const keep = EVS.slice(); EVS.length = 0; EVS.push(e); try { await actionCheck(); await new Promise(r => setTimeout(r, 30)); } finally { EVS.length = 0; EVS.push(...keep); } out.push({ k, q, f }); }
  return { mk, out }; }, st);
 console.log(JSON.stringify(r.mk), r.out.length, r.out.filter(o => !o.f).length, JSON.stringify(r.out.slice(0, 6))); const o = JSON.parse(fs.readFileSync('tk_speaker.json')); o.talk = r.out; fs.writeFileSync('tk_speaker.json', JSON.stringify(o)); await b.close(); })();
