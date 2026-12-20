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

        RawImage previewImg;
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
        Text armoryCoins, previewName;
        Button[] tabs;
        RectTransform statPanel, upgList, stripContent, titleTag;
        ScrollRect strip;

        // BuildArmory: see UIArmoryLook.cs

        public void ShowArmory()
        {
            ShowOnly(armory);
            previewDef = Economy.Equipped;
            previewSkin = null;
            armoryTab = 0;
            stripTab = -1;   // the card strip starts from the left when the armory opens
            SetPreview(true);
            RefreshArmory();
        }

        /// <summary>0 guns, 1 upgrades, 2 skins, 3 attachments.</summary>
        /// <summary>Play-test: look at a gun in the armory as if its card was tapped.</summary>
        public void ArmoryPreviewForTest(string id) { previewDef = Weapons.Get(id); previewSkin = null; RefreshArmory(); }

        public float ArmoryStripPosForTest => strip != null ? strip.horizontalNormalizedPosition : -1f;
        public void ArmoryStripScrollForTest(float v) { if (strip != null) strip.horizontalNormalizedPosition = v; }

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
            // side-on (pivot turned 90 degrees): the gun's length is across the picture, its height up the picture
            previewSize = b.size;
            previewPivot.rotation = Quaternion.Euler(0f, 90f, 0f);
            spin = 0f;
            FramePreview();
        }

        Vector3 previewSize;

        /// <summary>Moves the preview camera back until the whole gun fits the visible part of the preview box
        /// (the box is wider than the picture, so only a band of it shows), with a margin for the slow turn.</summary>
        void FramePreview()
        {
            if (previewCam == null || previewSize == Vector3.zero) return;
            var sz = previewImg.rectTransform.sizeDelta;
            float rtAspect = (float)previewRT.width / previewRT.height;
            float tanV = Mathf.Tan(previewCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * rtAspect;
            float tanVis = tanV * Mathf.Clamp01(rtAspect / Mathf.Max(0.1f, sz.x / sz.y));   // the band that shows
            float len = Mathf.Max(previewSize.z, previewSize.x * 0.6f), hgt = previewSize.y, dep = Mathf.Min(previewSize.x, previewSize.z);
            float d = Mathf.Max(len * 0.5f * 1.12f / tanH, hgt * 0.5f * 1.12f / tanVis) + dep * 0.5f;
            previewCam.transform.position = PreviewPos + new Vector3(0f, 0f, -d);
            previewCam.transform.LookAt(PreviewPos);
        }

        float spin;

        void UpdateArmory(float dt)
        {
            RenderWaiting();
            if (previewPivot == null) return;
            // A slow showroom turn that pauses side-on so the gun reads clearly.
            spin += dt;
            float yaw = 90f + Mathf.Sin(spin * 0.45f) * 14f;
            previewPivot.rotation = Quaternion.Slerp(previewPivot.rotation, Quaternion.Euler(-4f, yaw, 0f), 1f - Mathf.Exp(-3f * dt));
        }

        // ---------------- refresh ----------------

        void RefreshArmory()
        {
            if (previewDef == null) previewDef = Economy.Equipped;
            armoryCoins.text = Economy.Coins.ToString();
            DTabState(tabs, armoryTab == 0 ? 0 : armoryTab == 1 ? 1 : armoryTab == 3 ? 2 : 3);
            var w = previewDef;
            var skin = previewSkin ?? Progression.EquippedFor(w.id);
            var r = armoryTab == 2 ? Rarity(skin) : Rarity(w);
            LoadPreview(w);

            previewName.text = armoryTab == 2 ? skin.name : w.name;
            string kind = armoryTab == 2 ? "Skin for " + w.name : Title(w.kind) + ", " + AmmoInfo.Name(w.ammo).ToLowerInvariant() + " ammo, " + skin.name + " skin";
            if (armoryTab == 3)
            {
                var a = previewBare ? null : previewAtt ?? Attachments.Fitted(w, attSlot);
                kind = a != null ? a.info : Attachments.SlotName(attSlot) + ": nothing fitted";
            }
            SetTitleTag(r.name, kind);
            LayoutPreview();

            statPanel.gameObject.SetActive(armoryTab == 0);
            upgList.gameObject.SetActive(armoryTab == 1);
            attList.gameObject.SetActive(armoryTab == 3);
            if (armoryTab == 1) RefreshUpgrades();
            else if (armoryTab == 3) RefreshAttSlots();
            else RefreshStats(w, r.color);
            RefreshAction();
            RefreshStrip();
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
                    StripCard(n++, "None", new RarityInfo { name = "", color = new Color(0.6f, 0.62f, 0.68f) }, gun, skin, shown == null, false, fitted == null ? "FITTED" : "", false,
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
                    if (!Progression.Fits(s, gun.id)) continue;
                    var sk = s;
                    bool unlocked = Progression.IsUnlocked(s);
                    string corner = Progression.EquippedFor(gun.id) == s ? "EQUIPPED" : unlocked ? "" : s.price > 0 ? s.price.ToString() : "LV " + s.unlockLevel;
                    StripCard(n++, s.name, Rarity(s), gun, s, s == cur, !unlocked, corner, s.price > 0 && !unlocked,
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
            stripContent.sizeDelta = new Vector2(StripLeft * 2f + n * (CardW + CardGap) - CardGap, 146f);
        }

        // ---------------- upgrades ----------------

        // ---------------- attachments ----------------

        static RarityInfo AttRarity(AttDef a)
        {
            if (a.price >= 240) return new RarityInfo { name = "LEGENDARY", color = Palette.Gold };
            if (a.price >= 150) return new RarityInfo { name = "EPIC", color = Palette.Magenta };
            if (a.price >= 80) return new RarityInfo { name = "RARE", color = Palette.Cyan };
            if (a.price > 0) return new RarityInfo { name = "UNCOMMON", color = Palette.Lime };
            return new RarityInfo { name = "STOCK", color = new Color(0.6f, 0.62f, 0.68f) };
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
