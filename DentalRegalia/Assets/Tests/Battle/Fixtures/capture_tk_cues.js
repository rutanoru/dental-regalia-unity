// 戦闘の 効果音・アニメ・待ちを TK から 取る(tk_cues.json)。capture_tk_battle.js と 同じ 再生に、se / playAnim / fxAt / wait の 記録を 足した もの。
// 実行: export NODE_PATH=$(npm root -g); node capture_tk_cues.js(TK を 配信中に。BASE は Tools/export/lib.js)
//  印: *se 名 / *anim 名 相手(e番号 か a番号) 大きさ / *fx 形 相手 / *wait ms / *pause ms / *me 曲 / . は 文 1行
const fs = require('fs'), path = require('path'), os = require('os');
let s = fs.readFileSync(path.join(__dirname, 'capture_tk_battle.js'), 'utf8');
const rep = (a, b) => { if (!s.includes(a)) throw new Error('置きかえる 所が ない: ' + a); s = s.replace(a, () => b); };
rep("require(process.env.LIB || path0.resolve(__dirname, '../../../../../Tools/export/lib.js'))", `require(${JSON.stringify(path.resolve(__dirname, '../../../../../Tools/export/lib.js'))})`);
rep("path0.join(__dirname, 'tk_expected.json')", JSON.stringify(path.join(__dirname, 'tk_cues.json')));
rep("require(process.env.SCEN || path0.join(__dirname, 'scenarios.json'))", `require(${JSON.stringify(path.join(__dirname, 'scenarios.json'))})`);
// 表:技・呪文・道具・敵の 技と、絵の 名前
rep('const replays = [];', `const replays = [];
  const table = await p.evaluate(() => { const o = { animN: ANIM_N, atk: ATK_ANIM, act: {} }; for (const [k, D] of [['spell', GD.SPELLS], ['skill', GD.SKILLS]]) for (const id in D) o.act[k + ':' + id] = spellAnim(D[id]);
    o.items = Object.keys(GD.ITEMS).filter(i => ['heal', 'mp', 'elixir', 'cure', 'revive'].includes(GD.ITEMS[i].kind)); o.eacts = Object.keys(GD.EACTS); return o; });
  for (const k of Object.keys(table.act).concat(table.items.map(i => 'item:' + i))) SCEN.push({ name: 'one ' + k, one: k, seed: 77, r: 3, party: [['hero', 70], ['rin', 70], ['ganz', 70], ['nox', 70]], enemies: [], items: Object.fromEntries(table.items.map(i => [i, 9])), dead: 'nox', policy: 'one', escape: Array.from({ length: 70 }, (_, i) => i + 2) });
  for (const k of table.eacts) if (k !== 'split') SCEN.push({ name: 'eact ' + k, eact: k, seed: 78, r: 3, party: [['hero', 70], ['rin', 70], ['ganz', 70], ['nox', 70]], enemies: [], policy: 'guard', escape: Array.from({ length: 70 }, (_, i) => i + 5) });`);
rep("const troop = sc.gen", `const mob = GD.MONSTERS.filter(m => m.reg === 3 && !m.metal); const own = sc.one ? [mob[0], mob[0], mob[1]].map(d => mkEnemy(d, 3)) : sc.eact ? [mob[0], mob[0], mob[1]].map(d => mkEnemy(Object.assign({}, d, { acts: [sc.eact], mp: 200 }), 3)) : null;
        if (sc.dead) S.mem[sc.dead].hp = 0;
        const troop = own ? own : sc.gen`);
rep("const atk = { type: 'attack', m, t: firstAlive() };", `if (sc.policy === 'guard') return { type: 'defend', m };
          if (sc.policy === 'one') { if (m.id !== 'hero') return { type: 'defend', m }; const [type, id] = sc.one.split(':'), q = (type === 'item' ? GD.ITEMS : type === 'skill' ? GD.SKILLS : GD.SPELLS)[id]; m.mp = 400;
            return { type, m, id, t: q.kind === 'revive' ? battleM().find(x => x.hp <= 0) : type === 'item' || q.tgt === 'ally' ? lowAlly() : q.tgt === 'group' ? groups()[0] : ['enemy', 'random'].includes(q.tgt) ? firstAlive() : null }; }
          const atk = { type: 'attack', m, t: firstAlive() };`);
rep("window.se = function () { };   // 合成音の", `const who = (x, y) => { const i = BT.en.findIndex(e => e.x === x && e.y - e.img.height / 2 === y); if (i >= 0) return 'e' + i; const j = BT.ap.findIndex(p => (p.cx || p.x) === x && p.y + 20 === y); return 'a' + j; };
        window.se = n => { LOG.push('*se ' + n); }; window.playAnim = (n, x, y, k) => { if (!ANIM_N[n]) return 0; LOG.push('*anim ' + n + ' ' + who(x, y) + ' ' + (k || 1)); return ANIM_N[n] * 50; }; window.fxAt = (k, x, y) => { LOG.push('*fx ' + k + ' ' + who(x, y)); }; window.me = async n => { LOG.push('*me ' + n); }; window.BWAIT = async ms => { LOG.push('*pause ' + ms); };
        // 合成音の`);
rep("window.setTimeout = function (f) {", "window.setTimeout = function (f, ms) { if (ms > 16) LOG.push('*wait ' + Math.round(ms));");
rep("window.blog = async function (t) { LOG.push(t);", "window.blog = async function (t) { LOG.push('.');");
rep("if (T > 80) throw new Error('長すぎる');", "if (T > 80) throw new Error('長すぎる'); LOG.push('#' + T); ");
rep("LOG.push('#' + T + ' kt'", "if (0) LOG.push('#' + T + ' kt'");
rep("JSON.stringify({ generatedFrom: 'http://127.0.0.1:8791/index.html (TK)', tables, replays })", "JSON.stringify({ table, replays: replays.map(r => ({ sc: /^(one|eact) /.test(r.scenario.name) ? r.scenario : undefined, name: r.scenario.name, error: r.error, result: r.result, log: (r.log || []).join('\\n') })) })");
const f = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'cues')), 'cap.js'); fs.writeFileSync(f, s); require(f);
