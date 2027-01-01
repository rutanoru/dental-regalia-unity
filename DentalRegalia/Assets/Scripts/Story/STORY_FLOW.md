# 物語の進行(STORY_FLOW)

TK(`/home/user/work/dr_tk2`。物語を作り直した版)の本編 step 0〜18 と後日譚を、Unity でどう進めるかをまとめる。
幼いころの序章〈禁裏の森〉(K1→K2→K3→K0)も扱う。
文はすべて TK を Playwright で実際に動かして記録したもので、Story 担当が書いた文は 1 つもない。
記録した時点で TK の実行時の書き換え(`fmt` の FIX、カリオス→カリオストロ、ボーンドラゴン→ボルカース)は済んでいる。

## ファイル

| ファイル | 役目 |
|---|---|
| `Assets/Resources/Story/story_events.json` | 台本 87 本(うち幼いころ 37 本)、発火条件(triggers)、通行止め(blocks)、門(gates)、出口の魔法陣(exits)、章・目的・あらすじ・仲間との会話・TK の文(texts)。**Story が使うのはこのファイル。** Export の `Resources/TK/data/story.json` はまだ無く、台本には使わない(章や目的は同じ値。UI はそちらを使ってよい) |
| `StoryDirector.cs` | World から呼ばれる窓口:`IsBusy`、`OnMapEnter`、`TryHandle`、`LinesFor`、`IsBlocked`、`BlockedMessage`、`OnBossBeaten`。ほかに `ChapterTitle`、`Goal` |
| `StoryRunner.cs` | 台本を順に動かす。`LiveStage` は DialogueService、ChoiceService、StoryScreen(黒幕)、World の移動、`GameFlow.StartBattle` を使う。`HeadlessStage` は試験用 |
| `StoryState.cs` | 状態を変える操作:step、旗、冠、加入、離脱、道具、装備、だいじなもの、お金、全快、聖剣の生まれ変わり、幼いころの入りと終わり(`kid` の旗)、ガンツの引きつぎ |
| `StoryAudio.cs` | 台本の `bgm` / `me` / `se` を AudioDirector・Sfx へ。台本の戦闘の間と、台本が終わったら `Override(null)` に戻す |
| `StoryData.cs` / `StoryWorldBridge.cs` | JSON の読み込み / WorldManager への窓口(名前で探すのでコンパイルは World に依存しない) |
| `Editor/StoryScenarioTests.cs` | EditMode 試験(下記) |
| `Editor/StoryTkExpect.cs` | 試験の期待値。TK の記録から自動で作ったもの |
| `Tools~/` | 記録用の道具(Unity は読み込まない)。`rec_main.js`(本編を 0→18 の順に記録)、`rec_extra.js`(DIRECTOR、黒槍、塔、地下)、`rec_kid.js`(幼いころの序章を TK の順に)、`rec_lib.js`(共通。say などを差しかえて記録する)、`build_story.js`(記録 → story_events.json)、`gen_expect.js`(記録 → StoryTkExpect.cs)。TK を http://127.0.0.1:8791 で配信し、`NODE_PATH=$(npm root -g)` を付けて node で動かす |

台本の操作は次のとおり。`say` / `narr`(\f で改ページ、{H} は主人公名)、`choice`(`branches` に分岐、`cancelIdx`)、`menu`(エンディングの「どうする?」の繰り返し)、`fade` / `pic`(黒幕)、`map`、`battle`(`troopId`, `boss`, `enemies`)、`step`、`flag`、`crown`、`join`(`lv` は TK の最低 Lv)、`leave`、`item`、`equip`、`key`、`unkey`、`gold`、`heal`、`holyForge`、`save`、`kparty`(幼いころ:TK が S.party を直接書きかえた所。顔ぶれ・並び・初めての者の Lv)、`kidCarry`(序章の終わりの引きつぎの文)、`run`(別の台本を差しこむ)。
`bgm`(曲名。null=無音)→ `AudioDirector.Override`、`me`(Fanfare1 → "fanfare")→ `AudioDirector.PlayMe`、`se`(TK の名前のまま)→ `Sfx.Play`。TK の `cursor`(会話送りの小さな音)は台本から外してある。`flash`、`shake` は記録してあるが光らせも揺らしもしない。

