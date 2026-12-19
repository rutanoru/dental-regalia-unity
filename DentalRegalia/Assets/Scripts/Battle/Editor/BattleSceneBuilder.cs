// Assets/Scenes/Battle.unity と 戦闘用の 材質(Assets/Scripts/Battle/Materials/)を 作る。
//  エディタから:メニュー DentalRegalia/Battle/Build Battle Scene(または script eval で Build() を 呼ぶ)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DentalRegalia.Battle.EditorTools
{
    public static class BattleSceneBuilder
    {
        const string MatDir = "Assets/Scripts/Battle/Materials";
        const string ScenePath = "Assets/Scenes/Battle.unity";
        const string ProfilePath = "Assets/Rendering/HD2D_Profile.asset";

        [UnityEditor.MenuItem("DentalRegalia/Battle/Build Battle Scene")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Scripts/Battle", "Materials");
            var sprite = MakeMat("Battle_Sprite", "Universal Render Pipeline/Lit", m =>
            {
                m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0); m.SetFloat("_Smoothness", 0.1f); m.SetFloat("_Metallic", 0);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.renderQueue = (int)RenderQueue.AlphaTest;
            });
            var shadow = MakeMat("Battle_Shadow", "Universal Render Pipeline/Unlit", Transparent);
            var overlay = MakeMat("Battle_Overlay", "Universal Render Pipeline/Unlit", Transparent);
            var backdrop = MakeMat("Battle_Backdrop", "Universal Render Pipeline/Unlit", m => { });
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // カメラ(BattleStage が 位置を 決める)
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.fieldOfView = 34; cam.nearClipPlane = 0.1f; cam.farClipPlane = 60;
            camGo.transform.position = new Vector3(0.2f, 2.3f, -7.6f); camGo.transform.LookAt(new Vector3(0.2f, 1.0f, 0.6f));
            var cd = camGo.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.None;
            camGo.AddComponent<AudioListener>();

            // 光(斜め上からの 暖かい 太陽光 + 影)と 青い 逆光(HD-2D の 輪郭光)
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.95f, 0.86f); sun.intensity = 1.25f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.6f;
            sun.transform.rotation = Quaternion.Euler(52, -35, 0);
            var rim = new GameObject("RimLight").AddComponent<Light>();
            rim.type = LightType.Directional; rim.color = new Color(0.55f, 0.65f, 1f); rim.intensity = 0.35f; rim.shadows = LightShadows.None;
            rim.transform.rotation = Quaternion.Euler(20, 160, 0);

            // ポストエフェクト(HD2D_Profile)
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            var vol = new GameObject("Global Volume").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;

            // 戦闘の 進行役
            var bv = new GameObject("Battle").AddComponent<BattleView>();
            bv.spriteMaterial = sprite; bv.shadowMaterial = shadow; bv.overlayMaterial = overlay; bv.backdropMaterial = backdrop; bv.volumeProfile = profile;

            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.55f, 0.56f, 0.62f);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[BattleSceneBuilder] " + ScenePath + " を 作った(volume=" + (profile != null) + ")");
        }

        static void Transparent(Material m)
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0); m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
        }

        static Material MakeMat(string name, string shader, System.Action<Material> setup)
        {
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
