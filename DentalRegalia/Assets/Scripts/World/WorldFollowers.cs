using System.Collections.Generic;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 仲間の隊列歩行(TK scene_map.js: FOL / gatherFollowers / playerStep)。
    /// パーティの2人目以降が、1歩ごとに「前の人が居たマス」へ同じ速さで動く。マップに入った時は全員プレイヤーと同じマス。
    /// 絵は Resources/TK/chars/party_&lt;id&gt;(無ければ chars/&lt;id&gt;)。仲間は通行を塞がない。
    /// </summary>
    public class WorldFollowers : MonoBehaviour
    {
        public readonly List<WorldCharacter> Members = new List<WorldCharacter>();
        readonly List<string> m_ids = new List<string>();
        bool m_kid;

        /// <summary>仲間の表に居ない同行者の歩行シート(TK drawPartyChar の s2vx = 兜のヴァイス)。居なければ null。</summary>
        public static string Guest(string id) => id == "s2vx" ? "chars/vx_helm" : null;

        /// <summary>今の並び(確認用)。</summary>
        public IReadOnlyList<string> Ids => m_ids;

        /// <summary>パーティの並び(先頭=主人公)に合わせて作り直し、全員をプレイヤーの位置に集める。</summary>
        public void Gather(MapBuilder builder, WorldCharacter leader, List<string> party) { ClearExtras(); GatherCore(builder, leader, party); }

        void GatherCore(MapBuilder builder, WorldCharacter leader, List<string> party)
        {
            var want = new List<string>();
            for (int i = 1; i < party.Count && want.Count < 3; i++) want.Add(party[i]);   // TK: 後ろを歩くのは 3 人まで(nakama.js:192)
            bool same = want.Count == m_ids.Count && m_kid == WorldAssets.KidOn;
            m_kid = WorldAssets.KidOn;
            for (int i = 0; same && i < want.Count; i++) same = want[i] == m_ids[i];
            if (!same)
            {
                foreach (var m in Members) if (m != null) Destroy(m.gameObject);
                Members.Clear(); m_ids.Clear();
                foreach (var id in want) { RemoveExtra(id); Members.Add(Make(id, builder)); m_ids.Add(id); }
            }
            for (int i = 0; i < Members.Count; i++)
            {
                Members[i].Place(leader.Cell.x, leader.Cell.y, leader.Facing);
                // 同じマスに重なる間は、後ろの人ほど少し奥(TK: y - 0.1*(i+1) で先に描く)
                Members[i].SetDepthOffset(0.012f * (i + 1));
            }
        }

        WorldCharacter Make(string id, MapBuilder builder)
        {
            var go = new GameObject("Follower_" + id);
            go.transform.SetParent(transform, false);
            var ch = go.AddComponent<WorldCharacter>();
            var tex = WorldAssets.LoadTexture(WorldAssets.TkRoot, Guest(id) ?? WorldAssets.PartySheet(id)) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/party_" + id) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/" + id);
            if (tex == null) Debug.LogWarning("[World] 仲間の歩行シートが無い: chars/party_" + id);
            ch.Setup(builder, tex, builder.Map != null ? builder.Map.ts : 48, builder.standTilt, new Color(0.6f, 0.5f, 0.8f), true);
            ch.SetFootShadow(WorldAssets.PartyShadow(id), builder, builder.Map != null ? builder.Map.ts : 48);
            return ch;
        }

        // ---- 控えの仲間(TK FOL の s2x): 隊列の 3 人に居ない人が話す間だけ となりに出る。主人公が歩き出すと消える ----
        readonly Dictionary<string, WorldCharacter> m_extras = new Dictionary<string, WorldCharacter>();
        public IReadOnlyDictionary<string, WorldCharacter> Extras => m_extras;
        /// <summary>控えの人を返す(居なければ先頭の升に作る)。</summary>
        public WorldCharacter Extra(string id, MapBuilder builder, WorldCharacter leader)
        {
            if (m_extras.TryGetValue(id, out var ch) && ch != null) return ch;
            ch = Make(id, builder); ch.Place(leader.Cell.x, leader.Cell.y, leader.Facing); ch.SetDepthOffset(0.012f * (4 + m_extras.Count));
            m_extras[id] = ch; return ch;
        }
        public void RemoveExtra(string id) { if (m_extras.Remove(id, out var ch) && ch != null) Destroy(ch.gameObject); }
        public void ClearExtras() { if (m_extras.Count == 0) return; foreach (var ch in m_extras.Values) if (ch != null) Destroy(ch.gameObject); m_extras.Clear(); }

        /// <summary>
        /// 場面や話の後: 集めずに、立っている所へ残す(TK は場面の終わりに gatherFollowers を呼ばない。次に歩き出すと付いて来る)。
        /// 顔ぶれが変わっていれば作り直し、前から居た人だけ元の升へ戻す。
        /// </summary>
        public void Settle(MapBuilder builder, WorldCharacter leader, List<string> party)
        {
            bool kid = m_kid != WorldAssets.KidOn;
            var old = new List<(string id, Vector2Int cell, Dir dir)>();
            bool same = !kid && Members.Count == Mathf.Min(3, Mathf.Max(0, party.Count - 1));
            for (int i = 0; i < Members.Count; i++)
            {
                if (Members[i] == null) { same = false; continue; }
                old.Add((m_ids[i], Members[i].Cell, Members[i].Facing));
                if (same && m_ids[i] != party[i + 1]) same = false;
            }
            if (same) return;   // 歩きかけの人も そのまま
            GatherCore(builder, leader, party);
            if (kid || WorldAssets.KidOn) return;
            for (int i = 0; i < Members.Count; i++)
                foreach (var o in old) if (o.id == m_ids[i]) { Members[i].Place(o.cell.x, o.cell.y, o.dir); break; }
        }

        /// <summary>隠れている人を出す。出るまで居た升は古いので、先頭の升から出す。</summary>
        public void ShowHidden(WorldCharacter leader)
        {
            foreach (var m in Members)
                if (m != null && !m.Visible) { if (leader != null) m.Place(leader.Cell.x, leader.Cell.y, leader.Facing); m.SetVisible(true); }
        }

        /// <summary>先頭が prev から歩き出した: 各仲間は「1つ前の人が居たマス」へ。</summary>
        public void Follow(Vector2Int leaderPrev, float duration)
        {
            var prev = leaderPrev;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                var here = m.Cell;
                if (here != prev) m.MoveToCell(prev, duration);
                prev = here;
            }
        }

        void Update()
        {
            foreach (var m in Members) if (m != null) m.Tick(Time.deltaTime, out _);
            foreach (var m in m_extras.Values) if (m != null) m.Tick(Time.deltaTime, out _);
        }

        public void SetVisible(bool on) { if (!on) ClearExtras(); foreach (var m in Members) if (m != null) m.SetVisible(on); }
    }
}
