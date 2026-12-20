using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>The armory's look (design "Armory guns / upgrades / attachments / skins"): layout, cards, rows and the action box.
    /// The shop rules stay in UIArmory.cs.</summary>
    public partial class UIManager
    {
        RectTransform armFrame, actionBox, stripView, calloutRoot;
        GameObject actionStatus;
        Text actionTitle, actionSub, actionText;
        Button actionBtn;
        System.Action action;

        void BuildArmory()
        {
            armory = MakeScreen("Armory");
            var f = DFrame(armory, DStage);
            armFrame = f;
            DArt(f, "floor_armory", 0, 491, 1280, 100);

            DHeader(f, "Armory", ShowMenu);
            var t = DTabs(f, 437, 18, new[] { "Guns", "Upgrades", "Attach", "Skins" }, j =>
            {
                armoryTab = j == 0 ? 0 : j == 1 ? 1 : j == 2 ? 3 : 2;
                previewSkin = null; previewAtt = null; previewBare = false;
                RefreshArmory();
            });
            // tabs[] is indexed by armoryTab (0 guns, 1 upgrades, 2 skins, 3 attach) elsewhere; keep the visual order here.
            tabs = t;
            armoryCoins = DCoins(f, 1232);

            previewName = DText(f, "", 48, 84, 900, 84, 84, DInk, DF.Cond, TextAnchor.LowerLeft);
            previewName.horizontalOverflow = HorizontalWrapMode.Overflow;
            titleTag = DRect(f, "TitleTag", 48, 176, 900, 27);

            // 3D preview (a render texture), behind the panels.
            previewImg = DArt(f, "none", 20, 206, 880, 216);

            statPanel = DRect(f, "Stats", 892, 92, 340, 324);
            upgList = DRect(f, "Upgrades", 780, 92, 452, 320);
            attList = DRect(f, "Attachments", 0, 0, 1280, 591);
            calloutRoot = attList;

            // Action box: a big button, or a status line with a tick ("Equipped / Your current gun").
            actionBox = DRect(f, "Action", 914, 352, 296, 60);
            var bx = DBox(actionBox, 0, 0, 296, 60, DGold, true, "Btn");
            bx.rectTransform.anchorMin = Vector2.zero; bx.rectTransform.anchorMax = Vector2.one; bx.rectTransform.offsetMin = bx.rectTransform.offsetMax = Vector2.zero;
            actionText = DText(bx.transform, "", 0, 0, 296, 60, 32, DInk, DF.Cond, TextAnchor.MiddleCenter);
            actionText.rectTransform.anchorMin = Vector2.zero; actionText.rectTransform.anchorMax = Vector2.one; actionText.rectTransform.offsetMin = actionText.rectTransform.offsetMax = Vector2.zero;
            actionText.resizeTextForBestFit = true; actionText.resizeTextMaxSize = 32; actionText.resizeTextMinSize = 14;
            actionBtn = DClick(bx, () => action?.Invoke());
            actionStatus = DRect(actionBox, "Status", 0, 0, 296, 60).gameObject;
            var tick = DArt(actionStatus.transform, "check", 0, 18, 26, 24);
            tick.color = DGold;
            actionTitle = DText(actionStatus.transform, "", 38, 0, 260, 34, 30, DGold, DF.Cond, TextAnchor.LowerLeft);
            actionSub = DText(actionStatus.transform, "", 38, 34, 260, 40, 17, DGold, DF.Sans);

            // Card strip along the bottom (scrolls sideways).
            stripView = DRect(f, "Strip", 0, 426, 1280, 146);
            stripView.gameObject.AddComponent<RectMask2D>();
            var hit = stripView.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            stripContent = DRect(stripView, "Content", 0, 0, 1280, 146);
            strip = stripView.gameObject.AddComponent<ScrollRect>();
            strip.content = stripContent;
            strip.horizontal = true;
            strip.vertical = false;
            strip.movementType = ScrollRect.MovementType.Clamped;
            strip.scrollSensitivity = 30f;
        }

        /// <summary>Rarity tag and the grey line after it, under the big title.</summary>
        void SetTitleTag(string rarity, string kind)
        {
            for (int i = titleTag.childCount - 1; i >= 0; i--) Destroy(titleTag.GetChild(i).gameObject);
            float w = DTag(titleTag, rarity, 0, 0);
            DText(titleTag, kind, w + 12, 2, 760, 26, 18, DGrey, DF.SansBold, TextAnchor.MiddleLeft);
        }

        /// <summary>Where the preview, action box and strip sit for the current tab.</summary>
        void LayoutPreview()
        {
            // the preview sits between the title tag and the card strip, so nothing hides part of the gun
            float x = 20, y = 206, w = 880, h = 216;
            if (armoryTab == 1) { x = 20; w = 740; }
            if (armoryTab == 3) { x = 100; w = 860; }
            var r = previewImg.rectTransform;
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            float rtAspect = 1280f / 694f, aspect = w / h;
            float vh = Mathf.Clamp01(rtAspect / aspect);
            previewImg.uvRect = new Rect(0f, (1f - vh) / 2f, 1f, vh);
            previewImg.texture = previewRT;
            previewImg.enabled = previewRT != null;

            // the strip leaves room on the right for the action box on the ATTACH tab
            stripView.sizeDelta = new Vector2(armoryTab == 3 ? 980f : 1280f, 146f);
            // keep the strip where it was scrolled to; only a new tab starts it from the left
            if (stripTab != armoryTab) { stripTab = armoryTab; stripView.GetComponent<ScrollRect>().horizontalNormalizedPosition = 0f; }
            FramePreview();
        }

        int stripTab = -1;

        void PlaceAction(float x, float y, float w, float h)
        {
            actionBox.anchoredPosition = new Vector2(x, -y);
            actionBox.sizeDelta = new Vector2(w, h);
            ((RectTransform)actionStatus.transform).sizeDelta = new Vector2(w, h);
        }

        static string ActionLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (s.StartsWith("BUY")) return "Buy " + s.Substring(3).Trim();
            int sp = s.IndexOf(' ');
            // "FIT Red dot" -> "Fit Red dot"; "GET COINS" -> "Get coins"
            if (sp > 0 && s.Substring(sp + 1) != s.Substring(sp + 1).ToUpperInvariant()) return Title(s.Substring(0, sp)) + s.Substring(sp);
            return Title(s);
        }

        void SetAction(string label, Color bg, bool enabled, string note, System.Action a)
        {
            action = a;
            // where the box sits depends on the tab
            if (armoryTab == 0) PlaceAction(914, 344, 296, 60);
            else if (armoryTab == 1) PlaceAction(780, 420, 452, 0);
            else if (armoryTab == 2) PlaceAction(960, 92, 272, 82);
            else PlaceAction(992, 431, 240, 136);

            bool status = !enabled && (armoryTab != 1);
            actionStatus.SetActive(status);
            actionBtn.gameObject.SetActive(!status && !string.IsNullOrEmpty(label));
            var boxImg = actionBox.GetComponent<Image>();
            if (armoryTab == 2 || armoryTab == 3)
            {
                // these tabs show the action in its own ink box
                if (boxImg == null) boxImg = actionBox.gameObject.AddComponent<Image>();
                boxImg.color = DInk; boxImg.enabled = true;
            }
            else if (boxImg != null) boxImg.enabled = false;

            float pad = armoryTab >= 2 ? 18f : 0f;
            var st = (RectTransform)actionStatus.transform;
            st.anchoredPosition = new Vector2(pad, 0f);
            var tick = actionStatus.transform.GetChild(0) as RectTransform;
            float bh = actionBox.sizeDelta.y;
            tick.anchoredPosition = new Vector2(0f, -(bh / 2f - 12f));
            actionTitle.rectTransform.anchoredPosition = new Vector2(38f, -(bh / 2f - 32f));
            actionSub.rectTransform.anchoredPosition = new Vector2(38f, -(bh / 2f + 2f));
            actionTitle.rectTransform.sizeDelta = actionSub.rectTransform.sizeDelta = new Vector2(actionBox.sizeDelta.x - 38f - pad * 2f, 34f);
            actionTitle.text = ActionLabel(label);
            actionSub.text = note;

            var br = (RectTransform)actionBtn.transform;
            if (armoryTab >= 2) { br.offsetMin = new Vector2(14f, 14f); br.offsetMax = new Vector2(-14f, -14f); }
            else br.offsetMin = br.offsetMax = Vector2.zero;
            if (armoryTab == 1) { br.anchorMin = br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 1f); br.anchoredPosition = Vector2.zero; br.sizeDelta = new Vector2(452f, 60f); }
            else { br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.pivot = new Vector2(0.5f, 0.5f); }
            Color c = bg == Palette.Gold ? DGold : bg == Palette.Cyan ? DCyan : bg == Palette.Lime ? DLime : DOff;
            DSetBtn(actionBtn, ActionLabel(label), c, DInk);
            actionBtn.interactable = enabled;
        }

        // ---------------- GUNS: stats ----------------

        void RefreshStats(WeaponDef w, Color c)
        {
            for (int i = statPanel.childCount - 1; i >= 0; i--) Destroy(statPanel.GetChild(i).gameObject);
            var bg = DBox(statPanel, 0, 0, 340, 324, DInk);
            bg.transform.SetAsFirstSibling();
            var up = Economy.Upgraded(w);
            float y = 13f;
            DStat(statPanel, "Damage", Mathf.RoundToInt(up.damage) + (up.pellets > 1 ? " x" + up.pellets : ""), up.damage * up.pellets / 150f, 22, y, 296); y += 49f;
            DStat(statPanel, "Fire rate", Mathf.RoundToInt(60f / up.interval) + " rpm", 1f / up.interval / 13f, 22, y, 296); y += 49f;
            DStat(statPanel, "Magazine", up.mag.ToString(), up.mag / 60f, 22, y, 296); y += 49f;
            DStat(statPanel, "Reload", up.reload.ToString("0.0") + " s", 1f - up.reload / 6f, 22, y, 296); y += 49f;
            DStat(statPanel, "Range", Mathf.RoundToInt(up.range) + " m", up.range / 60f, 22, y, 296);
        }

        // ---------------- card strip ----------------

        const float CardW = 176f, CardH = 136f, CardGap = 10f, StripLeft = 48f;

        void StripCard(int i, string title, RarityInfo r, WeaponDef gun, GunSkin skin, bool selected, bool locked, string corner, bool cornerIsPrice, System.Action onPick, Attachments.Loadout att = null)
        {
            float x = StripLeft + i * (CardW + CardGap);
            var c = DBox(stripContent, x, 5, CardW, CardH, DCard, true, "Card_" + title);
            if (selected)
            {
                foreach (var d in new[] { new Vector2(5f, -5f), new Vector2(-5f, 5f), new Vector2(5f, 5f), new Vector2(-5f, -5f) })
                {
                    var o = c.gameObject.AddComponent<Outline>();
                    o.effectColor = DInk; o.effectDistance = d; o.useGraphicAlpha = false;
                }
            }
            DClick(c, onPick);
            var img = DArt(c.transform, "none", 12, selected ? 12 : 4, 152, 76);
            img.color = locked ? new Color(0.55f, 0.58f, 0.6f, 0.85f) : Color.white;
            img.enabled = false;
            waiting.Add((img, gun, skin, att ?? Attachments.Of(gun)));   // rendered one per frame so the screen opens at once

            var rc = DRarityColor(r.name);
            if (string.IsNullOrEmpty(r.name)) rc = Hex("566670");
            var band = DBox(c.transform, 0, 86, CardW, 50, rc);
            var fg = r.name == "LEGENDARY" ? DInk : Color.white;
            var tt = DText(band.transform, Title2(title), 10, 4, 160, 28, 26, fg, DF.Cond, TextAnchor.MiddleLeft);
            tt.resizeTextForBestFit = true; tt.resizeTextMaxSize = 26; tt.resizeTextMinSize = 14;
            tt.horizontalOverflow = HorizontalWrapMode.Wrap;
            DText(band.transform, string.IsNullOrEmpty(r.name) ? "Leave it empty" : Title(r.name), 10, 30, 160, 18, 16, fg, DF.SansBold, TextAnchor.MiddleLeft);

            if (!string.IsNullOrEmpty(corner))
            {
                string label = cornerIsPrice ? corner : Title(corner);
                var probe = DText(c.transform, label, 0, 0, 200, 26, 16, Color.white, DF.SansBold);
                float w = probe.preferredWidth + 16f + (cornerIsPrice ? 20f : 0f);
                Destroy(probe.gameObject);
                var tag = DBox(c.transform, CardW - w, 0, w, 26, DInk, false, "Corner");
                if (cornerIsPrice) DArt(tag.transform, "coin", 6, 5, 16, 16);
                DText(tag.transform, label, cornerIsPrice ? 26 : 8, 0, w, 26, 16, cornerIsPrice ? DGold : Color.white, DF.SansBold, TextAnchor.MiddleLeft);
            }
        }

        /// <summary>Names written in capitals (skins, rarities) become "Desert tan"-style; mixed-case names stay.</summary>
        static string Title2(string s) => s == s.ToUpperInvariant() && s.Length > 3 && s.IndexOf(' ') > 0 ? Title(s) : s;

        // ---------------- UPGRADES ----------------

        void RefreshUpgrades()
        {
            for (int i = upgList.childCount - 1; i >= 0; i--) Destroy(upgList.GetChild(i).gameObject);
            var w = previewDef;
            bool owned = Economy.Owns(w);
            for (int k = 0; k < Economy.Stats.Length; k++)
            {
                var st = Economy.Stats[k];
                int lv = Economy.UpgradeLevel(w, st);
                var row = DBox(upgList, 0, k * 80, 452, 72, DInk, false, "Upg_" + st);
                DText(row.transform, Economy.StatName(st), 16, 6, 220, 32, 28, Color.white, DF.Cond, TextAnchor.MiddleLeft);
                DText(row.transform, Economy.StatInfo(st), 16, 40, 320, 22, 17, Color.white, DF.Sans, TextAnchor.UpperLeft);
                for (int p = 0; p < Economy.MaxUpgrade; p++)
                    DBox(row.transform, 196 + p * 48, 19, 44, 8, p < lv ? DGold : DPip);
                if (lv >= Economy.MaxUpgrade)
                {
                    var mx = DBox(row.transform, 348, 0, 104, 72, DLime);
                    DText(mx.transform, "Max", 0, 0, 104, 72, 32, DInk, DF.Cond, TextAnchor.MiddleCenter);
                    continue;
                }
                int cost = Economy.UpgradeCost(w, st);
                bool can = owned && Economy.Coins >= cost;
                var sst = st;
                var bb = DBox(row.transform, 348, 0, 104, 72, can ? DGold : DPip, true, "Buy");
                DArt(bb.transform, "coin", 18, 23, 26, 26);
                DText(bb.transform, cost.ToString(), 50, 0, 54, 72, 32, can ? DInk : Hex("9AA8AE"), DF.Cond, TextAnchor.MiddleLeft);
                var b = DClick(bb, () =>
                {
                    if (!Economy.BuyUpgrade(w, sst)) { Sfx.Play("click", 0.6f); return; }
                    Sfx.Play("coin", 0.7f);
                    Sfx.Play("levelup", 0.5f, 1.3f);
                    if (Economy.Equipped.id == w.id || w.id == Weapons.Sidearm) PlayerWeapon.I.SetLoadout(Economy.Equipped);
                    RefreshArmory();
                });
                b.interactable = can;
            }
        }

        // ---------------- ATTACH ----------------

        /// <summary>Optic as a gold callout over the gun, the other slots as a column on the right; tap one to shop it.</summary>
        void RefreshAttSlots()
        {
            for (int i = attList.childCount - 1; i >= 0; i--) Destroy(attList.GetChild(i).gameObject);
            var w = previewDef;
            float ry = 172f;
            for (int k = 0; k < Attachments.Slots.Length; k++)
            {
                var sl = Attachments.Slots[k];
                var opts = Attachments.Options(w, sl);
                bool can = opts.Length > 0 && !(sl == AttSlot.Optic && opts.Length == 1);
                bool sel = sl == attSlot;
                var fitted = Attachments.Fitted(w, sl);
                string head = Attachments.SlotName(sl) + (can ? ": " + (fitted != null ? fitted.name : "Empty") : "");
                string sub = !can ? (sl == AttSlot.Optic ? "Iron sights only" : sl == AttSlot.Muzzle ? "Cannot take a suppressor" : "Does not fit this gun")
                           : sl == AttSlot.Optic ? "Up to " + Attachments.Get(opts[opts.Length - 1]).name : opts.Length + " to choose from";
                float x, y, bw;
                if (sl == AttSlot.Optic) { x = 648; y = 128; bw = 250; }
                else { x = 992; y = ry; bw = 240; ry += 84; }
                var bg = !can ? DOff : sel ? DGold : DCard;
                var bx = DBox(attList, x, y, bw, 72, bg, can, "Slot_" + sl);
                var fg = can ? DInk : DGrey;
                var ht = DText(bx.transform, head, 16, 8, bw - 24, 32, 28, fg, DF.Cond, TextAnchor.MiddleLeft);
                ht.resizeTextForBestFit = true; ht.resizeTextMaxSize = 28; ht.resizeTextMinSize = 14;
                DText(bx.transform, sub, 16, 42, bw - 24, 22, 17, fg, DF.SansBold, TextAnchor.UpperLeft);
                if (can) DClick(bx, () => { attSlot = sl; previewAtt = null; previewBare = false; RefreshArmory(); });
            }
            // A thin line from the optic callout down to the gun's rail.
            DBox(attList, 503, 163, 145, 3, DInk);
            DBox(attList, 503, 163, 3, 85, DInk);
            var dot = DBox(attList, 498, 244, 12, 12, DGold);
            dot.sprite = circle;
        }
    }
}
