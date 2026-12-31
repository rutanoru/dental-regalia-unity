// 依頼(QX)・町を 歩く 人を Assets/Resources/Story/qx.json に。中身は TK 実行後(dump_qx.js)と nakama.js の WDATA・STEP_GIVER・SIDE_META。
'use strict';
const fs = require('fs');
const d = JSON.parse(fs.readFileSync(__dirname + '/qx_dump.json', 'utf8'));
const src = fs.readFileSync('/home/user/work/dr_tk2/js/nakama.js', 'utf8');
const at = src.indexOf('const QDATA = [');
const lit = (k, end) => { const i = src.indexOf(k, at); const a = src.indexOf('=', i) + 1; const e = src.indexOf(end || ';\n', a); return eval('(' + src.slice(a, e) + ')'); };
const CH = fs.readdirSync('/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/TK/chars').filter(f => f.endsWith('.bytes')).map(f => f.slice(0, -6));
const noSheet = new Set();
for (const v of Object.values(d.place)) for (const e of v) { e.sprite = 'chars/' + (CH.includes(e.look) ? e.look : (noSheet.add(e.look), 'npc1')); }
const out = {
  note: 'TK nakama.js:4316-4700 依頼(QX)・町を 歩く 人。置き場所は TK の buildEvents を 全件 受けた 状態で 動かした 結果(TK は 町の 空きマスから 決まった 順で 選ぶ)。',
  src: 'nakama.js:4316-4700',
  quests: d.quests, walkers: lit('const WDATA = '), place: d.place, choose: d.choose, props: d.props, poles: d.poles, regions: d.regions,
  stepGiver: lit('const STEP_GIVER = '), sideMeta: (() => { const i = src.indexOf('const SIDE_META = ', at); const a = src.indexOf('{', i); const e = src.indexOf('\n  };', a); return eval('(' + src.slice(a, e + 4) + ')'); })(),
  noSheet: [...noSheet],
  // 本編の 行(main.js:9 fixDir を 通した 目標)
  goals: require('/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/story_events.json').steps.map(s => (function fixDir(s) { return String(s).replace(/南東|北東/g, '東').replace(/西の橋を渡って/g, '東の橋を渡って').replace(/西の橋の結界/g, '東の道の結界').replace(/北の火山帯/g, '東の火山帯').replace(/南の橋を越えて峡谷を進めば/g, '東の雪原を抜けて峡谷に入れば').replace(/西の長い橋/g, '東の長い橋'); })(s.goal))
};
const OUT = '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/qx.json';
fs.writeFileSync(OUT, JSON.stringify(out, null, 1));
console.log('qx.json', fs.statSync(OUT).size, 'noSheet', [...noSheet].join(','), Object.keys(out.walkers).length, Object.keys(out.sideMeta).length);
