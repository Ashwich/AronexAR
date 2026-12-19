using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Main menu ("Play" page of the design): Zombie Survival, Multiplayer Laser Tag, and the equipped gun.</summary>
    public partial class UIManager
    {
        RawImage menuGunImg;
        Text menuGunName, menuGunKind;
        RectTransform menuStats, menuTag;
        Button[] menuTabs;

        void BuildMenu()
        {
            menu = MakeScreen("Menu");
            var f = DFrame(menu, DStage);
            DArt(f, "floor_menu", 0, 0, 1280, 591);

            // ---- header ----
            DArt(f, "logo_dark", 48, 23, 242, 42);
            menuTabs = DTabs(f, 334, 18, new[] { "Play", "Armory", "Squad", "Controls" }, i =>
            {
                if (i == 1) ShowArmory();
                else if (i == 2) GameManager.I.OpenMultiplayer();
                else if (i == 3) ShowEditor();
            });
            DTabState(menuTabs, 0);

            DBox(f, 797, 18, 184, 52, DCard);
            var sq = DBox(f, 797, 18, 52, 52, DCyan);
            levelText = DText(sq.transform, "1", 0, 0, 52, 52, 34, DInk, DF.Cond, TextAnchor.MiddleCenter);
            xpText = DText(f, "0 / 100 XP", 861, 26, 116, 20, 16, DInk, DF.SansBold, TextAnchor.MiddleLeft);
            var xpBg = DBox(f, 861, 49, 104, 8, DFloor);
            xpFill = DBox(xpBg.transform, 0, 0, 104, 8, DInk).rectTransform;
            menuCoins = DCoins(f, 1168);
            var gear = DBox(f, 1180, 18, 52, 52, DInk, true, "Btn_Settings");
            DArt(gear.transform, "gear", 12, 12, 28, 28);
            DClick(gear, ShowSettings);

            // ---- Zombie Survival ----
            var zb = DBox(f, 48, 92, 340, 414, DEdge, true, "Mode_Zombie");
            DBox(zb.transform, 10, 10, 320, 404, DLime);
            DArt(zb.transform, "card_zombie", 10, 10, 320, 404);
            DText(zb.transform, "Zombie Survival", 28, 24, 300, 60, 54, DInk, DF.Cond);
            DText(zb.transform, "Hold your room against endless waves of the dead.", 28, 80, 284, 50, 18, DInk, DF.SansBold);
            zombieBest = DText(zb.transform, "", 28, 131, 284, 24, 18, DInk, DF.SansBold);
            var zp = DBox(zb.transform, 10, 352, 320, 62, DInk);
            DText(zp.transform, "Play", 0, 0, 320, 62, 36, Color.white, DF.Cond, TextAnchor.MiddleCenter);
            DClick(zb, () => StartMode(GameMode.ZombieSurvival));

            // ---- Multiplayer Laser Tag ----
            var mp = DArt(f, "card_mp", 412, 92, 336, 458);
            mp.color = mp.texture != null ? Color.white : DPink;
            mp.enabled = true;
            DText(mp.transform, "Multiplayer\nLaser Tag", 50, 172, 250, 100, 54, Color.white, DF.Cond);
            DText(mp.transform, "Host or join friends on the same Wi-Fi or a phone hotspot", 50, 279, 244, 50, 18, Color.white, DF.SansBold);
            var mpb = DBox(mp.transform, 50, 366, 236, 62, Color.white);
            DText(mpb.transform, "Play", 0, 0, 236, 62, 36, DInk, DF.Cond, TextAnchor.MiddleCenter);
            DClick(mp, () => GameManager.I.OpenMultiplayer());

            // ---- equipped gun ----
            menuGunName = DText(f, "", 780, 88, 340, 64, 58, DInk, DF.Cond, TextAnchor.LowerLeft);
            menuGunName.resizeTextForBestFit = true; menuGunName.resizeTextMaxSize = 58; menuGunName.resizeTextMinSize = 30;
            menuGunName.horizontalOverflow = HorizontalWrapMode.Wrap;
            menuTag = DRect(f, "Tag", 1032, 117, 200, 27);
            menuGunKind = DText(f, "", 780, 150, 452, 24, 18, DGrey, DF.SansBold);
            menuGunImg = DArt(f, "none", 780, 176, 452, 112);
            menuGunImg.uvRect = new Rect(0f, 0.2f, 1f, 0.6f);
            DClick(menuGunImg, ShowArmory);
            DBox(f, 780, 291, 452, 7, DEdge);
            DBox(f, 780, 298, 452, 6, Hex("A3B2B7"));
            var panel = DBox(f, 780, 316, 452, 157, DInk);
            menuStats = DRect(panel.transform, "Stats", 20, 18, 412, 50);
            DBtn(panel.transform, "Armory", 20, 77, 200, 60, DGold, DInk, 32, ShowArmory);
            DBtn(panel.transform, "Skins", 232, 77, 200, 60, Hex("374955"), Color.white, 32, () => { ShowArmory(); ArmoryTab(2); });

            hintText = DText(f, "", 0, 552, 1280, 26, 18, DInk, DF.SansBold, TextAnchor.MiddleCenter);

            // RefreshMenu still writes these; they are not shown in this layout.
            droneBest = DText(f, "", 0, 0, 1, 1, 1, Color.clear);
            droneBest.gameObject.SetActive(false);
            armoryEquipped = DText(f, "", 0, 0, 1, 1, 1, Color.clear);
            armoryEquipped.gameObject.SetActive(false);
        }

        /// <summary>Rarity tag whose right edge sits at the container's right.</summary>
        void DTagRight(RectTransform box, string rarity)
        {
            for (int i = box.childCount - 1; i >= 0; i--) Destroy(box.GetChild(i).gameObject);
            var probe = DText(box, Title(rarity), 0, 0, 300, 27, 16, Color.white, DF.SansBold);
            float w = probe.preferredWidth + 18f;
            Destroy(probe.gameObject);
            DTag(box, rarity, box.sizeDelta.x - w, 0);
        }

        void RefreshShowcase()
        {
            if (menuGunName == null) return;
            var w = Economy.Equipped;
            var up = Economy.Upgraded(w);
            var r = Rarity(w);
            menuGunName.text = w.name;
            DTagRight(menuTag, r.name);
            menuGunKind.text = "Equipped " + w.kind.ToLowerInvariant() + " with " + Progression.EquippedFor(w.id).name + " skin";
            for (int i = menuStats.childCount - 1; i >= 0; i--) Destroy(menuStats.GetChild(i).gameObject);
            DStat(menuStats, "Damage", Mathf.RoundToInt(up.damage * up.pellets).ToString(), up.damage * up.pellets / 150f, 0, 0, 118);
            DStat(menuStats, "Fire rate", Mathf.RoundToInt(60f / up.interval) + " rpm", 1f / up.interval / 13f, 134, 0, 142);
            DStat(menuStats, "Magazine", up.mag.ToString(), up.mag / 60f, 292, 0, 120);
            if (menu.activeSelf)
            {
                previewSkin = null;
                SetPreview(true);
                LoadPreview(w);
                menuGunImg.texture = previewRT;
                menuGunImg.enabled = true;
                float vh = Mathf.Clamp01((1280f / 694f) / (452f / 112f));
                menuGunImg.uvRect = new Rect(0f, (1f - vh) / 2f, 1f, vh);
            }
        }
    }
}