## World との受け渡し

- **OnMapEnter(map)**:はじめから(`prologue`・`kid`・`kinri` の旗が無く step 0)なら kinri:875 のとおり、初めて遊ぶときは `kid_opening`(幼いころの序章)を流す。序章を一度見ていれば(PlayerPrefs `dr_kinri_seen`。TK の localStorage `drtk_kinri_seen` に当たる)「幼いころの 序章〈禁裏の森〉から 遊びますか?」と聞き、いいえなら `kinri` の旗を立てて `opening`(本編の朝)。そうでなければ `on:"enter"` の発火条件を上から順に見る(map、step、flags、notFlags、party)。普通の出来事が 1 つも無いときだけ、DIRECTOR の小さな出来事(`low`)を 1 つ流す。そのときは `evd_<id>` を立てて自動で保存する(nakama.js:4846、TK と同じく、入ったときに会話が出たら見送る)。演出中に呼ばれたら何もしない。
- **TryHandle(eventJson, map)**:
  1. `kind:"boss"` で `boss:n`(GD.BOSSES の番号。10 は地域 9 の塔)なら台本 `boss<r>` を流す。口上 → 戦闘 → 勝った後の場面、までが 1 本の台本。
  2. `on:"event"` に当たるもの:王城の階段(I0_castle 17,8)、地下 U2 の鎧の騎士(spr vx)、U4 の少女(spr ura)、U5 の王(kind boss)、U5 の出口(kind circle)。
  3. 門:F7 の魔城(32,8 から 2×2)。聖剣が無ければ通行止め。初めてのときは `castle_gate`(結界を断つ)を流してから D8_0 へ移る。2 回目からは false を返し、World が普通に移す。F0 の白の塔(3,10 から 1×2)は step 18 から World が移す。
  4. ダンジョンの出口の魔法陣(exits):ボスを倒していなければ何もせず true を返す。倒していれば「光の魔法陣だ。…出ますか?」(main.js:70)と聞き、はいならフィールドへ移す。
  5. 結界や塔の扉:TK の文を出す。
- **IsEventVisible(eventJson, map)**(幼いころの K 地図だけ。それ以外は null):仲間になった魔物(spr nk)、倒した黒いしずく(rot)、かえったたまご、倒したヤミガラス、ルクスの 2 マス目を false にする(kinri_story.js:423 kinEvents)。World がこれを見て隠す必要がある。
- **IsBlocked / BlockedMessage**:結界(main.js:33 / 76、地域 0〜6 のボスを倒すまで)、魔城(main.js:112 / 422、`sword` の旗が立つまで)、白の塔(main.js:113、step 18 まで)。
- **LinesFor(eventJson)**:`linesByStep` のうち今の step を含むものの `lines` を返す。無ければ null。
- **OnBossBeaten(bossId)**:World が自分でボス戦をして勝ったとき用の予備(通常は台本の中で戦う)。演出中は何もしない。`boss<n>` なら台本 `boss<r>` を戦闘の後から流す。`boss9`(蝕神カリオストロ、boss8 の 2 戦目)は無視する。`ura:gaius`、`ura:c1`、`vice` も同じように扱う。
- 台本の中の戦闘は `GameFlow.StartBattle(isBoss:true, canEscape:false, troopId)`。World に戻るのを待ち、勝てば続け、負ければそこで打ち切る(旗が立たないので、もう一度挑める)。

## step ごとの進行(TK の順)

元の場所の表記:`main` = js/main.js、`shinen` = js/shinen.js、`nakama` = js/nakama.js、`npc2` = js/npc2.js、`kinri` = js/kinri_story.js。

