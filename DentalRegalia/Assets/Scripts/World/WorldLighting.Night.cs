using System.Collections.Generic;
using System.Text.RegularExpressions;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 夜の 部屋(宿の 夜の 会話)と 黒い 月の 町。灯りの まわりだけ 残して 暗くする(TK nakama.js 10734〜 の shade / hook の 写し)。
    /// 部屋は 文に 合わせて 暗くなり、操作が 返るか 朝の 挨拶で 明るく 戻る。計算は WorldReveal.hlsl の DRNight。
    /// </summary>
    public partial class WorldLighting
    {
        struct Lamp { public float x, z, r, seed; }
        readonly List<Lamp> m_lamps = new List<Lamp>();
        float m_nightTown, m_night, m_nt, m_nightTilt; bool m_nightRoom; float m_nightOut;
        static WorldLighting s_live;

        /// <summary>今の 夜の 濃さ(試験用)。</summary>
        public float NightAmount => m_nightTown > 0f ? m_nightTown : m_nt;
        public float NightGoal => m_night;
        public int LampCount => m_lamps.Count;

        // 灯りの 位置と 半径(TK の 画素。升の 左上から)。OUT_L(nakama.js 10736)と IN_LIGHT(interior.js 447、半径は 1.7 倍)
        static readonly Dictionary<string, Vector3> OutL = new Dictionary<string, Vector3>
        {
            ["torch"] = new Vector3(24, -4, 120), ["lantern"] = new Vector3(24, 0, 92), ["lamp"] = new Vector3(24, -64, 130), ["campfire"] = new Vector3(24, 20, 150), ["brazier"] = new Vector3(24, 2, 120),
        };
        static readonly Dictionary<string, Vector3> InL = new Dictionary<string, Vector3>
        {
            ["irori"] = new Vector3(24, 30, 70), ["fireplace"] = new Vector3(72, -10, 90), ["hearth"] = new Vector3(48, 16, 80), ["stove"] = new Vector3(24, 18, 60), ["oven"] = new Vector3(48, 30, 70),
            ["forge"] = new Vector3(48, -4, 100), ["brazier"] = new Vector3(24, 2, 60), ["cand"] = new Vector3(24, -30, 46), ["lanternP"] = new Vector3(24, -11, 50), ["lampF"] = new Vector3(24, -30, 50), ["lanternS"] = new Vector3(24, 18, 40),
        };
        static readonly Regex Dark74 = new Regex("灯りが 消えた あと"), Dark60 = new Regex("^夜ふけ。|^夜中。|^その夜、誰も 眠れ|^決戦の 前の夜|^最果ての 宿。"), Morning = new Regex("おはよう|ゆうべは");

        /// <summary>会話・語りの 1 頁(名前の 札を 含む もとの 文)。夜の 文なら 部屋を 暗くする。</summary>
        public static void NightCue(string page)
        {
            var w = s_live; if (w == null || !w.m_nightRoom || string.IsNullOrEmpty(page) || StoryRecall.On) return;
            foreach (var p in page.Split('\f'))
            {
                if (Dark74.IsMatch(p)) w.m_night = 0.74f;
                if (Dark60.IsMatch(p)) w.m_night = 0.6f;
                if (Morning.IsMatch(p)) w.m_night = 0f;
            }
        }

        public void SetupNightForTest(MapData m, SaveData st) => SetupNight(MoodFor(m, st), m, 8f);

        void SetupNight(Mood md, MapData map, float tiltDeg)
        {
            s_live = this; m_lamps.Clear(); m_night = m_nt = m_nightOut = 0f; WorldStoryStage.Talking = false;
            m_nightRoom = map.kind == "room"; m_nightTown = !md.flat && map.kind == "town" ? md.night : 0f;
            float t = tiltDeg * Mathf.Deg2Rad; m_nightTilt = (1f - Mathf.Sin(t)) / Mathf.Cos(t);
            if (!m_nightRoom && m_nightTown <= 0f) return;
            float ts = Mathf.Max(1f, map.ts);
            void Add(float px, float py, float r) => m_lamps.Add(new Lamp { x = px / ts, z = -py / ts, r = r / ts, seed = m_lamps.Count * 2f });
            if (m_nightRoom) foreach (var l in map.lights) Add(l.x, l.y, Mathf.Max(86f, l.r * 1.7f));
            foreach (var o in map.objects)
                if (o.key != null && o.tx >= 0 && (m_nightRoom ? InL : OutL).TryGetValue(o.key, out var d))
                    Add(o.tx * ts + d.x, o.ty * ts + d.y, d.z * (m_nightRoom ? 1.7f : 1f));
            if (!m_nightRoom)
                foreach (var e in map.events)
                    if (e.sprType != null && Regex.IsMatch(e.sprType, "candle|lantern|torch|fire")) Add(e.x * ts + 24f, e.y * ts + 20f, 84f);
            if (m_nightTown > 0f) PushNight(m_nightTown, new Color(15f / 255f, 7f / 255f, 44f / 255f));
        }

        void UpdateNight()
        {
            if (m_nightTown > 0f) { PushNight(m_nightTown, new Color(15f / 255f, 7f / 255f, 44f / 255f)); return; }
            if (!m_nightRoom) return;
            if (m_night > 0f)
            {
                // 操作が 返ったら 明るく。宿の 夜話は StoryBusy に ならず 続けて 主人の「おはようございます」に なるので、舞台の 外の 会話が 開いたら 朝(窓が 閉じる 途中と 間違えないよう 少し 待つ)
                var wm = WorldManager.Instance;
                bool free = wm != null && !wm.Busy, outside = DialogueService.IsOpen && !WorldStoryStage.Talking && !StoryRunner.IsRunning;
                m_nightOut = free || outside ? m_nightOut + Time.unscaledDeltaTime : 0f;
                if (m_nightOut > 0.3f) m_night = 0f;
            }
            if (m_nt <= 0f && m_night <= 0f) return;
            m_nt = Mathf.MoveTowards(m_nt, m_night, Mathf.Min(0.1f, Time.unscaledDeltaTime) * 1.6f);
            if (m_nt <= 0.01f && m_night <= 0f) { m_nt = 0f; m_darkVec = Vector4.zero; Shader.SetGlobalVector(DarkId, Vector4.zero); return; }
            PushNight(m_nt, new Color(5f / 255f, 7f / 255f, 30f / 255f));
        }

        void PushNight(float a, Color col)
        {
            Vector3 c = m_player != null ? m_player.position : Vector3.zero;
            int n = 0;
            if (m_player != null) m_holeBuf[n++] = new Vector4(c.x, WorldCamera.PlayerCellCenter(c).z + 14f / 48f, 120f / 48f, 0.42f);   // TK spot(px + 24, py + 10): 升の 上端から 10(position は 足元)
            m_holeOrder.Clear();
            for (int i = 0; i < m_lamps.Count; i++)
            {
                float dx = m_lamps[i].x - c.x, dz = m_lamps[i].z - c.z, d = Mathf.Sqrt(dx * dx + dz * dz) - m_lamps[i].r;
                if (d < 24f) m_holeOrder.Add(new Vector2(d, i));
            }
            if (m_holeOrder.Count > MaxHoles - n) m_holeOrder.Sort((p, q) => p.x.CompareTo(q.x));
            float now = Time.time * 1000f / 170f;
            for (int k = 0; k < m_holeOrder.Count && n < MaxHoles; k++)
            {
                var h = m_lamps[(int)m_holeOrder[k].y];
                m_holeBuf[n++] = new Vector4(h.x, h.z, h.r * (1f + 0.03f * Mathf.Sin(now + h.seed)), 0.92f);
            }
            HoleCount = n;
            m_darkVec = new Vector4(a, 2f, 0f, m_nightTilt);
            Shader.SetGlobalVector(DarkId, m_darkVec); Shader.SetGlobalVector(DarkColId, new Vector4(col.r, col.g, col.b, 1f));
            Shader.SetGlobalVectorArray(HolesId, m_holeBuf); Shader.SetGlobalFloat(HoleCountId, n);
        }
    }
}
