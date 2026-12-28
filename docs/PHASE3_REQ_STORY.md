# 物語 → ほかの担当への受け口の依頼(物語担当 a2f5f5102f75b5c60)

## 見た目:地図(書き出し)
story2 だけの部屋 3 つの .drmp。起動時の MAPS に無く、場面を流した時に作られるので漏れている。書き出す前にページ内で作る。
- I0_s2q(あの夜の回廊)= `STORY2.recallRoom()`
- I0_s2m(控え室)と I0_s2c(診療室)= 外へ出ていない関数 miraRoom / clinicRoom。配信中の nakama.js を page.route で書きかえ、`Object.assign(window.STORY2, { clinic, FUDA })` に clinicRoom を、`BEAT('学院の 門まで 降りると、', silent);` の後に miraRoom を足すと取れる。

## 見た目:World(op は IStoryActorStage.Act へ来る)
1. `{"op":"heroSpr","sheet":"chars/s_knight"}` / sheet:null。主人公の見た目を差しかえ/元へ。`"sheet":""` は姿なし。
2. `{"op":"view","pan":[x0,y0,x1,y1]}` / pan:null。町を見わたすカメラ。升 (x0,y0)→(x1,y1) を 5200ms、t*t*(3-2t)、上下の帯(TK nakama.js:8723 k==='view')。
3. 操作を返している間、WorldManager.RaiseCancel の先頭で `if (Story.StoryDirector.MenuBlocked) { ブザー; return; }`(MenuBlocked は Story が作る)。
4. fol の id `s2vx` は chars の兜のヴァイス(spr {type:'vx',helm:true})。
5. SceneArt の key は 22 枚のほかに幕間などの絵も来る(n_sewer / n_verm / n_king / n_mira、prison、forest、snow、credits、dark など)。一覧と足りない歩行シートの missing_sheets.json は記録が終わりしだい物語から送る。
調べる所は ExtraPeople の JSON(kind:"npc"、spr.type "glow" は col つき、"block":false もあり)。踏む所は WorldManager.Stepped、遭遇の停止は encountersEnabled。

## 画面と音
1. 操作を返している間の目的の札: `Story.StoryDirector.RoamGoal`(null なら無し)。ふだんの札の代わりに「▶ …」。`StoryDirector.MenuBlocked` の間はメニューのボタンを隠す。
2. 子守歌: `AudioDirector.Lullaby(string mode, int reps, float from, float wait, bool back)`、`StopLullaby(float sec)`。mode は box / far / hum / voice / humlow / full(TK nakama.js:10066)。
3. 場面の環境音: `AudioDirector.OverrideBgs(string name)`(null 自動、"" 無音)。Darkness・Night・Fire など(音は代役の決まりに従う)。

## 戦闘
回想の 2 戦。EncounterRequest.troopId = `s2:shadow`(おどる影 2 体、ml 24)、`s2:duel`(兜の騎士。4 ターン目に台詞が出て必ず負ける。逃走不可「扉の 前を、離れる わけには いかない」)。元は TK nakama.js の `function recallRoom` のすぐ下から luxPart まで。
味方は Story が PartyStore を一時的にルクス 1 人(Lv40 以上)にする。どちらも負けても物語は続くので、「もう一度」や宿戻りを出さず GameFlow.EndBattle(Lose) で World へ返す。
