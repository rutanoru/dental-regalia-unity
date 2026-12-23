using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>WebGL ビルド。コマンドラインからは -executeMethod WebBuild.Run -outDir &lt;dir&gt; [-fastBuild] で呼ぶ。</summary>
public static class WebBuild
{
    public static readonly string[] Scenes =
    {
        "Assets/Scenes/Title.unity",
        "Assets/Scenes/World.unity",
        "Assets/Scenes/Battle.unity",
    };

    [MenuItem("DentalRegalia/Build/Set Build Scenes")]
    public static void SetScenes()
    {
        EditorBuildSettings.scenes = Scenes.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
        AssetDatabase.SaveAssets();
    }

    public static void Run()
    {
        SetScenes();
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-outDir");
        string outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Build/WebGL";
        // 途中確認用: コンパイルを速くする(公開用では付けない)
        if (args.Contains("-fastBuild"))
            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.BuildTimes;
        else   // 公開先は 1 ファイル 32MiB まで。wasm を収めるため大きさを優先する
            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;
        // 使っていないコードを削る。名前で探して呼ぶ型は Assets/link.xml が守る
        var web = UnityEditor.Build.NamedBuildTarget.WebGL;
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.SetManagedStrippingLevel(web, ManagedStrippingLevel.High);
        PlayerSettings.SetIl2CppCodeGeneration(web, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SplashScreen.show = false;
        // 読むのは自分のファイルだけ。http の検査環境でも動くようにする(公開先は https)
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        // 圧縮はしない。公開用の圧縮と分割は Tools/web/pack_web.py が行い、ページ側(WebGLTemplates/DentalRegalia)で戻す
        PlayerSettings.WebGL.template = "PROJECT:DentalRegalia";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = false;
        BuildReport r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        });
        Debug.Log($"[WebBuild] {r.summary.result} errors={r.summary.totalErrors} size={r.summary.totalSize} time={r.summary.totalTime}");
        EditorApplication.Exit(r.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
