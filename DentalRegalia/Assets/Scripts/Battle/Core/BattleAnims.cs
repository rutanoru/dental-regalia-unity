// 戦闘アニメの 決まり(TK js/mvassets.js ANIM_N・ATK_ANIM・spellAnim、js/battle.js hurtA)。絵は Resources/TK/rtp/anim(素材。無ければ 前の 光)
using System.Collections.Generic;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BattleAnims
    {
        public const int FrameMs = 50, Cols = 5, Cell = 192;
        public const float ActorScale = 0.6f;
        /// <summary>コマの 数(ANIM_N)</summary>
        public static readonly Dictionary<string, int> N = new Dictionary<string, int>
        {
            { "Absorb", 25 }, { "Blow", 6 }, { "Breath", 15 }, { "Claw", 6 }, { "Cure1", 28 }, { "Cure2", 26 }, { "Darkness1", 20 }, { "Earth2", 18 }, { "Fire1", 30 }, { "Fire2", 10 },
            { "Fire3", 26 }, { "Hit1", 4 }, { "HitSpecial1", 9 }, { "Holy1", 27 }, { "Howl", 10 }, { "Ice1", 15 }, { "Ice2", 21 }, { "Ice4", 4 }, { "Light1", 30 }, { "Light4", 30 },
            { "Pollen", 14 }, { "Recovery1", 30 }, { "Revival1", 25 }, { "Slash", 5 }, { "SlashSpecial1", 18 }, { "SlashSpecial2", 16 }, { "Song", 11 }, { "Special1", 6 }, { "StateDown1", 12 }, { "StateParalys", 23 },
            { "StatePoison", 15 }, { "StateSilent", 19 }, { "StateSleep", 22 }, { "StateUp1", 19 }, { "Stick", 7 }, { "Thunder1", 15 }, { "Thunder2", 6 }, { "Thunder4", 12 }, { "Wind2", 15 },
        };
        /// <summary>ふつうの 攻撃(ATK_ANIM)</summary>
        public static readonly Dictionary<string, string> Atk = new Dictionary<string, string>
        {
            { "hero", "Slash" }, { "ganz", "Slash" }, { "nox", "Claw" }, { "rin", "Stick" }, { "salt", "Stick" }, { "puru", "Blow" }, { "yata", "Claw" }, { "grin", "Slash" },
            { "pokkle", "Stick" }, { "iwao", "Blow" }, { "kohaku", "Claw" }, { "ciel", "Stick" }, { "lux", "Slash" }, { "vice", "Stick" },
        };
        public static string Attack(string id) => id != null && Atk.TryGetValue(id, out var n) ? n : null;
        /// <summary>spellAnim(s)</summary>
        public static string Act(ActionDef s)
        {
            bool strong = s.Mp >= 15, grp = s.Tgt == "group" || s.Tgt == "enemies";
            switch (s.Kind)
            {
                case "dmg":
                    return s.Elem == "fire" ? (strong ? "Fire3" : grp ? "Fire2" : "Fire1") : s.Elem == "ice" ? (grp ? "Ice2" : "Ice1") : s.Elem == "thunder" ? (strong ? "Thunder4" : grp ? "Thunder2" : "Thunder1")
                        : s.Elem == "light" ? (strong ? "Light4" : "Holy1") : "Special1";
                case "status": return s.St == "sleep" ? "StateSleep" : s.St == "silence" ? "StateSilent" : s.St == "paralyze" ? "StateParalys" : "StatePoison";
                case "debuff": return "StateDown1";
                case "drain": return "Absorb";
                case "scan": return "Light1";
                case "phys": case "multi": return s.Mul >= 2 ? "SlashSpecial2" : s.Tgt == "enemies" ? "Wind2" : "SlashSpecial1";
            }
            return null;
        }
        public static string Hurt(string el) => el == "fire" ? "Fire1" : el == "ice" ? "Ice1" : el == "thunder" ? "Thunder1" : "Hit1";
        public static string ElemSe(string el) => el == "fire" || el == "ice" || el == "thunder" ? el : "magic";
        /// <summary>呪文の 絵を 見せる 待ち(最初の 1体だけ)</summary>
        public static int DmgWait(string n) => n != null && N.TryGetValue(n, out var k) ? System.Math.Min(700, (int)System.Math.Round(k * FrameMs * 0.6)) : 0;
    }
}
