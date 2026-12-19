using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Start-up intro (about 3 seconds, tap to skip):
    /// a neon reticle draws itself in, the tick marks slam into place, the "A" emblem punches in with a flash,
    /// ARONEX types out letter by letter, then everything fades into the main menu.
    /// </summary>
    public partial class UIManager
    {
        GameObject intro;
        CanvasGroup introGroup;
        bool introSkip;
        public bool IntroPlaying => intro != null && intro.activeSelf;

        void BuildIntro()
        {
            intro = MakeScreen("Intro");
            intro.transform.SetAsLastSibling();
            introGroup = intro.AddComponent<CanvasGroup>();
            var bg = Img(intro.transform, "Tap", new Color(0f, 0f, 0f, 0f), true);
            Stretch(bg.rectTransform);
            bg.gameObject.AddComponent<Button>().onClick.AddListener(() => introSkip = true);
            StartCoroutine(IntroRoutine());
        }

        public void SkipIntro() => introSkip = true;

        /// <summary>Loading screen from the design ("Aronex AR splash screen"), with two of the game's own zombies
        /// coming at the big "A". About 2.4 seconds, tap to skip.</summary>
        IEnumerator IntroRoutine()
        {
            var f = DFrame(intro, DInk);
            var bgArt = DArt(f, "splash_bg", 0, 0, 1280, 591);
            // the game's zombies (rendered from their 3D models), lurching in from both sides
            var zl = DArt(f, "splash_zombie_l", 470, 150, 400, 449);
            var zr = DArt(f, "splash_zombie_r", 750, 105, 420, 484);
            zr.transform.SetSiblingIndex(zl.transform.GetSiblingIndex());   // the boss stands behind
            DArt(f, "logo_white", 48, 168, 598, 104);
            DText(f, "Loading...", 48, 312, 360, 36, 32, Color.white, DF.Cond);
            DBox(f, 48, 360, 360, 14, DTrack);
            var bar = DBox(f, 48, 360, 14, 14, DGold).rectTransform;
            DText(f, "Play in a clear space and watch your surroundings. Walls and furniture are real cover.", 48, 510, 440, 60, 18, Color.white, DF.SansBold);
            Vector2 zlp = zl.rectTransform.anchoredPosition, zrp = zr.rectTransform.anchoredPosition;

            float T = 0f;
            const float End = 2.4f;
            bool growl = false;
            while (T < End && !introSkip)
            {
                T += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float k = EaseOut(Mathf.Clamp01(T / 2.0f));
                bar.sizeDelta = new Vector2(Mathf.Lerp(14f, 360f, k), 14f);
                // a slow shamble: a little sway and bob, stepping closer
                float step = Mathf.Clamp01(T / End);
                zl.rectTransform.anchoredPosition = zlp + new Vector2(Mathf.Lerp(-60f, 0f, step), Mathf.Abs(Mathf.Sin(T * 3.1f)) * 6f);
                zl.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(T * 3.1f) * 2.5f);
                zr.rectTransform.anchoredPosition = zrp + new Vector2(Mathf.Lerp(60f, 0f, step), Mathf.Abs(Mathf.Sin(T * 2.7f + 1f)) * 6f);
                zr.rectTransform.localEulerAngles = new Vector3(0f, 0f, -Mathf.Sin(T * 2.7f + 1f) * 2.5f);
                if (!growl && T > 0.4f) { growl = true; Sfx.Play("groan", 0.5f, 0.9f); }
                introGroup.alpha = 1f - Mathf.Clamp01((T - (End - 0.3f)) / 0.3f);
                yield return null;
            }
            float a = introGroup.alpha;
            while (a > 0f)
            {
                a -= Time.unscaledDeltaTime * 4f;
                introGroup.alpha = Mathf.Max(0f, a);
                yield return null;
            }
            Destroy(intro);
            intro = null;
        }

        static float EaseOut(float x) => 1f - (1f - x) * (1f - x) * (1f - x);

        static Texture2D IntroGrid()
        {
            const int n = 32;
            var tx = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    tx.SetPixel(x, y, x == 0 || y == 0 ? Color.white : new Color(1f, 1f, 1f, 0f));
            tx.Apply();
            return tx;
        }
    }
}
