using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Multiplayer: when you are shot, blood splashes on your screen, on the side the shot came from, and fades away.
    /// The splats are drawn once at start-up (no image files).
    /// </summary>
    public partial class UIManager
    {
        const int BloodSlots = 5, BloodKinds = 4;
        Image[] bloodImgs;
        float[] bloodT;
        static Sprite[] bloodSprites;
        int bloodNext;

        void BuildBlood()
        {
            if (bloodSprites == null)
            {
                bloodSprites = new Sprite[BloodKinds];
                for (int i = 0; i < BloodKinds; i++) bloodSprites[i] = MakeSplat(1234 + i * 77);
            }
            var rootRt = NewRect("Blood", hud.transform);
            Stretch(rootRt);
            rootRt.SetAsFirstSibling();   // under the crosshair and buttons
            bloodImgs = new Image[BloodSlots];
            bloodT = new float[BloodSlots];
            for (int i = 0; i < BloodSlots; i++)
            {
                var im = Img(rootRt, "Splat" + i, Color.clear);
                im.raycastTarget = false;
                im.gameObject.SetActive(false);
                bloodImgs[i] = im;
            }
        }

        /// <summary>We were shot. attacker = where the shooter is (null if unknown); head = a headshot.</summary>
        public void Blood(Vector3? attacker, float amount, bool head)
        {
            if (bloodImgs == null) return;
            var size = ((RectTransform)hud.transform).rect.size;
            Vector2 at;
            float ang = Random.Range(-180f, 180f);
            if (attacker.HasValue)
            {
                var cam = ARRig.I.Cam.transform;
                Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up), to = Vector3.ProjectOnPlane(attacker.Value - cam.position, Vector3.up);
                if (to.sqrMagnitude > 0.01f && f.sqrMagnitude > 0.001f) ang = Vector3.SignedAngle(f, to, Vector3.up);
            }
            float r = Mathf.Deg2Rad * ang;
            // In front: up the middle; to the side: that edge; behind: the bottom.
            at = new Vector2(Mathf.Sin(r) * size.x * 0.36f, Mathf.Cos(r) * size.y * 0.26f);
            at += Random.insideUnitCircle * size.y * 0.1f;

            int n = head ? 2 : 1;
            for (int k = 0; k < n; k++)
            {
                int i = bloodNext; bloodNext = (bloodNext + 1) % BloodSlots;
                var im = bloodImgs[i];
                im.sprite = bloodSprites[Random.Range(0, BloodKinds)];
                float s = size.y * Random.Range(0.36f, 0.5f) * (head ? 1.25f : 1f) * Mathf.Lerp(0.85f, 1.15f, Mathf.Clamp01(amount / 40f));
                var rt = im.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(s, s);
                rt.anchoredPosition = at + (k == 0 ? Vector2.zero : Random.insideUnitCircle * s * 0.45f);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                rt.localScale = new Vector3(Random.value < 0.5f ? -1f : 1f, 1f, 1f);
                im.gameObject.SetActive(true);
                bloodT[i] = 0f;
            }
        }

        void UpdateBlood(float dt)
        {
            if (bloodImgs == null) return;
            for (int i = 0; i < BloodSlots; i++)
            {
                var im = bloodImgs[i];
                if (!im.gameObject.activeSelf) continue;
                float t = bloodT[i] += dt;
                // Splash in fast, hold, then fade.
                float a = t < 0.06f ? t / 0.06f : t < 0.7f ? 1f : 1f - (t - 0.7f) / 1.3f;
                if (a <= 0f) { im.gameObject.SetActive(false); continue; }
                im.color = new Color(1f, 1f, 1f, 0.8f * a);
                float pop = t < 0.1f ? Mathf.Lerp(0.8f, 1f, t / 0.1f) : 1f + (t - 0.1f) * 0.02f;
                var sc = im.rectTransform.localScale;
                im.rectTransform.localScale = new Vector3(Mathf.Sign(sc.x) * pop, pop, 1f);
            }
        }

        public void ClearBlood()
        {
            if (bloodImgs == null) return;
            foreach (var im in bloodImgs) im.gameObject.SetActive(false);
        }

        /// <summary>A blood splat: a lumpy central blob, streaks thrown outward and fine droplets.</summary>
        static Sprite MakeSplat(int seed)
        {
            const int n = 192;
            var rnd = new System.Random(seed);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

            var balls = new System.Collections.Generic.List<Vector3>();   // x, y, radius (0..1 space, centre 0.5)
            balls.Add(new Vector3(0.5f, 0.5f, 0.09f));
            int lumps = rnd.Next(7, 12);
            for (int i = 0; i < lumps; i++)
            {
                float a = R(0f, 6.283f), d = R(0.05f, 0.15f);
                balls.Add(new Vector3(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(0.03f, 0.06f)));
            }
            // Streaks: chains of shrinking balls thrown outward.
            int streaks = rnd.Next(4, 8);
            for (int i = 0; i < streaks; i++)
            {
                float a = R(0f, 6.283f), len = R(0.25f, 0.45f), r0 = R(0.018f, 0.032f);
                for (float t = 0.12f; t < len; t += 0.024f)
                    balls.Add(new Vector3(0.5f + Mathf.Cos(a) * t, 0.5f + Mathf.Sin(a) * t, r0 * (1f - t / len * 0.8f)));
            }
            // Droplets: separate small dots.
            var drops = new System.Collections.Generic.List<Vector3>();
            int dc = rnd.Next(18, 32);
            for (int i = 0; i < dc; i++)
            {
                float a = R(0f, 6.283f), d = R(0.2f, 0.47f);
                drops.Add(new Vector3(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(0.005f, 0.02f)));
            }

            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float aa = 1.5f / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n, fy = (y + 0.5f) / n;
                    float field = 0f;
                    foreach (var b in balls)
                    {
                        float dx = fx - b.x, dy = fy - b.y;
                        field += b.z * b.z / (dx * dx + dy * dy + 1e-6f);
                    }
                    // Field >= 1 is inside; turn the distance to the edge into a smooth alpha.
                    float alpha = Mathf.Clamp01((field - 1f) * 14f + 0.5f);   // crisp, wet-looking edge
                    foreach (var d in drops)
                    {
                        float dist = Mathf.Sqrt((fx - d.x) * (fx - d.x) + (fy - d.y) * (fy - d.y));
                        alpha = Mathf.Max(alpha, Mathf.Clamp01((d.z - dist) / aa + 0.5f));
                    }
                    float c = Mathf.Sqrt((fx - 0.5f) * (fx - 0.5f) + (fy - 0.5f) * (fy - 0.5f));
                    // Darker, thicker blood in the middle; a wet highlight near the top-left of the blob.
                    float depth = Mathf.Clamp01(1f - c / 0.3f);
                    float rim = Mathf.Clamp01(1f - (field - 1f) * 1.5f);   // edges of the liquid are darker
                    float rr = Mathf.Lerp(0.6f, 0.42f, depth) * (1f - 0.35f * rim), gg = Mathf.Lerp(0.03f, 0.01f, depth);
                    float hl = Mathf.Clamp01(1f - Mathf.Abs(field - 2.2f)) * 0.08f;
                    px[y * n + x] = new Color32((byte)(Mathf.Clamp01(rr + hl) * 255f), (byte)(Mathf.Clamp01(gg + hl * 0.5f) * 255f),
                                               (byte)(Mathf.Clamp01(gg + hl * 0.5f) * 255f), (byte)(alpha * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
