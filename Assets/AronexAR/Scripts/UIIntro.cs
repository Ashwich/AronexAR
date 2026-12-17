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
            var bg = Img(intro.transform, "Bg", new Color(0.01f, 0.015f, 0.04f, 1f), true);
            Stretch(bg.rectTransform);
            bg.gameObject.AddComponent<Button>().onClick.AddListener(() => introSkip = true);
            StartCoroutine(IntroRoutine());
        }

        public void SkipIntro() => introSkip = true;

        IEnumerator IntroRoutine()
        {
            var t = intro.transform;
            // Faint grid lines sweeping
            var grid = new GameObject("Grid", typeof(RectTransform)).AddComponent<RawImage>();
            grid.transform.SetParent(t, false);
            Stretch(grid.rectTransform);
            grid.texture = IntroGrid();
            grid.uvRect = new Rect(0, 0, 16, 9);
            grid.color = new Color(0.2f, 0.6f, 1f, 0f);
            grid.raycastTarget = false;

            const float R = 300f;
            var reticle = NewRect("Reticle", t);
            Place(reticle, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(R * 2, R * 2));
            var ringImg = Img(reticle, "Ring", Palette.Cyan);
            ringImg.sprite = ring;
            ringImg.type = Image.Type.Filled;
            ringImg.fillMethod = Image.FillMethod.Radial360;
            ringImg.fillOrigin = (int)Image.Origin360.Top;
            ringImg.fillAmount = 0f;
            Stretch(ringImg.rectTransform);
            Glow(ringImg, Palette.Cyan, 6f);
            var outer = Img(reticle, "Outer", Palette.Magenta);
            outer.sprite = ring;
            Place(outer.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(R * 2.3f, R * 2.3f));
            outer.color = new Color(1f, 0.2f, 0.75f, 0f);
            var ticks = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                var tk = Img(reticle, "Tick" + i, Palette.Cyan);
                tk.rectTransform.sizeDelta = i % 2 == 0 ? new Vector2(14f, 90f) : new Vector2(90f, 14f);
                Glow(tk, Palette.Cyan, 4f);
                ticks[i] = tk.rectTransform;
            }
            var logo = new GameObject("Logo", typeof(RectTransform)).AddComponent<RawImage>();
            logo.transform.SetParent(reticle, false);
            Place(logo.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(R * 2.2f, R * 2.2f));
            logo.texture = Resources.Load<Texture2D>("UI/logo");
            logo.color = new Color(1f, 1f, 1f, 0f);
            logo.raycastTarget = false;

            const string word = "ARONEX";
            var letters = new Text[word.Length];
            for (int i = 0; i < word.Length; i++)
            {
                var l = Txt(t, word[i].ToString(), 120, Color.white);
                Place(l.rectTransform, new Vector2(0.5f, 0.5f), new Vector2((i - 2.5f) * 112f, -330f), new Vector2(140f, 150f));
                Glow(l, i < 3 ? Palette.Magenta : Palette.Cyan, 5f);
                l.color = new Color(1f, 1f, 1f, 0f);
                letters[i] = l;
            }
            var sub = Txt(t, "A U G M E N T E D   R E A L I T Y   S H O O T E R", 30, new Color(0.7f, 0.9f, 1f, 0f));
            Place(sub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -430f), new Vector2(1400f, 50f));
            var flash = Img(t, "Flash", new Color(1f, 1f, 1f, 0f));
            Stretch(flash.rectTransform);
            flash.raycastTarget = false;
            var skip = Txt(t, "TAP TO SKIP", 24, new Color(1f, 1f, 1f, 0.35f), TextAnchor.LowerRight, FontStyle.Normal);
            Place(skip.rectTransform, new Vector2(1f, 0f), new Vector2(-40f, 30f), new Vector2(400f, 40f), new Vector2(1f, 0f));

            float T = 0f;
            bool chargeSfx = false, boomSfx = false;
            int typed = 0;
            const float End = 3.3f;
            while (T < End && !introSkip)
            {
                T += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                grid.color = new Color(0.2f, 0.6f, 1f, Mathf.Clamp01(T / 0.6f) * 0.18f);
                grid.uvRect = new Rect(0f, -T * 0.6f, 16f, 9f);

                // 0.1 - 0.8: ring draws itself clockwise
                float k = Mathf.Clamp01((T - 0.1f) / 0.7f);
                ringImg.fillAmount = 1f - (1f - k) * (1f - k);
                reticle.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, EaseOut(k));
                reticle.localRotation = Quaternion.Euler(0f, 0f, (1f - EaseOut(k)) * 70f);
                if (!chargeSfx && T > 0.1f) { chargeSfx = true; Sfx.Play("charge", 0.6f, 0.8f); }

                // 0.5 - 0.9: ticks slam in from outside
                for (int i = 0; i < 4; i++)
                {
                    float tk = EaseOut(Mathf.Clamp01((T - 0.5f - i * 0.05f) / 0.3f));
                    float ang = i * 90f * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
                    ticks[i].anchoredPosition = dir * Mathf.Lerp(R * 2.4f, R * 1.0f, tk);
                    ticks[i].GetComponent<Image>().color = new Color(0f, 0.9f, 1f, tk);
                }

                // 1.0: emblem punches in with a flash
                float e = Mathf.Clamp01((T - 1.0f) / 0.25f);
                logo.color = new Color(1f, 1f, 1f, e);
                logo.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, EaseOut(e));
                outer.color = new Color(1f, 0.2f, 0.75f, e * 0.8f);
                if (!boomSfx && T > 1.05f) { boomSfx = true; Sfx.Play("wave", 0.8f); Sfx.Play("explode", 0.35f, 1.4f); }
                float fl = T > 1.1f ? Mathf.Clamp01(1f - (T - 1.1f) / 0.35f) : 0f;
                flash.color = new Color(1f, 1f, 1f, fl * 0.55f);
                if (T > 1.1f && T < 1.4f)
                    reticle.anchoredPosition = new Vector2(0f, 60f) + Random.insideUnitCircle * 14f * (1.4f - T) / 0.3f;
                else reticle.anchoredPosition = new Vector2(0f, 60f);

                // 1.4 - 2.0: ARONEX types out
                for (int i = 0; i < letters.Length; i++)
                {
                    float lk = Mathf.Clamp01((T - 1.4f - i * 0.09f) / 0.18f);
                    letters[i].color = new Color(1f, 1f, 1f, lk);
                    letters[i].rectTransform.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, EaseOut(lk));
                    if (lk > 0f && typed <= i) { typed = i + 1; Sfx.Play("beep", 0.25f, 1.2f + i * 0.08f); }
                }
                sub.color = new Color(0.7f, 0.9f, 1f, Mathf.Clamp01((T - 2.1f) / 0.4f) * 0.8f);
                // Slow breathing glow
                logo.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(T * 2f) * 1.5f * e);

                // Fade out into the menu
                introGroup.alpha = 1f - Mathf.Clamp01((T - (End - 0.45f)) / 0.45f);
                yield return null;
            }
            // Skip or finish: quick fade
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
