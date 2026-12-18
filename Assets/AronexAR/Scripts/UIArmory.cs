using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Armory: a big rotating 3D preview of any gun (owned or not) in any skin (unlocked or not), its stats,
    /// one main action (buy / equip), and a scrolling strip of rarity cards rendered from the real models.
    /// Tabs: GUNS, UPGRADES, ATTACH (optics, grips, suppressor, laser), SKINS.
    /// </summary>
    public partial class UIManager
    {
        const int PreviewLayer = 29;
        static readonly Vector3 PreviewPos = new Vector3(0f, -500f, 0f);

        RawImage previewImg, armoryBg;
        Camera previewCam;
        RenderTexture previewRT;
        Transform previewPivot;
        GameObject previewModel;
        WeaponDef previewDef;
        GunSkin previewSkin;           // skin being looked at in the SKINS tab (null = the gun's equipped skin)
        int armoryTab;                 // 0 guns, 1 upgrades, 2 skins, 3 attachments
        AttSlot attSlot;               // ATTACH tab: the slot being shopped
        AttDef previewAtt;             // ATTACH tab: attachment being looked at (null = what is fitted)
        bool previewBare;              // ATTACH tab: looking at the slot left empty
        RectTransform attList;
        Text armoryCoins, previewName, previewKind, previewRarityText, actionText, actionNote;
        Image previewRarity, actionBg;
        Button actionBtn;
        Button[] tabs;
        RectTransform statPanel, upgList, stripContent;
        ScrollRect strip;
        System.Action action;

        void BuildArmory()
        {
            armory = MakeScreen("Armory");
            armoryBg = Raw(armory.transform, "Backdrop", Grad(new Color(0.015f, 0.025f, 0.06f, 0.97f), new Color(0.05f, 0.12f, 0.2f, 0.95f)), Color.white, true);
            Stretch(armoryBg.rectTransform);
            var sheen = Raw(armory.transform, "Sheen", Stripes(), new Color(1f, 1f, 1f, 0.025f));
            Stretch(sheen.rectTransform);
            sheen.uvRect = new Rect(0f, 0f, 30f, 17f);

            // Preview (behind the texts).
            previewImg = Raw(armory.transform, "Preview", null, Color.white);
            Place(previewImg.rectTransform, new Vector2(0.38f, 0.56f), Vector2.zero, new Vector2(1180f, 640f));

            // Top bar
            FlatBtn(armory.transform, "<", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(0f, 1f), new Vector2(100f, -70f), new Vector2(90f, 80f), 40, ShowMenu);
            var title = Txt(armory.transform, "ARMORY", 56, Color.white, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.BoldAndItalic;
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(170f, -70f), new Vector2(400f, 80f), new Vector2(0f, 0.5f));
            string[] names = { "GUNS", "UPGRADES", "SKINS", "ATTACH" };
            int[] order = { 0, 1, 3, 2 };   // GUNS  UPGRADES  ATTACH  SKINS
            tabs = new Button[4];
            for (int j = 0; j < 4; j++)
            {
                int i = order[j], k = i;
                tabs[i] = FlatBtn(armory.transform, names[i], new Color(0f, 0f, 0f, 0f), Color.white, new Vector2(0.5f, 1f), new Vector2(-330f + j * 220f, -70f), new Vector2(205f, 70f), 30,
                    () => { armoryTab = k; previewSkin = null; previewAtt = null; previewBare = false; RefreshArmory(); });
                var u = Img(tabs[i].transform, "Underline", Palette.Cyan);
                Place(u.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(130f, 5f));
            }
            armoryCoins = CoinPill(armory.transform, new Vector2(1f, 1f), new Vector2(-60f, -70f));

            // Name, type and rarity (top-left)
            previewName = Txt(armory.transform, "", 76, Color.white, TextAnchor.MiddleLeft);
            previewName.fontStyle = FontStyle.BoldAndItalic;
            Place(previewName.rectTransform, new Vector2(0f, 1f), new Vector2(80f, -190f), new Vector2(1000f, 96f), new Vector2(0f, 0.5f));
            previewRarity = Img(armory.transform, "Rarity", Palette.Gold);
            Place(previewRarity.rectTransform, new Vector2(0f, 1f), new Vector2(80f, -258f), new Vector2(190f, 38f), new Vector2(0f, 0.5f));
            previewRarityText = Txt(previewRarity.transform, "", 20, Color.black);
            Stretch(previewRarityText.rectTransform);
            previewKind = Txt(armory.transform, "", 24, Dim60, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(previewKind.rectTransform, new Vector2(0f, 1f), new Vector2(290f, -258f), new Vector2(800f, 38f), new Vector2(0f, 0.5f));

            // Right panel: stats (GUNS / SKINS) or upgrades (UPGRADES), and the main action.
            statPanel = NewRect("Stats", armory.transform);
            Place(statPanel, new Vector2(1f, 1f), new Vector2(-60f, -180f), new Vector2(480f, 330f), new Vector2(1f, 1f));
            upgList = NewRect("Upgrades", armory.transform);
            Place(upgList, new Vector2(1f, 1f), new Vector2(-60f, -160f), new Vector2(620f, 560f), new Vector2(1f, 1f));
            attList = NewRect("Attachments", armory.transform);
            Place(attList, new Vector2(1f, 1f), new Vector2(-60f, -160f), new Vector2(560f, 400f), new Vector2(1f, 1f));

            actionBtn = FlatBtn(armory.transform, "", Palette.Gold, Color.black, new Vector2(1f, 0f), new Vector2(-300f, 400f), new Vector2(480f, 104f), 36, () => action?.Invoke());
            actionBg = actionBtn.GetComponent<Image>();
            actionText = actionBtn.GetComponentInChildren<Text>();
            actionText.fontStyle = FontStyle.BoldAndItalic;
            actionNote = Txt(armory.transform, "", 22, Dim60, TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(actionNote.rectTransform, new Vector2(1f, 0f), new Vector2(-300f, 320f), new Vector2(480f, 40f));

            // Bottom strip of cards (scrolls sideways).
            var stripBg = Raw(armory.transform, "StripBg", Fade(new Color(0f, 0f, 0f, 0.55f), false), Color.white);
            stripBg.rectTransform.anchorMin = new Vector2(0f, 0f); stripBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            stripBg.rectTransform.pivot = new Vector2(0.5f, 0f); stripBg.rectTransform.sizeDelta = new Vector2(0f, 280f);
            var view = NewRect("Strip", armory.transform);
            view.anchorMin = new Vector2(0f, 0f); view.anchorMax = new Vector2(1f, 0f);
            view.pivot = new Vector2(0.5f, 0f); view.sizeDelta = new Vector2(-120f, 230f); view.anchoredPosition = new Vector2(0f, 28f);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            stripContent = NewRect("Content", view);
            stripContent.anchorMin = new Vector2(0f, 0f); stripContent.anchorMax = new Vector2(0f, 1f);
            stripContent.pivot = new Vector2(0f, 0.5f); stripContent.anchoredPosition = Vector2.zero;
            strip = view.gameObject.AddComponent<ScrollRect>();
            strip.content = stripContent;
            strip.horizontal = true;
            strip.vertical = false;
            strip.movementType = ScrollRect.MovementType.Clamped;
            strip.scrollSensitivity = 30f;
        }

        public void ShowArmory()
        {
            ShowOnly(armory);
            previewDef = Economy.Equipped;
            previewSkin = null;
            armoryTab = 0;
            SetPreview(true);
            RefreshArmory();
        }

        /// <summary>0 guns, 1 upgrades, 2 skins, 3 attachments.</summary>
        public void ArmoryTab(int t) { armoryTab = t; previewSkin = null; previewAtt = null; previewBare = false; RefreshArmory(); }

        /// <summary>Attachments shown on the preview gun: what is fitted, with the one being looked at swapped in.</summary>
        Attachments.Loadout PreviewLoadout(WeaponDef w) =>
            armoryTab != 3 ? Attachments.Of(w) : Attachments.Of(w, previewAtt, previewBare ? attSlot : (AttSlot?)null);

        // ---------------- 3D preview ----------------

        void SetPreview(bool on)
        {
            if (on && previewCam == null)
            {
                previewRT = new RenderTexture(1280, 694, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                previewPivot = new GameObject("ArmoryPreview").transform;
                previewPivot.position = PreviewPos;
                var cg = new GameObject("PreviewCam");
                previewCam = cg.AddComponent<Camera>();
                previewCam.clearFlags = CameraClearFlags.SolidColor;
                previewCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                previewCam.cullingMask = 1 << PreviewLayer;
                previewCam.targetTexture = previewRT;
                previewCam.fieldOfView = 24f;
                previewCam.nearClipPlane = 0.05f;
                previewCam.farClipPlane = 10f;
                previewImg.texture = previewRT;
                foreach (var (pos, inten, col) in new[] {
                    (new Vector3(-1.2f, 1.2f, -1.5f), 2.4f, new Color(1f, 0.95f, 0.9f)),     // key
                    (new Vector3(1.6f, 0.7f, 1.2f), 2.0f, new Color(0.55f, 0.8f, 1f)),       // cool rim
                    (new Vector3(0.2f, -1.1f, -1.2f), 0.7f, Color.white) })                  // fill
                {
                    var l = new GameObject("PreviewLight").AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = 5f;
                    l.intensity = inten;
                    l.color = col;
                    l.cullingMask = 1 << PreviewLayer;
                    l.transform.position = PreviewPos + pos;
                }
                if (ARRig.I != null) ARRig.I.Cam.cullingMask &= ~(1 << PreviewLayer);
            }
            if (previewCam != null) previewCam.enabled = on;
            if (previewPivot != null) previewPivot.gameObject.SetActive(on);
        }

        void LoadPreview(WeaponDef w)
        {
            if (previewModel != null) Destroy(previewModel);
            previewPivot.rotation = Quaternion.identity;
            previewModel = PlayerWeapon.MakeGun(w.id, previewPivot, previewSkin ?? Progression.EquippedFor(w.id), PreviewLoadout(w));
            if (previewModel == null) return;
            PlayerWeapon.SetLayer(previewModel, PreviewLayer);
            var rs = previewModel.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            previewModel.transform.position -= b.center - PreviewPos;
            float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
            previewCam.transform.position = PreviewPos + new Vector3(0f, len * 0.16f, -len * 2.3f);
            previewCam.transform.LookAt(PreviewPos);
            previewPivot.rotation = Quaternion.Euler(0f, 70f, 0f);
            spin = 0f;
        }

        float spin;

        void UpdateArmory(float dt)
        {
            RenderWaiting();
            if (previewPivot == null) return;
            // A slow showroom turn that pauses side-on so the gun reads clearly.
            spin += dt;
            float yaw = 90f + Mathf.Sin(spin * 0.45f) * 38f;
            previewPivot.rotation = Quaternion.Slerp(previewPivot.rotation, Quaternion.Euler(-4f, yaw, 0f), 1f - Mathf.Exp(-3f * dt));
        }

        // ---------------- refresh ----------------

        void RefreshArmory()
        {
            if (previewDef == null) previewDef = Economy.Equipped;
            armoryCoins.text = Economy.Coins.ToString();
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].GetComponentInChildren<Text>().color = i == armoryTab ? Color.white : Dim60;
                tabs[i].transform.Find("Underline").gameObject.SetActive(i == armoryTab);
            }
            var w = previewDef;
            var skin = previewSkin ?? Progression.EquippedFor(w.id);
            var r = armoryTab == 2 ? Rarity(skin) : Rarity(w);
            armoryBg.texture = Grad(new Color(0.015f, 0.025f, 0.06f, 0.97f), Color.Lerp(new Color(0.05f, 0.12f, 0.2f, 0.95f), r.color * 0.45f, 0.55f));
            LoadPreview(w);

            previewName.text = armoryTab == 2 ? skin.name.ToUpper() : w.name;
            previewRarity.color = r.color;
            previewRarityText.text = r.name;
            previewKind.text = armoryTab == 2 ? "SKIN FOR " + w.name : w.kind + "   -   " + AmmoInfo.Name(w.ammo) + " AMMO   -   SKIN: " + skin.name.ToUpper();
            if (armoryTab == 3)
            {
                var a = previewBare ? null : previewAtt ?? Attachments.Fitted(w, attSlot);
                previewKind.text = a != null ? a.name + "   -   " + a.info : Attachments.SlotName(attSlot) + "   -   nothing fitted";
            }

            statPanel.gameObject.SetActive(armoryTab == 0 || armoryTab == 2);
            upgList.gameObject.SetActive(armoryTab == 1);
            attList.gameObject.SetActive(armoryTab == 3);
            if (armoryTab == 1) RefreshUpgrades();
            else if (armoryTab == 3) RefreshAttSlots();
            else RefreshStats(w, r.color);
            RefreshAction();
            RefreshStrip();
        }

        void RefreshStats(WeaponDef w, Color c)
        {
            for (int i = statPanel.childCount - 1; i >= 0; i--) Destroy(statPanel.GetChild(i).gameObject);
            var up = Economy.Upgraded(w);
            float y = 0f;
            StatLine(statPanel, "DAMAGE", Mathf.RoundToInt(up.damage) + (up.pellets > 1 ? " x" + up.pellets : ""), up.damage * up.pellets / 150f, y, 480f, c); y -= 62f;
            StatLine(statPanel, "FIRE RATE", Mathf.RoundToInt(60f / up.interval) + " RPM", 1f / up.interval / 13f, y, 480f, c); y -= 62f;
            StatLine(statPanel, "MAGAZINE", up.mag.ToString(), up.mag / 60f, y, 480f, c); y -= 62f;
            StatLine(statPanel, "RELOAD", up.reload.ToString("0.0") + " S", 1f - up.reload / 6f, y, 480f, c); y -= 62f;
            StatLine(statPanel, "RANGE", Mathf.RoundToInt(up.range) + " M", up.range / 60f, y, 480f, c);
        }

        void SetAction(string label, Color bg, bool enabled, string note, System.Action a)
        {
            actionText.text = label;
            actionBg.color = bg;
            actionText.color = bg.grayscale > 0.5f ? Color.black : Color.white;
            actionBtn.interactable = enabled;
            actionNote.text = note;
            action = a;
        }

        void RefreshAction()
        {
            actionBtn.gameObject.SetActive(true);
            var w = previewDef;
            bool owned = Economy.Owns(w);
            var grey = new Color(1f, 1f, 1f, 0.12f);
            if (armoryTab == 3) { RefreshAttAction(w, owned, grey); return; }
            if (armoryTab == 1)
            {
                if (owned) { SetAction("", grey, false, "", null); actionBtn.gameObject.SetActive(false); return; }
                else if (Economy.Coins >= w.price) SetAction("BUY   " + w.price, Palette.Gold, true, "Buy the gun to upgrade it", () => BuyGun(w));
                else NeedCoins(w.price);
                return;
            }
            if (armoryTab == 2)
            {
                var s = previewSkin ?? Progression.EquippedFor(w.id);
                bool unlocked = Progression.IsUnlocked(s);
                bool on = Progression.EquippedFor(w.id) == s;
                if (on) SetAction("EQUIPPED", grey, false, "This skin is on your " + w.name, null);
                else if (unlocked && owned) SetAction("EQUIP SKIN", Palette.Cyan, true, "", () =>
                {
                    Progression.EquipFor(w.id, s);
                    if (PlayerWeapon.I.Def.id == w.id) PlayerWeapon.I.ApplySkin(s);
                    Sfx.Play("levelup", 0.4f, 1.4f);
                    previewSkin = null;
                    RefreshArmory(); RefreshMenu();
                });
                else if (unlocked) SetAction("GET THE GUN FIRST", grey, false, "Buy the " + w.name + " in GUNS", null);
                else if (s.price > 0)
                {
                    if (Economy.Coins < s.price) { NeedCoins(s.price); return; }
                    SetAction("BUY   " + s.price, Palette.Gold, true, "Or reach level " + s.unlockLevel + " to unlock it free", () =>
                    {
                        if (!Progression.BuySkin(s)) { Sfx.Play("click", 0.6f); return; }
                        Sfx.Play("coin", 0.7f);
                        if (owned) { Progression.EquipFor(w.id, s); if (PlayerWeapon.I.Def.id == w.id) PlayerWeapon.I.ApplySkin(s); }
                        RefreshArmory(); RefreshMenu();
                    });
                }
                else SetAction("LEVEL " + s.unlockLevel, grey, false, "Unlocks at level " + s.unlockLevel + " (you are " + Progression.Level + ")", null);
                return;
            }
            if (Economy.Equipped == w) SetAction("EQUIPPED", grey, false, "Your current gun", null);
            else if (owned) SetAction("EQUIP", Palette.Cyan, true, "", () =>
            {
                Economy.Equip(w);
                PlayerWeapon.I.SetLoadout(w);
                Sfx.Play("levelup", 0.4f, 1.4f);
                RefreshArmory(); RefreshMenu();
            });
            else
            {
                if (Economy.Coins < w.price) NeedCoins(w.price);
                else SetAction("BUY   " + w.price, Palette.Gold, true, "", () => BuyGun(w));
            }
        }

        /// <summary>Not enough coins: the main button opens the coin shop instead of being greyed out.</summary>
        void NeedCoins(int price) =>
            SetAction("GET COINS", Palette.Lime, true, "Costs " + price + "  -  you need " + (price - Economy.Coins) + " more", ShowShop);

        void BuyGun(WeaponDef w)
        {
            if (!Economy.Buy(w)) { Sfx.Play("click", 0.6f); return; }
            Sfx.Play("coin", 0.7f);
            Sfx.Play("levelup", 0.5f);
            Economy.Equip(w);
            PlayerWeapon.I.SetLoadout(w);
            RefreshArmory();
            RefreshMenu();
        }

        // ---------------- card strip ----------------

        const float CardW = 300f, CardH = 200f, CardGap = 18f;

        readonly List<(RawImage img, WeaponDef gun, GunSkin skin, Attachments.Loadout att)> waiting = new List<(RawImage, WeaponDef, GunSkin, Attachments.Loadout)>();

        void RenderWaiting()
        {
            bool fresh = false;
            while (waiting.Count > 0 && !fresh)
            {
                var (img, gun, skin, att) = waiting[0];
                waiting.RemoveAt(0);
                if (img == null) continue;
                fresh = !thumbs.ContainsKey(ThumbKey(gun, skin, att));
                img.texture = GunThumb(gun, skin, att);
                img.enabled = img.texture != null;
            }
        }

        void RefreshStrip()
        {
            for (int i = stripContent.childCount - 1; i >= 0; i--) Destroy(stripContent.GetChild(i).gameObject);
            waiting.Clear();
            int n = 0;
            if (armoryTab == 3)
            {
                var gun = previewDef;
                var skin = Progression.EquippedFor(gun.id);
                var fitted = Attachments.Fitted(gun, attSlot);
                var shown = previewBare ? null : previewAtt ?? fitted;
                if (attSlot != AttSlot.Optic && Attachments.Options(gun, attSlot).Length > 0)
                    StripCard(n++, "NONE", new RarityInfo { name = "", color = new Color(0.6f, 0.62f, 0.68f) }, gun, skin, shown == null, false, fitted == null ? "FITTED" : "", false,
                        () => { previewAtt = null; previewBare = true; Sfx.Play("beep", 0.3f, 1.7f); RefreshArmory(); }, Attachments.Of(gun, null, attSlot));
                foreach (var id in Attachments.Options(gun, attSlot))
                {
                    var a = Attachments.Get(id);
                    bool have = Attachments.Owns(gun, a);
                    string corner = fitted == a ? "FITTED" : have ? "" : a.price.ToString();
                    StripCard(n++, a.name, AttRarity(a), gun, skin, shown == a, !have, corner, !have,
                        () => { previewAtt = a; previewBare = false; Sfx.Play("beep", 0.3f, 1.7f); RefreshArmory(); }, Attachments.Of(gun, a));
                }
            }
            else if (armoryTab == 2)
            {
                var gun = previewDef;
                var cur = previewSkin ?? Progression.EquippedFor(gun.id);
                foreach (var s in Progression.Skins)
                {
                    var sk = s;
                    bool unlocked = Progression.IsUnlocked(s);
                    string corner = Progression.EquippedFor(gun.id) == s ? "EQUIPPED" : unlocked ? "" : s.price > 0 ? s.price.ToString() : "LV " + s.unlockLevel;
                    StripCard(n++, s.name.ToUpper(), Rarity(s), gun, s, s == cur, !unlocked, corner, s.price > 0 && !unlocked,
                        () => { previewSkin = sk; Sfx.Play("beep", 0.3f, 1.7f); RefreshArmory(); });
                }
            }
            else
            {
                foreach (var w in Weapons.All)
                {
                    var wd = w;
                    bool owned = Economy.Owns(w);
                    string corner = Economy.Equipped == w ? "EQUIPPED" : owned ? "" : w.price.ToString();
                    StripCard(n++, w.name, Rarity(w), w, Progression.EquippedFor(w.id), w == previewDef, !owned, corner, !owned,
                        () => { previewDef = wd; previewSkin = null; Sfx.Play("beep", 0.3f, 1.7f); RefreshArmory(); });
                }
            }
            stripContent.sizeDelta = new Vector2(n * (CardW + CardGap), 0f);
        }

        void StripCard(int i, string title, RarityInfo r, WeaponDef gun, GunSkin skin, bool selected, bool locked, string corner, bool cornerIsPrice, System.Action onPick, Attachments.Loadout att = null)
        {
            var c = Card(stripContent, "Card_" + title, r.color, locked ? 0.55f : 1f, true);
            Place(c.rectTransform, new Vector2(0f, 0.5f), new Vector2(i * (CardW + CardGap), 0f), new Vector2(CardW, CardH), new Vector2(0f, 0.5f));
            if (selected)
            {
                var o = c.gameObject.AddComponent<Outline>();
                o.effectColor = Color.white;
                o.effectDistance = new Vector2(4f, -4f);
            }
            var b = c.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => onPick());
            {
                var img = Raw(c.transform, "Thumb", null, locked ? new Color(0.75f, 0.75f, 0.8f, 0.9f) : Color.white);
                Place(img.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(CardW - 20f, (CardW - 20f) / 2f), new Vector2(0.5f, 1f));
                img.enabled = false;
                waiting.Add((img, gun, skin, att ?? Attachments.Of(gun)));   // pictures are rendered one per frame so the screen opens at once
            }
            var band = Img(c.transform, "Band", new Color(0f, 0f, 0f, 0.55f));
            band.rectTransform.anchorMin = new Vector2(0f, 0f); band.rectTransform.anchorMax = new Vector2(1f, 0f);
            band.rectTransform.pivot = new Vector2(0.5f, 0f); band.rectTransform.sizeDelta = new Vector2(0f, 46f);
            band.rectTransform.anchoredPosition = Vector2.zero;
            var t = Txt(band.transform, title, 22, Color.white, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.BoldAndItalic;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 12; t.resizeTextMaxSize = 22;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(t.rectTransform, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(168f, 40f), new Vector2(0f, 0.5f));
            var rt = Txt(band.transform, r.name, 15, r.color, TextAnchor.MiddleRight);
            Place(rt.rectTransform, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(110f, 30f), new Vector2(1f, 0.5f));
            if (locked)
            {
                var lk = Img(c.transform, "Lock", new Color(0f, 0f, 0f, 0.6f));
                Place(lk.rectTransform, new Vector2(0f, 1f), new Vector2(10f, -10f), new Vector2(34f, 34f), new Vector2(0f, 1f));
                var lt = Txt(lk.transform, "L", 22, Dim60);   // a simple lock mark
                Stretch(lt.rectTransform);
                lt.text = "■";
            }
            if (!string.IsNullOrEmpty(corner))
            {
                var col = corner == "EQUIPPED" || corner == "FITTED" ? Palette.Lime : cornerIsPrice ? Palette.Gold : Dim60;
                var ct = Pill(c.transform, (cornerIsPrice ? "● " : "") + corner, new Color(0f, 0f, 0f, 0.6f), col, new Vector2(1f, 1f), new Vector2(-70f, -26f), new Vector2(124f, 34f), 18);
                ct.color = col;
            }
        }

        // ---------------- upgrades ----------------

        void RefreshUpgrades()
        {
            for (int i = upgList.childCount - 1; i >= 0; i--) Destroy(upgList.GetChild(i).gameObject);
            var w = previewDef;
            bool owned = Economy.Owns(w);
            for (int k = 0; k < Economy.Stats.Length; k++)
            {
                var st = Economy.Stats[k];
                int lv = Economy.UpgradeLevel(w, st);
                var row = Card(upgList, "Upg_" + st, Palette.Lime, 0.4f);
                Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -k * 112f), new Vector2(620f, 102f), new Vector2(0.5f, 1f));
                var nm = Txt(row.transform, Economy.StatName(st), 28, Color.white, TextAnchor.MiddleLeft);
                Place(nm.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -26f), new Vector2(380f, 40f), new Vector2(0f, 0.5f));
                var inf = Txt(row.transform, Economy.StatInfo(st), 18, Dim60, TextAnchor.MiddleLeft, FontStyle.Normal);
                Place(inf.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -56f), new Vector2(390f, 28f), new Vector2(0f, 0.5f));
                for (int p = 0; p < Economy.MaxUpgrade; p++)
                {
                    var pip = Img(row.transform, "Pip", p < lv ? Palette.Lime : new Color(1f, 1f, 1f, 0.15f));
                    Place(pip.rectTransform, new Vector2(0f, 1f), new Vector2(24f + p * 70f, -84f), new Vector2(60f, 9f), new Vector2(0f, 0.5f));
                }
                if (lv >= Economy.MaxUpgrade)
                {
                    var tag = Txt(row.transform, "MAXED", 26, Palette.Lime);
                    Place(tag.rectTransform, new Vector2(1f, 0.5f), new Vector2(-100f, 0f), new Vector2(170f, 70f));
                    continue;
                }
                int cost = Economy.UpgradeCost(w, st);
                bool can = owned && Economy.Coins >= cost;
                var sst = st;
                var b = FlatBtn(row.transform, "● " + cost, can ? Palette.Lime : new Color(1f, 1f, 1f, 0.12f), can ? Color.black : Dim60,
                    new Vector2(1f, 0.5f), new Vector2(-100f, 0f), new Vector2(170f, 70f), 26, () =>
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

        // ---------------- attachments ----------------

        static RarityInfo AttRarity(AttDef a)
        {
            if (a.price >= 240) return new RarityInfo { name = "LEGENDARY", color = Palette.Gold };
            if (a.price >= 150) return new RarityInfo { name = "EPIC", color = Palette.Magenta };
            if (a.price >= 80) return new RarityInfo { name = "RARE", color = Palette.Cyan };
            if (a.price > 0) return new RarityInfo { name = "UNCOMMON", color = Palette.Lime };
            return new RarityInfo { name = "STOCK", color = new Color(0.6f, 0.62f, 0.68f) };
        }

        /// <summary>One row per slot (optic, grip, muzzle, laser): what is fitted. Tap a row to shop that slot.</summary>
        void RefreshAttSlots()
        {
            for (int i = attList.childCount - 1; i >= 0; i--) Destroy(attList.GetChild(i).gameObject);
            var w = previewDef;
            for (int k = 0; k < Attachments.Slots.Length; k++)
            {
                var sl = Attachments.Slots[k];
                var opts = Attachments.Options(w, sl);
                bool can = opts.Length > 0 && !(sl == AttSlot.Optic && opts.Length == 1);
                bool sel = sl == attSlot;
                var row = Card(attList, "Slot_" + sl, sel ? Palette.Cyan : new Color(0.6f, 0.62f, 0.68f), sel ? 0.75f : 0.35f);
                Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -k * 98f), new Vector2(560f, 86f), new Vector2(0.5f, 1f));
                var nm = Txt(row.transform, Attachments.SlotName(sl), 20, sel ? Palette.Cyan : Dim60, TextAnchor.MiddleLeft);
                Place(nm.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, 16f), new Vector2(200f, 30f), new Vector2(0f, 0.5f));
                var fitted = Attachments.Fitted(w, sl);
                string val = fitted != null ? fitted.name : can ? "EMPTY" : "-";
                string sub = !can ? (sl == AttSlot.Optic ? "Iron sights only" : sl == AttSlot.Muzzle ? "Cannot take a suppressor" : "Does not fit this gun")
                           : sl == AttSlot.Optic ? "Up to " + Attachments.Get(opts[opts.Length - 1]).name : opts.Length + " to choose from";
                var v = Txt(row.transform, val, 28, can ? Color.white : Dim60, TextAnchor.MiddleLeft);
                v.fontStyle = FontStyle.BoldAndItalic;
                Place(v.rectTransform, new Vector2(0f, 0.5f), new Vector2(22f, -16f), new Vector2(300f, 40f), new Vector2(0f, 0.5f));
                var st = Txt(row.transform, sub, 18, Dim60, TextAnchor.MiddleRight, FontStyle.Normal);
                Place(st.rectTransform, new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(260f, 30f), new Vector2(1f, 0.5f));
                if (!can) continue;
                var b = row.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => { attSlot = sl; previewAtt = null; previewBare = false; Sfx.Play("beep", 0.3f, 1.7f); RefreshArmory(); });
            }
        }

        void RefreshAttAction(WeaponDef w, bool owned, Color grey)
        {
            var fitted = Attachments.Fitted(w, attSlot);
            var a = previewBare ? null : previewAtt ?? fitted;
            if (a == null)
            {
                if (fitted == null) SetAction("NOTHING FITTED", grey, false, "Pick an attachment below", null);
                else SetAction("REMOVE " + fitted.name, Palette.Cyan, owned, owned ? "" : "Buy the " + w.name + " in GUNS first", () => { Attachments.Remove(w, attSlot); AttChanged(w); });
                return;
            }
            if (a == fitted) { SetAction("FITTED", grey, false, a.info, null); return; }
            if (Attachments.Owns(w, a))
            {
                if (!owned) SetAction("GET THE GUN FIRST", grey, false, "Buy the " + w.name + " in GUNS", null);
                else SetAction("FIT " + a.name, Palette.Cyan, true, a.info, () => { Attachments.Fit(w, a); AttChanged(w); });
                return;
            }
            if (Economy.Coins < a.price) { NeedCoins(a.price); return; }
            SetAction("BUY   " + a.price, Palette.Gold, true, "Yours for every gun that takes it", () =>
            {
                if (!Attachments.Buy(a)) { Sfx.Play("click", 0.6f); return; }
                Sfx.Play("coin", 0.7f);
                if (owned) Attachments.Fit(w, a);
                AttChanged(w);
            });
        }

        void AttChanged(WeaponDef w)
        {
            Sfx.Play("levelup", 0.4f, 1.4f);
            previewAtt = null; previewBare = false;
            if (Economy.Equipped.id == w.id || w.id == Weapons.Sidearm) PlayerWeapon.I.SetLoadout(Economy.Equipped);
            RefreshArmory(); RefreshMenu();
        }
    }
}