| step | 進むきっかけ | 台本 | 中身(加入、冠、旗、もらう物) | step の変化 |
|---|---|---|---|---|
| 0 | はじめから(王都 T0 に入る) | `opening`(main prologue / shinen:708 / kinri:875) | 物語の始まり 23 頁、gum×3、40G、`prologue` | 0 |
| 0 | F0 に出る | `enter_F0_masha`(main:185 → npc2:136) | プルゼリー×2 と戦う(troopId 無し、敵の名前で)。**マーシャ Lv2 が加入**、`mashaJoin` | — |
| 0 | D0_1 のゼリーキング | `boss0`(shinen:725) | 口上 → boss0 → **黎明の聖冠**、ミラの手紙、`mark` `letter`、選択「ノクスについていきますか?」 | 0→1 |
| 1 | T1 に入る | `town1_s1`(main:188 / shinen:739) | **リン Lv6 が加入** | 1→2 |
| 2 | D1_2 のドリュアス | `boss1` | **翠樹の聖冠** | 2→3 |
| 3 | T2 に入る | `town2_s3` | 古い石柱 | 3→4 |
| 4 | D2_2 の古王セトラ | `boss2` | **砂陽の聖冠**、`il_gate` | 4→5 |
| 5 | T3 に入る | `town3_s5` | **ガンツ Lv16 が加入** | 5→6 |
| 6 | D3_3 のラーヴァタイタン | `boss3` | **紅蓮の聖冠**、`il_mira` | 6→7 |
| 7 | T4 に入る | `town4_s7` | **ノクス Lv24 が加入**(npc2:135 でマーシャは列の後ろへ) | 7→8 |
| 8 | D4_3 のヒュドラ | `boss4` | **霧雨の聖冠**、ノクスの告白(選択「ノクスを信じますか?」)、**ノクスが抜ける**、`noxConfess` | 8→9 |
| 9 | T5 に入る | `town5_s9` | **ソルト Lv30 が加入** | 9→10 |
| 10 | D5_4 の氷竜グレイシア | `boss5`(蝕の日 → 国王との再会) | **白銀の聖冠** → 6 つの冠を奪われる(旗 crown0〜5 を消し、冠も手放す)、**リンが抜ける**(`rinTaken`)、`fall`、王都へ移る(step 11)、国王「国王を 許しますか?」、royalShield、ticket×3、**ノクス Lv36 が加入** | 10→11→12 |
| 11 | (step 11 で保存し、続きから始めたとき)T0 に入る | `town0_s11` | boss5 の王都の場面だけ | 11→12 |
| 12 | T6 に入る | `town6_s12`(+ 黒槍 nakama:579) | 砦オステオ、`vxOsteo` | 12→13 |
| 13 | D6_4 の骨竜ボルカース | `boss6` | **大地の聖冠**、mbHammer、`il_pray` `vxBone` | 13→14 |
| 14 | T7 に入る | `town7_s14` | 最果ての村 | 14→15 |
| 15 | D7_5 の魔将アビス | `boss7` | **宵闇の聖冠**、**リン Lv40 が戻る**、`lullaby` `vxAbyss` | 15→16 |
| 16 | T3 に入る | `town3_s16`(工房、nakama:4962 くず鉄、国王、黒槍) | 国王の選択、門守の誓書、聖剣レガリア(holyImp)、`sword`、**黒槍のヴァイス**と戦う(troopId `vice`)、**ヴァイス Lv48 が加入**、`oath` `vxWin` `vxJoin` | 16→17 |
| 17 | (黒槍に負けたとき)F のマップに入る | `vx_road`(nakama:590) | ヴァイスと再戦 → 加入 | — |
| 17 | F7 の魔城の門(初めて) | `castle_gate`(main:421) | 結界を断つ、`gateCut` → D8_0 へ | — |
| 17 | D8_2 に入る | `enter_D8_2`(nakama:3328 awaken) | 研究帳、`gzm`、**レガリアがグランザイムに、星の杖がパーフォリンに**(nakama:3269 forge:主人公とソルト、ソルトがいなければリンが装備) | — |
| 17 | D8_5 のカリオストロ | `boss8`(nakama:604 / shinen:481 finalBoss → endingNew:505) | boss8(蝕の魔王)→ 全快 → boss9(蝕神)、冠 0〜5 が戻る、「カリオストロを 許しますか?」、「{H}は……」、エンディングの「どうする?」の繰り返し、`selene` `broken` `clear`、冠を全部手放して聖冠のかけら、T0 へ | 17→18 |
| 18 | 後日譚 | DIRECTOR `dir_ev_t0_epilogue_song` / `dir_ev_f0_epilogue_picnic` など | | |

