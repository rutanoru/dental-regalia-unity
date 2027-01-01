// 記録 (rec_main.json, rec_extra.json) を 整理して Unity の Assets/Resources/Story/story_events.json を 作る
'use strict';
const fs = require('fs');
const path = require('path');
const TK = process.env.TK || '/home/user/work/dr_tk2';
const OUT = process.env.OUT || '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/story_events.json';
const main = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_main.json'), 'utf8'));
const extra = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_extra.json'), 'utf8'));
const info = extra.info;
const nk = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_nk.json'), 'utf8'));
const kid = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_kid.json'), 'utf8'));

// ---- TK の 文を ソースから そのまま 取り出す(JS の 文字列リテラルを 評価) ----
const src = (f) => fs.readFileSync(path.join(TK, f), 'utf8');
function lit(file, before) {
  const s = src(file); const i = s.indexOf(before); if (i < 0) throw new Error('not found: ' + before);
  let j = s.indexOf("'", i); // 最初の ' から
  let k = j + 1; while (k < s.length) { if (s[k] === '\\') { k += 2; continue; } if (s[k] === "'") break; k++; }
  return { text: eval(s.slice(j, k + 1)), file, line: s.slice(0, j).split('\n').length };
}
const T = {
  barrier0: lit('js/main.js', "async function barrierMsg() { await say(CUR.r === 0 && !S.flags.boss0 ? "),
  tower: lit('js/main.js', "else { await say('白くそびえる"),
  castleNoSword: lit('js/main.js', "if (!S.flags.sword) { await say("),
  stairsLocked: lit('js/nakama.js', "if (!F.clear) { await say('地下へ 続く 階段だ。"),
  dunExit: lit('js/main.js', "touch: async () => { if (await confirmYN("),
  kinriAsk: lit('js/kinri_story.js', "if (seen && !(await confirmYN("),
};
// barrierMsg の 2つ目(テンプレート文字列)
{
  const s = src('js/main.js'); const a = s.indexOf("消えるかもしれない。' : `") + "消えるかもしれない。' : ".length; const b = s.indexOf('`', a + 1);
  T.barrier = { text: s.slice(a + 1, b).replace(/\\n/g, '\n'), file: 'js/main.js', line: s.slice(0, a).split('\n').length };
}
// 幼いころの 序章の 引きつぎの 文(テンプレート文字列そのまま。Unity が ${...} を 埋める)
function tpl(file, before, endMark) {
  const s = src(file); const i = s.indexOf(before); if (i < 0) throw new Error('not found: ' + before);
  const a = i + before.length; const b = s.indexOf(endMark, a); if (b < 0) throw new Error('end not found');
  return { text: s.slice(a, b).replace(/\\n/g, '\n').replace(/\\f/g, '\f'), file, line: s.slice(0, a).split('\n').length };
}
T.kidCarry = tpl('js/kinri_story.js', 'if (c) { delete S.kidCarry; await say(`', '`); }');
T.ganzCarry = tpl('js/kinri_story.js', "const c = KS.ganzCarry; KS.ganzCarry = null; return t + `", '`; }]);');
for (const k in T) if (!T[k] || !T[k].text) throw new Error('text missing ' + k);

// ---- 操作列の 整理 ----
const DROP = new Set(['toast']);
// 入れ子の 操作列(選択の 枝・旗の 差・途中で 操作を 返す 所)を f で 作り直す
function nest(o, f) {
  if (!o || typeof o !== 'object') return o;
  if (o.op === 'choice') return Object.assign({}, o, { branches: o.branches.map(f) });
  if (o.op === 'if') return Object.assign({}, o, { ops: f(o.ops) }, o.els ? { els: f(o.els) } : {});
  if (o.op === 'case') return Object.assign({}, o, { of: Object.fromEntries(Object.entries(o.of).map(([k, v]) => [k, f(v)])), ops: f(o.ops) });
  if (o.op === 'roam') return Object.assign({}, o, { spots: o.spots.map(s => Object.assign({}, s, { first: f(s.first) }, s.again ? { again: f(s.again) } : {})), zones: o.zones.map(z => Object.assign({}, z, { ops: f(z.ops) })) });
  return o;
}
// 一枚絵:TK が その場で 選んだ 絵(k)→ 挿絵(art / unart)・町を 見わたす(view)
const ARTS = new Set();
let picOn = null;
function pic(o) {
  if (o.n == null) { const v = picOn; picOn = null; return v === 'view' ? { op: 'view', pan: null, at: o.at } : { op: 'unart', at: o.at }; }
  if (o.k === 'view') { picOn = 'view'; return { op: 'view', pan: o.pan, at: o.at }; }
  if (!o.k) throw new Error('絵の 行き先が 無い: ' + JSON.stringify(o));
  picOn = 'art'; const key = o.k.replace(/^s:/, ''); ARTS.add(key); return { op: 'art', key, at: o.at };
}
const RECALL_DROP = new Set(['join', 'leave', 'party', 'item', 'equip', 'gold', 'flag', 'save']   /* 全快は 中でも 効く(nakama.js:5630・5636・5648・5652) */);
let inRecall = false;
function clean(ops) {
  const out = [];
  for (const o of ops) {
    if (o.op === 'recall') { inRecall = o.on; out.push(o); continue; }
    if (inRecall && RECALL_DROP.has(o.op)) continue;
    if (o.op === 'pic') { out.push(pic(o)); continue; }
    // 旗の 差が 見え方の 記録(see / evs)だけなら 分けない
    if (o.op === 'case' && [...Object.values(o.of), o.ops].every(L => L.every(x => x.op === 'see' || x.op === 'evs'))) { out.push(...clean(o.ops)); continue; }
    if (o.op === 'case' || o.op === 'roam') { const r0 = inRecall, p0 = picOn; out.push(nest(o, L => { inRecall = r0; picOn = p0; return clean(L); })); continue; }
    if (o.op === 'choice') { const r0 = inRecall, p0 = picOn; let r1, p1; const br = o.branches.map((b, i) => { inRecall = r0; picOn = p0; const x = clean(b); if (!i) { r1 = inRecall; p1 = picOn; } return x; }); inRecall = r1; picOn = p1; out.push(Object.assign({}, o, { branches: br })); continue; }
    if (o.op === 'battle' && o.recall) {
      out.push(Object.assign({ op: 'battle', boss: false, troopId: o.duel ? 's2:duel' : 's2:shadow', enemies: o.enemies.map(() => o.alias[1]), r: o.r, bgm: o.bgm, at: o.at }, o.duel ? { soft: 1 } : { soft: 4, softSay: ['――ちがう。まだ、倒れて いない。\n(記憶を すこし 戻した)'] })); continue;
    }
    if (DROP.has(o.op)) continue;
    if (o.op === 'se' && o.n === 'cursor') continue;   // 登場人物の 吹き出しの 音(演技は 移さない)
    if (o.op === 'flag' && o.v !== null && typeof o.v === 'object') continue;   // qx 等(クエストの 入れ物)
    if (o.op === 'battle') {
      const e = o.enemies.map(x => x.name);
      let troop = '';
      const bi = o.enemies.length === 1 ? (o.enemies[0].boss >= 0 ? o.enemies[0].boss : info.bossNames.indexOf(o.enemies[0].name)) : -1;
      const URA = { '門送りの祖 ガイウス': 'ura:gaius', '齲蝕神カリエス': 'ura:c1', '齲蝕神カリエス〈冠〉': 'ura:c2', '齲蝕神カリエス〈真〉': 'ura:c3', '黒槍のヴァイス': 'vice' };
      if (bi >= 0) troop = 'boss' + bi; else if (URA[e[0]]) troop = URA[e[0]];
      out.push({ op: 'battle', boss: o.boss, troopId: troop, enemies: e, r: o.r, bgm: o.bgm });
      continue;
    }
    out.push(o);
  }
  return out;
}
// 比べる ときは 仮の 時計の 時刻(at)を 見ない(枝ごとに 時刻が ずれても 同じ 操作)
const J = (o) => JSON.stringify(o, (k, v) => k === 'at' ? undefined : v);
const SEEOPS = new Set(['see', 'evs']);
// 選択肢の 枝の 共通の 後半を 外へ 出す
function hoist(ops) {
  const out = [];
  for (const o of ops) {
    if (o.op !== 'choice') { out.push(nest(o, hoist)); continue; }
    const br = o.branches.map(hoist);
    // 見え方の 記録(see / evs)は 枝ごとに 違ってよい: それを 除いて 共通の 後半を 探し、後半は 枝 0 の 物を 使う
    const core = br.map(b => b.map((x, i) => i).filter(i => !(b[i] && SEEOPS.has(b[i].op))));
    let n = 0; const min = Math.min(...core.map(c => c.length));
    while (n < min && br.every((b, k) => J(b[core[k][core[k].length - 1 - n]]) === J(br[0][core[0][core[0].length - 1 - n]]))) n++;
    const cut = br.map((b, k) => n ? core[k][core[k].length - n] : b.length);
    const tail = n ? br[0].slice(cut[0]) : [];
    out.push(Object.assign({}, o, { branches: br.map((b, k) => b.slice(0, cut[k])) }));
    out.push(...tail);
  }
  return out;
}
// まるごと 分けた 条件(case)の 枝の、同じ 前半と 後半を 外へ 出す。前半に その 条件を 変える 命令が ある ときは そこで 止める(TK は 読んだ 時の 値で 分ける)
function factor(ops) {
  const out = [];
  for (const o0 of ops) {
    if (!['case', 'choice', 'roam', 'if'].includes(o0.op)) { out.push(o0); continue; }
    const o = nest(o0, factor); if (o.op !== 'case') { out.push(o); continue; }
    const keys = Object.keys(o.of), br = [o.ops].concat(keys.map(k => o.of[k])), core = br.map(b => b.map((x, i) => i).filter(i => !SEEOPS.has(b[i].op))), min = Math.min(...core.map(c => c.length));
    const same = (f) => br.every((b, k) => J(b[f(core[k])]) === J(br[0][f(core[0])]));
    const setsKey = (x) => o.flag[0] === '@' ? ['join', 'leave', 'party'].includes(x.op) : x.op === 'flag' && x.k === o.flag;
    let a = 0; while (a < min && same(c => c[a]) && !setsKey(br[0][core[0][a]])) a++;
    let z = 0; while (z < min - a && same(c => c[c.length - 1 - z])) z++;
    if (!a && !z) { out.push(o); continue; }
    const lo = core.map((c, k) => a ? (c.length > a ? c[a] : br[k].length) : 0), hi = core.map((c, k) => z ? c[c.length - z] : br[k].length), mid = br.map((b, k) => b.slice(Math.min(lo[k], hi[k]), hi[k]));
    out.push(...br[0].slice(0, Math.min(lo[0], hi[0])));
    if (mid.some(m => m.some(x => !SEEOPS.has(x.op)))) { const n = Object.assign({}, o, { of: Object.fromEntries(keys.map((k, i) => [k, mid[i + 1]])), ops: mid[0] }); const f = mid[0][0] || mid.find(m => m.length)[0]; if (f && f.at != null) n.at = f.at; out.push(n); } else out.push(...mid[0]);
    out.push(...br[0].slice(hi[0]));
  }
  return out;
}
for (const R of [main, extra, nk, kid]) for (const s of Object.values(R.scripts || {})) if (Array.isArray(s.ops)) s.ops = factor(s.ops);
// menuPick(TK の while ループの 選択)を menu に まとめる。plan = [0,0,1,1,2]
function menus(ops) {
  const out = []; let i = 0;
  while (i < ops.length) {
    const o = ops[i];
    if (o.op === 'choice' || o.op === 'case' || o.op === 'roam') { out.push(nest(o, menus)); i++; continue; }
    if (o.op !== 'menuPick') { out.push(o); i++; continue; }
    const idx = []; for (let k = i; k < ops.length; k++) if (ops[k].op === 'menuPick') idx.push(k);
    if (idx.length !== 5) throw new Error('menu picks ' + idx.length);
    const seg = (a) => ops.slice(idx[a] + 1, idx[a + 1]);
    out.push({ op: 'menu', q: o.q, opts: o.opts, exit: 2, first: [seg(0), seg(2), []], repeat: [seg(1), seg(3), []] });
    i = idx[4] + 1;
  }
  return out;
}
// 台本の 頭の 場所移り(記録が 主人公を 置くための もの)を 除く。その前の see / evs は 移る前の 地図の ものなので 捨て、
// 最初の see の 旗・段階は 移った後の 最初の see へ 移す(主人公の 位置は 場所移りの 位置)
const ACT0 = new Set(['evs', 'see']);
const stripMap = (ops) => {
  const i = ops.findIndex(o => !(o && ACT0.has(o.op)));
  if (!(i >= 0 && ops[i].op === 'map')) return ops;
  const mp = ops[i], first = ops.slice(0, i).find(o => o.op === 'see' && o.fl);
  const rest = ops.slice(i + 1);
  if (first) {
    const k = rest.findIndex(o => o && o.op === 'see');
    if (k >= 0 && !rest[k].fl) rest[k] = Object.assign({}, rest[k], { x: mp.x, y: mp.y, dir: mp.dir || 'down', step: first.step, pt: first.pt, fl: first.fl });
  }
  return rest;
};
// 聖剣の 生まれ変わり(装備の 付けかえ)を 1つの 操作に
function holy(ops) {
  const out = []; let skip = false;
  for (const o of ops) {
    if (o.op === 'flag' && o.k === 'gzm') { out.push(o, { op: 'holyForge', note: 'nakama.js forge(): holyImp→granzyme(装備中でも袋でも)、perforin をソルト(いなければリン)に' }); skip = true; continue; }
    if (skip && o.op === 'equip') continue;
    skip = false; out.push(nest(o, holy));
  }
  return out;
}

