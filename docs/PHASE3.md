# 第3段階: ツクール版の大改修を Unity 版へ写す(統括の取り決め。全担当が必ず読む)

元: `/home/user/work/dr_tk2`(git あり。`git log -p` で変更が追える)= 公開中のツクール版 = http://127.0.0.1:8791 と 8792(同じ中身)。**読むだけ。書き換えない。**
比べる相手: `daa0664`(改修の前。いまの Unity 版が写している版)。`git diff daa0664..HEAD -- js data index.html`(nakama.js の長い 1 行は除いて読む)。
先: `/home/user/dental-regalia-unity/DentalRegalia`。`docs/PHASE2.md` の「共通の決まり」と「確定した署名」は そのまま有効。

## 目標
改修後のツクール版の **物語・依頼・戦闘・画面・曲・地図・挿絵** が、Unity 版でも同じように遊べること。
HD-2D の見せ方(光・奥行き・ぼかし・カメラ)は Unity の良さを生かす。文と数値は TK が正。作り話や、写していないのに「写した」と書くことはしない。

## 分担(ほかの担当のフォルダは書かない。必要なら SendMessage で相手か main に頼む)
| 担当 | 中身 | 書いてよい場所 |
|---|---|---|
| 物語 | 台本の取り直し(rec_*.js)、文の直し、途中で操作を返す場面(ROAM/BEAT)、遊べる回想「あの夜」、依頼・サイド・交流・絆・町の人の新しい文と選ぶ依頼、挿絵の出る頁の指定 | `Assets/Scripts/Story/`、`Assets/Resources/Story/` |
| 戦闘 | 予兆と応手・ボスの芸と段階・弱点・役割つきの隊・状態の札・MP の回復と節約・敗北後の「もう一度」・遭遇の間隔・出題の既定・難易度の数値・自動送り。戦闘画面(縦も)。TK の勝率表との照合 | `Assets/Scripts/Battle/`、`Assets/Tests/Battle/`、`Assets/Scripts/UI/BattleHud*.cs` `TacticScene.cs`、`Assets/Scripts/World` の遭遇判定だけは main に頼む |
| 画面と音 | メニュー・装備比較・買い戻し・ちず・目的の案内と方角・会話窓(挿絵の間は下端に薄く)・縦持ち・パッド・学習記録。曲:TK の曲の割り当て(AU の表・場面の曲・or_ と利用者の曲の使い分け)と環境音 | `Assets/Scripts/UI/`(上の戦闘分を除く)、`Assets/Scripts/Audio/`、`Assets/Scripts/Core/`、`Assets/StreamingAssets/audio/`、`Tools/audio/` |
| 見た目 | 新しい地図の書き出し結果の検分と World 側の直し、場面絵 22 枚・カリオスの顔・リリアの立ち絵と歩行、挿絵の表示係(下記)、花の泉・門・広間・輪などの場面の絵、光、遭遇判定の受け口 | `Assets/Scripts/World/`、`Assets/Resources/TK/scene/`(新設)、`Assets/Rendering/`、`Tools/export/` |
| 統括 | 地図とデータの書き出しの実行、WebGL ビルド、通し確認、git、公開 | 上記以外 |

## 担当の間の約束
- 挿絵の表示係(見た目が作る。すぐ中身なしの形だけ先に置くこと):
  `DentalRegalia.World.SceneArt`(static)`void Show(string key)` / `void Hide()` / `bool IsShowing` / `static event Action<bool> Changed`。
  key は TK の `s:zero` の `zero`。縦持ちの左右の動き(ART の [縦%, 始め%, 終わり%])は表示係の中で行う。画面は会話窓の下・地図の上。
  物語は台本の操作 `{"op":"art","key":…}` / `{"op":"unart"}` で呼ぶ。画面と音は `Changed` で会話窓を薄くする。
- 地図の `.drmp` と `Resources/TK/data` は統括が書き出す(`Tools/export/run_all.sh` の流れ)。書き出しの道具の不具合は見た目が直す。直したら統括に「どの地図を取り直すか」を伝える。
- 敗北後の「もう一度」は、`GameFlow` の旗や物語の状態を**戦闘の前の値に戻すのではなく、箱を保ったまま**扱う(TK で旗が消える重い不具合が出た所。TK の a1339e4 を読む)。
- 古い保存:いまの Unity 版の保存が読めること。

## 機械の使い方(メモリ 16GB・4 コア。落ちたことがある)
- Unity Editor は起動ずみの 1 つだけ。起動・終了・ビルドは統括だけ。`unity command console clear` は使わない。すべての `unity command` に `--caller plugin --skill unity-cli`。
- Play・試験は `SCR/lock.sh take <担当名>` → 終わったらすぐ `drop`(SCR=/tmp/claude-0/s/961023552967/scratchpad)。1 回の持ち時間は長くても 8 分。
- 1 人が同時に開くブラウザは 1 つ。重い検査は 1 分ほどに区切る。
- コンパイルが通らない状態を残さない。ほかの担当の未完成が原因なら、触らずに相手へ伝える。
- git のコミットは統括だけ。

## 報告(日本語・短く)
1. 写したもの 2. 写していないもの・簡略にしたものと理由 3. 確かめた方法と結果(試験の数、見た画面のパス)4. 残る不安。

## 連絡先(直接やり取りしてよい)
物語 a2f5f5102f75b5c60 / 戦闘 a99e66530047179cd / 画面と音 ada00ffd4ba84c789 / 見た目 aa6c4dca003f5921e
