using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Builds every screen in code, for landscape phones: main menu, armory, floor scan, HUD with PUBG-style
    /// buttons (movable in CONTROLS), game over, and the multiplayer lobby / setup / results.
    /// Split across UIManager*.cs files.
    /// </summary>
    public partial class UIManager : MonoBehaviour
    {
        public static UIManager I { get; private set; }

        Font font;
        RectTransform root;
        GameObject menu, armory, scan, hud, over, lobby, calib, results, editor, controlsRoot;
        Sprite circle, ring, softRect;

        // Menu
        Text levelText, xpText, zombieBest, droneBest, armoryEquipped, hintText, menuCoins;
        RectTransform xpFill;
        // Scan
        RectTransform scanBar;
        Text scanTitle, scanSub;
        // HUD
        Text waveText, enemiesText, scoreText, comboText, ammoText, gunText, hpText, bannerTitle, bannerSub, coinText, nadeText, timerText, feedText;
        RectTransform hpFill, crosshair, hpCard;
        Image hpFillImg;
        RectTransform[] crossLines;
        Image[] hitLines;
        GameObject hitMarker, scopeRoot, deathRoot, waveCard;
        Text deathText;
        RawImage vignette;
        CanvasGroup bannerGroup;
        float crossSpread, hitTimer, vignetteA, bannerT = 99f, comboPop, coinPop, deathUntil;
        int shownScore = -1, shownAmmo = -1, shownEnemies = -1, shownCoins = -1;
        bool shownReloading;
        // Game over
        Text overTitle, overStats, overXP, overUnlock;
        RectTransform overXPFill;
        GameMode lastMode;

        public static readonly Vector2 Ref = new Vector2(1920f, 1080f);

        void Awake()
        {
            I = this;
            // A bundled display font if one is in Resources/Fonts, else Unity's built-in one.
            font = Resources.Load<Font>("Fonts/UI");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            circle = MakeCircleSprite(false);
            ring = MakeCircleSprite(true);
            BuildCanvas();
            BuildHUD();
            BuildControls();
            BuildScan();
            BuildMenu();
            BuildArmory();
            BuildGameOver();
            BuildLobby();
            BuildCalibrate();
            BuildResults();
            BuildEditor();
            BuildSettings();
            BuildPause();
            BuildPermission();
            BuildShop();
            BuildSync();
            Settings.Apply();
            ShowMenu();
            BuildIntro();
        }

        // ================= helpers =================

        RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void SetFill(RectTransform fill, float v)
        {
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }

        Image Img(Transform parent, string name, Color c, bool raycast = false)
        {
            var rt = NewRect(name, parent);
            var i = rt.gameObject.AddComponent<Image>();
            i.color = c;
            i.raycastTarget = raycast;
            return i;
        }

        Text Txt(Transform parent, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
        {
            var rt = NewRect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = a;
            t.fontStyle = style;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static void Glow(Graphic g, Color c, float d = 3f)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(c.r, c.g, c.b, 0.65f);
            o.effectDistance = new Vector2(d, -d);
        }

        Button Btn(Transform parent, string label, string sub, Color accent, Vector2 anchor, Vector2 pos, Vector2 size, System.Action onClick, out Text subText)
        {
            var bg = Img(parent, "Btn_" + label, Palette.Panel, true);
            Place(bg.rectTransform, anchor, pos, size);
            var outline = bg.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);

            var bar = Img(bg.transform, "Accent", accent);
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            bar.rectTransform.sizeDelta = new Vector2(10f, 0f);
            bar.rectTransform.anchoredPosition = Vector2.zero;

            var t = Txt(bg.transform, label, size.y >= 110f ? 40 : 32, Color.white, TextAnchor.MiddleLeft);
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(36f, sub != null ? size.y * 0.36f : 0f);
            t.rectTransform.offsetMax = new Vector2(-16f, sub != null ? -6f : 0f);

            subText = null;
            if (sub != null)
            {
                subText = Txt(bg.transform, sub, 24, new Color(1f, 1f, 1f, 0.65f), TextAnchor.MiddleLeft, FontStyle.Normal);
                Stretch(subText.rectTransform);
                subText.rectTransform.offsetMin = new Vector2(36f, 8f);
                subText.rectTransform.offsetMax = new Vector2(-16f, -size.y * 0.6f);
            }

            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var cb = b.colors;
            cb.pressedColor = new Color(0.7f, 0.9f, 1f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
            b.colors = cb;
            b.onClick.AddListener(() => { Sfx.Play("beep", 0.5f, 1.4f); onClick(); });
            bg.gameObject.AddComponent<UIPressScale>();
            return b;
        }

        Button SmallBtn(Transform parent, string label, Color accent, Vector2 anchor, Vector2 pos, Vector2 size, System.Action onClick)
        {
            var b = Btn(parent, label, null, accent, anchor, pos, size, onClick, out _);
            var t = b.GetComponentInChildren<Text>();
            t.alignment = TextAnchor.MiddleCenter;
            t.fontSize = size.y < 80f ? 24 : 28;
            t.rectTransform.offsetMin = new Vector2(12f, 0f);
            return b;
        }

        static void SetLabel(Button b, string s)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = s;
        }

        GameObject MakeScreen(string name)
        {
            var rt = NewRect(name, root);
            Stretch(rt);
            return rt.gameObject;
        }

        Image Dim(GameObject screen, float a)
        {
            var d = Img(screen.transform, "Dim", new Color(0.02f, 0.03f, 0.07f, a), true);
            Stretch(d.rectTransform);
            return d;
        }

        InputField Field(Transform parent, string placeholder, Vector2 anchor, Vector2 pos, Vector2 size, string value)
        {
            var bg = Img(parent, "Field", new Color(1f, 1f, 1f, 0.1f), true);
            Place(bg.rectTransform, anchor, pos, size);
            Glow(bg, Palette.Cyan, 1.5f);
            var t = Txt(bg.transform, "", 32, Color.white, TextAnchor.MiddleLeft, FontStyle.Normal);
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(20f, 0f);
            t.rectTransform.offsetMax = new Vector2(-20f, 0f);
            var ph = Txt(bg.transform, placeholder, 30, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleLeft, FontStyle.Italic);
            Stretch(ph.rectTransform);
            ph.rectTransform.offsetMin = new Vector2(20f, 0f);
            var f = bg.gameObject.AddComponent<InputField>();
            f.textComponent = t;
            f.placeholder = ph;
            f.targetGraphic = bg;
            f.text = value;
            return f;
        }

        /// <summary>A settings cog: 8 teeth around a ring.</summary>
        static Sprite GearSprite()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                    float tooth = Mathf.Clamp01((Mathf.Cos(ang * 8f) - 0.25f) * 4f);           // 8 square-ish teeth
                    float outerR = Mathf.Lerp(44f, 60f, tooth);
                    float a = Mathf.Clamp01(outerR - d) * Mathf.Clamp01(d - 19f);             // ring with a hole
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply(true);
            t.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite MakeCircleSprite(bool hollow)
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    float outer = Mathf.Clamp01(n / 2f - d);
                    float a = hollow ? outer * Mathf.Clamp01(d - (n / 2f - 7f)) : outer;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        // ================= build =================

        void BuildCanvas()
        {
            var cgo = new GameObject("UI");
            var canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var sc = cgo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = Ref;
            sc.matchWidthOrHeight = 0.65f;
            cgo.AddComponent<GraphicRaycaster>();
            root = (RectTransform)cgo.transform;

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                var module = es.AddComponent<InputSystemUIInputModule>();
                module.AssignDefaultActions();
            }
        }

        // Menu showcase (the equipped gun, rendered live)
        RawImage menuGunImg;
        Text menuGunName, menuGunKind;
        Image menuRarity;
        Text menuRarityText;
        RectTransform menuStats;

        void BuildMenu()
        {
            menu = MakeScreen("Menu");
            // Backdrop: deep navy to teal, a faint tech sheen, the AR camera barely showing through.
            var bgr = Raw(menu.transform, "Backdrop", Grad(new Color(0.015f, 0.025f, 0.06f, 0.95f), new Color(0.03f, 0.17f, 0.24f, 0.9f)), Color.white, true);
            Stretch(bgr.rectTransform);
            var sheen = Raw(menu.transform, "Sheen", Stripes(), new Color(1f, 1f, 1f, 0.025f));
            Stretch(sheen.rectTransform);
            sheen.uvRect = new Rect(0f, 0f, 30f, 17f);
            var floorGlow = Raw(menu.transform, "Glow", Fade(new Color(0f, 0.9f, 1f, 0.16f), false), Color.white);
            Place(floorGlow.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(4000f, 320f), new Vector2(0.5f, 0f));

            // ---- top bar ----
            var top = Raw(menu.transform, "TopBar", Fade(new Color(0f, 0f, 0f, 0.55f), true), Color.white);
            top.rectTransform.anchorMin = new Vector2(0f, 1f); top.rectTransform.anchorMax = new Vector2(1f, 1f);
            top.rectTransform.pivot = new Vector2(0.5f, 1f); top.rectTransform.sizeDelta = new Vector2(0f, 130f);
            var logoTex = Resources.Load<Texture2D>("UI/logo");
            if (logoTex != null)
            {
                var logo = Raw(menu.transform, "Logo", logoTex, Color.white);
                Place(logo.rectTransform, new Vector2(0f, 1f), new Vector2(60f, -18f), new Vector2(96f, 96f), new Vector2(0f, 1f));
            }
            var title = Txt(menu.transform, "ARONEX", 64, Color.white, TextAnchor.MiddleLeft);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(logoTex != null ? 170f : 60f, -66f), new Vector2(330f, 80f), new Vector2(0f, 0.5f));
            title.fontStyle = FontStyle.BoldAndItalic;
            Glow(title, Palette.Cyan, 2f);
            Pill(menu.transform, "AR", Palette.Magenta, Color.white, new Vector2(0f, 1f), new Vector2((logoTex != null ? 170f : 60f) + 300f, -66f), new Vector2(64f, 40f), 26);

            float nx = 600f;
            foreach (var (label, act, on) in new (string, System.Action, bool)[] {
                ("PLAY", (System.Action)(() => { }), true),
                ("ARMORY", (System.Action)ShowArmory, false),
                ("SQUAD", (System.Action)(() => GameManager.I.OpenMultiplayer()), false),
                ("CONTROLS", (System.Action)ShowEditor, false) })
            {
                var tab = FlatBtn(menu.transform, label, new Color(0f, 0f, 0f, 0f), on ? Color.white : Dim60, new Vector2(0f, 1f), new Vector2(nx, -66f), new Vector2(165f, 70f), 26, act);
                if (on)
                {
                    var u = Img(tab.transform, "Underline", Palette.Cyan);
                    Place(u.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(120f, 5f));
                }
                nx += 170f;
            }

            // Level badge, coins, settings (right side of the top bar)
            menuCoins = CoinPill(menu.transform, new Vector2(1f, 1f), new Vector2(-150f, -66f));
            var gear = FlatBtn(menu.transform, "", new Color(1f, 1f, 1f, 0.08f), Color.white, new Vector2(1f, 1f), new Vector2(-62f, -66f), new Vector2(80f, 64f), 18, ShowSettings);
            gear.name = "Btn_Settings";
            var gi = Img(gear.transform, "Gear", Color.white);
            gi.sprite = GearSprite(); gi.raycastTarget = false;
            Place(gi.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            var lvl = Img(menu.transform, "LevelBadge", new Color(0f, 0f, 0f, 0.45f));
            Place(lvl.rectTransform, new Vector2(1f, 1f), new Vector2(-385f, -66f), new Vector2(300f, 64f), new Vector2(1f, 0.5f));
            Glow(lvl, Palette.Cyan, 1.5f);
            var ringImg = Img(lvl.transform, "Ring", Palette.Cyan);
            ringImg.sprite = ring;
            Place(ringImg.rectTransform, new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(52f, 52f));
            levelText = Txt(ringImg.transform, "1", 26, Color.white);
            Stretch(levelText.rectTransform);
            xpText = Txt(lvl.transform, "0 / 100 XP", 20, Dim60, TextAnchor.UpperLeft, FontStyle.Normal);
            Place(xpText.rectTransform, new Vector2(0f, 1f), new Vector2(72f, -8f), new Vector2(220f, 26f), new Vector2(0f, 1f));
            var xpBg = Img(lvl.transform, "XPBg", new Color(1f, 1f, 1f, 0.12f));
            Place(xpBg.rectTransform, new Vector2(0f, 0f), new Vector2(72f, 14f), new Vector2(210f, 10f), new Vector2(0f, 0f));
            xpFill = Img(xpBg.transform, "XPFill", Palette.Cyan).rectTransform;
            SetFill(xpFill, 0f);

            // ---- missions (left) ----
            var head = Txt(menu.transform, "CHOOSE YOUR MISSION", 26, Dim60, TextAnchor.MiddleLeft);
            Place(head.rectTransform, new Vector2(0f, 0.5f), new Vector2(60f, 330f), new Vector2(700f, 40f), new Vector2(0f, 0.5f));
            zombieBest = ModeCard("ZOMBIE\nSURVIVAL", "Hold your room against endless waves of the dead.", Palette.Lime, new Vector2(60f, 20f),
                () => StartMode(GameMode.ZombieSurvival));
            droneBest = ModeCard("DRONE\nASSAULT", "10 waves of attack drones. Use cover: walls stop their shots.", Palette.Cyan, new Vector2(680f, 20f),
                () => StartMode(GameMode.DroneAssault));

            var mp = Card(menu.transform, "Multiplayer", Palette.Magenta, 0.8f, true);
            Place(mp.rectTransform, new Vector2(0f, 0.5f), new Vector2(60f, -340f), new Vector2(1220f, 140f), new Vector2(0f, 0.5f));
            var mpb = mp.gameObject.AddComponent<Button>();
            mpb.onClick.AddListener(() => { Sfx.Play("beep", 0.5f, 1.4f); GameManager.I.OpenMultiplayer(); });
            mp.gameObject.AddComponent<UIPressScale>();
            var mpt = Txt(mp.transform, "MULTIPLAYER  LASER TAG", 42, Color.white, TextAnchor.MiddleLeft);
            mpt.fontStyle = FontStyle.BoldAndItalic;
            Place(mpt.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 18f), new Vector2(800f, 56f), new Vector2(0f, 0.5f));
            var mps = Txt(mp.transform, "Host or join friends on the same Wi-Fi or a phone hotspot", 22, Dim60, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(mps.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, -28f), new Vector2(800f, 34f), new Vector2(0f, 0.5f));
            Pill(mp.transform, "PLAY  >", Palette.Magenta, Color.white, new Vector2(1f, 0.5f), new Vector2(-130f, 0f), new Vector2(200f, 70f), 28);

            // ---- equipped gun showcase (right) ----
            var show = Card(menu.transform, "Showcase", Palette.Gold, 0.5f);
            Place(show.rectTransform, new Vector2(1f, 0.5f), new Vector2(-60f, -40f), new Vector2(560f, 780f), new Vector2(1f, 0.5f));
            var eqLabel = Txt(show.transform, "EQUIPPED", 22, Dim60, TextAnchor.MiddleLeft);
            Place(eqLabel.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -36f), new Vector2(300f, 30f), new Vector2(0f, 0.5f));
            menuRarity = Img(show.transform, "Rarity", Palette.Gold);
            Place(menuRarity.rectTransform, new Vector2(1f, 1f), new Vector2(-34f, -36f), new Vector2(170f, 36f), new Vector2(1f, 0.5f));
            menuRarityText = Txt(menuRarity.transform, "COMMON", 18, Color.black);
            Stretch(menuRarityText.rectTransform);
            menuGunImg = Raw(show.transform, "Gun", null, Color.white);
            Place(menuGunImg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(540f, 343f), new Vector2(0.5f, 1f));
            menuGunName = Txt(show.transform, "", 46, Color.white, TextAnchor.MiddleLeft);
            menuGunName.fontStyle = FontStyle.BoldAndItalic;
            Place(menuGunName.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -440f), new Vector2(500f, 60f), new Vector2(0f, 0.5f));
            menuGunKind = Txt(show.transform, "", 22, Dim60, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(menuGunKind.rectTransform, new Vector2(0f, 1f), new Vector2(34f, -482f), new Vector2(500f, 30f), new Vector2(0f, 0.5f));
            menuStats = NewRect("Stats", show.transform);
            Place(menuStats, new Vector2(0f, 1f), new Vector2(34f, -510f), new Vector2(492f, 170f), new Vector2(0f, 1f));
            armoryEquipped = Txt(show.transform, "", 1, Color.clear);   // kept for RefreshMenu
            armoryEquipped.gameObject.SetActive(false);
            FlatBtn(show.transform, "ARMORY", Palette.Gold, Color.black, new Vector2(0f, 0f), new Vector2(150f, 56f), new Vector2(232f, 72f), 28, ShowArmory);
            FlatBtn(show.transform, "SKINS", new Color(1f, 1f, 1f, 0.12f), Color.white, new Vector2(1f, 0f), new Vector2(-150f, 56f), new Vector2(232f, 72f), 28,
                () => { ShowArmory(); ArmoryTab(2); });

            hintText = Txt(menu.transform, "", 22, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(hintText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(1800f, 50f));
        }

        /// <summary>A big mission card: title, description, best result and a PLAY strip. Returns the "best" text.</summary>
        Text ModeCard(string title, string desc, Color accent, Vector2 pos, System.Action onPlay)
        {
            var c = Card(menu.transform, "Mode_" + title, accent, 1f, true);
            Place(c.rectTransform, new Vector2(0f, 0.5f), pos, new Vector2(600f, 470f), new Vector2(0f, 0.5f));
            var b = c.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => { Sfx.Play("beep", 0.5f, 1.4f); onPlay(); });
            c.gameObject.AddComponent<UIPressScale>();
            // Big faint chevrons as card art.
            var art = Txt(c.transform, ">>>", 260, new Color(accent.r, accent.g, accent.b, 0.08f), TextAnchor.MiddleRight);
            art.fontStyle = FontStyle.BoldAndItalic;
            Place(art.rectTransform, new Vector2(1f, 1f), new Vector2(10f, -150f), new Vector2(600f, 300f), new Vector2(1f, 0.5f));
            var t = Txt(c.transform, title, 64, Color.white, TextAnchor.UpperLeft);
            t.fontStyle = FontStyle.BoldAndItalic;
            t.lineSpacing = 0.85f;
            Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -40f), new Vector2(540f, 150f), new Vector2(0f, 1f));
            var d = Txt(c.transform, desc, 24, Dim60, TextAnchor.UpperLeft, FontStyle.Normal);
            Place(d.rectTransform, new Vector2(0f, 1f), new Vector2(36f, -200f), new Vector2(520f, 80f), new Vector2(0f, 1f));
            var best = Txt(c.transform, "", 26, Palette.Gold, TextAnchor.MiddleLeft);
            Place(best.rectTransform, new Vector2(0f, 0f), new Vector2(36f, 140f), new Vector2(520f, 40f), new Vector2(0f, 0.5f));
            var strip = Img(c.transform, "Play", accent);
            strip.rectTransform.anchorMin = new Vector2(0f, 0f); strip.rectTransform.anchorMax = new Vector2(1f, 0f);
            strip.rectTransform.pivot = new Vector2(0.5f, 0f); strip.rectTransform.sizeDelta = new Vector2(0f, 92f);
            strip.rectTransform.anchoredPosition = Vector2.zero;
            var pt = Txt(strip.transform, "PLAY  >", 40, new Color(0.02f, 0.04f, 0.08f));
            pt.fontStyle = FontStyle.BoldAndItalic;
            Stretch(pt.rectTransform);
            return best;
        }

        void BuildScan()
        {
            scan = MakeScreen("Scan");
            var card = Img(scan.transform, "Card", Palette.Panel);
            Place(card.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1100f, 250f));
            scanTitle = Txt(card.transform, "SCAN THE FLOOR", 60, Palette.Cyan);
            Place(scanTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(1060f, 84f));
            Glow(scanTitle, Palette.Magenta, 3f);
            scanSub = Txt(card.transform, "Point your phone at the floor and move it slowly  -  the game starts in a moment", 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(scanSub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -145f), new Vector2(1040f, 80f));
            var track = Img(card.transform, "Track", new Color(1f, 1f, 1f, 0.12f));
            Place(track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(900f, 10f), new Vector2(0.5f, 0f));
            scanBar = Img(track.transform, "Bar", Palette.Cyan).rectTransform;
            Place(scanBar, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(160f, 10f));
            Glow(scanBar.GetComponent<Image>(), Palette.Cyan, 3f);

            SmallBtn(scan.transform, "CANCEL", new Color(0.7f, 0.7f, 0.75f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(360f, 110f),
                () => GameManager.I.Quit());
        }

        void BuildHUD()
        {
            hud = MakeScreen("HUD");

            vignette = NewRect("Vignette", hud.transform).gameObject.AddComponent<RawImage>();
            Stretch(vignette.rectTransform);
            vignette.texture = VignetteTexture();
            vignette.color = new Color(1f, 0.1f, 0.1f, 0f);
            vignette.raycastTarget = false;

            BuildScope();
            BuildRadar();
            BuildPeopleHud();

            crosshair = NewRect("Crosshair", hud.transform);
            Place(crosshair, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
            crossLines = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                var l = Img(crosshair, "Line" + i, Color.white);
                l.rectTransform.sizeDelta = i < 2 ? new Vector2(5f, 22f) : new Vector2(22f, 5f);
                Glow(l, new Color(0f, 0f, 0f), 1.5f);
                crossLines[i] = l.rectTransform;
            }
            foreach (var l in crossLines) l.gameObject.SetActive(false);   // just a dot, no cross
            var cdot = Img(crosshair, "Dot", new Color(1f, 0.15f, 0.1f, 0.95f));
            cdot.sprite = circle;
            cdot.rectTransform.sizeDelta = new Vector2(10f, 10f);
            Glow(cdot, new Color(0f, 0f, 0f, 0.6f), 1.5f);

            hitMarker = NewRect("HitMarker", hud.transform).gameObject;
            Place((RectTransform)hitMarker.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100f, 100f));
            hitLines = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var l = Img(hitMarker.transform, "Hit" + i, Color.white);
                float ang = 45f + 90f * i;
                var dir = Quaternion.Euler(0f, 0f, ang) * Vector3.up;
                l.rectTransform.sizeDelta = new Vector2(5f, 22f);
                l.rectTransform.anchoredPosition = new Vector2(dir.x, dir.y) * 30f;
                l.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang);
                hitLines[i] = l;
            }
            hitMarker.SetActive(false);

            // Top-left: pause/quit + wave card
            var pauseBtn = FlatBtn(hud.transform, "II", new Color(0f, 0f, 0f, 0.45f), Color.white, new Vector2(0f, 1f), new Vector2(80f, -60f), new Vector2(96f, 80f), 34, OpenPause);
            Glow(pauseBtn.GetComponent<Image>(), Color.white, 1.5f);
            waveCard = Img(hud.transform, "WaveCard", Palette.Panel).gameObject;
            Place((RectTransform)waveCard.transform, new Vector2(0f, 1f), new Vector2(190f, -22f), new Vector2(330f, 120f), new Vector2(0f, 1f));
            waveText = Txt(waveCard.transform, "WAVE 1", 44, Color.white, TextAnchor.UpperLeft);
            Place(waveText.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -10f), new Vector2(300f, 56f), new Vector2(0f, 1f));
            enemiesText = Txt(waveCard.transform, "ENEMIES 0", 26, Palette.Lime, TextAnchor.UpperLeft);
            Place(enemiesText.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -70f), new Vector2(300f, 40f), new Vector2(0f, 1f));

            // Top-centre: score / match timer
            scoreText = Txt(hud.transform, "0", 54, Color.white, TextAnchor.UpperCenter);
            Place(scoreText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(700f, 70f), new Vector2(0.5f, 1f));
            Glow(scoreText, new Color(0f, 0f, 0f), 2f);
            timerText = Txt(hud.transform, "", 30, Palette.Gold, TextAnchor.UpperCenter);
            Place(timerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -86f), new Vector2(800f, 44f), new Vector2(0.5f, 1f));
            comboText = Txt(hud.transform, "", 36, Palette.Gold, TextAnchor.UpperCenter);
            Place(comboText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -132f), new Vector2(800f, 56f), new Vector2(0.5f, 1f));
            Glow(comboText, Palette.Orange, 2f);

            // Top-right: coins + kill feed
            var coinCard = Img(hud.transform, "Coins", Palette.Panel);
            Place(coinCard.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -22f), new Vector2(220f, 70f), new Vector2(1f, 1f));
            var cIcon = Img(coinCard.transform, "Icon", Palette.Gold);
            cIcon.sprite = circle;
            Place(cIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(38f, 0f), new Vector2(40f, 40f));
            coinText = Txt(coinCard.transform, "0", 36, Palette.Gold, TextAnchor.MiddleRight);
            Place(coinText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(150f, 60f), new Vector2(1f, 0.5f));
            feedText = Txt(hud.transform, "", 26, Color.white, TextAnchor.UpperRight, FontStyle.Normal);
            Place(feedText.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -110f), new Vector2(640f, 260f), new Vector2(1f, 1f));
            Glow(feedText, Color.black, 1.5f);

            // Bottom-centre: gun + ammo above the health bar
            gunText = Txt(hud.transform, "", 26, new Color(1f, 1f, 1f, 0.75f), TextAnchor.LowerCenter);
            Place(gunText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(600f, 36f), new Vector2(0.5f, 0f));
            ammoText = Txt(hud.transform, "15 / 15", 54, Color.white, TextAnchor.LowerCenter);
            Place(ammoText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 84f), new Vector2(600f, 70f), new Vector2(0.5f, 0f));
            Glow(ammoText, Color.black, 2f);
            hpCard = Img(hud.transform, "HPCard", Palette.Panel).rectTransform;
            Place(hpCard, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(560f, 54f), new Vector2(0.5f, 0f));
            var hpBg = Img(hpCard, "HPBg", new Color(1f, 1f, 1f, 0.12f));
            Place(hpBg.rectTransform, new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(430f, 24f), new Vector2(0f, 0.5f));
            hpFillImg = Img(hpBg.transform, "HPFill", Palette.Lime);
            hpFill = hpFillImg.rectTransform;
            SetFill(hpFill, 1f);
            hpText = Txt(hpCard, "100", 32, Color.white, TextAnchor.MiddleRight);
            Place(hpText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(100f, 44f), new Vector2(1f, 0.5f));
            StyleHealthBar();

            // Centre banner
            var bannerRoot = NewRect("Banner", hud.transform);
            Place(bannerRoot, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(1400f, 200f));
            bannerGroup = bannerRoot.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            bannerGroup.interactable = false;
            bannerTitle = Txt(bannerRoot, "", 92, Color.white);
            Place(bannerTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(1400f, 120f));
            Glow(bannerTitle, Palette.Cyan, 4f);
            bannerSub = Txt(bannerRoot, "", 34, Palette.Gold);
            Place(bannerSub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1400f, 56f));

            // Multiplayer death overlay
            deathRoot = NewRect("Death", hud.transform).gameObject;
            Stretch((RectTransform)deathRoot.transform);
            var dbg = Img(deathRoot.transform, "Bg", new Color(0.35f, 0f, 0.02f, 0.55f));
            Stretch(dbg.rectTransform);
            deathText = Txt(deathRoot.transform, "", 64, Color.white);
            Place(deathText.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600f, 300f));
            Glow(deathText, Palette.Red, 3f);
            deathRoot.SetActive(false);
        }

        void BuildScope()
        {
            scopeRoot = NewRect("Scope", hud.transform).gameObject;
            Stretch((RectTransform)scopeRoot.transform);
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(128f, 128f)) / 128f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 0.97f, d));
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.9f) * 60f) * 0.4f;
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Max(a, rim)));
                }
            tex.Apply();
            var mid = NewRect("Lens", scopeRoot.transform).gameObject.AddComponent<RawImage>();
            mid.texture = tex;
            mid.raycastTarget = false;
            mid.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            mid.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            mid.rectTransform.sizeDelta = new Vector2(1080f, 0f);
            mid.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            // Black side panels hang off the lens edges, so it works on any screen shape.
            var left = Img(mid.transform, "L", Color.black);
            left.rectTransform.anchorMin = new Vector2(0f, 0f); left.rectTransform.anchorMax = new Vector2(0f, 1f);
            left.rectTransform.pivot = new Vector2(1f, 0.5f);
            left.rectTransform.sizeDelta = new Vector2(3000f, 0f);
            left.rectTransform.anchoredPosition = new Vector2(1f, 0f);
            var right = Img(mid.transform, "R", Color.black);
            right.rectTransform.anchorMin = new Vector2(1f, 0f); right.rectTransform.anchorMax = new Vector2(1f, 1f);
            right.rectTransform.pivot = new Vector2(0f, 0.5f);
            right.rectTransform.sizeDelta = new Vector2(3000f, 0f);
            right.rectTransform.anchoredPosition = new Vector2(-1f, 0f);
            // Reticles: 2x thin cross with a dot; 4x a lit chevron (like a combat scope); 6x/8x fine cross with range marks.
            var ink = new Color(0f, 0f, 0f, 0.9f);
            reticles = new GameObject[3];
            for (int k = 0; k < 3; k++)
            {
                var g = NewRect("Reticle" + k, scopeRoot.transform).gameObject;
                Stretch((RectTransform)g.transform);
                reticles[k] = g;
            }
            {   // 2x
                var t = reticles[0].transform;
                foreach (var (pos, size) in new[] { (new Vector2(-300f, 0f), new Vector2(520f, 3f)), (new Vector2(300f, 0f), new Vector2(520f, 3f)),
                                                     (new Vector2(0f, -300f), new Vector2(3f, 520f)), (new Vector2(0f, 300f), new Vector2(3f, 520f)) })
                    Place(Img(t, "Line", ink).rectTransform, new Vector2(0.5f, 0.5f), pos, size);
                var dot = Img(t, "Dot", Palette.Red); dot.sprite = circle;
                Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 9f));
            }
            {   // 4x chevron
                var t = reticles[1].transform;
                for (int s = -1; s <= 1; s += 2)
                {
                    var c = Img(t, "Chevron", new Color(1f, 0.25f, 0.15f));
                    Place(c.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(s * 11f, -14f), new Vector2(4f, 36f));
                    c.rectTransform.localRotation = Quaternion.Euler(0f, 0f, s * 35f);
                }
                Place(Img(t, "Post", ink).rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -280f), new Vector2(4f, 500f));
                Place(Img(t, "H", ink).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 2f));
                Place(Img(t, "Gap", new Color(0f, 0f, 0f, 0f)).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80f, 4f));
            }
            {   // 6x / 8x
                var t = reticles[2].transform;
                Place(Img(t, "H", ink).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 2f));
                Place(Img(t, "V", ink).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 1000f));
                for (int i = 1; i <= 4; i++)
                    foreach (var dir in new[] { Vector2.left, Vector2.right, Vector2.down })
                    {
                        var m = Img(t, "Mark", ink);
                        Place(m.rectTransform, new Vector2(0.5f, 0.5f), dir * (i * 55f), dir.x != 0f ? new Vector2(2f, i % 2 == 0 ? 22f : 12f) : new Vector2(i % 2 == 0 ? 22f : 12f, 2f));
                    }
                var dot = Img(t, "Dot", Palette.Red); dot.sprite = circle;
                Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6f, 6f));
            }
            scopeRoot.SetActive(false);
        }

        GameObject[] reticles;
        GameObject sightDot, sightRing;

        /// <summary>Aiming through a red dot or holo sight: its glowing reticle, drawn crisp at the screen centre.</summary>
        public void SetSightDot(AttDef optic)
        {
            if (crosshair == null) return;
            bool on = optic != null && (optic.id == "rd" || optic.id == "holo");
            if (on && sightDot == null)
            {
                var parent = crosshair.transform.parent;
                var d = Img(parent, "SightDot", new Color(1f, 0.12f, 0.08f, 0.95f)); d.sprite = circle; d.raycastTarget = false;
                Place(d.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11f, 11f));
                sightDot = d.gameObject;
                var r = Img(parent, "SightRing", new Color(1f, 0.15f, 0.1f, 0.85f)); r.sprite = ring; r.raycastTarget = false;
                Place(r.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84f, 84f));
                sightRing = r.gameObject;
            }
            if (sightDot == null) return;
            if (sightDot.activeSelf != on) sightDot.SetActive(on);
            bool ringOn = on && optic.id == "holo";
            if (sightRing.activeSelf != ringOn) sightRing.SetActive(ringOn);
            bool cross = !on && (scopeRoot == null || !scopeRoot.activeSelf);
            if (crosshair.gameObject.activeSelf != cross) crosshair.gameObject.SetActive(cross);
        }

        void BuildGameOver()
        {
            over = MakeScreen("GameOver");
            Dim(over, 0.78f);
            overTitle = Txt(over.transform, "", 100, Palette.Red);
            Place(overTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(1600f, 140f));
            Glow(overTitle, Palette.Magenta, 4f);

            var card = Img(over.transform, "Stats", Palette.Panel);
            Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-420f, 40f), new Vector2(760f, 420f));
            overStats = Txt(card.transform, "", 40, Color.white, TextAnchor.MiddleCenter);
            overStats.lineSpacing = 1.3f;
            Stretch(overStats.rectTransform);

            var xpCard = Img(over.transform, "XPCard", Palette.Panel);
            Place(xpCard.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(420f, 150f), new Vector2(760f, 200f));
            overXP = Txt(xpCard.transform, "", 40, Palette.Cyan);
            Place(overXP.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(720f, 100f));
            var bg = Img(xpCard.transform, "XPBg", new Color(1f, 1f, 1f, 0.12f));
            Place(bg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(680f, 22f), new Vector2(0.5f, 0f));
            overXPFill = Img(bg.transform, "Fill", Palette.Cyan).rectTransform;
            SetFill(overXPFill, 0f);
            overUnlock = Txt(over.transform, "", 36, Palette.Gold);
            Place(overUnlock.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(420f, -40f), new Vector2(760f, 160f));
            Glow(overUnlock, Palette.Orange, 2f);

            var size = new Vector2(560f, 120f);
            Btn(over.transform, "PLAY AGAIN", null, Palette.Lime, new Vector2(0.5f, 0f), new Vector2(-300f, 110f), size, () => StartMode(lastMode), out _);
            Btn(over.transform, "MAIN MENU", null, Palette.Cyan, new Vector2(0.5f, 0f), new Vector2(300f, 110f), size, () => GameManager.I.GoToMenu(), out _);
        }

        static Texture2D VignetteTexture()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, d));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }

        // ================= screens =================

        void ShowOnly(GameObject screen)
        {
            foreach (var s in new[] { menu, armory, scan, hud, over, lobby, calib, results, editor, settingsScreen })
                if (s != null) s.SetActive(s == screen);
            controlsRoot.SetActive(screen == hud || screen == editor);
            SetControlsEditMode(screen == editor);
            if (screen != armory && screen != menu) SetPreview(false);
            if (pauseRoot != null && screen != hud) ClosePause();
            if (screen != hud) SetScope(false);
        }

        void StartMode(GameMode mode)
        {
            lastMode = mode;
            GameManager.I.StartGame(mode);
        }

        public void ShowMenu()
        {
            ShowOnly(menu);
            RefreshMenu();
        }

        public void ShowScanning()
        {
            ShowOnly(scan);
            scanTitle.text = "SCAN THE FLOOR";
            scanSub.text = "Point your phone at the floor and move it slowly  -  the game starts in a moment";
        }

        public void ShowHUD()
        {
            ShowOnly(hud);
            shownScore = shownAmmo = shownEnemies = shownCoins = -1;
            comboText.text = "";
            vignetteA = 0f;
            deathRoot.SetActive(false);
            bool mp = GameManager.I.Mode == GameMode.Multiplayer;
            waveCard.SetActive(!mp);
            feedText.text = "";
            RefreshFeed();
            SetHealth(1f);
            ApplyLayout();
        }

        public void RefreshMenu()
        {
            if (levelText == null) return;
            int lvl = Progression.Level;
            levelText.text = lvl.ToString();
            bool max = lvl >= Progression.MaxLevel;
            xpText.text = max ? "MAX LEVEL" : Progression.XP + " / " + Progression.XPToNext(lvl) + " XP";
            SetFill(xpFill, max ? 1f : Progression.XP / (float)Progression.XPToNext(lvl));
            menuCoins.text = Economy.Coins.ToString();
            int bz = Progression.BestWave(GameMode.ZombieSurvival);
            int bd = Progression.BestWave(GameMode.DroneAssault);
            zombieBest.text = bz > 0 ? "BEST  WAVE " + bz : "NEW";
            droneBest.text = bd > 0 ? "BEST  WAVE " + bd + " / " + GameManager.DroneWaves : "NEW";
            RefreshShowcase();
            armoryEquipped.text = "Gun: " + Economy.Equipped.name + "   Skin: " + Progression.Equipped.name;
            bool desktop = ARRig.I != null && ARRig.I.Desktop;
            hintText.text = desktop
                ? "PC TEST MODE   WASD move  -  right-drag look  -  click fire  -  E aim  -  R reload  -  G grenade  -  Q swap" + (Application.isEditor ? "  -  F9 +1000 XP  -  F10 +100 coins" : "")
                : ARRig.I != null && ARRig.I.CameraDenied ? "Camera access is off. Open SETTINGS to allow it."
                : "Play in a clear space and watch your surroundings. Walls and furniture are real cover.";
        }

        void RefreshShowcase()
        {
            if (menuGunName == null) return;
            var w = Economy.Equipped;
            var up = Economy.Upgraded(w);
            var r = Rarity(w);
            menuGunName.text = w.name;
            menuGunKind.text = w.kind + "   -   SKIN: " + Progression.EquippedFor(w.id).name.ToUpper();
            menuRarity.color = r.color;
            menuRarityText.text = r.name;
            for (int i = menuStats.childCount - 1; i >= 0; i--) Destroy(menuStats.GetChild(i).gameObject);
            StatLine(menuStats, "DAMAGE", Mathf.RoundToInt(up.damage * up.pellets).ToString(), up.damage * up.pellets / 150f, 0f, 492f, r.color);
            StatLine(menuStats, "FIRE RATE", Mathf.RoundToInt(60f / up.interval) + " RPM", 1f / up.interval / 13f, -56f, 492f, r.color);
            StatLine(menuStats, "MAGAZINE", up.mag.ToString(), up.mag / 32f, -112f, 492f, r.color);
            if (menu.activeSelf)
            {
                previewSkin = null;
                SetPreview(true);
                LoadPreview(w);
                menuGunImg.texture = previewRT;
            }
        }

        public void ShowGameOver(bool victory, GameMode mode, int wave, int kills, int score, int xp, int coins, int prevLevel, int newLevel, List<GunSkin> unlocked, bool newBest)
        {
            lastMode = mode;
            ShowOnly(over);
            overTitle.text = victory ? "VICTORY" : "YOU WERE OVERRUN";
            overTitle.color = victory ? Palette.Lime : Palette.Red;
            overStats.text = "WAVE REACHED   " + wave + "\nKILLS   " + kills + "\nSCORE   " + score.ToString("N0") +
                             "\n<color=#FFCC33>COINS   +" + coins + "</color>" + (newBest ? "\n<color=#FFCC33>NEW BEST!</color>" : "");
            overXP.text = "+" + xp + " XP";
            overUnlock.text = UnlockText(prevLevel, newLevel, unlocked);
            StopCoroutine(nameof(AnimateXPBar));
            StartCoroutine(nameof(AnimateXPBar));
        }

        static string UnlockText(int prevLevel, int newLevel, List<GunSkin> unlocked)
        {
            string unlock = "";
            if (newLevel > prevLevel) unlock = "LEVEL UP!  LEVEL " + newLevel;
            if (unlocked != null && unlocked.Count > 0)
            {
                var names = new List<string>();
                foreach (var s in unlocked) names.Add(s.name.ToUpper());
                unlock += "\nNEW SKIN UNLOCKED: " + string.Join(", ", names);
            }
            return unlock;
        }

        IEnumerator AnimateXPBar()
        {
            float target = Progression.Level >= Progression.MaxLevel ? 1f : Progression.XP / (float)Progression.XPToNext(Progression.Level);
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / 1.2f;
                SetFill(overXPFill, Mathf.Lerp(0f, target, 1f - Mathf.Pow(1f - t, 3f)));
                yield return null;
            }
        }

        // ================= HUD events =================

        public void Banner(string title, string sub)
        {
            bannerTitle.text = title;
            bannerSub.text = sub;
            bannerT = 0f;
        }

        public void HitMarker(bool strong)
        {
            hitTimer = 0.15f;
            hitMarker.SetActive(true);
            hitMarker.transform.localScale = Vector3.one * (strong ? 1.3f : 1f);
            foreach (var l in hitLines) l.color = strong ? Palette.Red : Color.white;
        }

        public void CrosshairKick(float kick = 3f) => crossSpread = Mathf.Min(crossSpread + 4f + kick * 2.5f, 44f);

        public void DamageFlash(float intensity) => vignetteA = Mathf.Max(vignetteA, Mathf.Clamp01(intensity) * 0.85f);

        public void SetHealth(float v)
        {
            if (hpFill == null) return;
            if (hpLag == null) { SetFill(hpFill, v); hpFillImg.color = v > 0.5f ? Palette.Lime : v > 0.25f ? Palette.Gold : Palette.Red; }
            hpText.text = Mathf.CeilToInt(Mathf.Max(0f, v) * PlayerHealth.Max).ToString();
        }

        public void OnKill(int combo)
        {
            if (combo < 2) return;
            comboText.text = "x" + combo + " COMBO" + (combo >= 5 ? "  (x" + (1 + combo / 5) + " POINTS)" : "");
            comboPop = 1f;
        }

        public void OnComboEnd() => comboText.text = "";

        public void CoinPop(int n)
        {
            coinPop = 1f;
            shownCoins = -1;
        }

        public void SetScope(bool on, AttDef optic = null, float alpha = 1f)
        {
            if (scopeRoot == null) return;
            var cg = scopeRoot.GetComponent<CanvasGroup>();
            if (cg == null) cg = scopeRoot.AddComponent<CanvasGroup>();
            cg.alpha = alpha;
            cg.blocksRaycasts = false; cg.interactable = false;
            if (on && optic != null && reticles != null)
            {
                int k = optic.zoom < 3f ? 0 : optic.zoom < 5f ? 1 : 2;
                for (int i = 0; i < reticles.Length; i++) if (reticles[i].activeSelf != (i == k)) reticles[i].SetActive(i == k);
            }
            if (scopeRoot.activeSelf != on)
            {
                scopeRoot.SetActive(on);
                crosshair.gameObject.SetActive(!on);
            }
        }

        public void ShowDeath(string msg, float seconds)
        {
            deathRoot.SetActive(true);
            deathUntil = Time.time + seconds;
            deathText.text = msg.ToUpper();
            deathText.gameObject.name = msg;
        }

        public void HideDeath() => deathRoot.SetActive(false);

        public void RefreshFeed()
        {
            if (feedText == null || NetGame.I == null) return;
            feedText.text = GameManager.I.Mode == GameMode.Multiplayer ? string.Join("\n", NetGame.I.Feed) : "";
        }

        void Update()
        {
            float dt = Time.deltaTime;
            UpdateSync(dt);

            if (scan.activeSelf)
            {
                scanBar.anchoredPosition = new Vector2(Mathf.Sin(Time.time * 2.2f) * 360f, 0f);
            }
            if (armory.activeSelf || menu.activeSelf) UpdateArmory(dt);
            if (lobby.activeSelf) UpdateLobby();
            if (calib.activeSelf) UpdateCalibrate();
            if (results.activeSelf) UpdateResults();
            if (editor.activeSelf) UpdateEditor();
            if (controlsRoot.activeSelf) UpdateControls();

            if (!hud.activeSelf) return;
            UpdateRadar(dt);
            var gm = GameManager.I;
            var gun = PlayerWeapon.I;
            bool mp = gm.Mode == GameMode.Multiplayer;

            // Crosshair spread
            crossSpread = Mathf.Lerp(crossSpread, 0f, dt * 10f);
            float spreadDeg = Mathf.Lerp(gun.Def.spreadHip, gun.Def.spreadAds, gun.AimBlend);
            float gap = 10f + spreadDeg * 7f + crossSpread;
            crossLines[0].anchoredPosition = new Vector2(0f, gap);
            crossLines[1].anchoredPosition = new Vector2(0f, -gap);
            crossLines[2].anchoredPosition = new Vector2(gap, 0f);
            crossLines[3].anchoredPosition = new Vector2(-gap, 0f);

            if (hitTimer > 0f)
            {
                hitTimer -= dt;
                if (hitTimer <= 0f) hitMarker.SetActive(false);
            }
            UpdatePeopleHud(dt);
            UpdateHealthBar(dt);

            vignetteA = Mathf.MoveTowards(vignetteA, 0f, dt * 1.4f);
            float hpLow = PlayerHealth.I.Alive && PlayerHealth.I.HP / PlayerHealth.Max < 0.3f ? 0.25f + 0.1f * Mathf.Sin(Time.time * 6f) : 0f;
            vignette.color = new Color(1f, 0.1f, 0.1f, Mathf.Max(vignetteA, hpLow));

            bannerT += dt;
            float a = bannerT < 0.2f ? bannerT / 0.2f : bannerT < 1.8f ? 1f : 1f - (bannerT - 1.8f) / 0.5f;
            bannerGroup.alpha = Mathf.Clamp01(a);
            bannerGroup.transform.localScale = Vector3.one * (bannerT < 0.2f ? Mathf.Lerp(1.4f, 1f, bannerT / 0.2f) : 1f);

            if (comboPop > 0f)
            {
                comboPop = Mathf.MoveTowards(comboPop, 0f, dt * 4f);
                comboText.transform.localScale = Vector3.one * (1f + comboPop * 0.35f);
            }
            if (coinPop > 0f)
            {
                coinPop = Mathf.MoveTowards(coinPop, 0f, dt * 3f);
                coinText.transform.parent.localScale = Vector3.one * (1f + coinPop * 0.25f);
            }
            if (Economy.Coins != shownCoins) { shownCoins = Economy.Coins; coinText.text = shownCoins.ToString(); }

            if (mp)
            {
                var ng = NetGame.I;
                var me = ng.Me;
                int t = Mathf.CeilToInt(ng.TimeLeft);
                if (ng.CurPhase == NetGame.Phase.Countdown) t = Mathf.CeilToInt(ng.CountdownEnd - Time.time);
                scoreText.text = ng.Teams
                    ? "<color=#00E5FF>" + ng.TeamScore(0) + "</color>  -  <color=#FF33BF>" + ng.TeamScore(1) + "</color>"
                    : (me != null ? me.kills + " KILLS" : "");
                timerText.text = (ng.CurPhase == NetGame.Phase.Countdown ? "STARTING IN " + t : (t / 60) + ":" + (t % 60).ToString("00")) +
                                 "   FIRST TO " + (ng.Teams ? ng.KillLimit * 2 : ng.KillLimit);
                if (deathRoot.activeSelf)
                {
                    int left = Mathf.Max(0, Mathf.CeilToInt(deathUntil - Time.time));
                    deathText.text = deathText.gameObject.name.ToUpper() + "\n<size=40>RESPAWNING IN " + left + "</size>";
                }
            }
            else
            {
                if (gm.Score != shownScore) { shownScore = gm.Score; scoreText.text = gm.Score.ToString("N0"); }
                timerText.text = "";
                if (gm.Enemies.Count != shownEnemies) { shownEnemies = gm.Enemies.Count; enemiesText.text = "ENEMIES " + shownEnemies; }
                waveText.text = gm.Mode == GameMode.DroneAssault ? "WAVE " + gm.Wave + "/" + GameManager.DroneWaves : "WAVE " + gm.Wave;
            }

            int ammoKey = gun.Ammo * 10000 + gun.Reserve;
            if (ammoKey != shownAmmo || gun.Reloading != shownReloading)
            {
                shownAmmo = ammoKey;
                shownReloading = gun.Reloading;
                // magazine / spare rounds (ammo is limited)
                string spare = gun.Reserve > 0 ? "<size=34><color=#BBBBBB> / " + gun.Reserve + "</color></size>" : "<size=34><color=#FF5050> / 0</color></size>";
                ammoText.text = gun.Reloading && !gun.Def.shellReload ? "RELOADING" : gun.OutOfAmmo ? "NO AMMO" : gun.Ammo + spare;
                ammoText.color = gun.OutOfAmmo || (gun.Ammo <= Mathf.Max(1, gun.MagSize / 5) && !gun.Reloading) ? Palette.Red : Color.white;
            }
            gunText.text = gun.Def.name + "  <size=18><color=#" + ColorUtility.ToHtmlStringRGB(AmmoInfo.Colour(gun.Def.ammo)) + ">" + AmmoInfo.Name(gun.Def.ammo) + "</color></size>";
        }
    }

    /// <summary>Buttons shrink slightly while pressed.</summary>
    public class UIPressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        float target = 1f;
        public void OnPointerDown(PointerEventData e) => target = 0.95f;
        public void OnPointerUp(PointerEventData e) => target = 1f;
        public void OnPointerExit(PointerEventData e) => target = 1f;
        void Update()
        {
            float s = Mathf.Lerp(transform.localScale.x, target, Time.unscaledDeltaTime * 18f);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>Gentle breathing pulse for the title.</summary>
    public class UIPulse : MonoBehaviour
    {
        void Update()
        {
            float s = 1f + Mathf.Sin(Time.unscaledTime * 2f) * 0.025f;
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