DIRECTOR の小さな出来事(nakama:4691 EDATA、:4846 check)は 12 本ある:T0 の朝(step 0)、F1 の野営(3)、F2 の砂丘(3〜4)、F3(6〜7)、F4(8)、F5(10)、T0 のろうそく(12)、F6(13〜14)、F7(15)、T3 のくず鉄(16。town3_s16 の中で済む)、T0 の夜の歌(18)、F0 の野遊び(18、5 人そろったとき)。

## 幼いころの序章〈禁裏の森〉(kinri_story.js / nk_data.js)

| 場所 | 台本 | 条件 | 結果(TK の記録と同じか試験で比べる) |
|---|---|---|---|
| はじめから | `kid_opening` | 上記 | 七年後の王都 → 森へ。`kid`、仲間 主人公 Lv1・ガンツ Lv1、K1 (11,19)、`nk_in_K1`、保存 |
| K1 (18,14) | `kid_puru` | `nk_puru` なし | 戦闘 `kid:puruFoes`(ナイトバット×2)→ プルル Lv2 |
| K1 (6,6) | `kid_yata` | `nk_yata` なし | ヤタ Lv3 |
| K1 下り (2,3) | 文 | puru → yata の順に、済んでいない鍵の `NKD.gateLine` | 済めば World が K2 へ。K2 に入ると `kid_arrive_K2`(保存・`nk_in_K2`・着いた文・全快) |
| K2 (7,19) | `kid_grin` | | 戦闘 `kid:grin` → グリン Lv4 |
| K2 しずく ×3 | `kid_rot_look`(頼まれる前)/ `kid_rot_n{何個目}_i{どれ}` | `nk_pokkleAsk` | 戦闘 `kid:rot`、`nk_rot_<i>` |
| K2 (18,11) | `kid_pokkleTalk` / `kid_pokkle`(3 つ倒した後) | | ポックル Lv4 |
| K3 光る石 ×3 | `kid_rune_n{何個目}_i{どれ}` / `kid_rune_lit` | | `nk_rune<i>` |
| K3 (10,11) | `kid_iwao_sleep` / `kid_iwao`(石 3 つの後) | | 戦闘 `kid:iwao` → イワオ Lv6 |
| K3 (4,19) | `kid_egg_cold` / `kid_egg`(イワオの後) | | コハク Lv5 |
| K0 (10,17) | `kid_ciel` | | シエル Lv7 |
| K0 (14,8)(15,8) | `kid_lux_wait` / `kid_lux`(シエルの後) | | 戦闘 `kid:lux` → ルクス Lv8 |
| K0 (12,5) kind boss | `kid_crow` | `kinCrow` なし | 戦闘 `kid:crow`(ヤミガラス)→ 白い石 → 朝 → 十年後の本編の序章 → 引きつぎの文。`kid` が消えるとき(kinri:622 kidEnd):主人公は森の Lv のまま、ガンツと森の魔物は抜ける、ガンツの持ち物でない装備は袋へ、ガンツの経験値は覚えておく |

本編 step 5 でガンツが加わると、森の経験値を足し(kinri:640)、「ガンツが 仲間に くわわった!」の頁に TK の文(kinri:658)を付ける。
森の地図の下り階段は `"gated":true` のものに当たる。上りの出口(K1 11,20)は地図の文のまま。

## 後日譚

- **白の塔**(F0 の 3,10):step 18 から開く。それまでは「白くそびえる 塔だ。…」(main:113)。D9_7 の虚無の王ゼロ(GD 10、troopId `boss10`)を倒すと `boss9`(shinen:725 bossEvent(9))。voidShank、elixir×3、`towerClear`。出口は D9_7 の 20,15。
- **王城の地下**(nakama:2541〜3220):
  - I0_castle の 17,8 の階段:クリアするまでは鎖(nakama:2930 `castle_stairs_locked`)。クリア後は初めてなら `castle_stairs`(`ura_intro`)、2 回目からは `castle_stairs_again`。「王城の 地下へ 降りますか?」→ U0。
  - U0〜U5 に入る:`enter_U#`(nakama:2971 arrive、`ura_in_U#`)。
  - U2 の鎧の騎士:`ura_U2_vx`(nakama:3016、`ura:gaius`、`ura_gaius`、uraShield)。
  - U4 の少女:`ura_U4_luna`(nakama:3042、`ura_lilia`)。
  - U5 の王:`ura_U5_king`(nakama:3069、`ura:c1` → `ura:c2` → `ura:c3`、`ura_clear`、uraCrown、elixir×3)。
  - U5 の出口:`ura_exit`(nakama:2998「白い 光の 魔法陣だ。王の間へ 戻りますか?」→ I0_castle)。

