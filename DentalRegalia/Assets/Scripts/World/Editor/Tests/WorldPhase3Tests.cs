using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Data;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.World.Tests
{
    /// <summary>遭遇の間隔(TK main.js encSteps)・住人の服装(TK mobKind)・挿絵の鍵の 試験(Play なし)。</summary>
    public class WorldPhase3Tests
    {
        [Test]
        public void BedsLieDown()
        {
            var go = new GameObject("b"); try
            {
                var b = go.AddComponent<MapBuilder>(); var tex = new Texture2D(256, 256);
                // 置いた 升(2, 2)から の ずれは TK の 絵と 同じ(top = 絵の 上端 − 升の 上端)。footY は 二升の 物の 足もと
                Bounds Of(string key, float w, float h, float top)
                {
                    var m = new MapData { id = "x", kind = "room", w = 10, h = 10 }; m.objects.Add(new MapObjectData { key = key, layer = "stand", x = 96, y = 96 + top, w = w, h = h, footY = 192, hasRect = true, rw = w, rh = h });
                    b.Build(new LoadedMap { Map = m, Atlas = tex }); var bs = new List<Bounds>(b.ObjectBounds); Assert.AreEqual(1, bs.Count, key); return bs[0];
                }
                // 寝かせた 物: 手前の 端は 絵の 下端、奥行きは 絵の 行数 − 枕元の 板 − 物の 高さ、高さは 物の 高さ + 枕元の 板(すべて px / 48)
                void Lies(string key, float w, float h, float top, float head, float rise)
                {
                    var z = Of(key, w, h, top);
                    Assert.AreEqual(-(96 + top + h) / 48f, z.min.z, 0.01f, key + " 手前"); Assert.AreEqual((h - head - rise) / 48f, z.size.z, 0.01f, key + " 奥行き");
                    Assert.AreEqual((head + rise) / 48f, z.max.y, 0.01f, key + " 高さ"); Assert.AreEqual(w / 48f, z.size.x, 0.01f, key + " 幅");
                    Assert.That(z.min.z, Is.GreaterThanOrEqualTo(-192f / 48f), key + " 足もとの 升から はみ出さない");
                }
                Lies("bed", 48, 102, -14, 14, 15); Lies("bedC", 48, 100, -15, 14, 15); Lies("pallet", 48, 88, 1, 0, 7);
                var k = Of("bunk", 48, 134, -44); Assert.AreEqual(86f / 48f, k.max.y, 0.01f); Assert.AreEqual(-(96 + 90) / 48f, k.min.z, 0.01f); Assert.AreEqual(47f / 48f, k.size.z, 0.05f);
k = Of("bedScreen", 10, 126, -34); Assert.AreEqual(54f / 48f, k.max.y, 0.01f); Assert.AreEqual(72f / 48f, k.size.z, 0.01f); Assert.AreEqual(-(96 + 92) / 48f, k.min.z, 0.01f);   // ついたては 寝台の 横に 沿って 立つ
                Assert.That(Of("shelf", 53, 58, 30).max.y, Is.GreaterThan(1f));
                Object.DestroyImmediate(tex);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void RoomsChangeWithTheStory()
        {
            var was = JsonUtility.ToJson(GameFlow.State); void Set(SaveData v) => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(v), GameFlow.State);
            try
            {
                MapData Room(string id, System.Action<SaveData> f)
                {
                    var st = new SaveData { step = 9 }; f(st); Set(st);
                    var p = MapPackLoader.Parse(id, System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "tk/maps", id + ".drmp")));
                    Assert.IsNotNull(p, id); var m = MapData.FromJson(p.Json, WorldAssets.TkRoot); m.id = id; WorldRoomVariants.Apply(m, st); return m;
                }
                int Alt(MapData m) => m.objects.Count(o => o.alt);
                Assert.AreEqual(0, Alt(Room("I4_clinic", s => { })));
                Assert.AreEqual(4, Alt(Room("I4_clinic", s => s.SetFlag("boss4"))));   // 大蛇を 倒すと 寝台が 4 つ 空く
                var c = Room("I4_clinic", s => { s.SetFlag("boss4"); s.SetFlag("clear"); }); Assert.AreEqual(6, Alt(c)); Assert.AreEqual(6, c.objects.Count(o => o.key == "bedC"));
                var a = Room("I0_emma", s => { }); var e = Room("I0_emma", s => { s.SetFlag("clear"); s.extraJson = "{\"ss\":{\"st\":{\"emma\":4},\"end\":{\"emma\":\"good\"},\"keep\":{},\"night\":{},\"pg\":0}}"; });
                Assert.AreEqual('1', a.pass[56]); Assert.AreEqual('0', e.pass[56]); Assert.AreEqual(4, Alt(e));
                Assert.AreEqual(1, Alt(Room("T3", s => s.step = 9))); var t3 = Room("T3", s => s.step = 5); Assert.AreEqual(0, Alt(t3)); Assert.AreEqual(1, t3.objects.Count(o => o.key == "furnace"));   // 巨人を 倒すまで 大炉は 黒い 炎
                Assert.AreEqual(1, Alt(Room("F1", s => s.SetFlag("boss1")))); Assert.AreEqual(1, Alt(Room("D5_4", s => s.SetFlag("clear"))));
                Assert.AreEqual("F0", WorldMapSource.PackId("F0")); var fs = new SaveData { step = 12 }; fs.SetFlag("fall"); Set(fs); Assert.AreEqual("F0_after", WorldMapSource.PackId("F0"));
                foreach (var o in e.objects) if (o.alt) Assert.IsTrue(o.hasRect);
            }
            finally { JsonUtility.FromJsonOverwrite(was, GameFlow.State); }
        }

        [Test]
        public void BlackMoonRoomsHaveNightWindows()
        {
            var day = new SaveData { step = 9 }; var fall = new SaveData { step = 12 }; fall.SetFlag("fall"); var clear = new SaveData { step = 18 }; clear.SetFlag("fall"); clear.SetFlag("clear");
            var m = new MapData { id = "I0_castle", kind = "room", w = 19, h = 14, region = 0 };
            var src = new Texture2D(912, 672, TextureFormat.RGBA32, false); var px = new Color32[912 * 672]; for (int i = 0; i < px.Length; i++) px[i] = new Color32(200, 200, 200, 255); src.SetPixels32(px); src.Apply();
            Assert.IsNull(WorldRoomDark.Make(m, src, day)); Assert.IsNull(WorldRoomDark.Make(m, src, clear));
            var rt = WorldRoomDark.Make(m, src, fall); Assert.IsNotNull(rt); Assert.AreEqual(912, rt.width);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(src); return; }   // 絵を 描けない Editor では、画素は 途中版の 画面で 見る
            var was = RenderTexture.active; RenderTexture.active = rt; var o = new Texture2D(912, 672, TextureFormat.RGBA32, false); o.ReadPixels(new Rect(0, 0, 912, 672), 0, 0); o.Apply(); RenderTexture.active = was;
            Color32 At(int x, int y) => o.GetPixel(x, 671 - y);
            var win = At(2 * 48 + 14, 60); var moon = At(2 * 48 + 30, 30); var floor = At(500, 600); var ray = At(2 * 48 + 24, 100);   // I0_castle の 窓は 升 2・4・13
            Object.DestroyImmediate(o); Object.DestroyImmediate(src); rt.Release(); Object.DestroyImmediate(rt);
            Assert.That((int)win.r, Is.InRange(76, 84), "窓 " + win); Assert.That((int)win.b, Is.InRange(106, 114), "窓 " + win);   // 200*.25 + (40,20,80)*.75
            Assert.That((int)moon.r, Is.InRange(14, 22), "月 " + moon); Assert.That((int)floor.r, Is.InRange(197, 203), "床 " + floor); Assert.That((int)ray.r, Is.InRange(190, 196), "光 " + ray);
        }

        [Test]
        public void PortraitShowsAndCloses()
        {
            SceneArt.Portrait(false);
            Assert.AreEqual(412f, PortraitView.HeightFor(624f)); Assert.AreEqual(620f, PortraitView.HeightFor(1700f));
            var t = TkTexture.Load("TK/pic/P_sel"); Assert.IsNotNull(t); Assert.AreEqual(582, t.width); Assert.AreEqual(780, t.height);
        }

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
            // 影の魔物は 0.6 秒で湧きあがり、その後は湧き切った姿(8 コマ目から)だけをくり返す
            var kage = WorldAssets.PropOf("chars/kin_shadow");
            Assert.IsNotNull(kage); Assert.IsTrue(kage.fx);
            Assert.AreEqual(0, WorldCharacter.PropFrameAt(kage, 0f, 0f));
            for (float t = 0.68f; t < 8f; t += 0.05f) Assert.GreaterOrEqual(WorldCharacter.PropFrameAt(kage, t, 0f), 8);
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
    
        // ---- 条件で 消える 出来事(旗を 立てる前は 出る・立てた後は 保存して 読み直しても 出ない) ----
        static MapData ReadMap(string id)
        {
            var p = MapPackLoader.Parse(id, System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "tk/maps/" + id + ".drmp")));
            if (p.Ground != null) Object.DestroyImmediate(p.Ground);
            if (p.Atlas != null) Object.DestroyImmediate(p.Atlas);
            foreach (var x in p.Extra.Values) if (x != null) Object.DestroyImmediate(x);
            return MapData.FromJson(p.Json, WorldAssets.TkRoot);
        }

        static readonly System.Reflection.FieldInfo StateField = typeof(GameFlow).GetField("s_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        [Test]
        public void EventsVanishAfterTheirFlagAndStayGone()
        {
            var keep = StateField.GetValue(null);
            var go = new GameObject("wm_test"); go.SetActive(false); var wm = go.AddComponent<WorldManager>();
            var bad = new List<string>(); int n = 0;
            try
            {
                void Check(string map, System.Func<MapEventData, bool> pick, string flag, bool before)
                {
                    var hits = 0; var m1 = ReadMap(map);
                    foreach (var e in m1.events)
                    {
                        if (!pick(e)) continue;
                        hits++; n++;
                        StateField.SetValue(null, new SaveData { step = 18 });
                        if (wm.EventVisible(e, m1) != before) bad.Add(map + " " + flag + " 前");
                        GameFlow.State.SetFlag(flag);
                        if (wm.EventVisible(e, m1) != !before) bad.Add(map + " " + flag + " 後");
                    }
                    if (hits != 1) { bad.Add(map + " " + flag + " の 出来事が " + hits); return; }
                    // 保存して 読み直した 状態と、読み直した 地図で
                    StateField.SetValue(null, JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(GameFlow.State)));
                    var m2 = ReadMap(map);
                    foreach (var e in m2.events) if (pick(e) && wm.EventVisible(e, m2) != !before) bad.Add(map + " " + flag + " 読み直し");
                }
                foreach (var (map, id) in new[] { ("D0_0", "puru"), ("D1_1", "pokkle"), ("D2_1", "ciel"), ("D3_2", "kohaku"), ("D4_2", "grin"), ("D5_3", "yata"), ("D6_3", "iwao"), ("D7_4", "lux") })
                    Check(map, e => e.sprType == "nk" && e.Json.Contains("\"" + id + "\""), "nkBack_" + id, true);
                Check("U2", e => e.sprType == "vx", "ura_gaius", true);
                Check("U5", e => e.sprType == "s2_lily", "ura_clear", false);
            }
            finally { StateField.SetValue(null, keep); Object.DestroyImmediate(go); }
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
            Assert.That(n, Is.EqualTo(10));
        }

        [Test]
        public void WhiteDarkFollowsTk()
        {
            // 道の 先: まっすぐ 上へ 6 升。壁なら 横へ 寄って 進む。行き止まりなら 無し
            Assert.IsTrue(WorldWhiteDark.Ahead((x, y) => x == 5 && y >= 0, 5, 20, out var ax, out var ay)); Assert.AreEqual((5, 14), (ax, ay));
            Assert.IsTrue(WorldWhiteDark.Ahead((x, y) => y >= 18 ? x == 5 : x == 7, 5, 20, out ax, out ay)); Assert.AreEqual((7, 14), (ax, ay));
            Assert.IsFalse(WorldWhiteDark.Ahead((x, y) => false, 5, 20, out _, out _));
            Assert.AreEqual(1f, WorldWhiteDark.GoldAt(9f), 1e-4f); Assert.AreEqual(0.5f, WorldWhiteDark.GoldAt(19.5f), 1e-3f); Assert.AreEqual(0f, WorldWhiteDark.GoldAt(30f), 1e-4f);
            Assert.IsTrue(WorldWhiteDark.IsLight(Color.white)); Assert.IsFalse(WorldWhiteDark.IsLight(new Color(0.02f, 0.03f, 0.12f)));
            var c = SceneMoonIntro.Cracks(); Assert.AreEqual(11, c.Length);
            foreach (var p in c) { Assert.AreEqual(1f, p[p.Count - 1].magnitude, 1e-3f); Assert.AreEqual(0f, p[0].magnitude); }
        }

        [Test]
        public void NightLampsFollowTk()
        {
            // TK nakama.js shade: 部屋は 家具の 灯り、黒い 月の 町は 街灯・たいまつ・ちょうちん
            int Lamps(string id, bool fall, out float town, out float cue)
            {
                var m = ReadMap(id); var go = new GameObject("night");
                try
                {
                    var l = go.AddComponent<WorldLighting>(); var st = new SaveData { step = 14 }; if (fall) st.SetFlag("fall");
                    l.SetupNightForTest(m, st); town = l.NightAmount;
                    WorldLighting.NightCue("夜ふけ。\n灯りが ひとつ。"); cue = l.NightGoal;
                    WorldLighting.NightCue("宿の 主人「おはようございます。」"); Assert.AreEqual(0f, l.NightGoal);
                    return l.LampCount;
                }
                finally { Object.DestroyImmediate(go); Shader.SetGlobalVector("_DRDark", Vector4.zero); }
            }
            Assert.Greater(Lamps("I0_inn", false, out var t, out var c), 0); Assert.AreEqual(0f, t); Assert.AreEqual(0.6f, c, 1e-4f);
            Assert.Greater(Lamps("T0", true, out t, out c), 0); Assert.AreEqual(0.62f, t, 1e-4f); Assert.AreEqual(0f, c);
            Assert.AreEqual(0, Lamps("T0", false, out t, out _)); Assert.AreEqual(0f, t);
        }

        [Test]
        public void WhiteCoverHasNoVignetteEvenInCorners()
        {
            // 描画設定の 既定(RPAsset)の 減光が 代わりに 出ない ことまで、合成した 結果で 確かめる
            var go = new GameObject("cam_test"); go.AddComponent<Camera>(); var vm = UnityEngine.Rendering.VolumeManager.instance; bool init = !vm.isInitialized;
            UnityEngine.Rendering.VolumeProfile Prof(string n) => UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/Settings/" + n + ".asset");
            if (init) vm.Initialize(Prof("DefaultVolumeProfile"), Prof("SampleSceneProfile"));   // 後ろは PC/Mobile_RPAsset の 既定(減光 0.2)
            try
            {
                var wc = go.AddComponent<WorldCamera>(); var stack = UnityEngine.Rendering.VolumeManager.instance.CreateStack();
                float Read() { UnityEngine.Rendering.VolumeManager.instance.Update(stack, go.transform, 1); return stack.GetComponent<UnityEngine.Rendering.Universal.Vignette>().intensity.value; }
                float normal = Read(); wc.DofOff = true; float white = Read(); wc.DofOff = false; float back = Read();
                UnityEngine.Rendering.VolumeManager.instance.DestroyStack(stack);
                if (init) Assert.Greater(normal, 0.1f); Assert.AreEqual(0f, white, 1e-5f); Assert.AreEqual(normal, back, 1e-5f); Debug.Log("[試験] ふだんの 周辺減光 " + normal);
            }
            finally { Object.DestroyImmediate(go); if (init) vm.Deinitialize(); }
        }

        /// <summary>World の シェーダの すべての パスが、使う キーワードの 組で WebGL 向けに 通る(29・30 で DepthOnly だけ 失敗して いた)。</summary>
        [Test]
        public void CalmedDungeonsHaveTheirOwnPicture()
        {
            // 坑道の 溶岩は 巨人、沼神殿の 水は 大蛇を 倒すと 変わる。通行・出来事は 前と 同じ、灯りの 色だけ 変わる
            foreach (var d in new[] { "D3_", "D4_" })
                for (int i = d == "D3_" ? 1 : 0; i < 4; i++)
                {
                    var ms = new List<MapData>();
                    foreach (var id in new[] { d + i, d + i + WorldMapSource.AfterSuffix })
                    {
                        var p = MapPackLoader.Parse(id, System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "tk/maps/" + id + ".drmp")));
                        ms.Add(MapData.FromJson(p.Json, WorldAssets.TkRoot));
                        Object.DestroyImmediate(p.Ground); Object.DestroyImmediate(p.Atlas); foreach (var t in p.Extra.Values) Object.DestroyImmediate(t);
                    }
                    Assert.AreEqual(d + i, ms[1].id); Assert.AreEqual(ms[0].events.Count, ms[1].events.Count); Assert.AreEqual(ms[0].lights.Count, ms[1].lights.Count, d + i);
                    for (int y = 0; y < ms[0].h; y++) for (int x = 0; x < ms[0].w; x++) Assert.AreEqual(ms[0].IsPassable(x, y), ms[1].IsPassable(x, y), d + i);
                    if (d == "D3_") Assert.IsTrue(ms[1].lights.Exists(l => ((Color32)l.color).r == 255 && ((Color32)l.color).g == 120) && !ms[1].lights.Exists(l => ((Color32)l.color).r == 150), d + i + " の 溶岩の 色");
                }
        }

        [Test]
        public void DungeonLightsHaveColour()
        {
            // TK dungeon2.js: 灯りの 色と ゆらぎの 種類。坑道の 溶岩は 巨人を 鎮めると 紫 → 赤
            Assert.IsFalse(WorldLighting.GlowSlow(new Color32(255, 160, 70, 255)), "松明"); Assert.IsFalse(WorldLighting.GlowSlow(new Color32(150, 70, 230, 255)), "溶岩");
            Assert.IsTrue(WorldLighting.GlowSlow(new Color32(170, 120, 255, 255)), "水晶"); Assert.IsTrue(WorldLighting.GlowSlow(new Color32(255, 230, 150, 255)), "天球儀");
            Assert.IsNotNull(Resources.Load<Shader>("TK/scene/WorldGlow"));
        }

        [Test]
        public void WorldShadersCompileForWebGL()
        {
            var sets = new[]
            {
                new string[0], new[] { "_ALPHATEST_ON" }, new[] { "_ALPHATEST_ON", "INSTANCING_ON" },
                new[] { "_ALPHATEST_ON", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS" },
                new[] { "_ALPHATEST_ON", "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_MEDIUM", "_ADDITIONAL_LIGHTS", "_ADDITIONAL_LIGHT_SHADOWS", "_CLUSTER_LIGHT_LOOP" },
                new[] { "_ALPHATEST_ON", "_MAIN_LIGHT_SHADOWS_SCREEN", "_ADDITIONAL_LIGHTS_VERTEX", "_SCREEN_SPACE_OCCLUSION" },
                new[] { "_SURFACE_TYPE_TRANSPARENT", "_EMISSION", "_RECEIVE_SHADOWS_OFF" },
            };
            var bad = new List<string>(); var ran = new HashSet<string>();
            foreach (var n in new[] { "DentalRegalia/WorldReveal", "DentalRegalia/WorldSilhouette", "DentalRegalia/WorldGlow" })
            {
                var sh = Shader.Find(n); Assert.IsNotNull(sh, n);
                var sub = UnityEditor.ShaderUtil.GetShaderData(sh).GetSubshader(0);
                for (int i = 0; i < sub.PassCount; i++)
                {
                    var p = sub.GetPass(i);
                    foreach (var t in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                    {
                        if (!p.HasShaderStage(t)) continue;
                        foreach (var k in sets)
                        {
                            var r = p.CompileVariant(t, k, UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.BuildTarget.WebGL);
                            ran.Add(p.Name);
                            foreach (var m in r.Messages) if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) bad.Add($"{n} {p.Name}/{t} [{string.Join(" ", k)}] {m.message} {m.file}:{m.line}");
                            if (!r.Success && r.Messages.Length == 0) bad.Add($"{n} {p.Name}/{t} [{string.Join(" ", k)}] 失敗");
                        }
                    }
                }
            }
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
            Assert.That(ran, Is.SupersetOf(new[] { "ForwardLit", "ShadowCaster", "DepthOnly", "DepthNormals", "Silhouette" }));
        }
    }
}
