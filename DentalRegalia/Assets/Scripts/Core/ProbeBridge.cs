using System;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using DentalRegalia.World;
using DentalRegalia.Battle;

/// <summary>
/// 動作確認用の入口。ページの URL に #probe が付いている時だけ作られ、ふだんの遊びには一切出てこない。
/// ブラウザから unityInstance.SendMessage("Probe", "Cmd", "map T3 10 12") のように呼ぶ。結果は [Probe] で始まるログに出る。
/// </summary>
public class ProbeBridge : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Application.absoluteURL == null || Application.absoluteURL.IndexOf("#probe", StringComparison.Ordinal) < 0) return;
        var go = new GameObject("Probe"); DontDestroyOnLoad(go); go.AddComponent<ProbeBridge>(); s_auto = go.AddComponent<ProbeAutoplay>();
    }

    static ProbeAutoplay s_auto;

    public void Cmd(string line)
    {
        try { Debug.Log("[Probe] " + Run((line ?? "").Split(' '))); }
        catch (Exception e) { Debug.LogError("[Probe] " + e); }
    }

    static int I(string[] a, int i, int d) => a.Length > i && int.TryParse(a[i], out var v) ? v : d;

    static string Ui(string[] a)
    {
        System.Collections.IEnumerator e = null;
        switch (a[1])
        {
            case "opt": e = OptionScreen.Run(true); break;
            case "save": e = SaveScreen.Run(false, new Box<int>(0)); break;
            case "load": e = SaveScreen.Run(true, new Box<int>(0)); break;
            case "map": MapScreen.Open(); return "ui";
            case "log": e = LogScreen.Run(); break;
            case "diff": e = DifficultyPicker.Pick(false, new Box<string>(null)); break;
            case "name": e = NameEntry.Run("アリア", new Box<string>(null)); break;
            case "study": e = AcademyService.StudyRecord(); break;
            case "aca": AcademyService.Open(1, true, null); return "ui";
            case "menu": GameMenu.Open(); return "ui";
            case "shop": ShopService.Open(a[2], null); return "ui";
        }
        if (e == null) return "?ui";
        UIModal.Run(Wrap(e)); return "ui";
    }
    static System.Collections.IEnumerator Wrap(System.Collections.IEnumerator e) { var k = new object(); UIModal.Begin(k); yield return e; UIModal.End(k); }

    static string Run(string[] a)
    {
        var s = GameFlow.State; var w = WorldManager.Instance;
        switch (a[0])
        {
            case "new": GameFlow.NewGame(a.Length > 1 ? a[1] : null, a.Length > 2 ? a[2] : "normal"); return "new";
            case "map": return "map " + (w != null && w.Transfer(a[1], I(a, 2, -1), I(a, 3, -1), null));
            case "battle":
                GameFlow.StartBattle(new EncounterRequest { troopId = a[1], isBoss = a[1].StartsWith("boss") || a[1] == "vice", returnMap = s.mapId, returnX = s.x, returnY = s.y });
                return "battle " + a[1];
            case "weak": { var bv = BattleView.Current; if (bv == null || bv.System == null) return "weak -"; foreach (var e in bv.System.En) if (e.Hp > 1) e.Hp = 1; return "weak " + bv.System.En.Count; }   // 次の 一撃で 終わらせる(検分用)
            case "item": if (PartyStore.Data.Equips.ContainsKey(a[1])) PartyStore.AddEquip(a[1], I(a, 2, 1)); else PartyStore.AddItem(a[1], I(a, 2, 1)); return "item " + a[1];
            case "extra": s.extraJson = string.Join(" ", a, 1, a.Length - 1); return "extra " + s.extraJson.Length;
            case "flag": for (int i = 1; i < a.Length; i++) if (!s.flags.Contains(a[i])) s.flags.Add(a[i]); return "flags " + string.Join(",", s.flags);
            case "unflag": for (int i = 1; i < a.Length; i++) DentalRegalia.Story.StoryState.SetFlag(a[i], false); return "flags " + string.Join(",", s.flags);
            case "beat": for (int i = 1; i < a.Length; i++) if (!s.beatenBosses.Contains(a[i])) s.beatenBosses.Add(a[i]); return "beaten " + string.Join(",", s.beatenBosses);
            case "step": s.step = I(a, 1, s.step); return "step " + s.step;
            case "gold": PartyStore.AddGold(I(a, 1, 0)); return "gold";
            case "save": return "save " + GameFlow.SaveSlot(I(a, 1, 0));
            case "load": return "load " + GameFlow.ContinueGame(I(a, 1, 0));
            case "enc": if (w != null) w.encountersEnabled = a[1] == "1"; return "enc";
            case "speed": Time.timeScale = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture); return "speed " + Time.timeScale;
            case "go": s_auto.Go(I(a, 1, 0), I(a, 2, 0)); return "go";
            case "render": UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = Mathf.Max(1, I(a, 1, 1)); return "render";
            case "join": for (int i = 2; i < a.Length; i++) DentalRegalia.Story.StoryState.Join(a[i], I(a, 1, 1)); return "join x" + PartyStore.Current.Members.Count;
            case "gear": return GameMenu.ProbeGear(I(a, 1, 0));
            case "boost": foreach (var m in PartyStore.Current.Members) foreach (var k in new[] { "atk", "def", "int", "spd" }) m.Seed[k] = I(a, 1, 0); PartyStore.HealAll(); PartyStore.Commit(); return "boost";
            case "party": { var t = ""; foreach (var m in PartyStore.Current.Members) t += m.Id + ":" + m.Lv + ":" + m.Hp + " "; return "party " + t + "G" + PartyStore.Current.Gold; }
            case "auto": s_auto.Mash = a[1] == "1"; return "auto";
            case "lv": return ProbeAutoplay.Level(I(a, 1, 1));
            case "story": return "story " + (a[1] == "epilogue" ? DentalRegalia.Story.StoryRunner.StartRoutine("epilogue", DentalRegalia.Story.StorySide.Epilogue()) : DentalRegalia.Story.StoryRunner.Start(a[1], null, I(a, 2, 0)));
            case "ui": return Ui(a);
            case "say": DialogueService.Show(string.Join(" ", a, 1, a.Length - 1), null); return "say";
            case "toast": UIKit.Toast(string.Join(" ", a, 1, a.Length - 1)); return "toast";
            case "toastrect": return "toastrect " + UIToast.Report();
            case "narr": DialogueService.Narrate(string.Join(" ", a, 1, a.Length - 1), null); return "narr";
            case "art": if (a[1] == "-") SceneArt.Hide(); else SceneArt.Show(a[1]); return "art";
            case "white":   // white 0=なし 1=白い 溶暗 2=白い 色味(検分用)
                { var fx = WorldScreenFx.For(w.worldCamera.GetComponent<Camera>()); int m = I(a, 1, 0); fx.fadeColor = fx.tintColor = Color.white; fx.fade.Set(m == 1 ? 1f : 0f); fx.tint.Set(m == 2 ? 0.6f : 0f); return "white " + WorldWhiteDark.WhiteScene; }
            case "pad":   // pad 項目=値 …(検分用。GameOptions の 欄の 名)
                for (int i = 1; i < a.Length; i++) { var kv = a[i].Split('='); var fi = typeof(GameOptionsData).GetField(kv[0]); if (fi != null) fi.SetValue(GameOptions.Data, System.Convert.ChangeType(kv[1], fi.FieldType, System.Globalization.CultureInfo.InvariantCulture)); }
                GameOptions.Save(); return "pad";
            case "padrect": return "padrect " + VirtualPad.ProbeRects();
            case "touch": UILayout.TestTouch = I(a, 1, 0); return "touch";
            case "music": return "music " + MusicOut.State() + " want=" + MusicOut.LastBgm + "/" + MusicOut.LastBgs;
            case "tap": WorldInput.PressPadConfirm(); return "tap";
            case "state":
                var b = new StringBuilder();
                b.Append("scene=").Append(SceneManager.GetActiveScene().name).Append(" map=").Append(s.mapId).Append(" pos=").Append(s.x).Append(',').Append(s.y)
                 .Append(" step=").Append(s.step).Append(" busy=").Append(w != null && w.Busy).Append(" walk=").Append(s_auto.Walk).Append(" cell=").Append(w != null && w.player != null ? w.player.Cell.x + "," + w.player.Cell.y : "-").Append(" cur=").Append(w != null && w.Current != null ? w.Current.id : "-").Append(" trans=").Append(GameFlow.IsTransitioning)
                 .Append(" beaten=").Append(string.Join(",", s.beatenBosses)).Append(" flags=").Append(string.Join(",", s.flags));
                return b.ToString();
        }
        return "?" + a[0];
    }
}