// sidestory.js:830 epilogue「それぞれの その後」:記録は サイドストーリーが 何も ない 時の 中身なので、TK と 同じく 状態で 決まる 一つの 手順に 置きかえる
// ひとりの 場面の 戻り(party)は、もとの 顔ぶれへ 戻す だけ(StoryState.SoloEnd)。顔ぶれごとに 分かれた 物は 1つに する
function soloBack(L) {
  for (let i = 0; i < L.length; i++) { const o = L[i];
    if (o.op === 'case') { const all = [o.ops || [], ...Object.values(o.of)]; if (all.every(a => a.length === 1 && a[0].op === 'party' && a[0].ids.length > 1)) { L[i] = o.ops[0]; continue; } all.forEach(soloBack); }
    if (o.op === 'choice') (o.branches || []).forEach(b => b && soloBack(b)); }
  return L;
}
function epi(ops) {
  let n = 0;
  const walk = (L) => {
    const a = L.findIndex(o => o && o.op === 'narr' && o.t === '―― それぞれの その後 ――');
    if (a >= 0) {
      const b = L.findIndex((o, i) => i > a && o.op === 'narr' && /^ひとつの 旅が 終わった。/.test(o.t));
if (a < 1 || b < 0) throw new Error('epilogue の 形が ちがう');
      // 前:epilogue の showPic(bg40)と「それぞれの その後」へ 移る 分 / 後:hidePic と 元の 町へ 戻る 暗転まで(町の 置き直しは 台本に 残す)
      let a0 = a; while (a0 > 0 && !(L[a0 - 1].op === 'art' && L[a0 - 1].key === 'forest')) { a0--; if (a - a0 > 12) throw new Error('epilogue の 前'); } a0--;
      let b0 = b; while (L[b0 + 1].op !== 'map') { b0++; if (b0 - b > 6) throw new Error('epilogue の 後'); }
      const born = new Set(L.slice(a0, b0 + 1).filter(o => o.op === 'actor').map(o => o.a));
      const off = (L) => L.filter(o => !(o.op === 'exit' && born.has(o.a))).map(o => { o = Object.assign({}, o);
        if (Array.isArray(o.ops)) o.ops = off(o.ops); if (o.of) { o.of = Object.assign({}, o.of); for (const k in o.of) o.of[k] = off(o.of[k]); } if (Array.isArray(o.branches)) o.branches = o.branches.map(b => b ? off(b) : b); return o; });
      const rest = off(L.slice(b0 + 1));
      L.length = a0; L.push({ op: 'sideEpilogue', src: 'sidestory.js:830' }, ...rest); n++;
      if (process.env.DBG) console.log('epi', a0, a, b, b0, 'born', born.size, JSON.stringify(L.slice(a0 - 3, a0 + 6)).slice(0, 700));
    }
    for (const o of L) if (o && typeof o === 'object') for (const k in o) if (Array.isArray(o[k])) { if (o[k].length && Array.isArray(o[k][0])) o[k].forEach(walk); else walk(o[k]); }
  };
  walk(ops);
  // 「その後」で 出た 人の 片づけは、顔ぶれで 分かれた 枝の 中にも ある:出て いない 人の exit を 外す(「その後」の 後だけ)
  { let past = false; const go = (L, up) => { for (let i = 0; i < L.length; i++) { const o = L[i];
      if (o.op === 'sideEpilogue') past = true; if (o.op === 'actor') up.add(o.a);
      if (o.op === 'exit' && past && !up.has(o.a)) { L.splice(i--, 1); continue; }
      if (o.op === 'case') { const U = [o.ops || [], ...Object.values(o.of)].map(b => { const u = new Set(up); go(b, u); return u; }); U.forEach(u => u.forEach(x => up.add(x))); }
      if (o.op === 'choice') (o.branches || []).forEach(b => b && go(b, new Set(up))); } }; go(ops, new Set()); }
  if (!n) throw new Error('epilogue が 見つからない'); if (process.env.DBG) console.log('epi', n);
  return ops;
}
const S = {};
const add = (id, ops, meta) => { S[id] = Object.assign({ id }, meta || {}, { ops }); };
for (const [id, s] of Object.entries(main.scripts)) {
  let ops = clean(s.ops);
  if (/^enter_|^town/.test(id)) ops = stripMap(ops);
  ops = soloBack(ops);
  if (id === 'boss8') ops = epi(menus(ops));
  if (id === 'enter_D8_2') ops = holy(ops);
  add(id, hoist(ops), { from: s.trigger });
}
for (const [id, s] of Object.entries(extra.scripts)) add(id, hoist(clean(s.ops)), { from: s.trigger });
// story2 の 調べもの(rec_s2.js):肖像画・戸口の 札・診療室の 札。焚き火の「札」の つづきは、話の その 頁の 後に 差しこむ
const s2 = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_s2.json'), 'utf8'));
for (const x of Object.values(s2.scripts)) if (Array.isArray(x.ops)) x.ops = factor(x.ops);
{
  for (const [id, s] of Object.entries(s2.scripts)) if (id !== 's2_fuda_camp') add(id, hoist(clean(s.ops)), { from: 'story2 75_recall.js / 90_crit4.js(rec_s2.js)' });
  const camp = s2.scripts.s2_fuda_camp.ops.filter(o => o.op !== 'see' && o.op !== 'evs'), VX7 = ['and', ['has', 'vice'], ['kl', 'vice', 7], ['not', ['f', 's2_fuda']]];
  let n = 0;
  const ins = (L) => { for (let i = 0; i < L.length; i++) { const o = L[i]; if ((o.op === 'say' || o.op === 'narr') && /……客が みんな、うなずいて 帰るよ。|……でも、いい 言葉は いい 言葉だ。/.test(o.t)) { L.splice(++i, 0, { op: 'if', c: VX7, ops: JSON.parse(JSON.stringify(hoist(clean(camp)))) }); n++; } else if (o.branches) o.branches.forEach(ins); else if (o.op === 'case') { Object.values(o.of).forEach(ins); ins(o.ops); } } };
  if (S.dir_ev_f0_epilogue_picnic) ins(S.dir_ev_f0_epilogue_picnic.ops);
  if (!n) { const m = '焚き火の 札の 差しこみ先が 無い'; if (process.env.ALLOW_MISSING) console.log(m); else throw new Error(m); }
}
// 白い 闇(WGATE)から 戻る 先が、いま World の 読んでいる 地図(遊べる U5)と ちがう とき:場所移りを 足す
{
  const L = S.boss8.ops; let cur = 'D8_5', n = 0;
  for (let i = 0; i < L.length; i++) { const o = L[i]; if (o.op === 'map') cur = o.id; else if (o.op === 'stage' && o.id !== 'WGATE' && o.id !== cur) { L.splice(++i, 0, { op: 'map', id: o.id, x: o.x, y: o.y, dir: o.dir, at: o.at }); cur = o.id; n++; } }
  if (n !== 1) throw new Error('D8_5 への 戻り ' + n);
}
// 白い 闇の 中の U5(ひとりで 歩く 所):TK は 出来事も 後ろの 仲間も 空(see の ev・f が [])。Unity は 地図を 読むと 両方 戻るので、ここで 消す
{
  const L = S.boss8.ops, i = L.findIndex(o => o.op === 'map' && o.id === 'U5'), e = L.slice(i).find(o => o.op === 'see');
  if (i < 0 || e.m !== 'U5' || e.ev.length || e.f.length) throw new Error('U5 の 空の 見え方が 変わった');
  L.splice(i + 1, 0, { op: 'fol', list: [], at: L[i].at }, { op: 'evs', gone: [[18, 9, 'uraW:k1']], moved: [], at: L[i].at });
}
// 三度とも「許さない」を 選んだ とき だけ、王妃の 文が 前に 足される(80_beats.js NEVER)。旗を 1つずつ 変えた 記録には 出ない ので、文を ソースから 取り出す
{
  const t = src('js/nakama.js'), k = "B('王妃セレネ「……泣いて、いいのよ。」', '", a = t.indexOf(k); if (a < 0 || !t.slice(a, a + 400).includes('NEVER)')) throw new Error('NEVER の 文');
  const b = a + k.length, text = eval("'" + t.slice(b, t.indexOf("'", b)) + "'"); let n = 0;
  const go = (L) => { for (let i = 0; i < L.length; i++) { const o = L[i]; if (o.op === 'say' && o.t === '王妃セレネ「……泣いて、いいのよ。」') { L.splice(i++, 0, { op: 'if', c: ['and', ['val', 's2_kr', 2], ['val', 's2_king', 2], ['val', 's2_nox', 2]], ops: text.split('\f').map(t => ({ op: 'say', t, at: o.at })) }); n++; } else if (o.branches) o.branches.forEach(go); else if (o.op === 'case') { Object.values(o.of).forEach(go); go(o.ops); } } };
  go(S.boss8.ops); if (n !== 1) throw new Error('NEVER の 場所 ' + n);
}
// 工房に 着いた 1回目の bg37 は TK では 絵を 出さない(story2 VIS.fg):台本から 外す
{
  let hit = 0;
  const go = (L) => { if (!Array.isArray(L)) return;
    const a = L.findIndex(o => o.op === 'art' && o.key === 'forge');
    if (a >= 0) { const b = L.findIndex((o, i) => i > a && o.op === 'unart'), c = L.findIndex((o, i) => i > b && o.op === 'art' && o.key === 'forge'); if (b > 0 && c > 0) { L.splice(b, 1); L.splice(a, 1); hit++; } }
    for (const o of L) { if (o.op === 'case') { go(o.ops); for (const k in o.of) go(o.of[k]); } if (o.op === 'choice') (o.branches || []).forEach(go); } };
  go(S.town3_s16.ops); console.log('forge の 1回目を 外した 枝', hit);
  if (!hit) throw new Error('forge の 1回目が 見つからない');
}
// 王都 段階11(蝕の日の あと、国王との 再会だけが 残った とき): boss5 の 王都へ 移った 後の 部分(TK: townArrival r0 q11 → kingReunion)
{
  const b5 = S.boss5.ops; const i = b5.findIndex(o => o.op === 'map' && o.id === 'T0');
  add('town0_s11', b5.slice(i + 1), { from: 'derived: boss5 の kingReunion 部分(main.js townArrival r===0&&q===11)' });
}
// 王城の 地下の 階段:2回目からは 問いだけ / クリア前は 鎖
{
  const cs = S.castle_stairs.ops; add('castle_stairs_again', cs.filter(o => o.op === 'choice'), { from: 'derived: castle_stairs の 問いだけ(ura_intro 済み)' });
  add('castle_stairs_locked', [{ op: 'say', t: T.stairsLocked.text }], { from: `${T.stairsLocked.file}:${T.stairsLocked.line}` });
  add('castle_nosword', [{ op: 'say', t: T.castleNoSword.text }], { from: `${T.castleNoSword.file}:${T.castleNoSword.line}` });
}

