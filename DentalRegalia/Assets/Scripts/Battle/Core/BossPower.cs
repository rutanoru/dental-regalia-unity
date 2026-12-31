// ボスに 挑む 前の「国試浪人の めやす」の 計算(TK nakama.js 7870-7889 BATTLE2.hint / bossEvent)。
//  国試浪人(ronin)で、前に 出る 4人の 平均レベルが ボスの レベル − 6 に 届かない ときだけ 出す。
//  学院で 1レベル 上げるのに 要る 問題数 = 1 ÷(1問の 割合 × 正答率)。正答率は 30問 以上 答えて いれば 本人の もの、まだなら 6割。
using System;
using System.Linq;

namespace DentalRegalia.Battle
{
    public sealed class BossPower
    {
        /// <summary>TK B2.GAP</summary>
        public const int Gap = 6;
        public int Lv, Need, Questions;
        public string Text => $"いまの 力:Lv{Lv}　めやす:Lv{Need}\n学院で あと {Questions}問ほど 学ぶと、互角に 戦えます。";

        /// <summary>GD.BOSSES の 番号(main.js bossDef / nakama.js 7883)。r = 地方 0〜9</summary>
        public static int BossOf(int r) => r == 9 ? 10 : r;

        /// <summary>案内が 要らなければ null。answered / correct = 学習記録の 総数(RLOG.n / c)</summary>
        public static BossPower Hint(BattleData d, BattleParty p, int r, string diff, bool kid, int answered, int correct)
        {
            int i = BossOf(r);
            if (diff != "ronin" || kid || i < 0 || i >= d.Bosses.Count) return null;
            var front = p.BattleM(); if (front.Count == 0) return null;
            int lv = JsMath.RoundI((double)front.Sum(m => m.Lv) / front.Count), need = Math.Max(1, (int)(d.Bosses[i].Ml - Gap));
            if (lv >= need) return null;
            double acc = answered >= 30 ? Math.Max(0.3, Math.Min(1, (double)correct / answered)) : 0.6;
            int q = Math.Max(10, (int)Math.Ceiling((need - lv) / (d.Diff(diff).Study * acc) / 10) * 10);
            return new BossPower { Lv = lv, Need = need, Questions = q };
        }
    }
}
