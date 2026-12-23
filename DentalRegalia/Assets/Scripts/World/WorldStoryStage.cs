using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 物語の台本(Story)には人物を立たせる命令が無いので、TK で actor() が立つ場面の姿を World が出す。
    /// StoryRunner.Stage を包み、決まった台詞が出る直前に人物を置く・歩かせる・消す。
    /// 今あるのは序章の学院前(main.js:272-285 prologue: 兵士・国王・宰相ヴェルム・兵 2 人)。
    /// 位置は towndef.js の anchors(pro_sol / pro_king / pro_verum / pro_g1 / pro_g2)。
    /// </summary>
    public sealed class WorldStoryStage : IStoryStage
    {
        public readonly IStoryStage Inner;
        readonly WorldManager m_world;
        readonly Dictionary<string, WorldCharacter> m_actors = new Dictionary<string, WorldCharacter>();

        public WorldStoryStage(IStoryStage inner, WorldManager world) { Inner = inner; m_world = world; }

        public IEnumerator Say(string[] pages)
        {
            string first = pages != null && pages.Length > 0 ? pages[0] ?? "" : "";
            yield return Cue(first);
            yield return Inner.Say(pages);
        }

        public IEnumerator Narrate(string text) => Inner.Narrate(text);
        public IEnumerator Ask(string question, string[] options, int cancelIndex, int[] r) => Inner.Ask(question, options, cancelIndex, r);
        public IEnumerator Curtain(bool on) => Inner.Curtain(on);
        public IEnumerator Transfer(string map, int x, int y, string dir) { ClearActors(); return Inner.Transfer(map, x, y, dir); }
        public IEnumerator Battle(EncounterRequest req, bool[] r) { ClearActors(); return Inner.Battle(req, r); }
        public void Save() => Inner.Save();

        /// <summary>台本が終わった/中断したときに残った人物を消す。</summary>
        public void ClearActors()
        {
            foreach (var a in m_actors.Values) if (a != null) Object.Destroy(a.gameObject);
            m_actors.Clear();
        }

        IEnumerator Cue(string line)
        {
            var w = m_world;
            if (w == null || w.Current == null || w.Current.id != "T0") yield break;
            if (line.StartsWith("兵士「た、大変です!"))
            {
                // const sol = actor('guard', pro_sol=(13,25), 'up'); walk up×4 (200ms); faceTo(sol, PL); PL.dir='right'
                var sol = Spawn("sol", "chars/guard", 13, 25, Dir.Up);
                if (sol != null)
                    for (int i = 0; i < 4; i++) { sol.StepTo(Dir.Up, 0.2f); yield return WalkWait(sol); }
                if (sol != null) sol.Face(FaceTo(sol.Cell, w.player.Cell));
                w.player.Character.Face(Dir.Right);
            }
            else if (line.StartsWith("国王と宰相が、兵を引きつれて"))
            {
                // fadeOut; exitActor(sol); king(9,19) verum(9,20) g1(8,19) g2(8,20) right; mira/PL left
                Remove("sol");
                Spawn("king", "chars/king", 9, 19, Dir.Right);
                Spawn("verum", "chars/verum", 9, 20, Dir.Right);
                Spawn("g1", "chars/guard", 8, 19, Dir.Right);
                Spawn("g2", "chars/guard", 8, 20, Dir.Right);
                w.player.Character.Face(Dir.Left);
            }
            else if (line.StartsWith("宰相ヴェルム「") && line.Contains("その手袋") && m_actors.TryGetValue("verum", out var v) && v != null)
            {
                // await walk(verum, ['right'], 300)
                v.StepTo(Dir.Right, 0.3f);
                yield return WalkWait(v);
            }
            else if (line.StartsWith("学院長ミラ「聖冠は、世界の封印を"))
            {
                // fadeOut; exitActor(king/verum/g1/g2); PL.dir='up'
                ClearActors();
                w.player.Character.Face(Dir.Up);
            }
        }

        static Dir FaceTo(Vector2Int from, Vector2Int to)
        {
            int dx = to.x - from.x, dy = to.y - from.y;
            if (Mathf.Abs(dx) > Mathf.Abs(dy)) return dx < 0 ? Dir.Left : Dir.Right;
            return dy < 0 ? Dir.Up : Dir.Down;
        }

        static IEnumerator WalkWait(WorldCharacter c)
        {
            float t = 0f;
            while (c != null && c.IsMoving && t < 2f) { c.Tick(Time.deltaTime, out _); t += Time.deltaTime; yield return null; }
        }

        WorldCharacter Spawn(string key, string sheet, int x, int y, Dir dir)
        {
            Remove(key);
            var w = m_world;
            if (w == null || w.builder == null || w.builder.Root == null) return null;
            var tex = WorldAssets.LoadTexture(WorldAssets.TkRoot, sheet);
            if (tex == null && sheet == "chars/verum") tex = WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/sage");   // 宰相の絵が書き出されるまでの代わり
            var go = new GameObject("Actor_" + key);
            go.transform.SetParent(w.builder.Root, false);
            var ch = go.AddComponent<WorldCharacter>();
            ch.Setup(w.builder, tex, w.Current.ts, w.builder.standTilt, new Color(0.7f, 0.6f, 0.4f));
            ch.Place(x, y, dir);
            m_actors[key] = ch;
            return ch;
        }

        void Remove(string key)
        {
            if (m_actors.TryGetValue(key, out var a) && a != null) Object.Destroy(a.gameObject);
            m_actors.Remove(key);
        }
    }
}
