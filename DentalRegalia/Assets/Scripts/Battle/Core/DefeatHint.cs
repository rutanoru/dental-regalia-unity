// ボスに 負けた あとの 一言(「もう一度 挑む」の 問いの 前)。TK nakama.js BATTLE2.advice。
//  上から 順に 当てはまる 物を 2行まで:店の 装備 → 迷宮に 残っている 闇の 仲間 → レベル。幼いころと 裏では 出さない(呼ぶ 側で 見る)
using System;
using System.Collections.Generic;
using System.Linq;

namespace DentalRegalia.Battle
{
    public static class DefeatHint
    {
        /// <param name="town">最後に 寄った 町の 名</param>
        /// <param name="shop">その 町の 店に ある 装備と 値段</param>
        /// <param name="score">装備の 点数(TK eqScore。店の「▲」と 同じ)</param>
        /// <param name="top">GD.BOSSES の 番号。ここまでの 迷宮の 闇の 仲間を 見る。ボス 以外は -1</param>
        /// <param name="flag">State の 旗</param>
        public static List<string> Lines(BattleData d, BattleParty p, string town, IEnumerable<KeyValuePair<string, long>> shop, Func<string, double> score, int top, double bossMl, Func<string, bool> flag)
        {
            var o = new List<string>();
            // いまの お金で 買えて、着けている 物より 強い(手持ちに もっと 良い 物が あれば 数えない)
            bool Better(PartyMember m, string id)
            {
                if (!p.CanEquip(m, id)) return false; string slot = d.Equips[id].Slot; double v = score(id);
                if (m.Eq.TryGetValue(slot, out var c) && c != null && d.Equips.ContainsKey(c) && score(c) >= v) return false;
                return !p.Equips.Any(k => k.Value > 0 && d.Equips.TryGetValue(k.Key, out var e) && e.Slot == slot && p.CanEquip(m, k.Key) && score(k.Key) >= v);
            }
            if (!string.IsNullOrEmpty(town) && shop.Any(s => s.Value <= p.Gold && d.Equips.ContainsKey(s.Key) && p.Members.Any(m => Better(m, s.Key))))
                o.Add(town + "の 店に、いまより 強い 装備が ありそうだ。");
            if (d.DarkFoes.Any(k => k.Value.Reg <= Math.Min(7, top) && !flag("nkBack_" + k.Key) && !p.Members.Any(m => m.Id == k.Key)))
                o.Add("迷宮の 奥で、黒い もやの 仲間が まだ 待っている。");
            var bm = p.BattleM(); int lv = JsMath.RoundI((double)bm.Sum(m => m.Lv) / Math.Max(1, bm.Count)), need = bossMl > 0 ? (int)bossMl - BossPower.Gap : 0;
            if (lv < need) o.Add($"まだ 少し、力が 足りない。(いま Lv{lv}　めやす Lv{need})");
            return o.Take(2).ToList();
        }
    }
}
