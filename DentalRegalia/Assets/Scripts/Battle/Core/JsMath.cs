// TK(JavaScript)と同じ数値の振る舞いを再現する小道具。
//  - Math.round は「+0.5 して切り捨て」(C# の Math.Round は銀行丸めなので使わない)
//  - rnd / rint / pick / shuffle は js/core.js 7-12 行と同じ式・同じ乱数の消費順
//  - Mulberry32 は js/core.js 14 行 srand() と同じ列を返す(テストで TK と乱数をそろえるため)
using System;
using System.Collections.Generic;

namespace DentalRegalia.Battle
{
    public static class JsMath
    {
        /// <summary>JS の Math.round。</summary>
        public static double Round(double x) => Math.Floor(x + 0.5);
        public static int RoundI(double x) => (int)Math.Floor(x + 0.5);
        public static long RoundL(double x) => (long)Math.Floor(x + 0.5);
        /// <summary>core.js 9: clamp</summary>
        public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        /// <summary>JS の `x || d`(数値。0 と未定義は d)。</summary>
        public static double Or(double? x, double d) => x.HasValue && x.Value != 0 && !double.IsNaN(x.Value) ? x.Value : d;
    }

    /// <summary>戦闘で使う乱数。Next() は JS の Math.random() と同じ [0,1)。</summary>
    public interface IBattleRandom
    {
        double Next();
    }

    public static class BattleRandomExt
    {
        /// <summary>core.js 7: rnd(a,b) = a + Math.random()*(b-a)</summary>
        public static double Rnd(this IBattleRandom r, double a, double b) => a + r.Next() * (b - a);
        /// <summary>core.js 8: rint(a,b) = floor(a + Math.random()*(b-a+1))</summary>
        public static int Rint(this IBattleRandom r, double a, double b) => (int)Math.Floor(a + r.Next() * (b - a + 1));
        /// <summary>core.js 10: pick(a) = a[floor(Math.random()*a.length)]</summary>
        public static T Pick<T>(this IBattleRandom r, IList<T> a) => a[(int)Math.Floor(r.Next() * a.Count)];
        /// <summary>core.js 12: shuffle(a)(その場で並べ替えて返す)</summary>
        public static List<T> Shuffle<T>(this IBattleRandom r, List<T> a)
        {
            for (int i = a.Count - 1; i > 0; i--)
            {
                int j = (int)Math.Floor(r.Next() * (i + 1));
                (a[i], a[j]) = (a[j], a[i]);
            }
            return a;
        }
    }

    /// <summary>core.js 14 srand(seed) と同じ Mulberry32。</summary>
    public sealed class Mulberry32 : IBattleRandom
    {
        uint a;
        public Mulberry32(uint seed) { a = seed; }
        public double Next()
        {
            unchecked
            {
                a += 0x6D2B79F5u;
                uint t = (a ^ (a >> 15)) * (1u | a);
                t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
    }

    /// <summary>ふだんの遊び用(System.Random)。</summary>
    public sealed class SystemBattleRandom : IBattleRandom
    {
        readonly Random r;
        public SystemBattleRandom(int? seed = null) { r = seed.HasValue ? new Random(seed.Value) : new Random(); }
        public double Next() => r.NextDouble();
    }

    /// <summary>決まった値を返す(テスト用)。</summary>
    public sealed class FixedBattleRandom : IBattleRandom
    {
        readonly double v;
        public FixedBattleRandom(double v) { this.v = v; }
        public double Next() => v;
    }
}
