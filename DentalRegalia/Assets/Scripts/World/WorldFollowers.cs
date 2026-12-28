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
        public void Gather(MapBuilder builder, WorldCharacter leader, List<string> party)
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
                foreach (var id in want)
                {
                    var go = new GameObject("Follower_" + id);
                    go.transform.SetParent(transform, false);
                    var ch = go.AddComponent<WorldCharacter>();
                    var tex = WorldAssets.LoadTexture(WorldAssets.TkRoot, Guest(id) ?? WorldAssets.PartySheet(id)) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/party_" + id) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/" + id);
                    if (tex == null) Debug.LogWarning("[World] 仲間の歩行シートが無い: chars/party_" + id);
                    ch.Setup(builder, tex, builder.Map != null ? builder.Map.ts : 48, builder.standTilt, new Color(0.6f, 0.5f, 0.8f), true);
                    ch.SetFootShadow(WorldAssets.PartyShadow(id), builder, builder.Map != null ? builder.Map.ts : 48);
                    Members.Add(ch); m_ids.Add(id);
                }
            }
            for (int i = 0; i < Members.Count; i++)
            {
                Members[i].Place(leader.Cell.x, leader.Cell.y, leader.Facing);
                // 同じマスに重なる間は、後ろの人ほど少し奥(TK: y - 0.1*(i+1) で先に描く)
                Members[i].SetDepthOffset(0.012f * (i + 1));
            }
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
        }

        public void SetVisible(bool on) { foreach (var m in Members) if (m != null) m.SetVisible(on); }
    }
}
