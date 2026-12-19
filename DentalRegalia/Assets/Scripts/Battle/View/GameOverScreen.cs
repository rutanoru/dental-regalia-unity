// 全滅の 画面(TK main.js 162-164:黒い 画面に GAME OVER。キーか タップで 先へ)。
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DentalRegalia.Battle
{
    public class GameOverScreen : MonoBehaviour, IPointerClickHandler
    {
        CanvasGroup group;
        public bool Tapped { get; set; }   // テストの 自動入力でも 立てる

        public static GameOverScreen Create(Transform parent)
        {
            var canvas = UIStyle.CreateCanvas("GameOver", 90, parent);
            var root = (RectTransform)canvas.transform;
            var bg = UIStyle.MakeImage("Bg", root, UIStyle.WhiteSprite, Color.black); UIStyle.Stretch(bg.rectTransform); bg.raycastTarget = true;
            var t = UIStyle.MakeText("Text", root, "GAME OVER", 72, TextAlignmentOptions.Center, new Color(0.85f, 0.15f, 0.15f));
            t.fontStyle = FontStyles.Bold; UIStyle.Stretch(t.rectTransform);
            var v = bg.gameObject.AddComponent<GameOverScreen>();
            v.group = canvas.gameObject.AddComponent<CanvasGroup>(); v.group.alpha = 0;
            return v;
        }

        public IEnumerator FadeIn(float sec)
        {
            float t = 0;
            while (t < sec) { t += Time.unscaledDeltaTime; group.alpha = Mathf.Clamp01(t / sec); yield return null; }
            group.alpha = 1;
        }

        public void OnPointerClick(PointerEventData e) { if (group.alpha >= 1) Tapped = true; }
    }
}