// ---- 幼いころの 序章〈禁裏の森〉(rec_kid.json) ----
const KTROOP = { kid_puru: 'kid:puruFoes', kid_grin: 'kid:grin', kid_iwao: 'kid:iwao', kid_lux: 'kid:lux', kid_crow: 'kid:crow' };
function kidClean(id, ops) {
  const cv = (L) => L.map(o => {
    if (o.op === 'case') { const r = Object.assign({}, o, { of: {}, ops: cv(o.ops || []) }); for (const k in o.of) r.of[k] = cv(o.of[k]); return r; }   // 条件の 枝の 中も
    if (o.op === 'choice' && o.branches) return Object.assign({}, o, { branches: o.branches.map(b => b && cv(b)) });
    if (o.op === 'party') return o.lv ? { op: 'kparty', ids: o.ids, lv: o.lv } : null;   // S.party を 直接 書きかえる 場面
    if (o.op === 'battle') return Object.assign({}, o, { troopId: KTROOP[id] || (/^kid_rot/.test(id) ? 'kid:rot' : o.troopId) });
    return o;
  }).filter(Boolean);
  return cv(clean(ops));
}
const KS = {};
for (const [id, sc] of Object.entries(kid.scripts)) KS[id] = kidClean(id, sc.ops);
// 引きつぎの 文(数は Unity が 入れる)
{
  const o = KS.kid_crow; const i = o.findIndex(x => x.op === 'say' && /^……森で 過ごした/.test(x.t));
  if (i < 0) throw new Error('kidCarry say not found');
  o.splice(i, o.length - i, { op: 'kidCarry', note: 'kinri_story.js:902 finishKid の S.kidCarry(Lv・森で 得た お金)' });
}
add('kid_opening', hoist(KS.kid_opening), { from: 'kinri_story.js:875 prologue(幼いころ)→ sceneCapital → toForest' });
for (const id of ['kid_puru', 'kid_yata', 'kid_grin', 'kid_pokkleTalk', 'kid_pokkle', 'kid_rot_look', 'kid_iwao_sleep', 'kid_iwao', 'kid_egg_cold', 'kid_egg', 'kid_rune_lit', 'kid_ciel', 'kid_lux_wait', 'kid_lux', 'kid_crow'])
  add(id, hoist(KS[id]), { from: 'nk_data.js SCENE / kinri_story.js kinEvents・crowEvent' });
// しずく・光る 石:何個目かで 文が 変わり、どれを 倒したかの 旗が 付く → (個数 × 位置) の 台本に 分ける
for (let n = 1; n <= 3; n++) for (let i = 0; i < 3; i++) {
  add(`kid_rot_n${n}_i${i}`, KS['kid_rot_n' + n].map(o => (o.op === 'flag' && /^nk_rot_\d$/.test(o.k)) ? { op: 'flag', k: 'nk_rot_' + i, v: true } : o), { from: 'nk_data.js:374 S.rot(' + n + '個目)' });
  add(`kid_rune_n${n}_i${i}`, KS['kid_rune_n' + n].map(o => (o.op === 'flag' && /^nk_rune\d$/.test(o.k)) ? { op: 'flag', k: 'nk_rune' + i, v: true } : o), { from: 'nk_data.js:393 S.rune(' + n + '個目)' });
}
// 階に 着いた(下り 階段の 後):移動を 除いた 部分
for (const f of ['K1', 'K2', 'K3']) { const nx = kid.info.floors[f].next; add('kid_arrive_' + nx, stripMap(KS['kid_' + f + '_down']), { from: 'kinri_story.js:486 arrive / nk_data.js NKD.ARRIVE' }); }

