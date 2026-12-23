using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using DentalRegalia.Battle;
using DentalRegalia.World;

/// <summary>確認用の自動プレイ(ProbeBridge が作る。ふだんの遊びには出てこない)。目的のマスまで本物の移動で歩き、会話と戦闘は決定を押して進める。</summary>
public class ProbeAutoplay : MonoBehaviour
{
    public bool Mash;
    /// <summary>歩いている間の状態: idle / walk / done / blocked</summary>
    public string Walk = "idle";
    string m_map; Vector2Int m_goal; float m_next; int m_stuck, m_ver;

    public void Go(int x, int y)
    {
        var w = WorldManager.Instance;
        m_map = GameFlow.State.mapId; m_goal = new Vector2Int(x, y); Walk = "walk"; m_stuck = 0;
        if (w != null && w.Current != null) { m_map = w.Current.id; m_ver = w.MapVersion; }
    }

    void Update()
    {
        var w = WorldManager.Instance;
        bool battle = SceneManager.GetActiveScene().name == "Battle";
        if (Mash && Time.unscaledTime >= m_next && (battle || w == null || w.Busy)) { m_next = Time.unscaledTime + 0.12f; WorldInput.PressPadConfirm(); }
        if (Walk != "walk" || battle || w == null || w.Current == null) return;
        var p = w.player;
        if (p == null) return;
        if (w.Current.id != m_map) { p.ScriptedMove = null; Walk = "done"; return; }
        if (w.Busy || GameFlow.IsTransitioning) { p.ScriptedMove = null; return; }
        if (p.Character.IsMoving) return;
        if (p.Cell == m_goal) { p.ScriptedMove = null; Walk = "done"; return; }
        if (!Next(w, p.Cell, out var d, out bool face))
        {
            p.ScriptedMove = null;
            if (++m_stuck > 240) Walk = "blocked";
            return;
        }
        m_stuck = 0;
        if (face) { p.ScriptedMove = null; p.Character.Face(d); Walk = "done"; w.Interact(); return; }
        p.ScriptedOnce = true; p.ScriptedMove = d;
    }

    static readonly Dir[] Dirs = { Dir.Down, Dir.Left, Dir.Right, Dir.Up };

    bool Next(WorldManager w, Vector2Int s, out Dir first, out bool face)
    {
        first = Dir.Down; face = false;
        int W = w.Current.w, H = w.Current.h;
        var avoid = new HashSet<int>();
        foreach (var e in w.Current.events) if (e.onTouch || e.IsTransfer) avoid.Add(e.y * W + e.x);
        var from = new Dictionary<int, int>(); var q = new Queue<Vector2Int>(); q.Enqueue(s); from[s.y * W + s.x] = -1;
        int best = -1; bool goalOpen = w.CanEnter(m_goal.x, m_goal.y, null);
        while (q.Count > 0)
        {
            var c = q.Dequeue(); int ck = c.y * W + c.x;
            if (goalOpen ? c == m_goal : Mathf.Abs(c.x - m_goal.x) + Mathf.Abs(c.y - m_goal.y) == 1) { best = ck; break; }
            foreach (var d in Dirs)
            {
                var n = c + DirUtil.Delta(d); int k = n.y * W + n.x;
                if (n.x < 0 || n.y < 0 || n.x >= W || n.y >= H || from.ContainsKey(k)) continue;
                if (n != m_goal && avoid.Contains(k)) continue;
                if (!w.CanEnter(n.x, n.y, null)) continue;
                from[k] = ck; q.Enqueue(n);
            }
        }
        if (best < 0) return false;
        int sk = s.y * W + s.x;
        if (best == sk) { face = true; foreach (var d in Dirs) if (s + DirUtil.Delta(d) == m_goal) first = d; return true; }
        while (from[best] != sk) best = from[best];
        var t = new Vector2Int(best % W, best / W);
        foreach (var d in Dirs) if (s + DirUtil.Delta(d) == t) first = d;
        return true;
    }

    public static string Level(int lv)
    {
        var p = PartyStore.Current;
        foreach (var m in p.Members) if (m.Lv < lv) p.SetLevel(m, lv);
        PartyStore.HealAll(); PartyStore.Commit();
        return "lv " + lv + " x" + p.Members.Count;
    }
}
