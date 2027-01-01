using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DentalRegalia.World
{
    /// <summary>
    /// 題名の画面が出ている間に、地図の画面で初めて使うシェーダと処理を 1 度だけ使っておく(「はじめから」「つづきから」の後の、真っ暗で止まる時間を減らす)。
    /// 小さな部屋を遠くに組み立て、地図と同じカメラ・光・仕上げで画面へ描いて、片づける(題名のカメラが後から塗りつぶすので見えない。
    /// 別の絵へ描くと 深度・HDR・MSAA や 仕上げの色の変換が本番と変わり、別の種類のシェーダが温まってしまう)。1 コマに 1 つずつなので題名は長くは止まらない。
    /// 途中で場面が移れば、場面といっしょに消える。地図の状態(WorldManager・セーブ)には触らない。
    /// </summary>
    public class WorldWarmup : MonoBehaviour
    {
        public const string PrefabPath = "TK/scene/WorldWarmKit", Room = "I0_house1";
        public MapBuilder builder; public WorldLighting lighting; public Camera cam; public Material silhouette;
        static bool s_done;
        public static bool Finished { get; private set; }
        Scene m_scene; bool m_kept;
        UnityEngine.Rendering.AmbientMode m_am; Color m_a0, m_a1, m_a2, m_fc; bool m_fog; FogMode m_fm; float m_fs, m_fe;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_done = false; Finished = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (!Application.isEditor && SceneManager.GetActiveScene().name == "Title" && !(Application.absoluteURL ?? "").Contains("nowarm")) Begin(); }   // #nowarm は測り比べ用

        public static WorldWarmup Begin()
        {
            if (s_done) return null;
            s_done = true;
            var p = Resources.Load<GameObject>(PrefabPath); if (p == null) return null;
            return Instantiate(p, new Vector3(4000f, 0f, 0f), Quaternion.identity).GetComponent<WorldWarmup>();
        }

        void Start() { cam.enabled = false; Destroy(gameObject, 20f); StartCoroutine(Guard(Work())); }

        /// <summary>何が起きても 題名の画面を じゃましない: 例外は記録だけして片づける。</summary>
        IEnumerator Guard(IEnumerator w)
        {
            while (!GameFlow.IsTransitioning)   // 「はじめから」「つづきから」が押されたら すぐやめる
            {
                object cur;
                try { if (!w.MoveNext()) break; cur = w.Current; }
                catch (Exception ex) { Debug.LogWarning("[WorldWarmup] " + ex.Message); break; }
                yield return cur;
            }
            Finished = true; cam.enabled = false; Restore(); Destroy(gameObject);
        }

        IEnumerator Work()
        {
            for (float t = 0f; t < 0.5f; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f)) yield return null;   // 題名が出てから
            LoadedMap lm = null;
            yield return WorldMapSource.Load(Room, r => lm = r);
            if (lm == null || lm.Map == null) yield break;
            yield return null;
            var root = builder.Build(lm);
            yield return null;
            var parts = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in parts) r.enabled = false;
            var go = new GameObject("Person"); go.transform.SetParent(root, false);
            var who = go.AddComponent<WorldCharacter>();
            who.Setup(builder, WorldAssets.LoadTexture(WorldAssets.TkRoot, WorldAssets.PartySheet("hero")), lm.Map.ts, builder.standTilt, Color.white);
            if (silhouette != null) who.EnableSilhouette(builder, silhouette);
            who.Place(lm.Map.w / 2, lm.Map.h / 2, Dir.Down);
            go.SetActive(false);
            yield return null;
            Keep();
            var main = Camera.main; var mf = main != null ? main.clearFlags : default; var mb = main != null ? main.backgroundColor : default;
            lighting.Apply(lm.Map, go.transform, root);
            if (main != null) { main.clearFlags = mf; main.backgroundColor = mb; }   // Apply は Camera.main(ここでは題名のカメラ)の色も変える
            cam.targetTexture = null; cam.depth = (main != null ? main.depth : 0f) - 10f; cam.enabled = true;   // 題名のカメラより先に描く
            cam.transform.localPosition = new Vector3(lm.Map.w * 0.5f, 18f * Mathf.Sin(40f * Mathf.Deg2Rad), -lm.Map.h * 0.5f - 18f * Mathf.Cos(40f * Mathf.Deg2Rad));
            cam.transform.localRotation = Quaternion.Euler(40f, 0f, 0f);
            foreach (var r in parts) { yield return null; if (r != null) r.enabled = true; }
            yield return null; go.SetActive(true);
            yield return null; yield return null;
        }

        // 環境の光と霧は 場面の持ち物。題名のぶんを控えて、終わったら戻す
        void Keep()
        {
            m_scene = SceneManager.GetActiveScene(); m_kept = true;
            m_am = RenderSettings.ambientMode; m_a0 = RenderSettings.ambientSkyColor; m_a1 = RenderSettings.ambientEquatorColor; m_a2 = RenderSettings.ambientGroundColor;
            m_fog = RenderSettings.fog; m_fm = RenderSettings.fogMode; m_fc = RenderSettings.fogColor; m_fs = RenderSettings.fogStartDistance; m_fe = RenderSettings.fogEndDistance;
        }

        void Restore()
        {
            if (!m_kept) return;
            m_kept = false;
            if (SceneManager.GetActiveScene() != m_scene) return;   // もう次の場面なら その場面の光に触らない
            RenderSettings.ambientMode = m_am; RenderSettings.ambientSkyColor = m_a0; RenderSettings.ambientEquatorColor = m_a1; RenderSettings.ambientGroundColor = m_a2;
            RenderSettings.fog = m_fog; RenderSettings.fogMode = m_fm; RenderSettings.fogColor = m_fc; RenderSettings.fogStartDistance = m_fs; RenderSettings.fogEndDistance = m_fe;
        }

        void OnDestroy() { Restore(); }
    }
}