// ---- 本編:闇に 堕ちた 仲間の 魔物(rec_nk.json)----
for (const [id, sc] of Object.entries(nk.scripts)) {
  const mon = sc.id.split('_')[1];
  const ops = clean(sc.ops).map(o => o.op === 'battle' ? Object.assign({}, o, { troopId: 'nk:' + mon }) : o);
  const j = ops.findIndex(o => o.op === 'join');
  ops.splice(j + 1, 0, { op: 'nkEq', id: mon, eq: sc.after.eq, note: 'nakama.js:202 bestGear(その 地方までの 店の いちばん 良い 物)の TK での 結果' });
  ops.push({ op: 'once', flag: 'bondTut', ops: [{ op: 'say', t: nk.info.bondTut }], note: 'nk_data.js NKD.reunion 初めての ときだけ' });
  add(id, hoist(ops), { from: 'nk_data.js:543 NKD.reunion(nakama.js:298 buildEvents)', nkAfter: sc.after });
}

// ---- きっかけ(TK の 条件を そのまま 書いた 表) ----
// 聖剣の 生まれ変わりを 後から 見る(nakama.js:3334・3335 awaken(true)):3階を 過ぎた 古い 記録/クリア済みの 地下。記録は rec_x4.js
{
  const x4 = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_x4.json'), 'utf8'));
  const T4 = (L) => L.flatMap(o => o.op === 'say' || o.op === 'narr' ? [o.t] : []); if (JSON.stringify(T4(x4.awaken_late)) !== JSON.stringify(T4(x4.awaken_late_ura))) throw new Error('awaken_late:魔城と 地下で 文が 違う');
  add('awaken_late', hoist(holy(clean(x4.awaken_late.filter(o => o.op !== 'case'), 'awaken_late'))), { from: 'nakama.js:3283 awaken(true)' });
  // 地下へ 初めて 入った 時は、入った 時の 話の あとに 続く
  for (const u of ['U0', 'U1', 'U2', 'U3', 'U4', 'U5']) S['enter_' + u].ops.push({ op: 'if', c: ['not', ['f', 'gzm']], ops: [{ op: 'run', id: 'awaken_late' }], note: 'nakama.js:3335' });
}

// カストで ガンツと 再会した とき:取りもどした 森の 仲間の 名を 挙げる(nk_data.js:567 payoffGanz。記録は 誰も 取りもどして いない 時)
{
  const L = fs.readFileSync(path.join(TK, 'js/nk_data.js'), 'utf8'), i0 = L.indexOf('NKD.payoffGanz = function'), body = L.slice(i0, L.indexOf('\n  };', i0));
  const q = [...body.matchAll(/t \+= (.*?);\n|t \+= (.*?);$/gm)].map(m => (m[1] || m[2])); if (q.length !== 3) throw new Error('payoffGanz の 文 ' + q.length);
  const [g1, g2, g3] = q.map(e => new Function('got', 'return ' + e)(['{nkGot}']).replace(/^\f/, '')); if (!g1.includes('{nkGot}が、')) throw new Error('payoffGanz 名前');
  let n = 0; const go = (A) => { for (let i = 0; i < A.length; i++) { const o = A[i]; if (o.op === 'say' && /^ガンツ「おれ、旅の 鍛冶屋から 聞いたんだ。/.test(o.t)) {
      A[i] = { op: 'if', c: ['nkgot', 1], ops: [{ op: 'say', t: g1, at: o.at }, { op: 'say', t: g2, at: o.at }, { op: 'if', c: ['not', ['nkgot', nk.info.order.length]], ops: [{ op: 'say', t: g3, at: o.at }] }], els: [o] }; n++; continue; }
    for (const k of ['ops', 'els']) if (Array.isArray(o[k])) go(o[k]); if (o.of) Object.values(o.of).forEach(go); if (o.branches) o.branches.forEach(b => b && go(b)); } };
  for (const id in S) go(S[id].ops); if (n !== 1) throw new Error('payoffGanz の 差しこみ先 ' + n);
}
// 白百合の 髪飾りを あずかって いる 時の 結末(shinen.js:516・nakama.js:5800 PIN)。髪飾りが ある/ない の 記録(rec_x5.json)の 差を そのまま 枝に する
{
  const x5 = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_x5.json'), 'utf8')), P1 = clean(x5.pin1), L = S.boss8.ops, KP = ['keep', 'hairpin'];
  const at = (A, re, f = 0) => { const i = A.findIndex((o, k) => k >= f && o.op === 'say' && re.test(o.t)); if (i < 0) throw new Error('髪飾り ' + re); return i; };
  const g0 = at(P1, /^\{H\}は、白百合の 髪飾りを 差し出した。/), g1 = at(P1, /今度こそ、ちゃんと 届けような/, g0), ug = at(P1, /^学院長ミラ「ううん。/); if (g1 - g0 !== 3) throw new Error('髪飾りを 渡す 文');
  const c = L.findIndex(o => o.op === 'choice' && /カリオス(トロ)?を 許しますか/.test(o.q)); if (c < 0 || L[c + 1].op !== 'actor') throw new Error('許しますか の 後');
  L.splice(c + 1, 0, { op: 'if', c: KP, ops: P1.slice(g0, g1 + 1) });
  const l0 = L.findIndex((o, k) => k > c && o.op === 'actor' && o.spr && o.spr.type === 's2_lily'), l1 = at(L, /^学院長ミラ「わたしも、ごめんね。/, l0); if (l0 < 0 || l1 - l0 > 6 || !/ごめん。」$/.test(L[l0 - 1].t)) throw new Error('こぼれ落ちる 白百合');
  const no = L.slice(l0, l1 + 1); L.splice(l0, no.length, { op: 'if', c: ['not', KP], ops: no, els: [P1[ug]] });
}
// U1 の 入り口:ヴァイスが いない 時は、はじめの 2文で 終わる(TK で @vice を 外して 流した 記録と 同じ)。新しい 記録に 枝が あれば そのまま
{ const L = S.enter_U1.ops; if (!L.some(o => o.op === 'case' && o.flag === '@vice')) { const i = L.findIndex(o => o.op === 'say' && o.t === 'ヴァイス「…………。」'), j = L.findIndex(o => o.op === 'say' && /左の 腕で、抱くからだ/.test(o.t)); if (i < 0 || j < i) throw new Error('U1 の 入り口');
  const s0 = L[i - 1].op === 'fol' ? i - 1 : i, b = L.slice(s0, j + 1); L.splice(s0, b.length, { op: 'case', flag: '@vice', of: { true: b }, ops: [] }); } }
