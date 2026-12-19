using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Multiplayer start scan screens and status:
    ///  - the sync picture, shown 5 cm wide on a white card, on the host's phone during the countdown (or on any
    ///    synced phone when someone asks to re-sync);
    ///  - a scanning frame with progress on the other phones;
    ///  - a small status line (synced / tracking) during matches;
    ///  - PUBG-style health bar: white bar, red when low, a fading strip shows damage just taken, green when healing.
    /// </summary>
    public partial class UIManager
    {
        GameObject syncShow, syncScan;
        RectTransform syncCard, syncBar;
        RawImage syncPic;
        Text syncShowText, syncScanText, mpStatus;
        RectTransform hpLag;
        Image hpLagImg;
        float hpShown = 1f, hpLagV = 1f, hpLagHold, healGlow;

        void BuildSync()
        {
            // Sync picture (shown on top of everything)
            syncShow = NewRect("SyncShow", root).gameObject;
            Stretch((RectTransform)syncShow.transform);
            var dim = Img(syncShow.transform, "Dim", new Color(0.02f, 0.03f, 0.06f, 0.85f), true);
            Stretch(dim.rectTransform);
            syncCard = Img(syncShow.transform, "White", Color.white).rectTransform;
            Place(syncCard, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(500f, 500f));
            syncPic = NewRect("Picture", syncCard).gameObject.AddComponent<RawImage>();
            syncPic.texture = NetGame.MarkerTexture();
            syncPic.raycastTarget = false;
            Place(syncPic.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 400f));
            syncShowText = Txt(syncShow.transform, "", 34, Color.white);
            Place(syncShowText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(1600f, 90f));
            Shadow(syncShowText);
            SmallBtn(syncShow.transform, "HIDE", new Color(0.7f, 0.7f, 0.75f), new Vector2(1f, 0f), new Vector2(-160f, 70f), new Vector2(240f, 84f),
                () => NetGame.I.StopMarker());
            syncShow.SetActive(false);

            // Scanning frame
            syncScan = NewRect("SyncScan", root).gameObject;
            Stretch((RectTransform)syncScan.transform);
            for (int i = 0; i < 4; i++)
            {
                // four corner brackets around the middle of the screen
                float sx = i % 2 == 0 ? -1f : 1f, sy = i < 2 ? 1f : -1f;
                var h = Img(syncScan.transform, "H" + i, Palette.Cyan);
                Place(h.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(sx * 230f, sy * 230f), new Vector2(90f, 10f));
                var v = Img(syncScan.transform, "V" + i, Palette.Cyan);
                Place(v.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(sx * 270f, sy * 195f), new Vector2(10f, 80f));
            }
            syncScanText = Txt(syncScan.transform, "", 32, Color.white);
            Place(syncScanText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -320f), new Vector2(1400f, 50f));
            Shadow(syncScanText);
            var barBg = Img(syncScan.transform, "BarBg", new Color(0f, 0f, 0f, 0.5f));
            Place(barBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -370f), new Vector2(500f, 16f));
            syncBar = Img(barBg.transform, "Bar", Palette.Lime).rectTransform;
            SetFill(syncBar, 0f);
            syncScan.SetActive(false);

            // Status line during matches
            mpStatus = Txt(hud.transform, "", 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.LowerLeft, FontStyle.Normal);
            Place(mpStatus.rectTransform, new Vector2(0f, 0f), new Vector2(24f, 8f), new Vector2(900f, 30f), new Vector2(0f, 0f));
            Shadow(mpStatus);
        }

        /// <summary>Restyles the health bar like PUBG: white bar on dark glass, no panel, a strip for damage just taken.</summary>
        void StyleHealthBar()
        {
            var card = hpCard.GetComponent<Image>();
            card.color = new Color(0f, 0f, 0f, 0f);
            var bg = hpFill.parent as RectTransform;
            bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            Place(bg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 16f));
            var edge = Img(bg, "Edge", new Color(1f, 1f, 1f, 0.35f));
            Stretch(edge.rectTransform);
            edge.rectTransform.offsetMin = new Vector2(-2f, -2f);
            edge.rectTransform.offsetMax = new Vector2(2f, 2f);
            edge.transform.SetAsFirstSibling();
            hpLagImg = Img(bg, "Lag", new Color(1f, 0.35f, 0.3f, 0.8f));
            hpLag = hpLagImg.rectTransform;
            SetFill(hpLag, 1f);
            hpFill.SetAsLastSibling();
            hpFillImg.color = Color.white;
            hpText.gameObject.SetActive(false);
        }

        public void HealFlash() => healGlow = 1f;

        void UpdateHealthBar(float dt)
        {
            if (hpLag == null || PlayerHealth.I == null) return;
            float v = Mathf.Clamp01(PlayerHealth.I.HP / PlayerHealth.Max);
            if (v < hpShown - 0.001f) { hpLagHold = 0.5f; hpLagV = Mathf.Max(hpLagV, hpShown); }
            hpShown = v < hpShown ? v : Mathf.MoveTowards(hpShown, v, dt * 0.8f);   // heals fill up smoothly
            hpLagHold -= dt;
            if (hpLagHold <= 0f) hpLagV = Mathf.MoveTowards(hpLagV, hpShown, dt * 0.6f);
            if (hpLagV < hpShown) hpLagV = hpShown;
            SetFill(hpFill, hpShown);
            SetFill(hpLag, hpLagV);
            healGlow = Mathf.MoveTowards(healGlow, 0f, dt * 0.8f);
            Color c = hpShown <= 0.25f ? new Color(1f, 0.22f, 0.18f) : Color.white;
            if (hpShown < v - 0.001f) c = Color.Lerp(c, new Color(0.3f, 1f, 0.45f), 0.8f);   // healing
            hpFillImg.color = Color.Lerp(c, new Color(0.3f, 1f, 0.45f), healGlow * 0.7f);
            if (hpShown <= 0.25f && hpShown > 0f) hpFillImg.color = Color.Lerp(hpFillImg.color, Color.white, 0.25f + 0.25f * Mathf.Sin(Time.time * 8f));
        }

        void UpdateSync(float dt)
        {
            var ng = NetGame.I;
            bool show = ng != null && ng.ShowingMarker && GameManager.I.Mode == GameMode.Multiplayer;
            if (syncShow.activeSelf != show) { syncShow.SetActive(show); if (show) syncShow.transform.SetAsLastSibling(); }
            if (show)
            {
                // exactly MarkerWidth wide on the glass, whatever the phone
                float dpi = Screen.dpi > 50f ? Screen.dpi : 400f;
                float px = NetGame.MarkerWidth / 0.0254f * dpi;
                var cv = root.GetComponentInParent<Canvas>();
                float units = px / Mathf.Max(0.01f, cv != null ? cv.scaleFactor : 1f);
                units = Mathf.Min(units, ((RectTransform)root).rect.height - 260f);
                syncPic.rectTransform.sizeDelta = new Vector2(units, units);
                syncCard.sizeDelta = new Vector2(units + 70f, units + 70f);
                int synced = 0, others = 0;
                foreach (var p in ng.Players.Values) if (p.id != ng.MyId) { others++; if (p.synced) synced++; }
                string count = ng.CurPhase == NetGame.Phase.Countdown ? "STARTING IN " + Mathf.CeilToInt(ng.CountdownLeft) + "   " : "";
                syncShowText.text = "SHOW THIS SCREEN TO THE OTHER PLAYERS  -  hold still\n<size=26><color=#9FE8FF>" + count + synced + " / " + others + " synced</color></size>";
            }

            bool scan = ng != null && ng.Scanning && !ng.Synced && GameManager.I.Mode == GameMode.Multiplayer;
            if (ng != null && ng.Scanning && ng.Synced) scan = true;   // re-sync
            if (syncScan.activeSelf != scan) syncScan.SetActive(scan);
            if (scan)
            {
                SetFill(syncBar, ng.SyncProgress);
                string who = ng.SyncFrom.Length > 0 ? ng.SyncFrom.ToUpper() : "THE HOST";
                syncScanText.text = ng.SyncProgress > 0f ? "HOLD STILL ON " + who + "'S SCREEN..." : "POINT YOUR CAMERA AT THE HOST'S SCREEN (the black and white picture)";
            }

            if (mpStatus != null && hud.activeSelf)
            {
                bool mp = GameManager.I.Mode == GameMode.Multiplayer && NetGame.Active;
                if (!mp) mpStatus.text = "";
                else
                {
                    var t = PeopleTracker.I;
                    string track = t == null ? "body tracking off" : !t.Working ? "body tracking off (" + t.Info + ")" :
                        t.Seen != null ? "<color=#7CFF8A>body tracking: player seen</color>" : "body tracking: searching";
                    mpStatus.text = (ng.Synced || ng.IsHost ? "<color=#7CFF8A>synced</color>" : "<color=#FFB040>not synced (pause > SYNC)</color>") +
                                    "   " + track + (t != null && t.Working ? "  " + t.RunsPerSecond.ToString("0") + "/s" : "");
                }
            }
        }
    }
}
