// TK の 場面を 実際の 画面で 撮る。node tkshot.js <out> <state.json> <前の 式> <流す 式> <ms> [歩く 目標 map:x:y,...]
const { chromium } = require('playwright'), fs = require('fs');
(async () => { const [,, out, st, pre, code, ms, go] = process.argv; const D = '../web26/' + out; fs.rmSync(D, { recursive: true, force: true }); fs.mkdirSync(D);
  const b = await chromium.launch(), p = await b.newPage({ viewport: { width: 960, height: 540 } }); p.on('pageerror', e => console.log('ERR', String(e).slice(0, 200)));
  await p.goto(process.env.TK_URL); await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 }); await p.evaluate(() => MV.ready); await p.waitForTimeout(800);
  await p.keyboard.press('Shift'); await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 });
  const err = await p.evaluate(async ([j, pre, code]) => { try { S = JSON.parse(j.replace(/\{H\}/g, 'ハル')); rmAllWins(); BUSY = 0; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH);
      battle = window.battle = async () => 'win'; await (0, eval)('(async()=>{' + pre + '})()'); document.querySelectorAll('.tcmd,#title').forEach(e => e.style.display = 'none'); window.__done = 0; window.__e = '';
      BUSY++; (0, eval)('(async()=>{' + code + '})()').then(() => { BUSY--; setTimeout(() => window.__done = 1, 1500); }, e => { window.__e = String(e.stack); window.__done = 1; }); return ''; } catch (e) { return String(e.stack); } }, [fs.readFileSync(st, 'utf8'), pre, code]);
  if (err) console.log(err); const G = (go || '').split(',').filter(Boolean).map(s => s.split(':')); let n = 0, fr = 0; const end = Date.now() + +ms;
  while (Date.now() < end) { await p.waitForTimeout(+process.env.GAP || 900); const s = await p.evaluate(() => ({ m: CUR && CUR.id, x: PL && PL.x, y: PL && PL.y, w: [...document.querySelectorAll('.win,#msg,.msg,#narr,.narr')].map(e => e.innerText).join('|').replace(/\n/g, ' ').slice(0, 60), d: window.__done, e: window.__e, f: (typeof FOL !== 'undefined' ? FOL : []).map(z => z.id + ',' + z.x + ',' + z.y + ',' + z.dir + (z.hidden ? 'h' : '')).join(' '), h: IN.stack[IN.stack.length - 1] === MAPH }));
    await p.screenshot({ path: `${D}/p${String(++n).padStart(3, '0')}.png` }); if (s.f !== global.lf) { global.lf = s.f; console.log('FOL', s.f); } console.log(n, s.m, s.x, s.y, s.h ? '歩' : '', s.w); if (s.d) { console.log('END', s.e); break; }
    if (s.h && ++fr > 3 && G.length && G[0][0] === s.m) { const g = G.shift(); fr = 0; await p.evaluate(([x, y]) => { PL.x = PL.fx = x; PL.y = PL.fy = y + 1; }, [+g[1], +g[2]]); await p.keyboard.down('ArrowUp'); await p.waitForTimeout(400); await p.keyboard.up('ArrowUp'); continue; }
    const lbl = process.env.PICK && s.w.includes(process.env.PICK); if (lbl) { await p.keyboard.press('ArrowDown'); await p.waitForTimeout(90); await p.keyboard.press('ArrowDown'); await p.waitForTimeout(90); await p.keyboard.press('Enter'); continue; }
    if (s.w.startsWith('どうする')) continue;
    for (let k = 0; k < (+process.env.K || 2); k++) { await p.keyboard.press('Enter'); await p.waitForTimeout(120); } }
  await b.close(); })().catch(e => { console.error(e); process.exit(1); });