// 場面の 途中で 同じ 旗が 立つ case は、始まりの 値で 選ぶ(StoryRunner の at0)。s2_recall・s2_kr は 場面の 中の 値で 変わるので 付けない(cmp_all.js で 両方 比べて 決めた)
{ const AT0 = new Set(['vxBone', 'evd_ev_t3_scrap_iron', 'vxLuxMet']); const g = o => { if (Array.isArray(o)) o.forEach(g); else if (o && typeof o === 'object') { if (o.op === 'case' && AT0.has(o.flag)) o.at0 = 1; Object.values(o).forEach(g); } }; for (const k in S) g(S[k].ops); }
// リリアに もう一度 話す(nakama.js:3044)
{
  const L = src('js/nakama.js'), m = /if \(F\.ura_lilia\) \{ await say\(F\.ura_iwao \? ('(?:[^'\\]|\\.)*') : ('(?:[^'\\]|\\.)*')\); return; \}/.exec(L); if (!m) throw new Error('リリア 2回目');
  add('ura_U4_again', [{ op: 'case', flag: 'ura_iwao', of: { true: [{ op: 'say', t: eval(m[1]) }] }, ops: [{ op: 'say', t: eval(m[2]) }] }], { from: 'nakama.js:3044 liliaEvent(ura_lilia の 後)' });
}
const TR = [];
TR.push({ script: 'opening', on: 'newgame', src: 'main.js prologue / shinen.js:708 / kinri_story.js:875(禁裏の森 済み扱い)' });
TR.push({ script: 'enter_F0_masha', on: 'enter', map: 'F0', flags: ['prologue'], notFlags: ['mashaJoin'], src: 'main.js:185 onMapEnter → npc2.js:136 mashaRescue' });
const TA = [[1, 1], [2, 3], [3, 5], [4, 7], [5, 9], [6, 12], [7, 14], [3, 16], [0, 11]];
for (const [r, q] of TA) TR.push({ script: `town${r}_s${q}`, on: 'enter', map: 'T' + r, step: q, src: 'main.js:188 townArrival / shinen.js:739 / nakama.js:579,4962' });
TR.push({ script: 'enter_D8_2', on: 'enter', map: 'D8_2', flags: ['sword'], notFlags: ['gzm', 'clear'], src: 'nakama.js:3328 (聖剣グランザイム awaken)' });
for (const f of ['D8_3', 'D8_4', 'D8_5']) TR.push({ script: 'awaken_late', on: 'enter', map: f, flags: ['sword'], notFlags: ['gzm', 'clear'], src: 'nakama.js:3334' });
TR.push({ script: 'vx_road', on: 'enter', mapPrefix: 'F', step: 17, flags: ['sword'], notFlags: ['vxJoin'], src: 'nakama.js:590 (黒槍に 負けた 後)' });
for (const u of ['U0', 'U1', 'U2', 'U3', 'U4', 'U5']) TR.push({ script: 'enter_' + u, on: 'enter', map: u, notFlags: ['ura_in_' + u], src: 'nakama.js:2971 arrive' });
for (const u of ['U0', 'U1', 'U2', 'U3', 'U4', 'U5']) TR.push({ script: 'awaken_late', on: 'enter', map: u, flags: ['clear'], notFlags: ['gzm'], src: 'nakama.js:3335' });
for (const e of info.EDATA) TR.push({ script: 'dir_' + e.id, on: 'enter', map: e.where, minStep: e.minStep, maxStep: e.maxStep == null ? 99 : e.maxStep, party: e.party, flags: ['prologue'].concat(e.clear ? ['clear'] : []), notFlags: ['evd_' + e.id, 'kid'], setFlag: 'evd_' + e.id, low: true, src: 'nakama.js:4846 DIRECTOR.check' });
for (let r = 0; r <= 7; r++) TR.push({ script: 'boss' + r, on: 'boss', boss: r, notFlags: ['boss' + r], src: 'shinen.js:725 bossEvent' });
TR.push({ script: 'boss8', on: 'boss', boss: 8, notFlags: ['boss8'], src: 'nakama.js:604 / shinen.js:481 finalBoss → ending' });
TR.push({ script: 'boss9', on: 'boss', boss: 9, notFlags: ['towerClear'], src: 'shinen.js:725 bossEvent(9) 虚無の王ゼロ' });
TR.push({ script: 'castle_stairs_locked', on: 'event', map: 'I0_castle', x: 17, y: 8, notFlags: ['clear'], src: 'nakama.js:2928 castleStairs' });
TR.push({ script: 'castle_stairs', on: 'event', map: 'I0_castle', x: 17, y: 8, flags: ['clear'], notFlags: ['ura_intro'], src: 'nakama.js:2928 castleStairs' });
TR.push({ script: 'castle_stairs_again', on: 'event', map: 'I0_castle', x: 17, y: 8, flags: ['clear', 'ura_intro'], src: 'nakama.js:2928 castleStairs' });
TR.push({ script: 'ura_U2_vx', on: 'event', map: 'U2', spr: 'vx', notFlags: ['ura_gaius'], src: 'nakama.js:3016 gaiusEvent' });
TR.push({ script: 'ura_U4_luna', on: 'event', map: 'U4', spr: 'ura', notFlags: ['ura_lilia'], src: 'nakama.js:3042 liliaEvent' });
TR.push({ script: 'ura_U4_again', on: 'event', map: 'U4', spr: 'ura', flags: ['ura_lilia'], src: 'nakama.js:3044' });
TR.push({ script: 'ura_U5_king', on: 'event', map: 'U5', boss: true, notFlags: ['ura_clear'], src: 'nakama.js:3069 kingEvent' });
TR.push({ script: 'ura_exit', on: 'event', map: 'U5', x: 18, y: 16, circle: true, flags: ['ura_clear'], src: 'nakama.js:2998 (U5 exitAt 18,16 は TK getMap("U5") の 実行時の 値)' });

// 地下 U4 の 下り階段:リリアの 話を 聞くまで 戻す(nakama.js:3169。座標は drmp の gated 階段)
TR.push({ text: (() => { const t = src('js/nakama.js'), k = "if (CUR.id === 'U4' && !FL().ura_lilia) { await say("; const a = t.indexOf(k) + k.length; let e = a + 1; while (t[e] !== "'") { if (t[e] === '\\') e++; e++; } return eval(t.slice(a, e + 1)); })(), on: 'event', map: 'U4', x: 18, y: 3, notFlags: ['ura_lilia'], src: 'nakama.js:3169' });
// 闇に 堕ちた 仲間(迷宮の 最後から 2つ目の 階。nkBack_<id> で 消える)
for (const id of nk.info.order) {
  const a = nk.info.at[id], base = { on: 'event', map: a.map, x: a.x, y: a.y, src: 'nakama.js:298 / nk_data.js:543' };
  TR.push(Object.assign({ script: `nk_${id}_memganz`, flags: ['nkMem'], party: ['ganz'], notFlags: ['nkBack_' + id, 'kid'] }, base));
  TR.push(Object.assign({ script: `nk_${id}_mem`, flags: ['nkMem'], notFlags: ['nkBack_' + id, 'kid'] }, base));
  TR.push(Object.assign({ script: `nk_${id}_new`, notFlags: ['nkBack_' + id, 'kid'] }, base));
}
// 幼いころの 序章
{
  const M = kid.info.maps;
  const ev = (script, map, p, flags, notFlags, src) => TR.push({ script, on: 'event', map, x: p.x, y: p.y, flags: flags || [], notFlags: notFlags || [], src });
  ev('kid_puru', 'K1', M.K1.nk.puru, [], ['nk_puru'], 'nk_data.js:321');
  ev('kid_yata', 'K1', M.K1.nk.yata, [], ['nk_yata'], 'nk_data.js:338');
  ev('kid_grin', 'K2', M.K2.nk.grin, [], ['nk_grin'], 'nk_data.js:350');
  ev('kid_pokkle', 'K2', M.K2.nk.pokkle, ['nk_rot_0', 'nk_rot_1', 'nk_rot_2'], ['nk_pokkle'], 'nk_data.js:366,383');
  ev('kid_pokkleTalk', 'K2', M.K2.nk.pokkle, [], ['nk_pokkle'], 'nk_data.js:366');
  const subsets = (arr) => arr.reduce((a, x) => a.concat(a.map(s => s.concat([x]))), [[]]);
  M.K2.nk.rot.forEach((p, i) => {
    ev('kid_rot_look', 'K2', p, [], ['nk_pokkleAsk'], 'nk_data.js:374');
    const others = [0, 1, 2].filter(k => k !== i);
    for (const sub of subsets(others)) ev(`kid_rot_n${sub.length + 1}_i${i}`, 'K2', p, ['nk_pokkleAsk'].concat(sub.map(k => 'nk_rot_' + k)), ['nk_rot_' + i].concat(others.filter(k => !sub.includes(k)).map(k => 'nk_rot_' + k)), 'nk_data.js:374');
  });
  M.K3.nk.rune.forEach((p, i) => {
    ev('kid_rune_lit', 'K3', p, ['nk_rune' + i], [], 'nk_data.js:393');
    const others = [0, 1, 2].filter(k => k !== i);
    for (const sub of subsets(others)) ev(`kid_rune_n${sub.length + 1}_i${i}`, 'K3', p, sub.map(k => 'nk_rune' + k), ['nk_rune' + i].concat(others.filter(k => !sub.includes(k)).map(k => 'nk_rune' + k)), 'nk_data.js:393');
  });
  ev('kid_iwao', 'K3', M.K3.nk.iwao, ['nk_rune0', 'nk_rune1', 'nk_rune2'], ['nk_iwao'], 'nk_data.js:402');
  ev('kid_iwao_sleep', 'K3', M.K3.nk.iwao, [], ['nk_iwao'], 'nk_data.js:402');
  ev('kid_egg', 'K3', M.K3.nk.egg, ['nk_iwao'], ['nk_kohaku'], 'nk_data.js:416');
  ev('kid_egg_cold', 'K3', M.K3.nk.egg, [], ['nk_iwao'], 'nk_data.js:416');
  ev('kid_ciel', 'K0', M.K0.nk.ciel, [], ['nk_ciel'], 'nk_data.js:431');
  for (const p of [M.K0.nk.lux, M.K0.nk.lux2]) { ev('kid_lux', 'K0', p, ['nk_ciel'], ['nk_lux'], 'nk_data.js:446'); ev('kid_lux_wait', 'K0', p, [], ['nk_ciel'], 'kinri_story.js:448'); }
  ev('kid_crow', 'K0', M.K0.bossAt, [], ['kinCrow'], 'kinri_story.js:715 crowEvent');
  // 下り 階段:その 階の 出来事が 済むまで 進めない(NKD.gateLine の 文)
  for (const f of ['K1', 'K2', 'K3']) {
    const d = M[f].down; for (const k of kid.info.floors[f].key) TR.push({ text: kid.info.gate[f][k], on: 'event', map: f, x: d.x, y: d.y, notFlags: ['nk_' + k], src: 'nk_data.js:277 gateLine / kinri_story.js:497' });
    const nx = kid.info.floors[f].next; TR.push({ script: 'kid_arrive_' + nx, on: 'enter', map: nx, flags: ['kid'], notFlags: ['nk_in_' + nx], src: 'kinri_story.js:486 arrive' });
  }
}

