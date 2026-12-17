using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Radar + distance read-outs. Everything is in real metres, because you physically walk in AR:
    ///  - heading-up radar (20 m range, rings every 5 m) with zombies, drones, ammo and coins;
    ///  - "NEAREST ENEMY 4.2 m" and a TRACKING / LOST YOU state so you know when running away is working;
    ///  - an edge-of-screen arrow pointing to the nearest ammo crate, with its distance;
    ///  - short toast messages.
    /// </summary>
    public partial class UIManager
    {
        public const float RadarRange = 20f;
        const float RadarSize = 270f;

        RectTransform radar, radarDots, ammoArrow;
        Text radarText, ammoArrowText, toastText;
        readonly List<Image> dotPool = new List<Image>();
        int dotsUsed;
        float toastT = 99f, radarTick;
        Sprite ringSprite;

        void BuildRadar()
        {
            radar = NewRect("Radar", hud.transform);
            Place(radar, new Vector2(0f, 0f), new Vector2(40f + RadarSize / 2f, 40f + RadarSize / 2f), new Vector2(RadarSize, RadarSize));
            var bg = Img(radar, "Bg", new Color(0.02f, 0.05f, 0.08f, 0.62f));
            bg.sprite = circle;
            Stretch(bg.rectTransform);
            ringSprite = Sprite.Create(RingTexture(), new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
            for (int i = 1; i <= 4; i++)
            {
                var r = Img(radar, "Ring" + i, new Color(0f, 0.9f, 1f, i == 4 ? 0.55f : 0.2f));
                r.sprite = ringSprite;
                Place(r.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * RadarSize * i / 4f);
            }
            // Your view cone.
            var cone = Img(radar, "Cone", new Color(0f, 0.9f, 1f, 0.12f));
            cone.sprite = circle;
            cone.type = Image.Type.Filled;
            cone.fillMethod = Image.FillMethod.Radial360;
            cone.fillOrigin = (int)Image.Origin360.Top;
            cone.fillAmount = 60f / 360f;
            cone.fillClockwise = true;
            Place(cone.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * RadarSize);
            cone.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 30f);
            radarDots = NewRect("Dots", radar);
            Stretch(radarDots);
            var me = Img(radar, "Me", Color.white);
            me.sprite = circle;
            Place(me.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
            var lbl = Txt(radar, "5m  10m  15m  20m", 14, new Color(1f, 1f, 1f, 0.35f), TextAnchor.LowerCenter, FontStyle.Normal);
            Place(lbl.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -18f), new Vector2(260f, 20f));
            radarText = Txt(hud.transform, "", 24, Color.white, TextAnchor.LowerLeft);
            Place(radarText.rectTransform, new Vector2(0f, 0f), new Vector2(44f, 40f + RadarSize + 8f), new Vector2(520f, 66f), new Vector2(0f, 0f));
            Glow(radarText, Color.black, 1.5f);

            ammoArrow = NewRect("AmmoArrow", hud.transform);
            Place(ammoArrow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 110f));
            var arrow = Txt(ammoArrow, "▲", 54, Palette.Gold);
            arrow.name = "Tip";
            Place(arrow.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(80f, 60f));
            Glow(arrow, Color.black, 2f);
            ammoArrowText = Txt(ammoArrow, "AMMO", 22, Palette.Gold);
            Place(ammoArrowText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(150f, 40f));
            Glow(ammoArrowText, Color.black, 2f);
            ammoArrow.gameObject.SetActive(false);

            toastText = Txt(hud.transform, "", 30, Color.white, TextAnchor.MiddleCenter);
            Place(toastText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(1200f, 50f));
            Glow(toastText, Color.black, 2.5f);
        }

        /// <summary>A short message in the middle of the screen.</summary>
        public void Toast(string msg)
        {
            if (toastText == null) return;
            toastText.text = msg;
            toastT = 0f;
        }

        static Texture2D RingTexture()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.975f) * 60f);
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        Image Dot(Color c, float size, bool square)
        {
            Image img;
            if (dotsUsed < dotPool.Count) img = dotPool[dotsUsed];
            else
            {
                img = Img(radarDots, "Dot", Color.white);
                dotPool.Add(img);
            }
            dotsUsed++;
            img.gameObject.SetActive(true);
            img.color = c;
            img.sprite = square ? null : circle;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            img.rectTransform.localRotation = square ? Quaternion.Euler(0f, 0f, 45f) : Quaternion.identity;
            return img;
        }

        /// <summary>Places a world position on the radar (heading-up). Things beyond range stick to the rim.</summary>
        void Blip(Transform cam, Vector3 world, Color c, float size, bool square, bool clampToRim)
        {
            Vector3 d = world - cam.position; d.y = 0f;
            float dist = d.magnitude;
            if (dist > RadarRange && !clampToRim) return;
            Vector3 f = cam.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.001f) f = Vector3.forward;
            float ang = Vector3.SignedAngle(f.normalized, d, Vector3.up) * Mathf.Deg2Rad;
            float r = Mathf.Min(dist, RadarRange) / RadarRange * (RadarSize / 2f - 8f);
            var img = Dot(c, size, square);
            img.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(ang) * r, Mathf.Cos(ang) * r);
        }

        void UpdateRadar(float dt)
        {
            if (radar == null) return;
            // Toast fade
            toastT += dt;
            float ta = toastT < 0.15f ? toastT / 0.15f : toastT < 2.4f ? 1f : 1f - (toastT - 2.4f) / 0.5f;
            toastText.color = new Color(1f, 1f, 1f, Mathf.Clamp01(ta));

            var gm = GameManager.I;
            if (ARRig.I == null || gm == null) return;
            var cam = ARRig.I.Cam.transform;
            bool mp = gm.Mode == GameMode.Multiplayer;

            radarTick -= dt;
            if (radarTick > 0f) return;
            radarTick = 0.05f;   // 20 Hz is plenty

            dotsUsed = 0;
            float nearest = -1f;
            Enemy nearestE = null;
            int tracking = 0, lost = 0;
            foreach (var e in gm.Enemies)
            {
                if (e == null || e.Dead) continue;
                bool drone = e is Drone;
                Color c = e.Lost ? new Color(0.6f, 0.6f, 0.6f, 0.7f) : drone ? Palette.Orange : Palette.Red;
                Blip(cam, e.transform.position, c, drone ? 13f : 15f, drone, true);
                float d = e.Distance;
                if (e.Lost) lost++; else tracking++;
                if (nearest < 0f || d < nearest) { nearest = d; nearestE = e; }
            }
            AmmoBox nearestCrate = null;
            float crateD = 0f;
            foreach (var a in FindObjectsByType<AmmoBox>())
            {
                Vector3 d = a.transform.position - cam.position; d.y = 0f;
                Blip(cam, a.transform.position, Palette.Gold, a.Crate ? 18f : 11f, true, a.Crate);
                if (a.Crate && (nearestCrate == null || d.magnitude < crateD)) { nearestCrate = a; crateD = d.magnitude; }
            }
            foreach (var c in FindObjectsByType<Coin>()) Blip(cam, c.transform.position, new Color(1f, 0.85f, 0.3f, 0.85f), 7f, false, false);
            if (mp && NetGame.I != null)
                foreach (var p in NetGame.I.Players.Values)
                    if (p.id != NetGame.I.MyId && p.alive && p.avatar != null)
                    {
                        bool mate = NetGame.I.Teams && NetGame.I.Me != null && p.team == NetGame.I.Me.team;
                        Blip(cam, p.avatar.transform.position, mate ? Palette.Cyan : Palette.Magenta, 14f, false, true);
                    }
            for (int i = dotsUsed; i < dotPool.Count; i++) dotPool[i].gameObject.SetActive(false);

            // Read-out
            if (!mp)
            {
                string s;
                if (nearestE == null) s = "<color=#88FF88>AREA CLEAR</color>";
                else
                {
                    string col = nearest < 3f ? "#FF4040" : nearest < 7f ? "#FFCC33" : "#FFFFFF";
                    s = "NEAREST <color=" + col + ">" + nearest.ToString("0.0") + " m</color>   " +
                        (tracking > 0 ? "<color=#FF6666>" + tracking + " TRACKING YOU</color>" : "<color=#AAAAAA>THEY LOST YOU</color>");
                    if (lost > 0 && tracking > 0) s += "  <color=#AAAAAA>" + lost + " lost</color>";
                }
                var pw = PlayerWeapon.I;
                if (pw != null && pw.TotalAmmo < pw.Def.mag * 2) s += "\n<color=#FFCC33>LOW AMMO - find a crate</color>";
                radarText.text = s;
            }
            else radarText.text = "";

            // Edge arrow to the ammo crate.
            bool show = nearestCrate != null;
            if (show)
            {
                Vector3 vp = ARRig.I.Cam.WorldToViewportPoint(nearestCrate.transform.position + Vector3.up * 0.3f);
                bool onScreen = vp.z > 0f && vp.x > 0.08f && vp.x < 0.92f && vp.y > 0.1f && vp.y < 0.9f;
                var canvasRect = (RectTransform)hud.transform;
                Vector2 size = canvasRect.rect.size;
                var tip = ammoArrow.Find("Tip");
                if (onScreen)
                {
                    ammoArrow.anchoredPosition = new Vector2((vp.x - 0.5f) * size.x, (vp.y - 0.5f) * size.y + 70f);
                    tip.localRotation = Quaternion.Euler(0f, 0f, 180f);   // points down at it
                }
                else
                {
                    Vector3 d = nearestCrate.transform.position - cam.position;
                    Vector3 local = cam.InverseTransformDirection(d);
                    var dir2 = new Vector2(local.x, local.z > 0f ? local.y : -Mathf.Abs(local.y) - 0.01f);
                    if (local.z <= 0f && Mathf.Abs(local.x) < 0.01f) dir2.x = 0.01f;
                    if (local.z < 0f) dir2 = new Vector2(Mathf.Sign(local.x) * 1f, -0.2f);
                    dir2.Normalize();
                    float hx = size.x / 2f - 110f, hy = size.y / 2f - 120f;
                    float k = Mathf.Min(hx / Mathf.Max(0.001f, Mathf.Abs(dir2.x)), hy / Mathf.Max(0.001f, Mathf.Abs(dir2.y)));
                    ammoArrow.anchoredPosition = dir2 * k;
                    tip.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dir2.x, dir2.y) * Mathf.Rad2Deg);
                }
                ammoArrowText.text = "AMMO " + crateD.ToString("0") + " m";
            }
            if (ammoArrow.gameObject.activeSelf != show) ammoArrow.gameObject.SetActive(show);
        }
    }
}