## 確かめ方

`unity command test run --filter StoryScenarioTests`(EditMode、Assembly-CSharp-Editor)。物語の分ぜんぶは `--filter Story` で 72 件。おもなもの:

- `MainStory_Step0To18_MatchesTk`:World を歩かずに `OnMapEnter` / `TryHandle` だけで 0→18 を進める。台本を 1 本終えるごとに、TK の記録と次の点が**完全に**同じか比べる:step、仲間の並び順、真になっている旗の全部、だいじなもの、TK の目的と章名(fixDir の後のもの)、加入したときの Lv。通行止めが開くかどうかも確かめる。
- `AfterEnding_TowerAndUnderground`:地下 U0→U5 → 王を倒す → 出口 → 白の塔 → ゼロ → 塔の出口。王の後の状態が TK の `state_ura` と同じかを比べる。
- `Extras_StairsLocked_Director_BossFallback`:クリア前の鎖、DIRECTOR が 1 回だけ流れること、`OnBossBeaten` の予備。
- `Step11Resume_KingReunion`:step 11 で保存したところから再開したとき。
- `KidPrologue_KinriForest_MatchesTk`:はじめて遊ぶ → `kid_opening` → K1〜K0 の出来事を TK の順に → ヤミガラス → 本編の朝。台本ごとに仲間の並び・Lv、旗の全部、居場所を TK の記録(`rec_kid.js`)と比べる。階段の通せんぼ、`IsEventVisible`、引きつぎの文、ガンツの引きつぎも見る。

- `Story2_*`:作り直した物語(回想、選ぶ依頼、消える魔物と騎士、クリア後のノクス、一度挑んだボスの問いなど)。
- 画面つき・Play での確認は `Editor/StoryPlayProbe.cs`(台本を1本、Play 中に実際に流す)。**最後の「終わり」の記録まで届いた回だけを合格に数える**。Play 中に .cs が保存されると再コンパイルで台本の状態が消え、エラーなしのまま止まるため。

本編の試験は「はじめから → 序章から遊びますか? → いいえ」から始める(TK の記録も `kinri` が立った状態で取った)。

選択はいつも 1 つ目を選び、戦闘はいつも勝つ(下の組の試験を除く)。

組の試験(仲間・旗・答えの組み合わせ)。どれも TK で実際に流した文と、改頁ごとに1字まで比べる:

- `Story2_Combos_MatchTk`(Editor/tk_combo.json):文が変わる条件の組。
- `Story2_Answers_MatchTk`(Editor/tk_answers.json):選択肢の2つ目以降の答えも。記録した全部の回を `cmp_all.js` で比べ、台本の枝を残らず通す分だけを試験に入れてある。
- `Story2_FixRules_MatchTk`(Editor/tk_fix.json):差しかえの規則の元の文 845 を、交流・絆・依頼・国試・旗・顔ぶれ・場所を変えた 60 の状態で TK の `STORY2.fix` に通した結果と比べる。
- `Story2_CaseAt0_UsesFlagAtScriptStart`:`at0` の付いた `case` は、台本が始まった時の旗で枝を選ぶ。
- `Story2_Portrait_TextMatchesPicture`:王の間の肖像画の文が、大きい絵(膝の本)と合う。
- `StoryTimeProbe`(Play で手で流す):台詞と台詞の間の長さを、TK の時計 `at` の差と比べる。
- `Tools~/tkpos.js`→`cmp_pos.js`:TK 実機で場面を流して1文ごとに主人公・仲間・人物の位置と向きを取り、台本と比べる。`tkshot.js` は同じ場面の画面を撮る。
- `StorySpeakerTests`(Editor/tk_speaker.json):名札に出す話し手と顔を、TK の `parseSpeaker`(nakama.js 17・5004・7605 の包みを通した答え)と比べる。主人公名が助詞で終わる場合(あやの・かおに・はるが)も。旅の記録と遺品に改める前の名(カリオス)が残らないことも見る。
- 並びの記録は、枝ごとに仲間を集め直してから取る(`rec_lib.js`)。集め直さないと前の枝の並びが残り、仲間が話す前に並んでしまう。
- `fol` の `keep`:いまの位置のまま/`lay`:話す時に主人公のそばの空きへ出る(TK の lay())。工房(town3_s16)だけで使う。
- `Story2_LateHoly_LiliaAgain_NkGot`:上の後から見る場面と、名前の並び。