// ---- 通行止め・移動 ----
const blocks = [];
for (const b of info.barriers) blocks.push({ map: b.map, x: b.x, y: b.y, w: 1, h: 1, unlessFlag: 'boss' + b.boss, text: b.boss === 0 ? T.barrier0.text : T.barrier.text, kind: 'barrier', src: 'main.js:33 buildEvents / main.js:76 barrierMsg' });
const F7 = info.fields.F7, F0 = info.fields.F0;
blocks.push({ map: 'F7', x: F7.castle.x, y: F7.castle.y, w: 2, h: 2, unlessFlag: 'sword', script: 'castle_nosword', kind: 'castle', src: 'main.js:112,421 castleGate' });
blocks.push({ map: 'F0', x: F0.tower.x, y: F0.tower.y, w: 1, h: 2, minStep: 18, text: T.tower.text, kind: 'tower', src: 'main.js:113' });
const gates = [
  { map: 'F7', x: F7.castle.x, y: F7.castle.y, w: 2, h: 2, to: { map: 'D8_0', x: info.D8_0.x, y: info.D8_0.y, dir: 'down' }, firstScript: 'castle_gate', firstFlag: 'gateCut', src: 'main.js:112 / 421 castleGate' },
  { map: 'F0', x: F0.tower.x, y: F0.tower.y, w: 1, h: 2, to: { map: 'D9_0', x: info.D9_0.x, y: info.D9_0.y, dir: 'down' }, minStep: 18, src: 'main.js:113' }
];
// 迷宮の 出口の 魔法陣(ボスを 倒すと 現れる)
const exits = [];
for (const [id, d] of Object.entries(info.dungeons)) {
  if (!d.exitAt) continue; const r = +id.slice(1, id.indexOf('_'));
  const f = r === 9 ? 'F0' : r === 8 ? 'F7' : 'F' + r; const fd = info.fields[f]; const p = r === 9 ? fd.tower : r === 8 ? fd.castle : fd.dun;
  exits.push({ map: id, x: d.exitAt.x, y: d.exitAt.y, flag: 'boss' + r, q: T.dunExit.text, to: { map: f, x: p.x, y: p.y + 2, dir: 'down' }, src: 'main.js:70,125 leaveDungeon' });
}

