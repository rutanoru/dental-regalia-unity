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
        /// <summary>first:順番が いちばん先(てっぺき・かげぶんしん)/ prey:毒・眠りの 敵に 1.4倍</summary>
        public bool First, Prey;
        /// <summary>regen:しばらく 回復が つづく ターン数</summary>
        public int Regen;
        /// <summary>bossRate:ボスに 状態異常が 入る 率</summary>
        public double? BossRate;
    }

    /// <summary>GD.ITEMS(gd.js 112-130)。</summary>
    public sealed class ItemDef
    {
        public string Id, Name, Kind, Stat, Desc;
        public int Price;
        public double? Pw, Ratio;
        public string[] Cure;
        public bool FieldOnly;
        /// <summary>keep:売る ときに 確かめる 品</summary>
        public bool Keep;
    }

    /// <summary>GD.EQUIPS(gd.js 132-185)。Stats は hp/mp/atk/def/int/imm/spd の加算値。</summary>
    public sealed class EquipDef
    {
        public string Id, Name, Slot, Eq;
        /// <summary>武器の 性格(GD.EQTR の 鍵 dbl/mercy/calm/venom/bulwark/sip/keen/pierce)と 刃に やどる 属性</summary>
        public string Tr, El;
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
        /// <summary>絵を 探す 名前(言いかえた 敵。ふだんは null)</summary>
        public string ArtName;
        public string Name, Fam, Weak, Resist;
        /// <summary>nk_data.js の 仲間モンスターの id(序章の 相手 grin/iwao/lux。絵は その 仲間の 歩行シートの 右向き)</summary>
        public string Nk;
        public int Pal, Reg;
        public double Ml;
        public string[] Acts = new string[0];
        public bool Boss, Metal;
        public double? HpM, AtkM, DefM, ExpM, GoldM, Size;
        /// <summary>rise:一度だけ 骨から 立ちあがる(戻る HPの 割合)</summary>
        public double? Rise;
        /// <summary>ai:ボスの 段階と 段取り</summary>
        public BossAi Ai;

        public MonsterDef Clone() => (MonsterDef)MemberwiseClone();
    }

    /// <summary>GD.BOSSES[i].ai。phases:HPが hp 以下で その 段階。seq を 上から くり返す(a|b は どちらか)。dbl:2回 動く 確率、ex:2回目の 手</summary>
    public sealed class BossAi
    {
        public sealed class Phase { public double Hp = 1; public string On, Say; public string[] Seq = new string[0]; }
        public List<Phase> Phases = new List<Phase>();
        public double? Dbl;
        public string Ex;
        public bool Heads, Eye;
    }

    /// <summary>GD.EACTS(gd.js 296-315)。</summary>
    public sealed class EActDef
    {
        public string Id, Name, Msg, St, Selfbuff, Elem, Spell;
        public double? Mul, Rate;
        public bool Drain, All, Flee;
        /// <summary>ch:ためる ときの 予兆の 文({t}=狙い)/ brk:打ち消せる 属性 / wd:言霊で 打ち消せる / pall:全員への 打撃 / trail:入れ替えても 追う / fly:空 / guard:防御で やりすごせる</summary>
        public string Ch, Brk, Pack, Grab, Gim;
        public bool Wd, Pall, Trail, Fly, Guard, Call, Cover;
        public double[] Breath, Heal;
    }

    /// <summary>KIN.DIFFS(kinri.js 26-46)。</summary>
    public sealed class DiffDef
    {
        public string Key, Name, Tag;
        public double Ehp = 1, Eatk = 1, Bhp = 1, Batk = 1, Exp = 1, Gold = 1, Study, Esc, Lose;
        /// <summary>qNg:問いを 外した ターンの 力(無ければ 1=落ちない)</summary>
        public double QNg = 1;
        /// <summary>kt:言霊 1〜3つの 倍率</summary>
        public double[] Kt = { 1.7, 2.3, 3 };
        public bool NoQuiz;
        public bool IsPatient => Key == "patient";
    }

    /// <summary>KIN.BOSS_FIX / REG_FIX(kinri.js 55-58)。</summary>
    public sealed class StatFix
    {
        public double? Hp, Atk, Mag;
    }

    /// <summary>GD.monStats の戻り値(gd.js 283-293)。</summary>
    public struct MonStatBlock
    {
        public int Hp, Mp, Atk, Def, Spd, Exp, Gold;
        public double Ml;
    }
}
