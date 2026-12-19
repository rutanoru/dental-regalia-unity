// 戦闘シーンの 進行役。BattleSystem(計算)の 出来事を 順に 見せ、UI 担当に イベントで 知らせる。
//  UI(uGUI)は 次のイベントに つなぐ:
//    OnBattleStart(view)            … 戦闘開始(view.System / view.Party で 中身を読む)
//    OnLog(text) / OnLogClear()     … ログ窓(TK の blog / blogClear と 同じ 文言)
//    OnCommandRequest(req)          … コマンド入力の 依頼。req.Submit(cmds[, quizMul]) か req.Escape() を 呼ぶ
//                                     (だれも つないでいなければ 自動戦闘 = 全員こうげき)
//    OnHpChanged(index, hp, mp)     … 戦う4人の HP / MP が 変わった(index は 隊列の 0〜3)
//    OnStatusChanged(index, text)   … 状態異常・強化の 字(毒 Zz 痺 黙 攻↑ 防↓ …)
//    OnActiveMember(index)          … コマンド入力中 / 行動中の 人(-1 で なし)
//    OnEvent(ev)                    … すべての 出来事(細かい 演出を 自前で やるとき)
//    OnBattleEnd(result)            … 結果(勝ち/負け/逃げ)。この後 GameFlow.EndBattle を 呼ぶ
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    /// <summary>コマンド入力の依頼。UI は 1人ずつ 選ばせ、全員分を Submit する。</summary>
    public sealed class CommandRequest
    {
        public BattleSystem System { get; }
        /// <summary>行動できる人(battle.js 219 canAct)。この順に 選ばせる</summary>
        public List<PartyMember> Members { get; }
        public bool Done { get; private set; }
        public bool IsEscape { get; private set; }
        public List<BattleCommand> Commands { get; private set; }
        public double? QuizMul { get; private set; }
        public CommandRequest(BattleSystem s) { System = s; Members = s.CommandableMembers(); }
        /// <summary>全員分の コマンド。quizMul は 叡智の問いの 倍率(System.QuizMul(正解か))。問わなければ null</summary>
        public void Submit(List<BattleCommand> cmds, double? quizMul = null) { if (Done) return; Commands = cmds ?? new List<BattleCommand>(); QuizMul = quizMul; Done = true; }
        public void Escape() { if (Done) return; IsEscape = true; Done = true; }
    }

    public class BattleView : MonoBehaviour
    {
        [Header("材質(WebGL の シェーダの 取りこぼしを 防ぐため アセットを 割り当てる)")]
        public Material spriteMaterial;     // URP/Lit 切り抜き・両面・発光
        public Material shadowMaterial;     // URP/Unlit 半透明
        public Material overlayMaterial;    // URP/Unlit 半透明
        public Material backdropMaterial;   // URP/Unlit
        public VolumeProfile volumeProfile; // HD2D_Profile

        [Header("進行")]
        [Tooltip("TK の メッセージ速度(OPT.msgSpd=2 →1.25)。大きいほど速い")]
        public float messageSpeed = 1.25f;
        [Tooltip("UI が つながっていない ときは 全員こうげきで 最後まで 進める")]
        public bool autoBattleWhenNoUI = true;
        [Tooltip("GameFlow から来たとき、終わったら World に戻る")]
        public bool returnToWorld = true;

        [Header("単独で 動かす ときの 戦い(GameFlow の 依頼が 無いとき)")]
        public int testRegion = 0;
        public string[] testEnemies = { "プルゼリー", "ナイトバット", "ゴブリン" };
        public string[] testParty = { "hero:5" };
        public string testDifficulty = "normal";
        [Tooltip("-1 なら 毎回 ちがう")]
        public int testSeed = -1;

        public event Action<BattleView> OnBattleStart;
        public event Action<string> OnLog;
        public event Action OnLogClear;
        public event Action<CommandRequest> OnCommandRequest;
        public event Action<int, int, int> OnHpChanged;
        public event Action<int, string> OnStatusChanged;
        public event Action<int> OnActiveMember;
        public event Action<BattleEvent> OnEvent;
        public event Action<BattleResult> OnBattleEnd;

        public BattleSystem System { get; private set; }
        public BattleParty Party { get; private set; }
        public BattleData Data { get; private set; }
        public BattleStage Stage { get; private set; }
        public bool IsRunning { get; private set; }
        public static BattleView Current { get; private set; }

        string diffKey = "normal";
        bool fromFlow;

        void Awake() { Current = this; }
        void OnDestroy() { if (Current == this) Current = null; }

        void Start()
        {
            Data = BattleData.LoadDefault();
            var req = GameFlow.PendingEncounter;
            fromFlow = req != null;
            // パーティ
            Party = PartySave.FromJson(Data, GameFlow.State.partyJson, GameFlow.HeroName, GameFlow.State.gold, out diffKey);
            if (Party == null)
            {
                if (fromFlow) { Party = PartySave.NewGame(Data, GameFlow.HeroName); }
                else
                {
                    Party = new BattleParty(Data) { HeroName = GameFlow.HeroName, Gold = 40 };
                    foreach (var s in testParty) { var p = s.Split(':'); Party.AddMember(p[0], p.Length > 1 ? int.Parse(p[1]) : 1); }
                    Party.Items["gum"] = 3;
                    diffKey = testDifficulty;
                }
            }
            // 敵
            var rng = testSeed >= 0 && !fromFlow ? (IBattleRandom)new SystemBattleRandom(testSeed) : new SystemBattleRandom();
            int region = testRegion; bool boss = false; string[] names = testEnemies;
            if (fromFlow)
            {
                boss = req.isBoss; names = req.enemies;
                if (!int.TryParse(req.battleback, out region)) region = 0;
            }
            List<Enemy> troop;
            if (names != null && names.Length > 0)
            {
                troop = new List<Enemy>();
                foreach (var n in names)
                {
                    var def = Data.FindMonster(n);
                    if (def == null) { Debug.LogWarning("[Battle] 敵が 見つからない: " + n); continue; }
                    troop.Add(BattleSystem.MkEnemy(Data, def, region, diffKey));
                }
                if (troop.Count == 0) troop = BattleSystem.MakeTroop(Data, Party, region, rng, diffKey);
            }
            else troop = BattleSystem.MakeTroop(Data, Party, region, rng, diffKey);

            System = new BattleSystem(Data, Party, troop, new BattleOptions { Region = region, Boss = boss, Diff = diffKey }, rng);

            // 見た目
            Stage = new GameObject("BattleStage").AddComponent<BattleStage>();
            Stage.transform.SetParent(transform, false);
            Stage.Init(spriteMaterial, shadowMaterial, overlayMaterial, backdropMaterial, volumeProfile);
            Stage.BuildBackground(LoadTex("battlebacks/" + Mathf.Min(region, 9)));
            Stage.BuildEnemies(troop, e => LoadTex("enemies/" + e.Def.Name));
            Stage.BuildParty(Party.BattleM(), m => LoadTex("chars/" + m.Id) ?? LoadTex("chars/party_" + m.Id));

            StartCoroutine(Run());
        }

        /// <summary>Resources/TK/ を先に、無ければ Resources/BattleTest/</summary>
        static Texture2D LoadTex(string rel) => Resources.Load<Texture2D>("TK/" + rel) ?? Resources.Load<Texture2D>("BattleTest/" + rel);

        IEnumerator Run()
        {
            IsRunning = true;
            OnBattleStart?.Invoke(this);
            PushAllHp();
            yield return new WaitForSeconds(0.4f);
            yield return Play(System.Start().Events);
            while (System.Result == BattleResult.None)
            {
                BattleStep step;
                if (OnCommandRequest != null || !autoBattleWhenNoUI)
                {
                    var req = new CommandRequest(System);
                    OnCommandRequest?.Invoke(req);
                    while (!req.Done) yield return null;
                    step = req.IsEscape ? System.TryEscape() : System.RunTurn(req.Commands, req.QuizMul);
                }
                else
                {
                    yield return new WaitForSeconds(0.25f);
                    step = System.RunTurn(System.AutoCommands());
                }
                yield return Play(step.Events);
            }
            OnActiveMember?.Invoke(-1);
            yield return new WaitForSeconds(0.5f);
            IsRunning = false;
            var res = System.Result;
            OnBattleEnd?.Invoke(res);
            SaveBack();
            if (fromFlow && returnToWorld)
                GameFlow.EndBattle(res == BattleResult.Win ? BattleOutcome.Win : res == BattleResult.Lose ? BattleOutcome.Lose : BattleOutcome.Escape);
            else Debug.Log($"[Battle] 結果: {res}  経験値 {System.WonExp} / {System.WonGold}G  ターン {System.Turn}");
        }

        /// <summary>パーティの 状態を GameFlow.State に 書き戻す</summary>
        void SaveBack()
        {
            if (!fromFlow) return;
            GameFlow.State.partyJson = PartySave.ToJson(Party, diffKey);
            GameFlow.State.gold = (int)Math.Min(int.MaxValue, Party.Gold);
        }

        int IndexOf(PartyMember m) => Party.BattleM().IndexOf(m);
        void PushAllHp()
        {
            var b = Party.BattleM();
            for (int i = 0; i < b.Count; i++) { OnHpChanged?.Invoke(i, b[i].Hp, b[i].Mp); OnStatusChanged?.Invoke(i, BattleSystem.StatusText(b[i])); }
        }

        float Sec(int ms) => ms / 1000f / Mathf.Max(0.1f, messageSpeed);

        IEnumerator Play(List<BattleEvent> evs)
        {
            foreach (var ev in evs)
            {
                OnEvent?.Invoke(ev);
                int mi = ev.Member != null ? IndexOf(ev.Member) : -1;
                switch (ev.Kind)
                {
                    case BattleEventKind.Log:
                        OnLog?.Invoke(ev.Text);
                        yield return new WaitForSeconds(Sec(ev.Ms));
                        break;
                    case BattleEventKind.ClearLog: OnLogClear?.Invoke(); break;
                    case BattleEventKind.EnemyAct: OnActiveMember?.Invoke(-1); Stage.BlinkEnemy(ev.Enemy); yield return new WaitForSeconds(0.16f); break;
                    case BattleEventKind.EnemyHit: Stage.HitEnemy(ev.Enemy, ev.Amount, ev.Crit); break;
                    case BattleEventKind.EnemyKilled: Stage.KillEnemy(ev.Enemy, ev.Enemy.Boss); break;
                    case BattleEventKind.EnemyFled: Stage.RemoveEnemy(ev.Enemy); break;
                    case BattleEventKind.EnemyHealed: Stage.HealEnemy(ev.Enemy, ev.Amount); break;
                    case BattleEventKind.ActorAct:
                        OnActiveMember?.Invoke(mi);
                        Stage.ActorAct(mi, ev.Text == "attack");
                        yield return new WaitForSeconds(ev.Text == "defend" ? 0 : 0.22f);
                        break;
                    case BattleEventKind.ActorHit:
                        Stage.HitActor(mi, ev.Amount); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorHealed:
                        Stage.HealActor(mi, ev.Amount, ev.Mp, ev.Text); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorDown: Stage.SetActorDown(mi, true); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorRevived: Stage.SetActorDown(mi, false); Stage.HealActor(mi, 0, false, "復活"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.LevelUp: Stage.HealActor(mi, 0, false, "LEVEL UP"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.Effect:
                        if (ev.Text == "bolt") Stage.Flash(new Color(1f, 1f, 0.86f, 0.5f), 0.3f);   // battle.js 152
                        else if (ev.Text == "burst" && ev.Enemy != null) Stage.BlinkEnemy(ev.Enemy);
                        break;
                    case BattleEventKind.Shake: Stage.Shake(ev.Ms / 1000f); break;
                    case BattleEventKind.Flash: Stage.Flash(CssColor(ev.Color), ev.Ms / 1000f); break;
                    case BattleEventKind.Refresh:
                        if (ev.PartyHp != null)
                            for (int i = 0; i < ev.PartyHp.Length; i++) { OnHpChanged?.Invoke(i, ev.PartyHp[i], ev.PartyMp[i]); OnStatusChanged?.Invoke(i, ev.PartyStatus[i]); Stage.SetActorDown(i, ev.PartyHp[i] <= 0); }
                        break;
                }
            }
        }

        static Color ElemColor(string el) => el == "fire" ? new Color(1f, 0.48f, 0.19f) : el == "ice" ? new Color(0.66f, 0.88f, 1f) : el == "thunder" ? new Color(1f, 1f, 0.5f) : new Color(1f, 0.97f, 0.75f);

        /// <summary>"rgba(r,g,b,a)" を 色に</summary>
        static Color CssColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return new Color(1, 1, 1, 0.5f);
            int a = s.IndexOf('('), b = s.IndexOf(')');
            if (a < 0 || b < a) return new Color(1, 1, 1, 0.5f);
            var p = s.Substring(a + 1, b - a - 1).Split(',').Select(x => float.Parse(x.Trim(), global::System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new Color(p[0] / 255f, p[1] / 255f, p[2] / 255f, p.Length > 3 ? p[3] : 1);
        }
    }
}
