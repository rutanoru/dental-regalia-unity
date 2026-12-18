# デンタルレガリア Unity移植 — 計画と分担

元: ツクール版(TK) HTML5/JS 版 `/home/user/work/dr_tk`(読み取り専用。絶対に書き換えない)。
先: Unity 6000.7.1f1 / URP / WebGL / HD-2D(3D空間 + 2Dドット絵のビルボード + 被写界深度・ブルーム・ライティング)。
プロジェクト: `/home/user/dental-regalia-unity/DentalRegalia`

## 方針
- 内容(マップ・人物・台詞・敵・数値)は TK から機械的に書き出したデータを使う。作り話で埋めない。
- 見た目は TK の絵素材をそのまま使い、3D 空間での立て方・光・影・ぼかしで HD-2D に仕上げる。
- 第1段階(縦切り): タイトル → 王都(T0)を歩く・人と話す → 外のフィールド → 敵と戦う → 戻る。

## データ書き出し形式(StreamingAssets ではなく Assets/Resources/TK/ 以下。WebGL で同期読み込みできるため)
`Assets/Resources/TK/`
- `maps/<id>.json` (TextAsset)
  ```
  { "id","name","kind": "town|field|dungeon|room|castle|...", "w","h", "ts":48,
    "pass": "w*h 文字。'1'=歩ける '0'=壁",           // TK の passable(x,y) を全マスで評価
    "ground": "maps/<id>_ground",                      // 地面だけの絵(Texture, 1px = 1/48 マス)
    "objects": [ { "sprite":"maps/<id>_o<N>", "x":px, "y":px, "w":px, "h":px,   // 切り抜いた絵の左上(マップ画素座標)
                   "footY": px,                       // 足元(この行で地面に立てる)
                   "layer":"stand|flat|upper" } ],     // stand=立てる / flat=地面に貼る / upper=屋根など上層
    "events": [ { "x","y","dir","sprite":"chars/<key>","npc":bool,"lines":["..."], "kind":"npc|door|chest|transfer|..", "to":{"map","x","y"} } ],
    "bgm": "...", "encounter": { "region":n, "rate":n } }
  ```
- `chars/<key>.png` 歩行シート(TK の MV 形式 3列×4行、下・左・右・上)。`chars/index.json` にキー一覧と1コマの大きさ。
- `enemies/<name>.png` 戦闘絵(右向き)。`data/monsters.json` `data/bosses.json` `data/party.json` `data/items.json` `data/skills.json`(TK の GD をそのまま JSON 化できる部分)。
- `battlebacks/<n>.png`

## Unity 側の構成(フォルダごとに担当を分ける。他担当のフォルダは書き換えない)
- `Assets/Scripts/Core/`   … 起動・シーン遷移・入力(キーボード＋タッチ)・セーブ・データ読み込み(DataStore)
- `Assets/Scripts/World/`  … マップ生成(HD-2D)、プレイヤー移動(マス単位)、カメラ、NPC、会話の起動
- `Assets/Scripts/Battle/` … 戦闘(TK の battle.js の計算式を移植)
- `Assets/Scripts/UI/`     … 会話窓・メニュー・タイトル・戦闘UI(uGUI + TextMeshPro、日本語フォント)
- `Assets/Rendering/`      … ボリューム設定(HD2D_Profile)、マテリアル、シェーダ
- `Tools/export/`          … TK から書き出す Node/Playwright スクリプト

## 守ること
- `manifest.json` を手で書き換えない(パッケージは unity-package-management の手順で)。
- `OnGUI` を使わない。URP のシェーダ名(Universal Render Pipeline/...)を使う。
- コミットは統括(私)が行う。各担当はコミットしない。
- 確認は `unity command console status` でエラー0件、`unity command script eval` で状態を読む。
