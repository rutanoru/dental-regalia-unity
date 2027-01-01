// ツクール版の 効果音(se/*.mp3)を 1つに まとめる。mp3 は 手を 加えない。
//   node pack_se.js <ツクール版のフォルダ>  → Assets/Resources/TK/rtp/se.bytes(無ければ Sfx は 合成音 Resources/Audio/se.bytes で 鳴らす)
// 形式: "DRSM" | u32 件数 | (u8 名前長 | 名前 | u8 ファイル番号)×件数 | u32 ファイル数 | (u8 名前長 | 名前 | f32 大きさ | u32 長さ)×ファイル数 | mp3 を 順に
const fs = require('fs'), path = require('path'), D = process.argv[2], OUT = path.join(__dirname, '../../DentalRegalia/Assets/Resources/TK/rtp');
const core = fs.readFileSync(path.join(D, 'js/core.js'), 'utf8'), get = n => eval('(' + core.match(new RegExp('const ' + n + ' = (\\{.*?\\});'))[1] + ')');
const F = get('SE_FILE'), G = get('SE_GAIN'), files = [...new Set(Object.values(F))];
const u8 = n => Buffer.from([n]), u32 = n => { const b = Buffer.alloc(4); b.writeUInt32LE(n); return b; }, f32 = n => { const b = Buffer.alloc(4); b.writeFloatLE(n); return b; }, str = s => Buffer.concat([u8(s.length), Buffer.from(s, 'ascii')]);
const data = files.map(f => fs.readFileSync(path.join(D, 'se', f + '.mp3'))), names = Object.keys(F), out = [Buffer.from('DRSM'), u32(names.length)];
for (const n of names) out.push(str(n), u8(files.indexOf(F[n])));
out.push(u32(files.length)); files.forEach((f, i) => out.push(str(f), f32(G[f] || 1), u32(data[i].length)));
const b = Buffer.concat(out.concat(data)); fs.mkdirSync(OUT, { recursive: true }); fs.writeFileSync(path.join(OUT, 'se.bytes'), b);
// 照合用(名前 → ファイル・大きさ・長さ)。素材は 入らないので コミットして よい
fs.writeFileSync(path.join(__dirname, '../../DentalRegalia/Assets/Tests/Battle/Fixtures/tk_se.txt'), names.map(n => [n, F[n], G[F[n]] || 1, data[files.indexOf(F[n])].length].join(' ')).join('\n') + '\n');
console.log(names.length + ' の名前、' + files.length + ' 本、' + b.length + ' バイト');
