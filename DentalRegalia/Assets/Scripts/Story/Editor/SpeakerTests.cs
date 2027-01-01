// 話し手の 名札と 顔:TK の parseSpeaker(3つの 包みを 通した 答え)と 同じか。
// tk_speaker.json は Story/Tools~/spk_gen.js・spk_talk.js が TK の 画面で 取った 答え(台本・町の人・調べる 文・TK の 元の 文の、「 の 前の 句 すべて)。
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DentalRegalia.Story.Tests
{
    public class StorySpeakerTests
    {
        static FieldInfo StateField => typeof(GameFlow).GetField("s_state", BindingFlags.NonPublic | BindingFlags.Static);
        static FieldInfo Talk(string n) => typeof(TalkFace).GetField(n, BindingFlags.NonPublic | BindingFlags.Static);
        static JObject Tk => JObject.Parse(System.IO.File.ReadAllText("Assets/Scripts/Story/Editor/tk_speaker.json"));
        object m_old;

        [SetUp]
        public void SetUp()
        {
            m_old = StateField.GetValue(null);
            typeof(StoryMenus).GetMethod("Install", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
            Talk("s_talk").SetValue(null, false); Talk("s_kind").SetValue(null, null); Talk("s_first").SetValue(null, null);
        }
        [TearDown]
        public void TearDown() { Talk("s_talk").SetValue(null, false); Talk("s_first").SetValue(null, null); StateField.SetValue(null, m_old); PartyStore.Clear(); }

        static void Begin(string hero, JToken nk, IEnumerable<string> mem)
        {
            var s = new SaveData { heroName = hero };
            if (nk is JObject o) s.extraJson = new JObject { ["nkNames"] = o }.ToString();
            StateField.SetValue(null, s);
            PartyStore.Clear(); PartyStore.NewGame();
            var p = PartyStore.Current;
            foreach (var id in mem) if (p.Member(id) == null) p.JoinParty(id, 1);
        }

        [Test]
        public void SpeakerAndFace_MatchTk()
        {
            var tk = Tk; var texts = tk["texts"].Select(x => (string)x).ToArray(); var bad = new List<string>(); int n = 0;
            foreach (var set in tk["sets"])
            {
                Begin((string)set["hero"], set["nk"], set["mem"].Select(x => (string)x));
                for (int i = 0; i < texts.Length; i++)
                {
                    string page = StoryText.Final(UIData.Fmt(texts[i] + "「あ」"));
                    string want = (string)set["n"][i], wf = (string)set["f"][i];
                    bool ok = DialogueWindow.ParseSpeaker(page, out var who, out var body); n++;
                    if (who != want || ok != (want != null) || body != (want == null ? page : "「あ」")) { bad.Add($"{set["hero"]}: {texts[i]} → {who ?? "地の文"} / TK {want ?? "地の文"}"); continue; }
                    string face = who == null ? null : TalkFace.For(who, UIData.FaceKeyForName(who));
                    if (face != wf) bad.Add($"{set["hero"]}: {texts[i]} 顔 {face} / TK {wf}");
                }
            }
            Assert.That(n, Is.GreaterThan(1500));
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(60)));
        }

        /// <summary>旅の記録と 遺品:改める 前の 名が 残らない(TK は メニューの 字も 改める)。</summary>
        [Test]
        public void Journal_HasNoOldNames()
        {
            Begin("ハル", null, new string[0]); var s = GameFlow.State; s.extraJson = "{\"ss\":{\"keep\":{\"hairpin\":true},\"pg\":9}}";
            foreach (var f in new[] { "oath", "broken", "clear", "kinri", "prologue" }) s.SetFlag(f, true); s.step = 18;
            var t = string.Join("\n", StorySide.Journal().Select(r => r.title + r.tag + string.Join("", r.lines)).Concat(StorySide.Keepsakes().Select(k => k.Key + k.Value)));
            Assert.That(t, Does.Contain("カリオストロ")); Assert.That(System.Text.RegularExpressions.Regex.IsMatch(t, "カリオス(?!トロ|タット)|ボーンドラゴン"), Is.False, t);
        }

        /// <summary>地下へ 歩く 王妃には、どの 枝でも 兜の 騎士が ついて 来る(nakama.js:5696 FOL=s2vx)。</summary>
        [Test]
        public void Recall_KnightFollowsQueen()
        {
            var root = JObject.Parse(UnityEngine.Resources.Load<UnityEngine.TextAsset>("Story/story_events").text); int n = 0; var bad = new List<string>();
            foreach (var r in root["scripts"].SelectTokens("$..*").OfType<JObject>().Where(o => (string)o["op"] == "roam" && (string)o["map"] == "U1").ToList())
            {
                var L = (JArray)r.Parent; int i = L.IndexOf(r); bool ok = false; n++;
                for (int j = i - 1; j >= 0 && (string)L[j]["op"] != "map"; j--) if ((string)L[j]["op"] == "fol" && L[j]["list"].Any(f => (string)f["id"] == "s2vx")) ok = true;
                if (!ok) bad.Add(r.Path);
            }
            Assert.That(n, Is.GreaterThan(5)); Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        /// <summary>話しかけた 相手の 歩き絵から 決まる 顔(nakama.js:5004)。</summary>
        [Test]
        public void TalkFace_MatchesTk()
        {
            Begin("ハル", null, new string[0]); var bad = new List<string>(); int n = 0;
            foreach (var r in Tk["talk"])
            {
                Talk("s_talk").SetValue(null, true); Talk("s_kind").SetValue(null, (string)r["k"]); Talk("s_first").SetValue(null, null);
                var q = r["q"].Select(x => (string)x).ToArray();
                for (int i = 0; i < q.Length; i++) { n++; var f = TalkFace.For(q[i], UIData.FaceKeyForName(q[i])); if (f != (string)r["f"][i]) bad.Add($"{r["k"]} {string.Join(",", q.Take(i + 1))}: {f} / TK {r["f"][i]}"); }
            }
            Assert.That(n, Is.GreaterThan(200));
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(60)));
        }
    }
}
