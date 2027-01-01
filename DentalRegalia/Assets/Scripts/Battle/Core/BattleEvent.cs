// 戦闘の進行で起きたこと(見た目・UI が順に再生する)。BattleSystem は状態を すぐ書き換え、
// 何が起きたかを この並びに積む。見た目側は Ms(TK の blog の待ち時間)を目安に 1つずつ見せる。
using System.Collections.Generic;

namespace DentalRegalia.Battle
{
    public enum BattleEventKind
    {
        /// <summary>何も 出さず 待つ(TK の BWAIT)。Ms</summary>
        Pause,
        Log,            // Text を ログ窓に 1行(TK blog)。Ms は TK の待ち時間(ms、メッセージ速度補正前)
        ClearLog,       // TK blogClear
        EnemyAct,       // 敵が 動き出す(点滅)
        EnemyHit,       // 敵に ダメージ(Amount。0 なら Miss)。Crit
        EnemyKilled,    // 敵が 倒れた(フェードアウト)
        EnemyHealed,    // 敵が 回復(Amount)
        EnemyFled,      // 敵が 逃げた(すぐ消える)
        EnemyStatus,    // 敵の 状態異常・強化が 変わった
        ActorAct,       // 味方が 動き出す(Text = attack/skill/spell/item/defend)
        ActorHit,       // 味方に ダメージ(Amount。0 なら かわした)。Elem
        ActorHealed,    // 味方が 回復(Amount。Mp なら MP)
        ActorDown,      // 味方が 倒れた
        ActorRevived,   // 味方が 生き返った
        ActorStatus,    // 味方の 状態異常・強化が 変わった
        Effect,         // 演出(Text = slash/burst/bolt/sparkle、Elem、対象 Enemy)
        Shake,          // 画面の揺れ(Ms)
        Flash,          // 画面の点滅(Color = CSS の色文字列、Ms)
        Refresh,        // 状態表示の 更新(TK refreshStatus)
        LevelUp,        // レベルが 上がった(Member、Amount = 新レベル)
        Se,             // 効果音(Text = TK の se の 名前)
        Pop,            // 頭上の 字(Enemy か Member、Text。中断! / 見切り / 捕)
        EnemyJoined,    // 敵が 増えた(分裂・指笛・ヒュドラの首)。Enemy
        Swap,           // 入れ替え(Member = 入った 人、Other = 下がった 人)
        Anim,           // 戦闘アニメ(TK playAnim)。Text = 絵の 名前(無ければ Fx だけ)、相手 Enemy か Member、Scale、Ms = 後の 待ち(絵か Fx が 出た ときだけ)
        Wait,           // TK の wait()。Ms
        Won,            // 勝った 瞬間(TK victory() の 始め:曲を 止めて 勝利の 曲)
        Result,         // 戦闘の結果が 決まった(Text = win/lose/escape)
    }

    public sealed class BattleEvent
    {
        public BattleEventKind Kind;
        public string Text;
        public int Ms;
        public Enemy Enemy;
        public PartyMember Member;
        public int Amount;
        public bool Crit, Mp;
        public string Elem, Color;
        /// <summary>Anim:大きさ(192px の 何倍か)と、絵が 無い ときの 光(Effect の Text)</summary>
        public float Scale; public string Fx;
        /// <summary>この出来事の 直後の HP / MP(味方は Member、敵は Enemy のもの)。</summary>
        public int HpAfter, MpAfter;
        /// <summary>味方の 出来事の 直後の 最大HP / 最大MP / 状態の字。計算は 先まで 進んで いるので、見た目は PartyMember では なく これを 使う</summary>
        public int MhpAfter, MmpAfter;
        public string StatusAfter;
        /// <summary>EnemyStatus の 直後に 眠って いるか</summary>
        public bool Asleep;
        /// <summary>Refresh のときの 戦う4人の HP / MP / 状態の短い字(TK ST_ICON)。</summary>
        public int[] PartyHp, PartyMp, PartyMhp, PartyMmp;
        public string[] PartyStatus;
        /// <summary>どの 出来事にも 付く 仲間の 印(ActorMarkOf)。0 なし / 1 糸 / 2 影 / 3 仁王立ち</summary>
        public int[] PartyMarks;
        /// <summary>Refresh のときの 戦う4人(入れ替えで 並びが 変わる)・傷が わからない 状態か・敵の 印</summary>
        public PartyMember[] Party;
        public PartyMember Other;
        public bool HpHidden;
        public EnemyMark[] Marks;
        /// <summary>LevelUp の 札</summary>
        public LevelCard Card;

        public override string ToString() => Kind == BattleEventKind.Log ? Text : $"<{Kind}{(Enemy != null ? " " + Enemy.Name : "")}{(Member != null ? " " + Member.Id : "")}{(Amount != 0 ? " " + Amount : "")}>";
    }

    /// <summary>敵の 上の 印の 写し(battle.js drawMarks / drawBones / drawPart)</summary>
    public struct EnemyMark
    {
        public Enemy Enemy;
        public int Hp;
        public bool Alive, Armor, Shell, Guard, Charge, Bones, Burnt;
        public string ChargeElem, Eye, Status;
    }

    /// <summary>レベルアップの 札(battle.js levelCard)</summary>
    public sealed class LevelCard
    {
        public struct Skill { public string Name, Desc; public int? Mp; }
        public PartyMember Member;
        public int LvFrom, LvTo;
        public Dictionary<string, int> Before, After;
        public List<Skill> Learned = new List<Skill>();
    }

    public enum BattleResult { None, Win, Lose, Escape }

    /// <summary>1回の進行(開始・1ターン・逃げる)で起きたこと。</summary>
    public sealed class BattleStep
    {
        public List<BattleEvent> Events = new List<BattleEvent>();
        public BattleResult Result;
    }
}
