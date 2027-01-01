// 戦闘の 味方の 姿(TK mvassets.js 180-225 SVM/SV_FACE/svCurMotion/drawSV、nakama.js 118-140・455-475 仲間モンスターと ヴァイス、8425・11248 立ち位置)。
// 絵は Resources/TK/sv/<id>(Tools/export/export_sv.js)。計算だけ。描くのは BattleStageParty.cs。Tests/Battle/tk_sv.json(TK に 描かせた 結果)と 照らす
using System.Collections.Generic;
using UnityEngine;

namespace DentalRegalia.Battle
{
    public static class SvMotion
    {
        public const int Walk = 0, Wait = 1, Chant = 2, Guard = 3, Damage = 4, Evade = 5, Thrust = 6, Swing = 7, Missile = 8, Skill = 9, Spell = 10, Item = 11, Escape = 12, Victory = 13, Dying = 14, Abnormal = 15, Sleep = 16, Dead = 17;
        public static readonly string[] Names = { "walk", "wait", "chant", "guard", "damage", "evade", "thrust", "swing", "missile", "skill", "spell", "item", "escape", "victory", "dying", "abnormal", "sleep", "dead" };

        /// <summary>その人の この 姿は どの 段の どの コマで 描くか(生成した 絵の 行と 動きの 名が ずれている ため)</summary>
        public sealed class Face { public int M, F = -1; public int[] Fr; public bool Br, Hop, Jolt, Flip; }
        static Face X(int m, int f = -1, int[] fr = null, bool br = false, bool hop = false, bool jolt = false, bool flip = false) => new Face { M = m, F = f, Fr = fr, Br = br, Hop = hop, Jolt = jolt, Flip = flip };
        public static readonly Dictionary<string, Dictionary<int, Face>> Faces = new Dictionary<string, Dictionary<int, Face>>
        {
            ["hero"] = new Dictionary<int, Face> { [Wait] = X(11, 0, br: true), [Walk] = X(0, fr: new[] { 0, 1, 0, 1 }, flip: true), [Chant] = X(2, flip: true), [Spell] = X(10, flip: true), [Skill] = X(6), [Victory] = X(2, 2, hop: true, flip: true), [Escape] = X(0, 1) },
            ["rin"] = new Dictionary<int, Face> { [Spell] = X(9), [Victory] = X(9, 0, hop: true) },
            ["ganz"] = new Dictionary<int, Face> { [Sleep] = X(16, 2), [Dead] = X(17, 0), [Victory] = X(13, 0, hop: true) },
            ["nox"] = new Dictionary<int, Face> { [Wait] = X(6, 0, br: true), [Guard] = X(6, 0, br: true), [Chant] = X(11, fr: new[] { 0, 1, 2, 1 }), [Spell] = X(11), [Swing] = X(9), [Victory] = X(6, 0, hop: true) },
            ["masha"] = new Dictionary<int, Face> { [Sleep] = X(16, flip: true), [Dead] = X(17, flip: true) },
            ["salt"] = new Dictionary<int, Face> { [Walk] = X(6, 0, br: true), [Wait] = X(6, 0, br: true), [Guard] = X(6, 0, br: true), [Chant] = X(10, fr: new[] { 0, 0, 1, 1 }), [Damage] = X(6, 0, jolt: true), [Evade] = X(6, 0, jolt: true), [Item] = X(8, 0), [Abnormal] = X(14), [Victory] = X(6, 0, hop: true), [Escape] = X(6, 0) },
        };
        public static readonly string[] Humans = { "hero", "rin", "ganz", "salt", "nox", "masha" };
        public static readonly string[] Monsters = { "puru", "yata", "grin", "pokkle", "iwao", "kohaku", "ciel", "lux" };
        /// <summary>1行3コマ だけの 絵(仲間モンスター 128px・ヴァイス 64px)</summary>
        public static bool IsRow(string key) => key == "vice" || System.Array.IndexOf(Monsters, key) >= 0;
        /// <summary>場の 光を 塗るのは 6人だけ(nakama.js の 外側の 包み。子どもの 絵は 内側で 差しかえるので 塗らない)</summary>
        /// <summary>倒れた 姿の 寝かせ方(TK nakama.js drawLay):まん中の コマの、左の 余白(寝ると 下に なる)と 上下の まん中。128 の コマの px。px は Unity の 下からの 並び</summary>
        public static (int left, int mid) LayBox(Color32[] px, int w, int h)
        {
            int fw = w / 3, l = fw, t = h, b = 0;
            for (int v = 0; v < h; v++) for (int u = 0; u < fw; u++) if (px[(h - 1 - v) * w + fw + u].a > 60) { l = Mathf.Min(l, u); t = Mathf.Min(t, v); b = Mathf.Max(b, v + 1); }
            if (b <= t) { l = 0; t = 0; b = h; }
            return (Mathf.FloorToInt(l * 128f / fw + 0.5f), Mathf.FloorToInt((t + b) * 64f / h + 0.5f));
        }
        /// <summary>横だおしの 板の まん中(足もとから 右・上、px)。ヴァイスは 剣の ぶん 26 沈める</summary>
        public static Vector2 LayAt(string key, (int left, int mid) b) => new Vector2(64 - b.mid, 66 - b.left - (key == "vice" ? 26 : 0));
        public static bool Lit(string key) => System.Array.IndexOf(Humans, key) >= 0;
        static readonly int[] LoopFr = { 0, 1, 2, 1 };
        static bool Loops(int mo) => mo <= Guard || mo >= Victory && mo <= Sleep;

