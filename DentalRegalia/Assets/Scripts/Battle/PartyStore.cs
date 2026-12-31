// パーティの 置き場(TK の S のうち パーティ・持ち物の 部分)。UI のメニュー・店・宿、World の 宝箱、Story の 加入は ここを 通す。
//  - Current:今の パーティ。無ければ GameFlow.State.partyJson から 復元、それも 無ければ 新規(state.js newGame)
//  - Commit():GameFlow.State.partyJson と State.gold へ 書く(セーブの 前・シーンを 出る 前に 呼ぶ)
//  - お金は Party.Gold が 正。ただし GameFlow.State.gold を 外から 書き換えた ときは Current を 読んだ 時点で そちらを 取りこむ
//  - 主人公の 名前は いつも GameFlow.State.heroName
//  - GameFlow.NewGame / Load で State が 入れ替わったら 自動で 読み直す
using System;
using UnityEngine;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class PartyStore
    {
        static BattleParty s_party;
        static SaveData s_state;      // 読んだ時の GameFlow.State(入れ替わりの 検出)
        static string s_json;         // 読んだ / 書いた 時の partyJson
        static int s_gold;            // 読んだ / 書いた 時の State.gold

        /// <summary>戦闘データ(TK の GD・KIN)。</summary>
        public static BattleData Data => BattleData.LoadDefault();

        /// <summary>今の パーティ。</summary>
        public static BattleParty Current
        {
            get
            {
                var st = GameFlow.State;
                if (s_party == null || !ReferenceEquals(st, s_state) || st.partyJson != s_json) Reload();
                else if (st.gold != s_gold) { s_party.Gold = st.gold; s_gold = st.gold; }
                s_party.HeroName = string.IsNullOrEmpty(st.heroName) ? "アリア" : st.heroName;
                s_party.BondSkillSource = id => DentalRegalia.Story.StoryBond.Skills(id);   // 絆の 記録と 数えは Story(extraJson "bond")
                s_party.Kid = st.HasFlag("kid");   // 序章の 間は 絆・交流の 技を 使わない(nakama.js 335/1386 kidOn)
                s_party.StoryStep = st.step; s_party.Gzm = st.HasFlag("gzm");   // 群れの 顔ぶれ・ボスの 数値が 見る
                return s_party;
            }
        }

        /// <summary>難易度(GameFlow.State.difficulty。TK の S.diff)。</summary>
        public static string Difficulty => string.IsNullOrEmpty(GameFlow.State.difficulty) ? "normal" : GameFlow.State.difficulty;

        /// <summary>GameFlow.State から 読み直す(無ければ 新規)。</summary>
        public static void Reload()
        {
            var st = GameFlow.State;
            var d = Data;
            var p = PartySave.FromJson(d, st.partyJson, st.heroName, st.gold, out _);
            if (p == null)
            {
                p = PartySave.NewGame(d, st.heroName);
                // 新規:State.gold が 0(SaveData の 初期値)なら TK の 40G を 使う。0 より 大きければ そちらを 尊重
                if (st.gold > 0) p.Gold = st.gold;
                s_party = p; s_state = st;
                Commit();
                return;
            }
            s_party = p; s_state = st; s_json = st.partyJson; s_gold = st.gold;
        }

        /// <summary>今の パーティを GameFlow.State へ 書く。</summary>
        public static void Commit()
        {
            if (s_party == null) return;
            var st = GameFlow.State;
            st.partyJson = PartySave.ToJson(s_party, Difficulty);
            st.gold = (int)Math.Min(int.MaxValue, Math.Max(0, s_party.Gold));
            s_state = st; s_json = st.partyJson; s_gold = st.gold;
        }

        /// <summary>新しい ゲーム(state.js newGame)。State.partyJson も 書きかえる。</summary>
        public static BattleParty NewGame()
        {
            var st = GameFlow.State;
            s_party = PartySave.NewGame(Data, st.heroName);
            s_state = st;
            Commit();
            return s_party;
        }

        /// <summary>仲間の 加入(state.js joinParty)。lv は 最低レベル(はじめての 加入は max(lv, round(平均Lv-1)))。すぐ Commit する。</summary>
        public static PartyMember AddMember(string id, int lv = 1)
        {
            var m = Current.JoinParty(id, lv);
            Commit();
            return m;
        }

        /// <summary>仲間が 抜ける(state.js leaveParty)。すぐ Commit する。</summary>
        public static void RemoveMember(string id)
        {
            Current.LeaveParty(id);
            Commit();
        }

        /// <summary>全員の HP・MP 全快・状態異常なし(state.js healAll。宿屋など)。すぐ Commit する。</summary>
        public static void HealAll()
        {
            Current.HealAll();
            Commit();
        }

        /// <summary>新規ゲーム用(NewGame と 同じ)。</summary>
        public static void Reset() => NewGame();

        /// <summary>道具を 足す/減らす(state.js addItem)。すぐ Commit する。</summary>
        public static void AddItem(string id, int n = 1) { Current.AddItem(id, n); Commit(); }
        /// <summary>装備品の 在庫を 足す/減らす(state.js addEquip)。すぐ Commit する。</summary>
        public static void AddEquip(string id, int n = 1) { Current.AddEquip(id, n); Commit(); }
        /// <summary>だいじなもの(state.js addKey)。すぐ Commit する。</summary>
        public static void AddKey(string id) { Current.AddKey(id); Commit(); }
        /// <summary>お金を 足す/減らす(0〜MAXP)。すぐ Commit する。</summary>
        public static void AddGold(long n) { var p = Current; p.Gold = Math.Max(0, Math.Min(BattleData.MAXP, p.Gold + n)); Commit(); }

        /// <summary>直前の 戦闘の EncounterRequest.troopId("region3" / "boss2" / "ura:gaius" …)。World が 勝利後に 読む。</summary>
        public static string LastTroopId { get; internal set; } = "";
        /// <summary>直前の 戦闘が ボス戦なら GD.BOSSES の 番号(boss&lt;n&gt;)、それ以外は -1。</summary>
        public static int LastBossIndex { get; internal set; } = -1;

        /// <summary>全滅して 宿屋(序章は 森の 入口)で 目を覚ました ときの 台詞(TK main.js 167 / kinri_story.js 532)。
        /// Battle が 入れ、World が DialogueService.Show で 出したあと 空にする。</summary>
        public static string PendingWakeMessage { get; set; } = "";
        /// <summary>目を 覚ます 所:"inn"(宿の 前)/ "academy"(学院の 門。文の あと 学院を 開く)/ "spring"(裏 U4 の 花の 泉)/ "castle"(王の間の 階段の 前)。
        /// PendingWakeMessage と 一緒に 入れる。World が 読んだら 空にする</summary>
        public static string PendingWakeAt { get; set; } = "";
        /// <summary>直前の 戦闘で 倒した 敵の 名前(倒した 数だけ。クエストの 討伐数え nakama.js 4550 用)。勝ち以外でも 倒した 分は 入る</summary>
        public static System.Collections.Generic.List<string> LastDefeated { get; internal set; } = new System.Collections.Generic.List<string>();
        /// <summary>前の 戦闘で 倒した 敵の 種族ごとの 数(fam → 数)。Story の 絆(「〜の 魔物を n 体 倒す」)が 読む</summary>
        public static System.Collections.Generic.IDictionary<string, int> LastKillFams { get; internal set; } = new System.Collections.Generic.Dictionary<string, int>();

        /// <summary>手元の 状態を 捨てる(テスト用)。</summary>
        public static void Clear() { s_party = null; s_state = null; s_json = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Clear(); LastTroopId = ""; LastBossIndex = -1; PendingWakeMessage = ""; PendingWakeAt = ""; LastDefeated = new System.Collections.Generic.List<string>(); LastKillFams = new System.Collections.Generic.Dictionary<string, int>(); }
    }
}