## TK と違うところ、移していないもの

- 禁裏の森で Story が移していないもの:森の敵の中身(`kid:puruFoes` `kid:grin` `kid:rot` `kid:iwao` `kid:lux` `kid:crow`。TK の KID_FOES・CROW。Battle の受け持ち)、森の雑魚と「森のクイズ」、森で負けたとき(kinri の gameOver の上書き:その階の入口で目を覚ます)、仲間の魔物の歩く絵、連れ歩き。森の中で仲間と話す(talk)・LOOKS の文。出来事を隠す(`IsEventVisible` を World が使う必要あり)。
- 幼いころの台本の中の戦闘も逃げられず、負ければ打ち切り(TK の森の負けは入口に戻る)。
- 選択によって変わる文は記録してあり、分岐ごとに流れる。ただし、仲間の顔ぶれで変わる文は、記録したときの順当な顔ぶれのものだけ。
- 台本の中の戦闘は逃げられない(マーシャを助ける戦闘も同じ。TK にある「逃げる」分岐は無い)。負けたときは TK の gameOver(お金を半分にして宿へ)ではなく、Battle と GameFlow の負けの処理に任せている。
- 章が変わるときの幕は出さない(TK にも無い。章はメニューのあらすじで見る)。
- 戦闘の中の会話(グランザイムの膜など)は Battle 担当の受け持ち。
- 闇に堕ちた仲間(nk 8体)・魔物のきずな(bond.json)・交流(kz.json)・依頼(qx.json)・サイドストーリー/手記/夜話/旅の記録/その後(side.json)は 移した(下)。

## 追加の 仕組み(TK nakama.js / nk_data.js / sidestory.js)

| 仕組み | コード | データ | 作り方(Tools~) |
|---|---|---|---|
| 闇に堕ちた仲間 | StoryDirector(spr nk)・台本 nk_<id>_* | story_events.json | rec_nk.js → build_story.js |
| 魔物のきずな 10段 | StoryBond.cs | bond.json | dump_bond.js → build_bond.js |
| 交流 11人×10段 | StoryKz.cs(記録は PartyStore.Current.Kz) | kz.json | dump_kz.js → build_kz.js |
| 依頼 24件・町を歩く人 | StoryQuest.cs(記録 extraJson "qx") | qx.json | dump_qx.js → build_qx.js |
| サイドストーリー・手記・夜話・旅の記録・その後 | StorySide.cs(小さな解釈器。記録 extraJson "ss") | side.json | ss_compile.js(TK の関数を機械で文の木に)+ dump_ss.js → build_ss.js |
| なまえ | StoryMenus.cs(extraJson "nkNames") | ― | ― |

- World へ: `StoryDirector.ExtraPeople(map)`(マップを読んだ後に置く人)、`StoryDirector.EventMark(json,map)`(! ? ♥)。触れたら TryHandle。
- UI へ: MenuBridge の Bond*/Kz*/Quest*/Journal*/Keepsakes、InnService.NightTalk。
- 終章の「それぞれの その後」は 台本 op `sideEpilogue`(記録の中身を、状態で決まる TK の epilogue に置きかえた)。
- F7 の魔城の門・F0 の白の塔は Story が移る(drmp の段ごとの台詞「結界を 切り裂いた!」が毎回出ないように)。U4 の下り階段は ura_lilia まで止める。

### TK との 違い
- 交流の台本で、列の頭に置いた 'n' を TK はそのまま「n」と表示する(書きもれ)。ここでは次の文を語りにしている。
- 人の立ち位置は TK を一人ずつ動かした結果。同時に何人も出ると、TK では少しずれることがある。
- 刀匠ボルトの色の並びは TK と同じく毎回ばらばら(乱数は Unity のもの)。

