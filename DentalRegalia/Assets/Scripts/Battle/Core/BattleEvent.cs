// 戦闘の進行で起きたこと(見た目・UI が順に再生する)。BattleSystem は状態を すぐ書き換え、
// 何が起きたかを この並びに積む。見た目側は Ms(TK の blog の待ち時間)を目安に 1つずつ見せる。
using System.Collections.Generic;

namespace DentalRegalia.Battle
{
    public enum BattleEventKind
    {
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
        /// <summary>この出来事の 直後の HP / MP(味方は Member、敵は Enemy のもの)。</summary>
        public int HpAfter, MpAfter;
        /// <summary>Refresh のときの 戦う4人の HP / MP / 状態の短い字(TK ST_ICON)。</summary>
        public int[] PartyHp, PartyMp;
        public string[] PartyStatus;

        public override string ToString() => Kind == BattleEventKind.Log ? Text : $"<{Kind}{(Enemy != null ? " " + Enemy.Name : "")}{(Member != null ? " " + Member.Id : "")}{(Amount != 0 ? " " + Amount : "")}>";
    }

    public enum BattleResult { None, Win, Lose, Escape }

    /// <summary>1回の進行(開始・1ターン・逃げる)で起きたこと。</summary>
    public sealed class BattleStep
    {
        public List<BattleEvent> Events = new List<BattleEvent>();
        public BattleResult Result;
    }
}