        /// <summary>svCurMotion:倒れ > 動いている 途中 > 勝ち > 眠り > 異常 > 防御 > 瀕死 > 待ち</summary>
        public static int Current(int hp, int mhp, bool sleep, bool ill, bool defend, bool won, int acting)
            => hp <= 0 ? Dead : acting >= 0 ? acting : won ? Victory : sleep ? Sleep : ill ? Abnormal : defend ? Guard : hp < mhp / 4f ? Dying : Wait;

        public struct Cell
        {
            /// <summary>絵の 中の 場所(左上から の px)と 1コマの 大きさ</summary>
            public int Sx, Sy, Size;
            /// <summary>足もとからの ずれ(画面の px、下が +)。Top = 絵の 上の はし(-128 が ふつう)。ShY = 影の まん中</summary>
            public float Dx, Top, ShY;
            /// <summary>Lay = 倒れた 仲間モンスター・ヴァイス(灰色・うすく・横だおし)。Z = 眠りの 字の 高さ(NaN で なし)</summary>
            public bool Flip, Lay; public float Z;
        }
        /// <summary>key の mo の 絵。t = 動き出してから の ms(動いた ことが なければ 999)、now = 時計の ms、order = 並び(勝ちの 跳ねの ずらし)</summary>
        public static Cell Frame(string key, int mo, float t, float now, int order, bool acting, bool fwd)
        {
            var c = new Cell { Z = float.NaN, ShY = -2 }; float dy = 0;
            float Hop() { float ph = (now / 640f + Mathf.Max(0, order) * 0.27f) % 1f; return ph < 0.4f ? -JsRound(Mathf.Sin(ph / 0.4f * Mathf.PI) * 12) : 0; }
            float Jolt() => JsRound(Mathf.Sin(Mathf.Min(1, t / 450f) * Mathf.PI) * 8);
            float breath = Mathf.Floor(now / 700f) % 2;
            if (IsRow(key))
            {
                c.Size = key == "vice" ? 64 : 128; int col = 1;
                if (mo == Walk || mo == Escape || acting && (mo == Swing || mo == Thrust || mo == Missile || mo == Skill || mo == Spell || mo == Item || mo == Chant)) col = LoopFr[(int)Mathf.Floor(now / 120f) % 4];
                if (mo == Wait || mo == Guard || mo == Dying || mo == Abnormal) dy = breath;
                if (mo == Victory) dy = Hop();
                if (mo == Damage || mo == Evade) c.Dx = Jolt();
                if (acting && fwd) c.Dx -= 6;
                c.Sx = col * c.Size; c.Top = dy - (key == "vice" ? 128 : 132);
                if (mo == Dead) c.Lay = true; else if (mo == Sleep) c.Z = -96 + Mathf.Sin(now / 200f) * 4;
                return c;
            }
            Face o = null; if (Faces.TryGetValue(key, out var fs)) fs.TryGetValue(mo, out o);
            bool loop = Loops(mo); int m = o != null ? o.M : mo, f;
            if (o != null && o.F >= 0) f = o.F;
            else if (loop) { var fr = o?.Fr ?? LoopFr; f = fr[(int)Mathf.Floor(now / 160f) % fr.Length]; }
            else f = Mathf.Min(2, Mathf.FloorToInt(t / 110f));
            if (o != null) { if (o.Br) dy = breath; if (o.Hop) dy = Hop(); if (o.Jolt) c.Dx = Jolt(); c.Flip = o.Flip; }
            float up = key == "salt" ? -10 : 0;   // 頭の てっぺんを 描き足した ぶん、絵の 中で 5px 下げて ある(fixSalt)
            c.Size = 64; c.Sx = (m / 6 * 3 + f) * 64; c.Sy = m % 6 * 64; c.Top = dy - 128 + up; c.ShY += up;
            return c;
        }
        /// <summary>JS の Math.round(.5 は 上へ)</summary>
        static float JsRound(float v) => Mathf.Floor(v + 0.5f);

