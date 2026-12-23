// TK の GD(data/gd.js)と KIN(js/kinri.js)の 戦闘に使う部分の 型。
using System.Collections.Generic;

namespace DentalRegalia.Battle
{
    /// <summary>GD.CLASSES[id](gd.js 18-29)。stat(L) = g0 + g1*(L-1) + g2*(L-1)^1.5</summary>
    public sealed class ClassDef
    {
        public string Id, Name, Title;
        public Dictionary<string, double[]> G = new Dictionary<string, double[]>();
    }

    /// <summary>GD.LEARN[id](gd.js 98-109)。[Lv, id] の並び。</summary>
    public sealed class LearnDef
    {
        public List<KeyValuePair<int, string>> Spells = new List<KeyValuePair<int, string>>();
        public List<KeyValuePair<int, string>> Skills = new List<KeyValuePair<int, string>>();
    }

    /// <summary>GD.SPELLS / GD.SKILLS の1件(gd.js 34-96)。</summary>
    public sealed class ActionDef
    {
        public string Id, Name, Kind, Tgt, Elem, St, Buff, Stat, Desc;
        public bool IsSpell;
        public int Mp;
        public double[] Pw;
        public int[] Hits;
        public double? Rate, Mul, Ko, Ratio;
        public bool Twice, CureAll, FieldOnly, Field, Fixed;
        public string[] Cure;
    }

    /// <summary>GD.ITEMS(gd.js 112-130)。</summary>
    public sealed class ItemDef
    {
        public string Id, Name, Kind, Stat, Desc;
        public int Price;
        public double? Pw, Ratio;
        public string[] Cure;
        public bool FieldOnly;
    }

    /// <summary>GD.EQUIPS(gd.js 132-185)。Stats は hp/mp/atk/def/int/imm/spd の加算値。</summary>
    public sealed class EquipDef
    {
        public string Id, Name, Slot, Eq;
        public int Price;
        public Dictionary<string, double> Stats = new Dictionary<string, double>();
        public Dictionary<string, double> Res = new Dictionary<string, double>();
    }

    /// <summary>GD.FAMILY(gd.js 199-204)。</summary>
    public sealed class FamilyDef
    {
        public double Hp = 1, Atk = 1, Def = 1, Spd = 1;
    }

    /// <summary>GD.MONSTERS / RARE / BOSSES の1件(gd.js 206-281)。</summary>
    public sealed class MonsterDef
    {
        public string Name, Fam, Weak, Resist;
        /// <summary>nk_data.js の 仲間モンスターの id(序章の 相手 grin/iwao/lux。絵は その 仲間の 歩行シートの 右向き)</summary>
        public string Nk;
        public int Pal, Reg;
        public double Ml;
        public string[] Acts = new string[0];
        public bool Boss, Metal;
        public double? HpM, AtkM, DefM, ExpM, GoldM, Size;

        public MonsterDef Clone() => (MonsterDef)MemberwiseClone();
    }

    /// <summary>GD.EACTS(gd.js 296-315)。</summary>
    public sealed class EActDef
    {
        public string Id, Name, Msg, St, Selfbuff, Elem, Spell;
        public double? Mul, Rate;
        public bool Drain, All, Flee;
        public double[] Breath, Heal;
    }

    /// <summary>KIN.DIFFS(kinri.js 26-46)。</summary>
    public sealed class DiffDef
    {
        public string Key, Name, Tag;
        public double Ehp = 1, Eatk = 1, Bhp = 1, Batk = 1, Exp = 1, Gold = 1, Study, QOk = 1.5, QNg = 0.7, Esc, Lose;
        public double? QFix;
        public bool NoQuiz;
        public bool IsPatient => Key == "patient";
    }

    /// <summary>KIN.BOSS_FIX / REG_FIX(kinri.js 55-58)。</summary>
    public sealed class StatFix
    {
        public double? Hp, Atk;
    }

    /// <summary>GD.monStats の戻り値(gd.js 283-293)。</summary>
    public struct MonStatBlock
    {
        public int Hp, Mp, Atk, Def, Spd, Exp, Gold;
        public double Ml;
    }
}
