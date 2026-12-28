using System.Collections.Generic;

namespace DentalRegalia.World
{
    /// <summary>
    /// 汎用の人物(npc1・guard・t2 など)を、その土地の服装の住人の歩行シートに替える
    /// (TK nakama.js:3734 mobKind と 8662 の swap。町と部屋だけ。地図に最初から居る人は書き出しの時に済んでいて、舞台の人物に使う)。
    /// </summary>
    public static class TkMob
    {
        static string Cat(string k)
        {
            switch (k)
            {
                case "npc1": case "npc4": case "npc5": return "YM";
                case "npc2": case "npc6": case "npc7": case "woman2": return "YF";
                case "npc3": return "OM"; case "elder": return "EL"; case "npc8": case "oldwoman": return "OW";
                case "guard": return "G"; case "clerk": return "CL"; case "innk": return "IN"; case "smith": case "armor": return "SM";
            }
            return null;
        }

        // 地方ごとの YM / YF / OM / G / GC(城) / CL
        static readonly string[][] R =
        {
            new[] { "m_travel m_boy m_farmer", "m_maid m_girl m_waitress", "m_oldman", "s_spear s_sword", "s_knight s_gknight", "m_travel", "m_waitress" },
            new[] { "m_farmer m_boy m_travel", "m_maid m_girl", "m_oldman", "m_guard", null, "m_farmer", "m_waitress" },
            new[] { "m_desM m_travel m_desM", "m_desW m_poorG m_desW", "m_beggar m_oldman", "d_spear d_sword", "d_officer d_general", "m_desM", "m_desW" },
            new[] { "m_smith m_farmer m_boy", "m_maid m_waitress m_girl", "m_oldman", "m_guard", null, "m_farmer", "m_waitress" },
            new[] { "m_travel m_boy m_farmer", "m_poorG m_maid m_girl", "m_beggar m_oldman", "m_guard", null, "m_travel", "m_waitress" },
            new[] { "m_furM m_furM m_travel", "m_furG m_maid m_furG", "m_oldman", "s_sword s_knight", "s_knight s_gknight", "m_furM", "m_waitress" },
            new[] { "s_spear s_sword m_travel", "m_waitress m_maid", "m_oldman", "s_spear s_sword s_knight", null, "m_smith", "m_waitress" },
            new[] { "m_farmer m_boy j_samurai", "m_maid m_girl", "m_oldman", "j_ashigaru j_samurai", "j_banner j_general", "m_farmer", "m_waitress" },
        };

        /// <summary>x, y は TK での人物の置き場所(絵の割りふりに使う)。</summary>
        public static string Kind(string k, string mapKind, string role, int r, int x, int y)
        {
            string by = r == 2 ? "m_desM" : r == 5 ? "m_furM" : "m_travel";
            switch (k)
            {
                case "t1": case "t5": return by;
                case "t2": return r == 5 ? "m_furM" : "m_farmer";
                case "t3": return r == 2 ? "d_sword" : "s_sword";
                case "t4": return r == 3 ? "m_smith" : r == 5 ? "m_oldman" : "m_travel";
                case "t6": return "m_travel";
                case "t7": return r == 2 ? "m_desM" : r == 5 ? "m_furM" : "m_farmer";
                case "t8": return "m_farmer";
                case "t9": return r == 4 ? "m_oldman" : by;
                case "t10": return r == 2 ? "m_beggar" : by;
                case "blonde": return "m_girl"; case "maid": return "m_maid"; case "whitegirl": return r == 5 ? "m_furG" : "m_maid"; case "wgirl": return "m_poorG";
                case "bknight": return r == 6 ? "s_gknight" : "s_knight"; case "redhair": return r == 2 ? "m_desM" : "m_smith";
                case "gboy": return r == 3 ? "gboy" : r == 6 ? "s_spear" : "m_boy";
            }
            string c = Cat(k);
            if (c == null || (mapKind != "town" && mapKind != "room") || r < 0 || r >= R.Length) return k;
            if (mapKind == "town" && r == 2 && k == "npc1") return "m_boy";
            if (mapKind == "town" && r == 2 && k == "woman2") return "m_poorG";
            if (c == "EL") return "m_oldman";
            if (c == "OW") return "m_oldwoman";
            if (c == "SM") return "m_smith";
            string l = c == "YM" ? R[r][0] : c == "YF" ? R[r][1] : c == "OM" ? R[r][2] : c == "CL" ? R[r][5] : c == "IN" ? R[r][6]
                : mapKind == "room" && role == "castle" && R[r][4] != null ? R[r][4] : R[r][3];
            var p = l.Split(' ');
            return p[(int)((uint)(x * 7 + y * 13) % (uint)p.Length)];
        }

        /// <summary>"chars/npc5" → "chars/m_travel"。替えない物はそのまま。</summary>
        public static string Sheet(string sheet, MapData m, int x, int y)
            => m == null || sheet == null || !sheet.StartsWith("chars/") ? sheet : "chars/" + Kind(sheet.Substring(6), m.kind, m.role, m.region, x, y);
    }
}
