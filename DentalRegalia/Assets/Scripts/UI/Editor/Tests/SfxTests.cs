using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

/// <summary>効果音の 名前・ファイル・大きさが TK の SE_FILE・SE_GAIN と 同じ(素材 TK/rtp/se が 無い ときは 合成音の 名前だけ)。</summary>
public class SfxTests
{
    static Dictionary<string, string[]> Tk() => File.ReadAllLines("Assets/Tests/Battle/Fixtures/tk_se.txt").Select(l => l.Split(' ')).ToDictionary(a => a[0]);

    [Test]
    public void MatchesTk()
    {
        var it = Sfx.Items; var tk = Tk(); Assert.AreEqual(62, tk.Count);
        if (!Sfx.Real) { foreach (var n in new[] { "cursor", "ok", "cancel", "buzzer", "hit", "heal", "fire", "chest", "door" }) Assert.IsNotNull(it[n].clip, n); return; }
        CollectionAssert.AreEquivalent(tk.Keys, it.Keys); Assert.AreEqual(59, it.Values.Distinct().Count());
        foreach (var a in tk.Values) { var x = it[a[0]]; Assert.AreEqual(a[1], x.file, a[0]); Assert.AreEqual(float.Parse(a[2], CultureInfo.InvariantCulture), x.gain, 1e-6, a[0]); Assert.AreEqual(int.Parse(a[3]), x.len, a[0]); }
    }

    /// <summary>コードから 呼ぶ 名前は どれも TK に ある。</summary>
    [Test]
    public void EveryCalledNameIsTk()
    {
        var tk = Tk(); var bad = new HashSet<string>();
        foreach (var p in Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(p), "(?:Sfx\\.Play|\\bSe)\\(\"(\\w+)\"")) if (!tk.ContainsKey(m.Groups[1].Value)) bad.Add(m.Groups[1].Value + " " + Path.GetFileName(p));
        Assert.IsEmpty(bad, string.Join(", ", bad));
    }
}
