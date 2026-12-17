using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Armory: buy guns with coins, equip guns and skins, with a rotating 3D preview of the gun.</summary>
    public partial class UIManager
    {
        const int PreviewLayer = 29;
        static readonly Vector3 PreviewPos = new Vector3(0f, -500f, 0f);

        RectTransform gunList, skinList, upgList;
        Text armoryCoins, previewName, previewInfo;
        RawImage previewImg;
        Camera previewCam;
        RenderTexture previewRT;
        Transform previewPivot;
        GameObject previewModel;
        WeaponDef previewDef;
        Button tabGuns, tabSkins, tabUpg;
        int armoryTab;   // 0 guns, 1 upgrades, 2 skins
        bool showSkins => armoryTab == 2;

        void BuildArmory()
        {
            armory = MakeScreen("Armory");
            Dim(armory, 0.85f);
            var title = Txt(armory.transform, "ARMORY", 84, Palette.Gold);
            Place(title.rectTransform, new Vector2(0.27f, 1f), new Vector2(0f, -70f), new Vector2(800f, 110f));
            Glow(title, Palette.Orange, 4f);

            var frame = Img(armory.transform, "PreviewFrame", new Color(1f, 1f, 1f, 0.04f));
            Place(frame.rectTransform, new Vector2(0.27f, 0.5f), new Vector2(0f, 40f), new Vector2(880f, 560f));
            Glow(frame, Palette.Gold, 1.5f);
            previewImg = NewRect("Preview", frame.transform).gameObject.AddComponent<RawImage>();
            Stretch(previewImg.rectTransform);
            previewImg.raycastTarget = false;
            previewName = Txt(armory.transform, "", 46, Color.white);
            Place(previewName.rectTransform, new Vector2(0.27f, 0.5f), new Vector2(0f, -280f), new Vector2(880f, 60f));
            previewInfo = Txt(armory.transform, "", 26, new Color(1f, 1f, 1f, 0.75f), TextAnchor.UpperCenter, FontStyle.Normal);
            Place(previewInfo.rectTransform, new Vector2(0.27f, 0.5f), new Vector2(0f, -340f), new Vector2(880f, 90f));

            tabGuns = SmallBtn(armory.transform, "GUNS", Palette.Gold, new Vector2(0.74f, 1f), new Vector2(-365f, -70f), new Vector2(225f, 80f), () => { armoryTab = 0; RefreshArmory(); });
            tabUpg = SmallBtn(armory.transform, "UPGRADES", Palette.Lime, new Vector2(0.74f, 1f), new Vector2(-125f, -70f), new Vector2(225f, 80f), () => { armoryTab = 1; RefreshArmory(); });
            tabSkins = SmallBtn(armory.transform, "SKINS", Palette.Magenta, new Vector2(0.74f, 1f), new Vector2(115f, -70f), new Vector2(225f, 80f), () => { armoryTab = 2; RefreshArmory(); });

            var coinCard = Img(armory.transform, "Coins", Palette.Panel);
            Place(coinCard.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(240f, 70f), new Vector2(1f, 1f));
            var ic = Img(coinCard.transform, "Icon", Palette.Gold);
            ic.sprite = circle;
            Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(38f, 0f), new Vector2(40f, 40f));
            armoryCoins = Txt(coinCard.transform, "0", 36, Palette.Gold, TextAnchor.MiddleRight);
            Place(armoryCoins.rectTransform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(170f, 60f), new Vector2(1f, 0.5f));

            gunList = NewRect("Guns", armory.transform);
            Place(gunList, new Vector2(0.74f, 0.5f), new Vector2(0f, -30f), new Vector2(880f, 820f));
            skinList = NewRect("Skins", armory.transform);
            Place(skinList, new Vector2(0.74f, 0.5f), new Vector2(0f, -30f), new Vector2(880f, 820f));
            upgList = NewRect("Upgrades", armory.transform);
            Place(upgList, new Vector2(0.74f, 0.5f), new Vector2(0f, -30f), new Vector2(880f, 820f));

            SmallBtn(armory.transform, "BACK", Palette.Cyan, new Vector2(0.27f, 0f), new Vector2(0f, 70f), new Vector2(380f, 90f), ShowMenu);
        }

        public void ShowArmory()
        {
            ShowOnly(armory);
            previewDef = Economy.Equipped;
            armoryTab = 0;
            SetPreview(true);
            RefreshArmory();
        }

        /// <summary>0 guns, 1 upgrades, 2 skins.</summary>
        public void ArmoryTab(int t) { armoryTab = t; RefreshArmory(); }

        void SetPreview(bool on)
        {
            if (on && previewCam == null)
            {
                previewRT = new RenderTexture(1024, 650, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                previewPivot = new GameObject("ArmoryPreview").transform;
                previewPivot.position = PreviewPos;
                var cg = new GameObject("PreviewCam");
                previewCam = cg.AddComponent<Camera>();
                previewCam.clearFlags = CameraClearFlags.SolidColor;
                previewCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                previewCam.cullingMask = 1 << PreviewLayer;
                previewCam.targetTexture = previewRT;
                previewCam.fieldOfView = 26f;
                previewCam.nearClipPlane = 0.05f;
                previewCam.farClipPlane = 10f;
                previewImg.texture = previewRT;
                foreach (var (pos, inten, col) in new[] {
                    (new Vector3(-1.2f, 1.2f, -1.5f), 2.2f, new Color(1f, 0.95f, 0.9f)),
                    (new Vector3(1.5f, 0.6f, 1.2f), 1.6f, new Color(0.6f, 0.8f, 1f)),
                    (new Vector3(0f, -1f, -1f), 0.6f, Color.white) })
                {
                    var l = new GameObject("PreviewLight").AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = 5f;
                    l.intensity = inten;
                    l.color = col;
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
            var prefab = Resources.Load<GameObject>("Guns/" + w.id);
            if (prefab == null) return;
            previewModel = Instantiate(prefab, previewPivot, false);
            foreach (var t in previewModel.GetComponentsInChildren<Transform>(true))
                if (t.name == "HandL" || t.name == "HandR") t.gameObject.SetActive(false);
            PlayerWeapon.ApplyMaterials(previewModel, Progression.EquippedFor(w.id));
            PlayerWeapon.SetLayer(previewModel, PreviewLayer);
            var rs = previewModel.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            previewModel.transform.position -= b.center - PreviewPos;
            float len = Mathf.Max(b.size.x, b.size.y, b.size.z);
            previewCam.transform.position = PreviewPos + new Vector3(0f, len * 0.18f, -len * 2.35f);
            previewCam.transform.LookAt(PreviewPos);
            previewPivot.rotation = Quaternion.Euler(0f, -90f, 0f);
        }

        void UpdateArmory(float dt)
        {
            if (previewPivot != null) previewPivot.Rotate(0f, 22f * dt, 0f, Space.World);
        }

        static float Bar(float v) => Mathf.Clamp01(v);

        void RefreshArmory()
        {
            armoryCoins.text = Economy.Coins.ToString();
            gunList.gameObject.SetActive(armoryTab == 0);
            upgList.gameObject.SetActive(armoryTab == 1);
            skinList.gameObject.SetActive(armoryTab == 2);
            tabGuns.GetComponent<Image>().color = armoryTab == 0 ? new Color(0.25f, 0.2f, 0.05f, 0.95f) : Palette.Panel;
            tabUpg.GetComponent<Image>().color = armoryTab == 1 ? new Color(0.12f, 0.25f, 0.05f, 0.95f) : Palette.Panel;
            tabSkins.GetComponent<Image>().color = armoryTab == 2 ? new Color(0.25f, 0.05f, 0.2f, 0.95f) : Palette.Panel;
            if (previewDef == null) previewDef = Economy.Equipped;
            LoadPreview(previewDef);
            var up = Economy.Upgraded(previewDef);
            previewName.text = previewDef.name + "  <size=28><color=#BBBBBB>" + previewDef.kind + "</color></size>";
            previewInfo.text = "Damage " + Mathf.RoundToInt(up.damage) + (up.pellets > 1 ? " x" + up.pellets : "") +
                               "   -   " + Mathf.RoundToInt(60f / up.interval) + " rounds/min   -   Mag " + up.mag +
                               "   -   Reload " + up.reload.ToString("0.0") + "s" +
                               "\nSkin: " + Progression.EquippedFor(previewDef.id).name + (previewDef.scope ? "   -   4x-style scope" : "");
            if (armoryTab == 2) RefreshSkins(); else if (armoryTab == 1) RefreshUpgrades(); else RefreshGuns();
        }

        void RefreshGuns()
        {
            for (int i = gunList.childCount - 1; i >= 0; i--) Destroy(gunList.GetChild(i).gameObject);
            var eq = Economy.Equipped;
            var all = Weapons.All;
            for (int i = 0; i < all.Length; i++)
            {
                var w = all[i];
                bool owned = Economy.Owns(w), isEq = w == eq, sel = w == previewDef;
                var row = Img(gunList, "Row_" + w.id, sel ? new Color(0.1f, 0.12f, 0.2f, 0.95f) : Palette.Panel, true);
                Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -i * 162f), new Vector2(880f, 148f), new Vector2(0.5f, 1f));
                if (isEq) Glow(row, Palette.Lime, 3f); else if (sel) Glow(row, Palette.Cyan, 2f);
                var pick = row.gameObject.AddComponent<Button>();
                var wd = w;
                pick.onClick.AddListener(() => { previewDef = wd; Sfx.Play("beep", 0.3f, 1.6f); RefreshArmory(); });

                var nm = Txt(row.transform, w.name, 36, owned ? Color.white : new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft);
                Place(nm.rectTransform, new Vector2(0f, 1f), new Vector2(28f, -36f), new Vector2(420f, 50f), new Vector2(0f, 0.5f));
                var kd = Txt(row.transform, w.kind, 22, new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, FontStyle.Normal);
                Place(kd.rectTransform, new Vector2(0f, 1f), new Vector2(430f, -36f), new Vector2(140f, 40f), new Vector2(0f, 0.5f));
                StatBar(row.transform, "DMG", Bar(w.damage * w.pellets / 150f), 0);
                StatBar(row.transform, "RATE", Bar(1f / w.interval / 13f), 1);
                StatBar(row.transform, "MAG", Bar(w.mag / 32f), 2);

                var anchor = new Vector2(1f, 0.5f);
                var pos = new Vector2(-130f, 0f);
                var size = new Vector2(220f, 92f);
                if (isEq)
                {
                    var tag = Txt(row.transform, "EQUIPPED", 28, Palette.Lime);
                    Place(tag.rectTransform, anchor, pos, size);
                }
                else if (owned)
                {
                    SmallBtn(row.transform, "EQUIP", Palette.Cyan, anchor, pos, size, () =>
                    {
                        Economy.Equip(wd);
                        PlayerWeapon.I.SetLoadout(wd);
                        previewDef = wd;
                        RefreshArmory();
                        RefreshMenu();
                    });
                }
                else
                {
                    bool afford = Economy.Coins >= w.price;
                    var b = SmallBtn(row.transform, "BUY  " + w.price, afford ? Palette.Gold : new Color(0.5f, 0.5f, 0.5f), anchor, pos, size, () =>
                    {
                        if (!Economy.Buy(wd)) { Sfx.Play("click", 0.6f); return; }
                        Sfx.Play("coin", 0.7f);
                        Sfx.Play("levelup", 0.5f);
                        Economy.Equip(wd);
                        PlayerWeapon.I.SetLoadout(wd);
                        previewDef = wd;
                        RefreshArmory();
                        RefreshMenu();
                    });
                    b.interactable = afford;
                    var coin = Img(b.transform, "Coin", Palette.Gold);
                    coin.sprite = circle;
                    Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(26f, 26f));
                }
            }
        }

        void StatBar(Transform row, string label, float v, int i)
        {
            float y = -78f - i * 0f;
            float x = 28f + i * 190f;
            var l = Txt(row, label, 18, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft);
            Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(x, y - 8f), new Vector2(70f, 26f), new Vector2(0f, 0.5f));
            var bg = Img(row, "Bar", new Color(1f, 1f, 1f, 0.12f));
            Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(x, y - 34f), new Vector2(160f, 10f), new Vector2(0f, 0.5f));
            var f = Img(bg.transform, "Fill", Palette.Cyan);
            SetFill(f.rectTransform, Mathf.Max(0.04f, v));
        }

        void RefreshUpgrades()
        {
            for (int i = upgList.childCount - 1; i >= 0; i--) Destroy(upgList.GetChild(i).gameObject);
            var w = previewDef;
            bool owned = Economy.Owns(w);
            var head = Txt(upgList, owned ? "UPGRADE  " + w.name.ToUpper() : "BUY THE " + w.name.ToUpper() + " FIRST TO UPGRADE IT", 30,
                owned ? Palette.Lime : new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(860f, 50f), new Vector2(0.5f, 1f));
            var hint = Txt(upgList, "Pick a gun in the GUNS tab to upgrade a different one. Upgrades are kept forever.", 20,
                new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -58f), new Vector2(860f, 34f), new Vector2(0.5f, 1f));
            for (int k = 0; k < Economy.Stats.Length; k++)
            {
                var st = Economy.Stats[k];
                int lv = Economy.UpgradeLevel(w, st);
                var row = Img(upgList, "Upg_" + st, Palette.Panel);
                Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f - k * 170f), new Vector2(880f, 155f), new Vector2(0.5f, 1f));
                var nm = Txt(row.transform, Economy.StatName(st), 34, Color.white, TextAnchor.MiddleLeft);
                Place(nm.rectTransform, new Vector2(0f, 1f), new Vector2(28f, -40f), new Vector2(460f, 50f), new Vector2(0f, 0.5f));
                var inf = Txt(row.transform, Economy.StatInfo(st), 22, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, FontStyle.Normal);
                Place(inf.rectTransform, new Vector2(0f, 1f), new Vector2(28f, -82f), new Vector2(520f, 36f), new Vector2(0f, 0.5f));
                for (int p = 0; p < Economy.MaxUpgrade; p++)
                {
                    var pip = Img(row.transform, "Pip", p < lv ? Palette.Lime : new Color(1f, 1f, 1f, 0.15f));
                    Place(pip.rectTransform, new Vector2(0f, 1f), new Vector2(28f + p * 92f, -124f), new Vector2(80f, 14f), new Vector2(0f, 0.5f));
                }
                var anchor = new Vector2(1f, 0.5f);
                var pos = new Vector2(-130f, 0f);
                var size = new Vector2(220f, 92f);
                if (lv >= Economy.MaxUpgrade)
                {
                    var tag = Txt(row.transform, "MAXED", 30, Palette.Lime);
                    Place(tag.rectTransform, anchor, pos, size);
                    continue;
                }
                int cost = Economy.UpgradeCost(w, st);
                bool can = owned && Economy.Coins >= cost;
                var sst = st;
                var b = SmallBtn(row.transform, "      " + cost, can ? Palette.Lime : new Color(0.5f, 0.5f, 0.5f), anchor, pos, size, () =>
                {
                    if (!Economy.BuyUpgrade(w, sst)) { Sfx.Play("click", 0.6f); return; }
                    Sfx.Play("coin", 0.7f);
                    Sfx.Play("levelup", 0.5f, 1.3f);
                    if (Economy.Equipped.id == w.id || w.id == "p9") PlayerWeapon.I.SetLoadout(Economy.Equipped);
                    RefreshArmory();
                });
                b.interactable = can;
                var coin = Img(b.transform, "Coin", Palette.Gold);
                coin.sprite = circle;
                Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(28f, 28f));
            }
        }

        void RefreshSkins()
        {
            for (int i = skinList.childCount - 1; i >= 0; i--) Destroy(skinList.GetChild(i).gameObject);
            var gun = previewDef;
            var equipped = Progression.EquippedFor(gun.id);
            var skins = Progression.Skins;
            var head = Txt(skinList, "SKINS FOR  " + gun.name.ToUpper() + "   <size=20><color=#AAAAAA>(each gun has its own skin)</color></size>", 26, Palette.Magenta, TextAnchor.MiddleLeft);
            Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(860f, 40f), new Vector2(0.5f, 1f));
            for (int i = 0; i < skins.Length; i++)
            {
                var s = skins[i];
                bool unlocked = Progression.IsUnlocked(s);
                bool isEquipped = s == equipped;
                int col = i % 2, line = i / 2;
                var row = Img(skinList, "Row_" + s.id, Palette.Panel);
                Place(row.rectTransform, new Vector2(0.5f, 1f), new Vector2(-222f + col * 444f, -54f - line * 128f), new Vector2(434f, 118f), new Vector2(0.5f, 1f));
                if (isEquipped) Glow(row, Palette.Lime, 3f);
                // Swatch: the real pattern texture.
                var sw = NewRect("Swatch", row.transform).gameObject.AddComponent<RawImage>();
                sw.texture = SkinSwatch(s);
                sw.color = unlocked ? Color.white : new Color(0.4f, 0.4f, 0.4f);
                Place(sw.rectTransform, new Vector2(0f, 0.5f), new Vector2(16f, 8f), new Vector2(78f, 78f), new Vector2(0f, 0.5f));
                var beam = Img(row.transform, "Tracer", unlocked ? s.beam : new Color(0.4f, 0.4f, 0.4f));
                Place(beam.rectTransform, new Vector2(0f, 0.5f), new Vector2(16f, -42f), new Vector2(78f, 6f), new Vector2(0f, 0.5f));
                var nameText = Txt(row.transform, s.name.ToUpper(), 24, unlocked ? Color.white : new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft);
                Place(nameText.rectTransform, new Vector2(0f, 0.5f), new Vector2(108f, 28f), new Vector2(310f, 36f), new Vector2(0f, 0.5f));
                string infoS = unlocked ? (isEquipped ? "On this gun" : "Unlocked") : "Level " + s.unlockLevel + (s.price > 0 ? "  or buy" : "");
                var info = Txt(row.transform, infoS, 18, unlocked ? new Color(0.7f, 1f, 0.7f, 0.85f) : new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, FontStyle.Normal);
                Place(info.rectTransform, new Vector2(0f, 0.5f), new Vector2(108f, -4f), new Vector2(170f, 30f), new Vector2(0f, 0.5f));

                var anchor = new Vector2(1f, 0f);
                var pos = new Vector2(-76f, 32f);
                var bsize = new Vector2(136f, 50f);
                var skin = s;
                if (isEquipped)
                {
                    var tag = Txt(row.transform, "EQUIPPED", 20, Palette.Lime);
                    Place(tag.rectTransform, anchor, pos, bsize);
                }
                else if (unlocked)
                {
                    SmallBtn(row.transform, "EQUIP", Palette.Cyan, anchor, pos, bsize, () =>
                    {
                        Progression.EquipFor(gun.id, skin);
                        if (PlayerWeapon.I.Def.id == gun.id) PlayerWeapon.I.ApplySkin(skin);
                        RefreshArmory();
                        RefreshMenu();
                    });
                }
                else if (s.price > 0)
                {
                    bool afford = Economy.Coins >= s.price;
                    var b = SmallBtn(row.transform, "    " + s.price, afford ? Palette.Gold : new Color(0.5f, 0.5f, 0.5f), anchor, pos, bsize, () =>
                    {
                        if (!Progression.BuySkin(skin)) { Sfx.Play("click", 0.6f); return; }
                        Sfx.Play("coin", 0.7f);
                        Progression.EquipFor(gun.id, skin);
                        if (PlayerWeapon.I.Def.id == gun.id) PlayerWeapon.I.ApplySkin(skin);
                        RefreshArmory();
                        RefreshMenu();
                    });
                    b.interactable = afford;
                    var coin = Img(b.transform, "Coin", Palette.Gold);
                    coin.sprite = circle;
                    Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(20f, 20f));
                }
                else
                {
                    var tag = Txt(row.transform, "LOCKED", 20, new Color(1f, 1f, 1f, 0.4f));
                    Place(tag.rectTransform, anchor, pos, bsize);
                }
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture> swatches = new System.Collections.Generic.Dictionary<string, Texture>();

        static Texture SkinSwatch(GunSkin s)
        {
            if (swatches.TryGetValue(s.id, out var t) && t != null) return t;
            if (s.pattern != SkinPattern.Solid) t = PlayerWeapon.PatternTex(s);
            else
            {
                var tx = new Texture2D(2, 2);
                tx.SetPixels(new[] { s.body, s.accent, s.body * 0.8f, s.body });
                tx.filterMode = FilterMode.Point;
                tx.Apply();
                t = tx;
            }
            swatches[s.id] = t;
            return t;
        }
    }
}
