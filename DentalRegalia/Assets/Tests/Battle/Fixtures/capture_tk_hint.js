// tk_hint.json を 作る。TK(http://127.0.0.1:8792)の bossEvent を ほんとうに 呼び、めやすの 文と 選択肢を 記録する。
//  使い方: NODE_PATH=$(npm root -g) node capture_tk_hint.js
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  const b = await chromium.launch(), p = await b.newPage(); p.on('pageerror', e => console.log('PE', String(e).slice(0, 200)));
  await p.goto('http://127.0.0.1:8792/index.html'); await p.waitForFunction(() => typeof SCENE !== 'undefined' && SCENE === 'title', null, { timeout: 60000 }); await p.waitForTimeout(1500);
  const out = await p.evaluate(async () => {
    newGame('テスト'); S.flags.prologue = true; for (const id of ['rin', 'ganz', 'salt', 'nox']) joinParty(id, 1);
    let got = null; const a0 = window.ask, s0 = window.say; const GO = new Error('go');
    window.ask = ask = async (q, o, x) => { got = { q, o, cancel: x && x.cancelIdx }; return 1; };
    window.say = say = async () => { throw GO; };   // 前口上まで 進んだ = 案内は 出ない
    const nar = window.narrate; if (nar) window.narrate = narrate = async () => { throw GO; };
    window.battle = battle = async () => { throw GO; };
    const R = [], L = [[1], [5, 6], [9, 9, 10], [12, 13, 13, 12, 60], [20, 21, 21, 20], [30, 31, 30, 30], [37, 36, 36, 36, 1], [41, 41, 41, 41], [46, 47, 45, 44], [60, 60, 60, 60], [90, 90, 90, 90]];
    const A = [[0, 0], [29, 29], [30, 3], [30, 18], [100, 85], [77, 77], [213, 142]], ids = ['hero', 'rin', 'ganz', 'salt', 'nox'];
    for (const diff of ['patient', 'easy', 'normal', 'ronin']) for (const kid of [false, true]) for (const lv of L) for (const [n, c] of A) {
      if ((diff !== 'ronin' || kid) && (n !== 30 || lv.length !== 4)) continue;
      S.diff = diff; S.flags.kid = kid; S.party = ids.slice(0, lv.length); lv.forEach((v, i) => { S.mem[ids[i]].lv = v; }); RLOG.n = n; RLOG.c = c;
      for (let r = 0; r <= 9; r++) { got = null; try { await bossEvent(r); } catch (e) { if (e !== GO) throw e; } R.push({ diff, kid, lv, n, c, r, ask: got }); }
    }
    return R;
  });
  fs.writeFileSync(path.join(__dirname, 'tk_hint.json'), JSON.stringify(out)); const h = out.filter(x => x.ask); console.log(out.length, '案内あり', h.length, JSON.stringify(h[0]), new Set(h.map(x => x.ask.o + '|' + x.ask.cancel)));
  await b.close();
})();
