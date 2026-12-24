# 物語の 台本の 取り直し(TK → story_events.json)

TK(ツクール版、`/home/user/work/dr_tk`)を Playwright で 実際に 動かして、出来事を 記録する。
TK を 直したら、次の 1 本で 台本を 全部 取り直せる。

```
bash Assets/Scripts/Story/Tools~/rerecord.sh [TK の フォルダ]
```

- 既定の TK は 公開版 `/home/user/work/dr_tk`。TK は 読むだけで、書きかえない。
- TK を `http://127.0.0.1:8791` で 配信する(配信中なら それを 使う。いなければ 立てて、終わりに 止める)。ポートは `PORT=` で 変えられる。
- 用意する もの: node と playwright(chromium)、python3 と Pillow。`NODE_PATH` が 無ければ `npm root -g` を 使う。
- 記録は 作業フォルダ(`WORK=`、既定は `/tmp/dr_rerecord.*`)に 残る。`rec_*.json` が 生の 記録。

## 流れ

1. `rec_main.js` → `rec_extra.js` → `rec_kid.js` → `rec_nk.js` を この 順に 流す。rec_main の 書く `state_*.json` を rec_extra が 読む。
2. `build_story.js` で 台本に まとめる。1 回目は `ALLOW_MISSING=1` で 流し、歩行シートの 無い 人物を `missing_sheets.json` に 書く。
3. 足りない シートが あれば `Tools/export/export_actor_sheets.js missing_sheets.json` で TK の 描画から 書き出す。
   書き出した 絵は `pack_textures.py` で `.bytes` に 詰める。`chars/index.json` と `data/feet.json` には 足すだけで、今ある 項目は 消さない。
4. `build_story.js` を もう 1 度 流し、`Assets/Resources/Story/story_events.json` に 書く。シートが まだ 足りなければ ここで 止まる。
5. 試験の 基準 `story_events.noactor.json` を 作り直す。人物・演出の 命令と、時刻 `at`、溶暗・閃光・揺れの `ms` を 抜いた もの。
   台詞や 旗などが 前の 基準から 変わった 台本の id を 表示するので、TK の 直しと 合っているか 確かめる。
6. Unity に 取りこませる(`AssetDatabase.Refresh`)。

取り直した あとは World の 試験と Story の 試験を 流す。そのあと Play で `WorldActorProbe.Start()` と
`WorldActorProbe.Start(null, true)` を 流す。後者は 選択の 全ての 道と、主人公の 入り方を 変えた 始まりで 試す。

## 記録する もの(rec_lib.js)

- 時計: TK の setTimeout と performance.now を 仮の 時計に 差しかえる。台詞・問い・選択は 読む 間 3000ms と して 進める。
  どの 命令にも `at`(台本の 始まりからの ms)が 付く。Unity は この `at` に 合わせて 待つ。これで、二人が 並んで 歩く(walkp)・
  カメラ・効果が TK と 同じ 間合いで 重なる。台詞の 後は `at + 3000` から 数え、選択・戦闘・場所移りの 後は 次の `at` に 合わせ直す。
- 人物: `actor`(置き方 how = near / script / rel / fixed / put)、`move`、`face`、`exit`、`emote`、`place`、`spr`(絵の 差しかえ)、
  `alpha`(透け。続けて 変わる 所は {v, ms} に まとめる)、`heroAt`、`heroHide`、`fol`(仲間の 並び)、`evSpr`(マップの 人の 絵)。
- 舞台: `stage`(マップを 読み直さずに 場面を 差しかえる。白の 門の 底 WGATE)。
- カメラ: `cam`(k = w 注目点 / z 寄り / lb シネマ帯 / tint 色味、v、ms、focus)、`camTint`、`camScript`。
  `fade`、`flash`、`shake` にも `ms` が 付く。

`merge_actor_rec.py` は、前の 記録(人物の 命令の 無い 版)に 新しい 記録の 人物・演出・時刻だけを 重ねる 道具。
台詞を 1 字も 変えずに 演出だけを 足した ときに 使った。TK の 文を 直した ときは 使わない(上の 1 本で 全部 取り直す)。
