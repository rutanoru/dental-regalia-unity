using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.World.Tests
{
    /// <summary>遭遇の間隔(TK main.js encSteps)・住人の服装(TK mobKind)・挿絵の鍵の 試験(Play なし)。</summary>
    public class WorldPhase3Tests
    {
        [Test]
        public void EncounterBaseMatchesTk()
        {
            Assert.AreEqual(44, WorldManager.EncBase("field", 3));
            var want = new[] { 34, 34, 34, 50, 34, 48, 36, 56, 46 };
            for (int i = 0; i < want.Length; i++) Assert.AreEqual(want[i], WorldManager.EncBase("dungeon", i), "D" + i);
            Assert.AreEqual(34, WorldManager.EncBase("dungeon", 9));
        }

        [Test]
        public void EncounterStepsStayInRange()
        {
            foreach (var b in new[] { 34, 44, 56 }) foreach (var o in new[] { 0.5f, 1f, 1.5f })
            {
                int prev = 0;
                for (int i = 0; i <= 100; i++)
                {
                    int n = WorldManager.EncSteps(b, i * 0.00999, o);
                    Assert.GreaterOrEqual(n, 16); Assert.GreaterOrEqual(n, prev); prev = n;
                }
            }
        }

        [Test]
        public void MobKindFollowsRegion()
        {
            Assert.AreEqual("m_boy", TkMob.Kind("npc5", "town", null, 0, 1, 0));      // 1*7 % 3 = 1
            Assert.AreEqual("s_knight", TkMob.Kind("guard", "room", "castle", 0, 0, 0));
            Assert.AreEqual("s_spear", TkMob.Kind("guard", "town", null, 0, 0, 0));
            Assert.AreEqual("m_furM", TkMob.Kind("t2", "town", null, 5, 0, 0));
            Assert.AreEqual("npc5", TkMob.Kind("npc5", "field", null, 0, 1, 0));
            Assert.AreEqual("mira", TkMob.Kind("mira", "town", null, 0, 1, 0));
        }

        [Test]
        public void MobSheetsExist()
        {
            var kinds = new[] { "npc1", "npc2", "npc3", "elder", "npc8", "guard", "clerk", "innk", "smith", "t1", "t2", "t3", "t4", "t7", "t9", "t10", "blonde", "maid", "whitegirl", "wgirl", "bknight", "redhair", "gboy" };
            var miss = (from k in kinds from r in Enumerable.Range(0, 8) from role in new[] { null, "castle" } from x in Enumerable.Range(0, 6)
                        select TkMob.Kind(k, "room", role, r, x, 0)).Distinct().Where(k => WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/" + k) == null).ToArray();
            Assert.IsEmpty(miss, string.Join(",", miss));
        }

        [Test]
        public void SceneArtAllLoad()
        {
            foreach (var k in "ancient fire letter seal lid sand gatein mist whitegate starlight blackday keeper crystal oath forge queen throne ascend rain dawn credits embrace zero n_verm n_mira n_king n_sewer prison forest snow cliff desert".Split(' '))
                Assert.IsTrue(SceneArt.Has(k), k);
            Assert.IsFalse(SceneArt.Has("bd:none"));
        }

        [Test]
        public void StoryRoomsArePacked()
        {
            foreach (var id in new[] { "I0_s2q", "I0_s2m", "I0_s2c" })
                Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(Application.streamingAssetsPath, "tk/maps/" + id + ".drmp")), id);
        }

        [Test]
        public void PropFramesFollowTk()
        {
            var fire = WorldAssets.PropOf("s2fire");
            Assert.IsNotNull(fire);
            Assert.AreEqual(0, WorldCharacter.PropFrameAt(fire, 0f, 0f));
            Assert.AreEqual(1, WorldCharacter.PropFrameAt(fire, 0.07f, 0f));
            Assert.AreEqual(0, WorldCharacter.PropFrameAt(fire, 0.068f * 12 + 0.001f, 0f));
            var door = new WorldAssets.Prop { cols = 5, rows = 1, n = 5, ms = 0 };
            Assert.AreEqual(0, WorldCharacter.PropFrameAt(door, 9f, 0f));
            Assert.AreEqual(4, WorldCharacter.PropFrameAt(door, 0f, 1f));
            Assert.IsNull(WorldAssets.PropOf("party_hero"));
        }

        [Test]
        public void PortraitCameraShowsEnoughTiles()
        {
            Assert.AreEqual(1f, WorldCamera.PortraitK(16f / 9f, 24f, 18f, 8f), 1e-4f);
            float k = WorldCamera.PortraitK(480f / 900f, 24f, 18f, 8f);
            float wide = 2f * Mathf.Tan(12f * Mathf.Deg2Rad) * 18f * k * 480f / 900f;
            Assert.That(wide, Is.InRange(7.9f, 8.1f));
        }

        [Test]
        public void CharacterLeansAwayFromCamera()
        {
            var b = new GameObject("b").AddComponent<MapBuilder>(); var g = new GameObject("c"); var c = g.AddComponent<WorldCharacter>();
            try { c.Setup(b, null, 48, 8f, Color.white); Assert.Greater(c.HeadTopLocal.z, 0.05f); }
            finally { Object.DestroyImmediate(g); Object.DestroyImmediate(b.gameObject); }
        }
    }
}