const STORY = info.STORY;
// 「それぞれの その後」の 景色:文 → 場所(nakama.js EPAT)と、場所へ 移る 操作
const EPI = (() => {
  if (!extra.epi) { if (process.env.ALLOW_MISSING) { console.log('epi なし'); return undefined; } throw new Error('epi が 無い'); }
  const t = src('js/nakama.js'), a = t.indexOf('const EPAT = ') + 13, pat = eval(t.slice(a, t.indexOf('];', a) + 1)).map(([r, k]) => [r.source.split('|'), String(k)]);
  const views = {}; for (const [k, v] of Object.entries(extra.epi.views)) {
    // 記録は 前の 場所から 移った 差分なので、どこから 来ても 同じに なる よう そろえる:最後の 暗転から 後、人の 片づけと 見え方の 記録は 除き、薄暗さを 戻し、主人公を 隠す
    let L = v; const f = L.map((o, i) => o.op === 'fade' && o.a > 0 ? i : -1).filter(i => i >= 0).pop(); L = clean(L.slice(f)).filter(o => !['see', 'evs', 'exit', 'heroHide', 'fol'].includes(o.op));
    const m = L.findIndex(o => o.op === 'map'), at = L[0].at;
    if (m >= 0) L.splice(m + 1, 0, { op: 'heroHide', v: true, at: L[m].at }, { op: 'fol', list: [], at: L[m].at });
    if (!L.some(o => o.op === 'camTint')) L.splice(1, 0, { op: 'camTint', c: '#000', at }, { op: 'cam', k: 'tint', v: 0, ms: 10, at });
    L = L.filter(o => o.op !== 'unart' && !(o.op === 'view' && !o.pan)); L.splice(1, 0, { op: 'unart', at }, { op: 'view', pan: null, at });
    for (const o of L) if (o.op === 'actor') o.a = 'e' + o.a;   // 台本の 人物と 番号が 重ならない ように
    views[k] = L;
  }
  for (const [, k] of pat) if (!views[k]) throw new Error('epi view ' + k);
  return { pat, views, src: extra.epi.src };
})();
const out = {
  note: 'TK(dr_tk)を Playwright で 実行し、say/narrate/選択/加入/段階/旗 を 記録した 台本(Assets/Scripts/Story/Tools~ の rec_*.js・build_story.js)。文は TK の 表示どおり(fmt 後。{H} は主人公名。カリオス→カリオストロ・ボーンドラゴン→ボルカース の 改名済み)。',
  crownNames: STORY.CROWN_NAMES,
  steps: STORY.STEPS,
  synopsis: STORY.SYNOPSIS,
  partyTalk: STORY.PARTY_TALK,
  bossNames: info.bossNames,
  nkNames: nk.info.names,
  nkRace: (() => { const t = src('js/nk_data.js'), o = {}; for (const id of nk.info.order) { const m = new RegExp('\\n    ' + id + ": \\{ name: '([^']*)', race: '([^']*)'").exec(t); if (!m) throw new Error('race ' + id); o[id] = m[2]; } return o; })(),
  texts: Object.fromEntries(Object.entries(T).map(([k, v]) => [k, { text: v.text, src: `${v.file}:${v.line}` }])),
  triggers: TR, blocks, gates, exits,
  s2spots: ['portrait_first', 'fuda_nox', 'clinic_card'].map((k, i) => { const r = s2.scripts['s2_' + k]; return { id: ['portrait', 'fuda', 'clinic'][i], map: r.map, x: r.x, y: r.y, col: ['200,210,255', '255,225,150', null][i] }; }),
  epi: EPI,
  scripts: S
};
// ---- 舞台の 人物(rec_lib.js が 記録した actor/move/face/exit/emote)。World が 同じ 姿を 立たせる ----
//   sheet: Resources/TK/chars の 名前(TK の spr と 同じ 絵)。how: near(nearFree)/script(runScript の freeNear)/fixed/pass
//   fixed で、すぐ そばに 先に 立った near・script の 人物が いれば rel:{a,dx,dy}(その人物からの ずれ。npc2.js:144 の 魔物など)
{
  const CH = JSON.parse(fs.readFileSync(process.env.CHARS_INDEX || '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/TK/chars/index.json', 'utf8')).chars;
  const same = (a, b) => JSON.stringify(a, Object.keys(a).sort()) === JSON.stringify(b, Object.keys(b).sort());
  // false の 項目は 無いのと 同じ(glow:false・dark:false・float:false)
  const norm = (o) => { const r = {}; for (const [k, v] of Object.entries(o || {})) if (v !== false && v != null) r[k] = v; return r; };
  const sheetOf = (spr0) => {
    if (!spr0) return null; const spr = norm(spr0);
    if (spr.type === 'vx') { delete spr.id; if (!spr.helm && !spr.kneel) return 'chars/party_vice'; if (!spr.helm && spr.kneel) return 'chars/vx_kneel'; }   // 兜の ない ヴァイス = 仲間の 姿(TK drawVx)
    if (spr.type === 'person' && CH[spr.kind]) return 'chars/' + spr.kind;
    if (spr.type === 'char' && CH['party_' + spr.id]) return 'chars/party_' + spr.id;
    for (const [k, v] of Object.entries(CH)) { const s = norm(v.src); delete s.openT; if (same(s, spr)) return 'chars/' + k; }
    return null;
  };
  const missing = new Set(); let nAct = 0;
  // 透けていく 途中の 値(仮の 時計で 16〜70ms ごと)を 1 つに まとめる: {op:'alpha', a, v: 最後の 値, ms: かかった 時間}
  const packAlpha = (ops) => {
    const out = [];
    for (let i = 0; i < ops.length; i++) {
      const o = ops[i];
      if (!o || o.op !== 'alpha') { out.push(o); continue; }
      let j = i; const last = {}, first = {}, cnt = {};
      while (j < ops.length && ops[j] && ops[j].op === 'alpha') { const q = ops[j]; if (!(q.a in first)) first[q.a] = q.at; last[q.a] = q; cnt[q.a] = (cnt[q.a] || 0) + 1; j++; }
      for (const a of Object.keys(first)) { const q = last[a], n = cnt[a], span = (q.at || 0) - (first[a] || 0); out.push({ op: 'alpha', a, v: q.v, ms: n > 1 ? Math.round(span + span / (n - 1)) : 0, at: first[a] }); }
      i = j - 1;
    }
    return out;
  };
  const prep = (ops, alive) => {
    const packed = packAlpha(ops); ops.length = 0; ops.push(...packed);
    for (const o of ops) {
      if (!o || typeof o !== 'object') continue;
      if (o.op === 'spr' && o.spr && o.spr.type === 's2door') { o.op = 'prop'; o.open = o.spr.open; delete o.spr; continue; }
      if (o.op === 'spr' || o.op === 'evSpr') { o.sheet = sheetOf(o.spr); if (!o.sheet) missing.add(JSON.stringify(norm(o.spr))); continue; }
      if (o.op === 'heroSpr') { o.sheet = o.spr == null ? null : o.spr.type === 's2none' ? '' : sheetOf(o.spr); if (o.spr && o.sheet == null) missing.add(JSON.stringify(norm(o.spr))); delete o.spr; continue; }
      if (o.op === 'case') { for (const v of Object.values(o.of)) prep(v, new Map(alive)); prep(o.ops, alive); continue; }
      if (o.op === 'roam') {
        for (const s of o.spots) {
          for (const [k, q] of [['sheet', s.spr], ['sheetAfter', s.sprAfter]]) if (q && q.type !== 'glow') { s[k] = sheetOf(q); if (!s[k]) missing.add(JSON.stringify(norm(q))); }
          prep(s.first, new Map(alive)); if (s.again) prep(s.again, new Map(alive));
        }
        for (const z of o.zones) prep(z.ops, new Map(alive)); continue;
      }
      if (o.op === 'actor') {
        if (o.how === 'near' && !o.near) o.how = 'put';   // 回想から 戻って 置き直した 人(選び直しでは ない):主人公からの ずれの まま
        nAct++; o.sheet = sheetOf(o.spr); if (!o.sheet) missing.add(JSON.stringify(norm(o.spr)));
        if (o.how !== 'near' && o.how !== 'script') {
          for (const b of alive.values()) if ((b.how === 'near' || b.how === 'script') && Math.max(Math.abs(b.x - o.x), Math.abs(b.y - o.y)) <= 1) { o.rel = { a: b.a, dx: o.x - b.x, dy: o.y - b.y }; break; }
        }
        alive.set(o.a, o);
      } else if (o.op === 'exit') alive.delete(o.a);
      else if (o.op === 'choice' && o.branches) o.branches.forEach(br => prep(br, new Map(alive)));
      else for (const k of ['ops', 'first', 'repeat']) if (Array.isArray(o[k])) { if (o[k].length && Array.isArray(o[k][0])) o[k].forEach(br => prep(br, new Map(alive))); else prep(o[k], new Map(alive)); }
    }
  };
  for (const sc of Object.values(S)) if (sc && Array.isArray(sc.ops)) prep(sc.ops, new Map());
  if (EPI) for (const v of Object.values(EPI.views)) prep(v, new Map());
  console.log('arts', [...ARTS].sort().join(' '));
  console.log('actors', nAct, 'missing sheets', missing.size, [...missing].join(' '));
  if (missing.size) { fs.writeFileSync(path.join(__dirname, 'missing_sheets.json'), JSON.stringify([...missing].map(x => JSON.parse(x)), null, 1)); if (!process.env.ALLOW_MISSING) throw new Error('歩行シートが 足りない(missing_sheets.json): ' + missing.size); }
}
fs.mkdirSync(path.dirname(OUT), { recursive: true });
// 夜明けの カスト(town3_s16):操作を 返した あと、TK は 主人公が 町の 出口に 着くと (20,30) に 戻して 続ける。rec_main は 工房の 前(13,8)に 立った まま 進めた 記録なので、
// 出口まで 歩いた 記録(rec_exit.js)と 対に して、T3 の 位置と 向きを 置きかえる。台詞の 並びは 同じ(ここで 確かめる)
{
  const RX = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_exit.json'), 'utf8')), key = f => f.id + ',' + f.x + ',' + f.y, FM = new Map(), PM = new Map(), AM = new Map();
  const put = (M, k, v, w) => { const z = JSON.stringify(v); if (M.has(k) && M.get(k) !== z) throw new Error('出口の 対 ' + w + ' ' + k + ' ' + M.get(k) + ' ' + z); M.set(k, z); };
  let head = null;
  for (const r of RX) {
    const cut = (L, f) => L.slice(L.findIndex(f) + 1), A = cut(r.pair.forge, o => o.op === 'roam' && o.map === 'T3' && o.out), B = cut(r.pair.exit, o => o.op === 'EXIT'), txt = L => L.filter(o => o.op === 'say' || o.op === 'narr' || o.op === 'choice').map(o => o.t || o.q).join('|');
    if (txt(A) !== txt(B)) throw new Error('出口の 記録の 台詞が 違う');
    const h = B.findIndex(o => o.op === 'heroAt'); if (h < 1 || B[h - 1].op !== 'fade' || B[h].x !== 20 || B[h].y !== 30) throw new Error('出口の heroAt'); head = B.slice(h - 1, h + 1);
    // 台詞ごとに 区切り、その 時点の 並び・人物・場所を 対に する
    const seg = L => { const S = []; let c = { fol: null, act: [], pl: [], map: null }, m = 'T3', fol = null; for (const o of L) { if (o.op === 'map') { m = o.id; if (m === 'T3') c.map = o; } if (m === 'T3') { if (o.op === 'fol') fol = o.list; if (o.op === 'actor') c.act.push(o); if (o.op === 'place') c.pl.push(o); } if (o.op === 'say' || o.op === 'narr') { c.fol = m === 'T3' ? fol : null; S.push(c); c = { act: [], pl: [], map: null }; } } return S; };
    const X = seg(A), Y = seg(B); X.forEach((x, i) => { const y = Y[i];
      if (x.fol && y.fol && x.fol.map(f => f.id).join() === y.fol.map(f => f.id).join()) put(FM, x.fol.map(key).join(' '), y.fol.map(f => ({ x: f.x, y: f.y, dir: f.dir })), '仲間');
      if (x.act.length !== y.act.length || x.pl.length !== y.pl.length || !x.map !== !y.map) throw new Error('出口の 対の 数 ' + i);
      x.act.forEach((o, j) => put(AM, (o.spr.kind || o.spr.type) + ',' + o.rx + ',' + o.ry, Object.fromEntries(['x', 'y', 'rx', 'ry', 'dir'].map(k => [k, y.act[j][k]])), '人物'));
      x.pl.forEach((o, j) => put(PM, o.x + ',' + o.y, { x: y.pl[j].x, y: y.pl[j].y }, '場所')); if (x.map) put(PM, 'map', { x: y.map.x, y: y.map.y, dir: y.map.dir }, '地図'); }); }
  let n = 0; const get = (M, k) => { if (!M.has(k)) throw new Error('出口の 対が 無い ' + k); n++; return JSON.parse(M.get(k)); };
  const go = (L, s) => { for (let i = 0; i < L.length; i++) { const o = L[i];
    if (o.op === 'roam') { if (o.map === 'T3' && o.out) { s.on = s.t3 = true; L.splice(i + 1, 0, ...head.map(z => Object.assign({}, z, { at: o.at }))); i += 2; } continue; }
    if (o.op === 'map') { s.t3 = o.id === 'T3'; if (s.on && s.t3) Object.assign(o, get(PM, 'map')); continue; }
    if (s.on && s.t3) {
      if (o.op === 'fol') { const v = get(FM, o.list.map(key).join(' ')); o.list.forEach((f, j) => Object.assign(f, v[j])); }
      if (o.op === 'actor') { const v = o.spr.type === 'vx' && o.rx === -3 && o.ry === 0 && o.near; Object.assign(o, get(AM, (o.spr.kind || o.spr.type) + ',' + o.rx + ',' + o.ry)); if (v) { const F = L.slice(i + 1, i + 3); if (F[0].op !== 'face' || F[0].a !== 'hero' || F[1].op !== 'face' || F[1].a !== o.a) throw new Error('ヴァイスの 向き'); F[0].dir = 'up'; L.splice(i + 2, 1); } }
      if (o.op === 'place') Object.assign(o, get(PM, o.x + ',' + o.y));
    }
    if (o.op === 'case' || o.op === 'choice' || o.op === 'if') { const s0 = Object.assign({}, s); let z = s; for (const b of [...Object.values(o.of || {}), ...(o.branches || []), o.els, o.ops]) if (Array.isArray(b)) { const q = Object.assign({}, s0); go(b, q); z = q; } Object.assign(s, z); }
  } };
  go(S.town3_s16.ops, { on: false, t3: true }); if (n < 60) throw new Error('出口の 置きかえ ' + n); console.log('出口の 位置', n);
}
// vx_road の 並び:前の 記録は 控えの 仲間が 初めから 並んで いた。顔ぶれの 組ごとに 仲間を 集め直して 取った 記録(rec_vxc.js)から 置く
{ const L = [], r = require('./fol_vx')(S.vx_road.ops, JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_vxc.json'), 'utf8')).map(r => Object.assign(r, { rec: !r.rc && !r.ans.length })), L); const bad = L.filter(l => l.startsWith('分けられない')); if (bad.length || r.ins < 50) throw new Error('vx_road の 並び ' + JSON.stringify(r) + ' ' + bad.slice(0, 2).join()); console.log('vx_road の 並び', JSON.stringify(r)); }
// 町の 出口の 後の 並び(話す 時に 並ぶ・控えは 一人ずつ 出る)も、仲間を 集め直して 取った 記録(rec_exit3.json:回想を 見る・見ない・前に 見た、ルクスに 会った ことの 組も)から
{ const L = [], X = JSON.parse(fs.readFileSync(path.join(__dirname, 'rec_exit3.json'), 'utf8')).map(r => ({ met: r.met, rc: !!r.rc, rec: !r.rc && !r.ans.length, lux: r.add.includes('lux'), ciel: r.add.includes('ciel'), ops: r.pair.exit.slice(r.pair.exit.findIndex(o => o.op === 'EXIT') + 1) }));
  const r = require('./fol_vx')(S.town3_s16.ops, X, L, { from: o => o.op === 'roam' && o.map === 'T3' && o.out }); if (process.env.FOLLOG) fs.writeFileSync("fol_none_s16.txt", L.join("\n")); const bad = L.filter(l => l.startsWith('分けられない')); console.log('出口の 後の 並び', JSON.stringify(r), bad.length, bad.slice(0, 3).join(' | ').slice(0, 900)); if (bad.length || r.ins < 30) throw new Error('出口の 後の 並び'); }
// 操作を 返した 後の 置き直しの 向き:TK は put(x,y,'down')・PL.dir='down'(nakama.js:5643・5687・6007)。記録の 間は もう その 向きだったので 命令が 残らず、歩いた 向きの ままに なる
{ const DIR = { '侍女に 声を かけて、扉の 前へ 戻る': 'down', '扉を 開ける': 'down', '夜明けの カストを 出て、魔境の 東の 魔城へ': 'down' }; let n = 0;
  const go = L => { if (!Array.isArray(L)) return; for (let i = 0; i < L.length; i++) { const o = L[i]; if (!o || typeof o !== 'object') continue;
    if (o.op === 'roam' && DIR[o.goal]) { const j = L.findIndex((q, k) => k > i && k < i + 4 && q.op === 'heroAt'); if (j < 0) throw new Error('向き:heroAt が ない ' + o.goal); if (!(L[j + 1].op === 'face' && L[j + 1].a === 'hero')) { L.splice(j + 1, 0, { op: 'face', a: 'hero', dir: DIR[o.goal], at: L[j].at }); n++; } }
    if (o.of && typeof o.of === 'object') Object.values(o.of).forEach(go); [o.ops, o.els].forEach(go); if (Array.isArray(o.branches)) o.branches.forEach(go); } };
  for (const k of Object.keys(S)) go(S[k].ops); if (n < 15) throw new Error('操作の 後の 向き ' + n); console.log('操作の 後の 向き', n); }
// 塔の 主:誰も 話さないので 仲間は 付いて 来た 位置の まま(記録の 前の 枝の 並びが 残って いた。集め直して 取ると 命令は 無い)
{ const L = S.boss9.ops, n = L.filter(o => o.op === 'fol').length; if (n !== 1 || L[0].op !== 'fol') throw new Error('boss9 の 並び ' + n); L.shift(); }
// FORGEBOX 工房(I3_forge)の 小箱を 調べた あと:自分で 歩いた 後なので、付いて 来た 三人は いまの 位置の まま(keep)、
// 控えの リンと マーシャは 話す 時に 主人公の となりの 空きへ 出る(lay。nakama.js:7242)。rec_main は 歩かずに 進めた 記録なので 位置が 使えない
{
  let n = 0, ins = 0; const copy = o => JSON.parse(JSON.stringify(o));
  const go = (L, on) => { for (let i = 0; i < (L || []).length; i++) { const o = L[i]; if (o.op === 'roam' && o.map === 'I3_forge') on = true; else if (o.op === 'map' || o.op === 'heroAt') on = false;
    if (on && o.op === 'fol' && !o.fb) { o.fb = 1; n++;
      for (const f of o.list) { if (['ganz', 'salt', 'nox'].includes(f.id)) f.keep = 1; else if (['rin', 'masha'].includes(f.id)) f.lay = 1; else throw new Error('工房の 並び ' + JSON.stringify(f)); }
      // リンは 自分の せりふ(わたしの祈りも)の 前に 出る。マーシャは その 次の せりふの 前
      let k = i - 1; while (k >= 0 && !(L[k].op === 'say' || L[k].op === 'narr')) k--;
      if (k >= 0 && L[k].op === 'say' && L[k].t.startsWith('リン「わたしの祈りも')) { const c = copy(o); c.list = c.list.filter(f => f.id !== 'masha'); if (L[k].at != null) c.at = L[k].at; L.splice(k, 0, c); i++; ins++; } }
    for (const b of [...Object.values(o.of || {}), ...(o.branches || []), o.els, o.ops]) if (Array.isArray(b)) go(b, on); } };
  go(S.town3_s16.ops, false);
  const clean = L => { for (const o of L || []) { delete o.fb; for (const b of [...Object.values(o.of || {}), ...(o.branches || []), o.els, o.ops]) if (Array.isArray(b)) clean(b); } }; clean(S.town3_s16.ops);
  if (n < 3 || ins !== n) throw new Error('工房の 並び ' + n + '/' + ins); console.log('工房の 並び', n, ins);
}
// 火ばさみは ガンツの いる 側へ 向く(nakama.js:7575)/抱きとめられた 王妃は 横に なる(7598 s2arm。その 場の BEAT は 文の 前)
{
  let n = 0, m = 0;
  for (const id in S) { let g = null; { const G = new Set(), f = o => { if (Array.isArray(o)) o.forEach(f); else if (o && typeof o === 'object') { if (o.op === 'fol') (o.list || []).filter(z => z.id === 'ganz').forEach(z => G.add(z.x + ',' + z.y)); Object.values(o).forEach(f); } }; f(S[id].ops); if (id === 'vx_road') { if (G.size > 2 || [...G].pop() !== '8,19') throw new Error('vx_road の ガンツ ' + [...G]); const [x, y] = [...G].pop().split(',').map(Number); g = { x, y }; } }   // ガンツが 動かない 場面は 始まりの 位置
    const go = (L, k) => { for (let i = 0; i < L.length; i++) { const o = L[i];
    if (o.op === 'fol') g = (o.list || []).find(f => f.id === 'ganz') || g;
    if (o.op === 'case' || o.op === 'choice' || o.op === 'if') { const g0 = g; let g1 = g; for (const b of [...Object.values(o.of || {}), ...(o.branches || []), o.els, o.ops]) if (Array.isArray(b)) { g = g0; go(b); g1 = g || g1; } g = g1; }
    if (o.op === 'actor' && o.spr && o.spr.type === 's2_tongs') { { const nf = L.slice(i, i + 6).find(x => x.op === 'fol'), gz = nf && nf.list.find(z => z.id === 'ganz'); if (gz) g = { x: gz.x, y: gz.y }; if (id === 'town3_s16' && (!g || Math.abs(g.x - o.x) + Math.abs(g.y - o.y) !== 1)) g = { x: o.x - 1, y: o.y }; }   // 町の 出口:ガンツは (19,27)、火ばさみは (20,27)(rec_exit2・実機とも)
        // 同じ 間に ガンツが 火ばさみの 所へ 出る
      if (!g) throw new Error('火ばさみ:ガンツの 位置 ' + id + ' ' + i + '/' + L.length + ' ' + JSON.stringify(L.slice(Math.max(0, i - 12), i).map(x => [x.op, x.flag || x.a || x.t || '', x.list])).slice(0, 900)); const dx = g.x - o.x, dy = g.y - o.y, d = dx < 0 ? 'l' : dx > 0 ? 'r' : dy < 0 ? 'u' : 'd'; if (Math.abs(dx) + Math.abs(dy) !== 1) throw new Error('火ばさみ:ガンツが 隣に いない ' + id + JSON.stringify([g, o.x, o.y, L.slice(Math.max(0, i - 6), i + 6).map(x => [x.op, x.at, (x.t || '').slice(0, 10), (x.list || []).filter(z => z.id === 'ganz').map(z => z.x + ',' + z.y).join()])])); o.spr = { type: 's2_tongs_' + d }; o.sheet = 'chars/s2_tongs_' + d; n++; }
    if (id === 'boss8' && o.op === 'say' && /その 体を 抱きとめた/.test(o.t || '')) { const sel = L.slice(0, i).reverse().find(x => x.op === 'spr' && x.spr && x.spr.k === 'sel'); if (!sel) throw new Error('抱く 母'); L.splice(i++, 0, { op: 'spr', a: sel.a, spr: { type: 's2arm_sel' }, sheet: 'chars/s2arm_sel', at: o.at }); m++; }
  } }; go(S[id].ops); }
  if (n < 2 || m < 1) throw new Error('絵の 差しかえ ' + n + ' ' + m); console.log('火ばさみ', n, '抱く 絵', m);
}
// 逃げられる 戦い(TK で boss では ない もの)。逃げた あとの 道:マーシャは 文を 出して 去り、また 近くで 会う/影は 勝ったのと 同じ/森は そこで 終わる
{
  let n = 0;
  for (const id in S) { const go = (L) => { for (let i = 0; i < L.length; i++) { const o = L[i];
    if (o.op === 'battle' && !o.boss && o.troopId !== 's2:duel') {
      n++;
      if (o.troopId === 's2:shadow') o.esc = 'win';
      else if (/^kid_(puru|rot)/.test(id)) o.esc = [];
      else if (id === 'enter_F0_masha') {
        const ex = L.slice(i + 1).filter(x => x.op === 'exit'), mons = ex.filter(x => x.a !== 'a1'), me = ex.find(x => x.a === 'a1'), sp = /mons\.forEach\(exitActor\); faceTo\(masha, PL\);\s*if \(res !== 'win'\) \{ await say\('((?:[^'\\]|\\.)*)'\); exitActor\(masha\); return; \}/.exec(src('js/npc2.js'));
        if (mons.length !== 2 || !me || !sp) throw new Error('マーシャの 逃げ道');
        o.esc = mons.map(x => ({ op: 'exit', a: x.a })).concat([{ op: 'say', t: eval("'" + sp[1] + "'") }, { op: 'exit', a: 'a1' }]);
      } else throw new Error('逃げ道の 決まって いない 戦い ' + id);
    }
    for (const k in o) if (k !== 'esc' && o[k] && typeof o[k] === 'object') walk(o[k]); } };
    const walk = (v) => { if (Array.isArray(v)) { if (v.some(x => x && x.op)) go(v); else v.forEach(x => x && typeof x === 'object' && walk(x)); } else Object.values(v).forEach(x => x && typeof x === 'object' && walk(x)); };
    go(S[id].ops); }
  console.log('逃げられる 戦い ' + n);
}
fs.writeFileSync(OUT, JSON.stringify(out));
console.log('scripts', Object.keys(S).length, 'triggers', TR.length, 'bytes', fs.statSync(OUT).size);
for (const k in T) console.log(k, T[k].file + ':' + T[k].line, JSON.stringify(T[k].text).slice(0, 80));
