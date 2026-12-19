# 第2段階: 全編移植(統括の取り決め。全担当が必ず読む)

目標: TK(ツクール版、`/home/user/work/dr_tk`、http://127.0.0.1:8791 で配信中)を、Unity WebGL(HD-2D)で
**タイトルからエンディングまで遊べる**ところまで移植する。内容は TK から機械的に書き出したものだけを使い、作り話で埋めない。
TK の中身は読むだけ。**TK のファイルは絶対に書き換えない。**

## 共通の決まり
- Unity Editor は 1 つだけ起動中(batchmode、統括が起動)。`export PATH=$HOME/.local/bin:$PATH` の上で
  `unity command <...> --caller plugin --skill unity-cli --project-path /home/user/dental-regalia-unity/DentalRegalia`。
  起動・終了・再起動は統括だけが行う(`unity open`/`unity close`/kill をしない)。
- 書いたら `unity command script recompile ...` → `unity command console status ...` でコンパイルエラー0・コンソールエラー0を確かめる。
  他担当も同じ Editor を使うので、**途中でコンパイルが通らない状態を残さない**(ファイルは完成形で書く。一時的に壊したらすぐ直す)。
  他担当のファイルが原因のエラーなら、そのファイルは触らず統括(SendMessage to "main")に知らせる。
- 自分の担当フォルダ以外は書き換えない。他担当の API が足りなければ統括に依頼する(自分の側で一時的な代用を書いてよい)。
- `manifest.json` を手で書き換えない。`OnGUI` を使わない。URP のシェーダを使う。シーン・アセットは Editor 経由(script eval)で作る。
- git のコミットは統括だけ。各担当はコミットしない。
- WebGL で動くこと: 実行時に `System.IO` でファイルを読まない(StreamingAssets は `UnityWebRequest`)。スレッドを使わない。
  Newtonsoft.Json を使う型は IL2CPP のストリップで消えないよう `Assets/link.xml`(統括が管理)に足すよう依頼する。
- 日本語フォント: `Assets/Fonts/MPLUS1p-Regular SDF.asset`(TextMeshPro)。
- 文は TK の文をそのまま使う(`{H}` は主人公名)。校正で変える場合は TK 側の文が正。
- 報告は日本語。できたこと・確かめた方法・できなかったことを正直に。

## 担当とフォルダ
| 担当 | 書いてよい場所 |
|---|---|
| Export(書き出し) | `Tools/export/`、`Assets/StreamingAssets/tk/`、`Assets/Resources/TK/`、`Assets/Scripts/Data/` |
| World | `Assets/Scripts/World/`、`Assets/Scenes/World.unity`、`Assets/Rendering/`、`Assets/Materials/World*` |
| Battle | `Assets/Scripts/Battle/`、`Assets/Scenes/Battle.unity`、`Assets/Tests/Battle/` |
| UI | `Assets/Scripts/UI/`、`Assets/Scripts/Core/`(GameFlow の SaveData のフィールド名は変えない)、`Assets/Scenes/Title.unity`、`Assets/UI/` |
| Story | `Assets/Scripts/Story/` |
| 統括 | 上記以外すべて(`ProjectSettings`、ビルド設定、`Assets/link.xml`、`docs/`) |

## データの形(Export が作り、他が読む)
### マップ: `Assets/StreamingAssets/tk/maps/<id>.drmp`(1マップ1ファイル。全176マップ)
バイナリ(リトルエンディアン):
```
"DRMP"(4バイト) | uint32 version=1 | uint32 jsonLen | json(UTF-8) | uint32 imageCount | (uint32 len | bytes) × imageCount
```
- json は従来の `maps/<id>.json` と同じ形(id,name,kind,role,region,w,h,ts,pass,objects,events,bgm,encounter,lights,extra…)に加えて:
  - `"images": [{"name":"ground","fmt":"jpg"},{"name":"atlas","fmt":"png"}]`(images の並び = バイナリの画像の並び)
  - 各 object に `"rect":{"x","y","w","h"}`(atlas の中の位置。px。左上原点)。`sprite` パスは使わない
  - 各 event に従来の `lines` に加え `"linesByStep":[{"from":0,"to":3,"lines":[...]}, ...]`(S.step ごとに違う台詞。無ければ lines)
  - events の `to` は `{"map","x","y","dir"}`。宝箱は `"chest":{"key","item","gold","name"}`、店は `"shop":"<shopId>"`、宿は `"inn":<値段>`
- 読み込み API(Export が `Assets/Scripts/Data/` に作る。World が使う):
  ```csharp
  namespace DentalRegalia.Data {
    public sealed class MapPack { public string Id; public string Json; public Texture2D Ground; public Texture2D Atlas; }
    public static class MapPackLoader {
      public static IEnumerator Load(string id, System.Action<MapPack> done);  // 失敗時は done(null)。キャッシュは直近数枚
      public static bool Exists(string id);  // Resources/TK/maps/index.json に載っているか
    }
  }
  ```
  テクスチャは Point フィルタ・mipmap なし・Clamp。
- `Assets/Resources/TK/maps/index.json` は全マップの一覧(既存の形のまま。exported を全部 true に)。
- 旧 `Assets/Resources/TK/maps/*.json|png` は、World が新形式に切り替え終えたあと統括が消す(それまで残す)。

### その他のデータ: `Assets/Resources/TK/data/*.json`
既存: monsters, bosses, party, items, skills, regions。追加(Export):
- `gd.json` … TK の GD のうち JSON にできる全部(EQUIPS, ITEMS, SKILLS, SPELLS, EACTS, LEVELS/経験値表, REGIONS, SHOPS 等。キー名は TK のまま)
- `story.json` … TK の STORY(STEPS, SYNOPSIS, BOSS_PRE, CROWN_NAMES, TOWNSFOLK, PARTY_TALK)+ ボス撃破後の文・エンディングの文(TK の main.js/shinen.js から取り出せる分)
- `shops.json` … 店ID → 品物と値段(TK の店の中身を TK の関数で求めた結果)
- `ura.json` … 裏ダンジョンの魔物・ボス・群れ(TK の URA)
### 絵
- `Assets/Resources/TK/enemies/<key>.png`(戦闘絵・右向き。TK の enemyImage の結果をそのまま。今回の差し替え15体・ボルカース改名を含む最新版)
- `Assets/Resources/TK/chars/<key>.png`(歩行シート)、`faces/<key>.png`(顔)、`battlebacks/<n>.jpg`(JPG にして軽く)
- ボスのマップ上の姿: `Assets/Resources/TK/walk/<key>.png`(96px 3列×4段、TK の歩行シート)

## 実行時の共有状態
- `GameFlow.State`(SaveData): `mapId,x,y,dir,gold,flags,partyJson,step,openedChests,beatenBosses,playSeconds,difficulty`。
- パーティ: Battle が `DentalRegalia.Battle.PartyStore`(static)を作る:
  `BattleParty Current { get; }`(無ければ State.partyJson から復元、それも無ければ新規)、`void Commit()`(State.partyJson へ書く)、`BattleData Data { get; }`。
  UI のメニュー・店・宿、World の宝箱はこれを通して読み書きする。
- 戦闘の依頼: `GameFlow.StartBattle(EncounterRequest)`。雑魚は `troopId = "region<n>"`(Battle が TK の makeTroop で群れを作る)、
  ボスは `isBoss=true, troopId="boss<n>"`(n は GD.BOSSES の番号)、裏ボスは `troopId="ura:<key>"`。
- 物語: Story が `DentalRegalia.Story.StoryDirector`(static)を作る。World は
  - マップに入った時 `StoryDirector.OnMapEnter(mapId)`、
  - イベントを調べた時 `StoryDirector.TryHandle(eventJson, mapId)`(true なら Story が処理した)、
  - ボスに勝った時 `StoryDirector.OnBossBeaten(n)` を呼ぶ。台詞の選び方は `StoryDirector.LinesFor(event)`(step に合う linesByStep)。
- UI が作る共通窓: `DialogueService.Show(lines, onDone)`、`ChoiceService.Ask(question, options, onPick)`、`ShopService.Open(shopId, onClose)`、
  `InnService.Open(price, onClose)`、`GameMenu.Open()`(状態・道具・装備・作戦なし・セーブ・図鑑は任意)、`StoryScreen.Show(text, onDone)`(章の幕・エンディング)。

## 確定した署名(統括、第2段階の途中で決定)
- `DentalRegalia.Story.StoryDirector`(static): `string[] LinesFor(string eventJson)`(該当なし null)、`bool TryHandle(string eventJson, string mapId)`、
  `static bool IsBusy`、`bool IsBlocked(string mapId,int x,int y)`、`string BlockedMessage(string mapId,int x,int y)`、
  `void OnMapEnter(string mapId)`、`void OnBossBeaten(string bossId)`(bossId = troopId と同じ "boss<n>" / "ura:<key>")。
- `DentalRegalia.Battle.PartyStore`(static): `Current`、`Data`、`Commit()`、`AddItem(id,n=1)`、`AddEquip(id,n=1)`、`AddKey(id)`、`AddGold(n)`、`Reset()`。
  お金の正は `Current.Gold`(Commit で GameFlow.State.gold にも写す)。BattleParty に `Equips`(装備品の在庫)と `Keys`(だいじなもの)。
- 顔: `Resources/TK/faces/index.json` = {"話者名":"顔キー"}。