## 作り直した物語(TK story2)

### 足した台本の操作
| op | 中身 |
|---|---|
| `art`(key)/ `unart` | 挿絵の頁。`World.SceneArt.Show(key)` / `Hide()`。頁は TK がその場で選んだ絵の記録どおり |
| `view`(pan) | 町を見わたすカメラ |
| `roam` | 途中で操作を返す(goal、need、lock、spots、zones)。StoryRoam.cs。試験の同期実行では全部の spot と zone を順に済ませる |
| `case`(flag、of、ops) | 値のある旗(`s2_kr#2` の形)で枝を選ぶ。無ければ ops |
| `if`(c、ops、els) | 条件の式(StoryText.Cond)で枝を選ぶ |
| `recall`(on) | 遊べる回想「あの夜」。StoryRecall.cs が仲間・持ち物・旗を控えて、終わりに戻す。回想の間は保存しない |
| `heroSpr` | 主人公の見た目の差しかえ |
| `bgs` / `lullaby` | 場面の環境音 / 子守歌 |
| `battle` の `soft` | 負けても続く戦い(`s2:duel`=必ず負ける。`s2:shadow`=4回まで) |

| `case` の flag が `@id` | その仲間が一行にいるか(`true` / 無ければ ops)。ひとりの場面(`solo`)の間は、もとの顔ぶれで決める |
| `once`(flag、ops) | 旗が無い時だけ流して旗を立てる |
| `run`(script) | 別の台本を差しこむ |

`Cond` の式には `keep`(手元に残した品。`["keep","hairpin"]`)と `nkgot`(取りもどした森の仲間の数)もある。文の `{nkGot}` はその仲間の名前の並びになる。

### 文の差しかえの層(StoryText.cs、fix.json)
依頼・交流・きずな・サイド・町の人の文は「もとの文」を持ち、出す直前に `StoryText.Final` / `Pages` / `Folk` が TK の RP・A・B・X と fmt の残りを順に当てる。本編の台本は当てた後の文を記録しているので通さない。条件は `["and",…] ["has",id] ["val",旗,値]` の式。

### コード
- StoryWalk.cs:迷宮の掛け合い(fix.json の walk、30組)、調べもの(王妃の肖像画・薬屋の戸口の札・診療室の札。story_events.json の `s2spots`)、蝕の日の後のろうそく、地下を歩く間の目的の文(`StoryDirector.GoalOverride`)
- StoryEpilogue.cs:「それぞれの その後」で話の場所の景色を見せる(story_events.json の `epi`)
- StoryQuest.cs:選ぶ依頼 4件(`choose`)、結果で町に残る物(`props`)、平原の杭(`poles`)、討伐の目当て(`BattleSystem.HuntTargets`)

- ボスに挑む前の問い(StoryDirector.StartBoss):「ふたたび 相まみえた」(TK nakama.js:10286。印は extraJson の `seenBoss`)→ 国試浪人のめやす(`StoryDirector.BossHint`、文と計算は Battle/BossHint.cs)→ 台本。前口上を飛ばすと、最初の戦いまで文だけを出さない。

- 顔ぶれや旗で変わる所(記録の道具が条件を1つずつ変えて見つけたもの)は台本の `case` / `if` に入っている。おもなもの: 聖剣の場面(`town3_s16`)、カストの火ばさみ(`vx_road`)、聖剣が生まれ変わる場面を後から見る `awaken_late`(古い保存で D8_3〜D8_5・U0〜U5 に入った時)、リリアにもう一度話す `ura_U4_again`、ガンツとの再会の一言(`town3_s5`)、白百合の髪飾りがある時の結末(`boss8` と「その後」)。

### 作り方
build_story.js は記録に無い次の処理を足す:boss8 で WGATE から D8_5 へ戻る `map`、U5 に入った直後の `fol []` と騎士を消す `evs`、`epi` の人物番号の 'e'。
`Tools~/rerecord.sh` が rec_main → rec_extra → rec_kid → rec_nk → rec_s2 → build_story の順に取り直す(約1時間)。文の差しかえは `fix_patch.js`(条件に札を付ける)→ `dump_fix0.js` / `dump_folk.js` → `build_fix.js`。