        /// <summary>立ち位置(足もと。816×624 の 座標)。縦に 広く、互い違いに。白い 髪の 二人(リン・ソルト)は 隣に しない</summary>
        public static Vector2[] Layout(IList<string> ids, bool touch, bool port)
        {
            int n = ids.Count; var r = new Vector2[n]; if (n == 0) return r;
            if (n == 1) { r[0] = new Vector2(588, 270); return r; }
            bool t = touch && !port; float y0 = t ? 132 : port ? 150 : 138, y1 = t ? 322 : port ? 408 : 376, gap = Mathf.Min(port ? 88 : 82, (y1 - y0) / (n - 1)), zig = t ? 92 : 78, top = n < 4 ? y0 + (3 - n + 1) * gap * 0.35f : y0;
            var od = new int[n]; for (int i = 0; i < n; i++) od[i] = i;
            bool Pale(int i) => ids[i] == "rin" || ids[i] == "salt";
            for (int i = 1; i < n; i++)
                if (Pale(od[i]) && Pale(od[i - 1])) { int j = i + 1 < n ? i + 1 : i - 2; if (j < 0) continue; if (j > i) (od[i], od[j]) = (od[j], od[i]); else (od[j], od[i - 1]) = (od[i - 1], od[j]); }
            for (int s = 0; s < n; s++) r[od[s]] = new Vector2(574 + s * 24 + s % 2 * zig, Mathf.Floor(top + s * gap + 0.5f) + 64);
            return r;
        }
        /// <summary>816 より 広い 画面では 中央へ 移し、味方は さらに 少し 右へ(nakama.js 10262 spread)。狭い 画面は 幅に 合わせて 縮める</summary>
        public static float WideX(float x, float w) => w >= 816 ? x + (w - 816) / 2 + Mathf.Min(64, (w - 816) * 0.16f) : x * w / 816f;

        /// <summary>場の 光(nakama.js 7981 VIS.AIR:照り返しの 色・強さ・影の 色)</summary>
        public static readonly Dictionary<string, (int glow, float ga, int shade)> Air = new Dictionary<string, (int, float, int)>
        {
            ["F0"] = (0xcfe89a, .16f, 0x6a86a8), ["F1"] = (0xa8d880, .20f, 0x3f6a52), ["F2"] = (0xf2c67c, .26f, 0x8a6a58), ["F3"] = (0xff7a30, .34f, 0x3a1c22), ["F4"] = (0xa890c0, .24f, 0x3c3450), ["F5"] = (0xe8f4ff, .30f, 0x6a86b4),
            ["F6"] = (0xd8b48a, .20f, 0x5a5668), ["F7"] = (0xc060ff, .32f, 0x241a40), ["D0"] = (0xb0a48c, .16f, 0x3a3436), ["D1"] = (0xa8d880, .20f, 0x3f6a52), ["D2"] = (0xf0b860, .26f, 0x4a2e22), ["D3"] = (0xff6a24, .34f, 0x2a1016),
            ["D4"] = (0x8ad0a0, .24f, 0x1c3430), ["D5"] = (0xc0e6ff, .32f, 0x3a5a90), ["D6"] = (0xfff0d0, .24f, 0x6a5648), ["D7"] = (0xa060ff, .34f, 0x160e2c), ["D8"] = (0xff9a50, .22f, 0x1c1830), ["D9"] = (0xfff0c8, .26f, 0x6a6080),
            ["fall"] = (0xa070d0, .26f, 0x241a38), ["throne"] = (0xff4060, .28f, 0x1a0c20), ["sky"] = (0xfff0c8, .24f, 0x5a5a80), ["ura"] = (0xe8e4f4, .22f, 0x4a4a68),
        };
        /// <summary>battleAir:どの 光か</summary>
        public static string AirKey(bool throne, bool ura, bool kin, bool dungeon, bool fall, int region)
        {
            int r = Mathf.Clamp(region, 0, 9);
            return throne ? "throne" : ura ? "ura" : kin ? "D1" : dungeon ? "D" + r : fall && r <= 6 ? "fall" : r == 9 ? "sky" : "F" + Mathf.Min(7, r);
        }
        /// <summary>絵に 場の 光を 塗る(コマごとに 足もとへ 照り返し、全体に 影の 色 1割)。px は Unity の 並び(下の 行から)</summary>
        public static void Light(Color32[] px, int w, int h, string air)
        {
            if (!Air.TryGetValue(air ?? "", out var a)) return;
            for (int y = 0; y < h; y++)
            {
                int ty = (h - 1 - y) % 64; float k = Mathf.Clamp01((ty + 0.5f - 24) / 36f) * a.ga * 0.8f;
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; var c = px[i]; if (c.a == 0) continue;
                    byte Mix(byte v, int sh) => (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(v, a.glow >> sh & 255, k), a.shade >> sh & 255, 0.10f));
                    px[i] = new Color32(Mix(c.r, 16), Mix(c.g, 8), Mix(c.b, 0), c.a);
                }
            }
        }
    }
}
