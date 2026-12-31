// 依頼(QX 24件)・町を 歩く 人(WDATA)・置き場所を TK 実行後に 取り出す → qx_dump.json
'use strict';
const fs = require('fs');
const { boot } = require('./rec_lib');
(async () => {
  const { b, p } = await boot();
  const r = await p.evaluate(() => {
    rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true; S.step = 0;
    const D = QX.DATA; const out = { quests: [], walkers: {}, place: {}, regions: GD.REGIONS.map(R => ({ town: R.town, name: R.name, dungeon: R.dungeon })) };
    // 全部 受けた ことに して 町ごとに 置く(依頼主・届け先・歩く人)
    S.flags.qx = {}; for (const q of D) S.flags.qx[q.id] = { s: 1, c: 0, t: 0 };
    for (let r = 0; r < 8; r++) {
      const m = getMap('T' + r); const ev = buildEvents(m); const add = [];
      for (const e of ev) { if (e.qid) add.push({ k: 'giver', q: e.qid, x: e.x, y: e.y, look: e.spr.kind }); else if (e.rq) add.push({ k: 'recv', q: e.rq, x: e.x, y: e.y, look: e.spr.kind }); else if (e.stroll) add.push({ k: 'walker', x: e.x, y: e.y, look: e.spr.kind, dir: e.dir, range: e.range, spd: e.spd, lines: e.lines }); }
      out.place['T' + r] = add;
    }
    S.flags.qx = {};
    for (const q of D) {
      const o = JSON.parse(JSON.stringify(q)); if (q.id === 'q_r4_3') { S.flags.boss4 = true; o.offer4 = q.offer; S.flags.boss4 = false; }
      o.giverWhere = QX.giverWhere(q); if (q.type === 'deliver') o.recvWhere = QX.recvWhere(q);
      o.rewardText = QX.rewardText(q);
      if (q.type === 'visit') o.placeName = QX.placeName(q.target);
      if (q.type === 'quiz') { const t = q.target; let h = 2166136261; for (const ch of q.id) { h ^= ch.charCodeAt(0); h = Math.imul(h, 16777619) >>> 0; } let n = h % 24; const a = t.choices.map((_, i) => i), rr = []; for (let i = a.length; i > 0; i--) { rr.push(a.splice(n % i, 1)[0]); n = Math.floor(n / i); } o.ord = rr; }
      out.quests.push(o);
    }
    // 選ぶ 四件(story2 CHQ):問い・答え・そのあと
    out.choose = {};
    const jn = (n, a) => (Array.isArray(a) ? a : [a]).map(t => t[0] === '*' ? t.slice(1) : n + '「' + t + '」').join('\f');
    for (const id in STORY2.CHQ) { const c = STORY2.CHQ[id], n = QX.byId[id].giver.name; out.choose[id] = { head: jn(n, c.head), q: c.q, opts: c.opts, out: c.out, r: c.r.map(x => jn(n, x)), keep: c.keep || [false, false], wait: jn(n, /q_r4_2|q_r5_1/.test(id) ? '……すぐには 決められんか。\nいい。待つよ。' : '……そう ですよね。\nゆっくりで いいです。') }; }
    // 選んだ 結果が 町に 残る 物(story2 qProps)と、平原の 三本の 杭
    const cap = []; const n0 = window.narrate; window.narrate = narrate = async t => { cap.push(t); };
    out.props = [];
    const spec = [['q_r5_1', 4, [1, 2]], ['q_r6_1', 6, [1, 2]], ['q_r7_3', 7, [1, 2]], ['q_r2_1', 0, [0]]];
    for (const [id, r, chs] of spec) for (const ch of chs) for (const clear of [false, true]) {
      S.flags.clear = clear; S.flags.qx = {}; for (const q of D) S.flags.qx[q.id] = { s: 1, c: 0, t: 0 }; S.flags.qx[id] = { s: 2, ch };
      for (const e of buildEvents(getMap('T' + r))) if (e.s2k) { cap.length = 0; e.act(); out.props.push({ q: id, ch, clear, r, k: e.s2k, x: e.x, y: e.y, block: e.block, spr: e.spr, text: cap.join('\f') }); }
    }
    S.flags.clear = false; S.flags.qx = { q_r4_3: { s: 1 } };
    out.poles = buildEvents(getMap('F4')).filter(e => e.spr && e.spr.type === 's2pole').map(e => ({ x: e.x, y: e.y }));
    window.narrate = narrate = n0; S.flags.qx = {};
    return out;
  });
  fs.writeFileSync('qx_dump.json', JSON.stringify(r, null, 1));
  console.log('quests', r.quests.length, Object.entries(r.place).map(([k, v]) => k + ':' + v.length).join(' '));
  await b.close();
})();
