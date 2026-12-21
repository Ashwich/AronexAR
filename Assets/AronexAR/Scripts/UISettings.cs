using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Settings screen, in-game pause menu, and the "camera access needed" screen.</summary>
    public partial class UIManager
    {
        GameObject settingsScreen, creditsRoot, pauseRoot, permRoot, syncShowBtn, syncScanBtn;
        Text soundValue, swayValue, camValue, accHelp, accBtn, pauseSound, pauseSway, permTitle, permBody;
        Button permAction;
        bool permDismissed;

        // ---------------- settings ----------------

        Image soundSwitch;
        RectTransform soundKnob;

        void BuildSettings()
        {
            settingsScreen = MakeScreen("Settings");
            var f = DFrame(settingsScreen, DStage);
            DHeader(f, "Settings", ShowMenu);
            DText(f, "Aronex AR v" + Application.version, 900, 18, 332, 52, 18, DGrey, DF.SansBold, TextAnchor.MiddleRight);

            // 2 x 4 grid of cards.
            const float cw = 584f, ch = 110f, gap = 12f;
            int n = 0;
            Transform Cell(string title, string help)
            {
                float x = 48 + (n % 2) * (cw + gap), y = 92 + (n / 2) * (ch + gap);
                n++;
                var c = DBox(f, x, y, cw, ch, DCard, false, "Row_" + title);
                DText(c.transform, title, 22, ch / 2f - 44f, 400, 40, 34, DInk, DF.Cond, TextAnchor.LowerLeft);
                DText(c.transform, help, 22, ch / 2f, 380, 50, 18, DGrey, DF.SansBold).name = "Help";
                return c.transform;
            }

            var snd = Cell("Sound", "Game sounds and music");
            var sb = DBtn(snd, "On", cw - 144, ch / 2f - 30f, 124, 60, DLime, DInk, 30, () => { Settings.Sound = !Settings.Sound; RefreshSettings(); });
            soundSwitch = sb.targetGraphic as Image;
            soundValue = sb.GetComponentInChildren<Text>();
            soundValue.alignment = TextAnchor.MiddleLeft;
            soundValue.rectTransform.offsetMin = new Vector2(22f, 0f);
            soundKnob = DBox(sb.transform, 70, 6, 48, 48, DInk).rectTransform;

            var sway = Cell("Gun sway", "How much the gun and hands follow your hand movement");
            swayValue = DBtn(sway, "Light", cw - 144, ch / 2f - 30f, 124, 60, DInk, Color.white, 30,
                () => { Settings.Sway = Settings.SwayValues[(Settings.SwayIndex + 1) % Settings.SwayValues.Length]; RefreshSettings(); }).GetComponentInChildren<Text>();

            var lay = Cell("Button layout", "Move and resize the Fire, Aim and other buttons");
            DBtn(lay, "Edit", cw - 144, ch / 2f - 30f, 124, 60, DInk, Color.white, 30, ShowEditor);

            var cam = Cell("Camera access", "AR needs the camera. If you said no, allow it in your phone's settings.");
            var cb = DBtn(cam, "Allowed", cw - 164, ch / 2f - 30f, 144, 60, new Color(0, 0, 0, 0), DGreen, 30, ARRig.OpenAppSettings);
            camValue = cb.GetComponentInChildren<Text>();

            var near = Cell("Nearby devices", "Multiplayer needs Local Network access (iPhone) or Wi-Fi");
            DBtn(near, "Open", cw - 144, ch / 2f - 30f, 124, 60, DInk, Color.white, 30, ARRig.OpenAppSettings);

            var cr = Cell("Credits", "The artists whose 3D models are in this game");
            DBtn(cr, "Show", cw - 144, ch / 2f - 30f, 124, 60, DInk, Color.white, 30, ShowCredits);

            var acc = Cell("Account", "");
            accHelp = acc.Find("Help").GetComponent<Text>();
            accBtn = DBtn(acc, "Sign in", cw - 164, ch / 2f - 30f, 144, 60, DInk, Color.white, 30, () =>
            {
                if (Account.SignedIn) Account.SignOut(); else Account.SignIn();
            }).GetComponentInChildren<Text>();
            Account.Changed += msg => { if (!string.IsNullOrEmpty(msg)) Notice(msg); RefreshSettings(); };

            var adp = Cell("Ad privacy", "Change the choices you made about ads");
            DBtn(adp, "Open", cw - 144, ch / 2f - 30f, 124, 60, DInk, Color.white, 30, () =>
            {
                if (Ads.PrivacyOptionsNeeded) Ads.ShowPrivacyOptions();
                else Notice("THERE ARE NO AD CHOICES TO CHANGE WHERE YOU ARE");
            });
        }

        // Model authors. The CC BY licence asks for name, title, source, licence and a note that the work was changed.
        static readonly string[][] Credits =
        {
            new[] { "M4 - FPS Weapon Animations Pack (v.1)", "BarcodeGames", "m4-fps-weapon-animations-pack-v1-662fc74dda2646cfb48fc610705768ef", "CC BY 4.0" },
            new[] { "animated pistol (arms)", "DJMaesen", "animated-pistol-30d1b612b2334a8294b02692b8c10cf1", "CC BY 4.0" },
            new[] { "Gun", "Dries Deryckere", "gun-a66b52ede9af472a9a9e0946154d603c", "CC BY 4.0" },
            new[] { "M248 Machine Gun", "mercurio22", "m248-machine-gun-1b3e77ce39b04503b8b14cdc5ab87ad2", "CC BY 4.0" },
            new[] { "Desert Eagle Gun", "attix84work", "desert-eagle-gun-1605b6c38826433fb3fe564e1d043199", "CC BY 4.0" },
            new[] { "GORETHAX // The Chainbound Devourer", "6 (Atahan3D)", "gorethax-the-chainbound-devourer-eb3b33890c1a49e48518ff5728de2c39", "CC BY 4.0" },
            new[] { "Zombie", "πRat (GrimZu)", "zombie-0541416bd635486f95cb3d44f8f676c1", "CC BY 4.0" },
            new[] { "9 mm", "Slava Zemlyanik", "9-mm-5124e7fe60fb4d3ab62460609d23f365", "Sketchfab Standard" },
            new[] { "Zombie", "David Glynch", "zombie-6ff73b06cf63405d9557720c78cf5e0c", "Sketchfab Standard" },
            new[] { "Abyssal Synapse Carbine Bio-Mechanical Weapon", "premgaming1223", "abyssal-synapse-carbine-bio-mechanical-weapon-4338cf2bdf164c5aae5497b927ca5863", "Sketchfab Standard" },
            new[] { "AK74", "wafla", "ak74-18f6c6f128df48d88d5462ae6695f27d", "Sketchfab Standard" },
            new[] { "AK74 Tuning", "wafla", "ak74-tuning-b24ae24ddc11484589ac4c9fb8152f0b", "Sketchfab Standard" },
            new[] { "Apocalyptic Hand-gun", "oliverbengtsson", "apocalyptic-hand-gun-6bc54de8afdf4ac99a8b05f2104c4bb8", "CC BY 4.0" },
            new[] { "Alien SMG (A.i.)", "Dylusion", "alien-smg-ai-ad897f85979746aab86630b8ea51a724", "Sketchfab Standard" },
            new[] { "Blaster Weapon (A.i)", "Dylusion", "blaster-weapon-ai-7c461cc48060458b9624cd7f1c1df54c", "Sketchfab Standard" },
            new[] { "Tentacle Pistol (A.i)", "Dylusion", "tentacle-pistol-ai-eccfe1cf0fcc424c8df84bb151d73438", "Sketchfab Standard" },
            new[] { "Flamethrower M2A1", "TwilightFox", "flamethrower-m2a1-c65be7d2c7304738b8da88739a18e0c4", "Sketchfab Standard" },
            new[] { "Heavy Pulse Machine Gun", "Polly Hermiston", "heavy-pulse-machine-gun-f955e6ebcbae4868abe837dcee45e42d", "CC BY 4.0" },
            new[] { "Gun (Leonel)", "CG Lads", "gun-leonel-c0b0293476664de1bc81fbb4f81bba00", "Sketchfab Standard" },
            new[] { "Model 12 Pump Action Shotgun", "the9thearl", "model-12-pump-action-shotgun-free-standard-c4145394ffca4f13be7be74a128df7b7", "Sketchfab Standard" },
            new[] { "Republic Enforcer", "Martin Rabanal 3D", "republic-enforcer-d1abaf649a824bd8b751ed9b34247c64", "Sketchfab Standard" },
            new[] { "RPG7", "MaX3Dd", "rpg7-e83a4ec772cf4a1a93b5b1f36bb0caaa", "Sketchfab Standard" },
            new[] { "Seashooter/Deepvolver", "tramdrey", "seashooterdeepvolver-b1cc3325ea794d38bb1a9dfd35e12733", "Sketchfab Standard" },
            new[] { "Sci Fi Weapon. Gameready Gun / Rifle.", "gbarzu", "sci-fi-weapon-gameready-gun-rifle-eca46c628f49410081eb73391c62b4ca", "CC BY 4.0" },
            new[] { "Stylized Rifle", "stokicdizajn", "stylized-rifle-c1dc5aca43f445c38807628e4c14ea89", "Sketchfab Standard" },
            new[] { "Zombie Ape", "TastyPY", "zombie-ape-877ef26d2d5540b59ee32f90582ad5f2", "Sketchfab Standard" },
            new[] { "T-Pose model of a male zombie", "PJ8080!", "t-pose-model-of-a-male-zombie-0d3f082053d04430bb032919c4a79f27", "Sketchfab Standard" },
            new[] { "virus zombie", "surfypolecat47", "virus-zombie-0e2fc34347a4469bbb5a5ac256721734", "Sketchfab Standard" },
            new[] { "WARZOMBIE F PEDROSO (zombie walk)", "Pooriphat022", "674230022-warzombie-f-pedroso-zombie-walk-a9209453b3bd4dfb81938264e10ad0c3", "Sketchfab Standard" },
        };

        void ShowCredits()
        {
            if (creditsRoot == null)
            {
                creditsRoot = NewRect("Credits", settingsScreen.transform).gameObject;
                Stretch((RectTransform)creditsRoot.transform);
                var cf = DFrame(creditsRoot, DStage);
                DHeader(cf, "Credits", () => creditsRoot.SetActive(false));
                var sb = new System.Text.StringBuilder("3D models from Sketchfab, changed for this game (fewer triangles, new texture sizes, new animations):\n\n");
                foreach (var c in Credits)
                    sb.Append("<b>").Append(c[0]).Append("</b>  by ").Append(c[1]).Append("  -  ").Append(c[3])
                      .Append("\n<size=17><color=#41515C>sketchfab.com/3d-models/").Append(c[2]).Append("</color></size>\n");
                sb.Append("\n<b>BlazePose</b> body tracking (multiplayer)  by Google MediaPipe, Unity Inference Engine version by Unity  -  Apache 2.0")
                  .Append("\n<size=17><color=#41515C>huggingface.co/unity/inference-engine-blaze-pose     apache.org/licenses/LICENSE-2.0</color></size>\n");
                sb.Append("\n<size=19><color=#41515C>CC BY 4.0: creativecommons.org/licenses/by/4.0     Sketchfab Standard: sketchfab.com/licenses</color></size>");
                var card = DBox(cf, 48, 92, 1184, 470, DCard);
                var view = DRect(card.transform, "View", 22, 16, 1140, 438);
                view.gameObject.AddComponent<RectMask2D>();
                view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
                var t = DText(view, sb.ToString(), 0, 0, 1140, 438, 15, DInk, DF.Sans);
                t.rectTransform.sizeDelta = new Vector2(1140f, t.preferredHeight + 20f);
                var sr = view.gameObject.AddComponent<ScrollRect>();
                sr.content = t.rectTransform; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped;
            }
            creditsRoot.SetActive(true);
            creditsRoot.transform.SetAsLastSibling();
        }

        public void OpenCredits() => ShowCredits();

        public void ShowSettings()
        {
            ShowOnly(settingsScreen);
            if (creditsRoot != null) creditsRoot.SetActive(false);
            RefreshSettings();
        }

        void RefreshSettings()
        {
            soundValue.text = Settings.Sound ? "On" : "Off";
            soundValue.color = DInk;
            soundSwitch.color = Settings.Sound ? DLime : DOff;
            soundValue.alignment = Settings.Sound ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            soundValue.rectTransform.offsetMin = new Vector2(Settings.Sound ? 22f : 0f, 0f);
            soundValue.rectTransform.offsetMax = new Vector2(Settings.Sound ? 0f : -22f, 0f);
            soundKnob.anchoredPosition = new Vector2(Settings.Sound ? 70f : 6f, -6f);
            swayValue.text = Title(Settings.SwayNames[Settings.SwayIndex]);
            bool denied = ARRig.I != null && ARRig.I.CameraDenied;
            camValue.text = denied ? "Allow" : "Allowed";
            camValue.color = denied ? DPink : DGreen;
            if (accHelp != null)
            {
                string who = Account.Name != "" ? Account.Name : Account.Email;
                accHelp.text = Account.SignedIn ? "Signed in with " + Account.Provider + (who != "" ? " as " + who : "")
                                                : "Sign in with " + Account.ProviderHere + " to use your name in multiplayer";
                accBtn.text = Account.SignedIn ? "Sign out" : "Sign in";
            }
            if (pauseSound != null)
            {
                pauseSound.text = "SOUND: " + (Settings.Sound ? "ON" : "OFF");
                pauseSway.text = "SWAY: " + Settings.SwayNames[Settings.SwayIndex];
            }
        }

        // ---------------- pause ----------------

        void BuildPause()
        {
            pauseRoot = NewRect("Pause", root).gameObject;
            Stretch((RectTransform)pauseRoot.transform);
            var dim = Img(pauseRoot.transform, "Dim", new Color(0.01f, 0.02f, 0.05f, 0.7f), true);
            Stretch(dim.rectTransform);
            var card = Card(pauseRoot.transform, "Card", Palette.Cyan, 0.6f);
            Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 740f));
            var t = Txt(card.transform, "PAUSED", 72, Color.white, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.BoldAndItalic;
            Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -80f), new Vector2(500f, 90f), new Vector2(0f, 0.5f));

            FlatBtn(card.transform, "RESUME", Palette.Lime, new Color(0.02f, 0.05f, 0.03f), new Vector2(0f, 1f), new Vector2(260f, -220f), new Vector2(420f, 100f), 38, ClosePause);
            FlatBtn(card.transform, "LEAVE GAME", new Color(1f, 1f, 1f, 0.1f), Palette.Red, new Vector2(0f, 1f), new Vector2(260f, -340f), new Vector2(420f, 90f), 30,
                () => { ClosePause(); GameManager.I.Quit(); });

            FlatBtn(card.transform, "RECENTER GUN", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(1f, 1f), new Vector2(-280f, -200f), new Vector2(440f, 84f), 28,
                () => { if (PlayerWeapon.I != null) PlayerWeapon.I.Recenter(); });
            pauseSound = FlatBtn(card.transform, "SOUND", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(1f, 1f), new Vector2(-280f, -300f), new Vector2(440f, 84f), 28,
                () => { Settings.Sound = !Settings.Sound; RefreshSettings(); }).GetComponentInChildren<Text>();
            pauseSway = FlatBtn(card.transform, "SWAY", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(1f, 1f), new Vector2(-280f, -400f), new Vector2(440f, 84f), 28,
                () => { Settings.Sway = Settings.SwayValues[(Settings.SwayIndex + 1) % Settings.SwayValues.Length]; RefreshSettings(); }).GetComponentInChildren<Text>();
            // Multiplayer: re-sync with a teammate (scan their screen) or let someone scan yours.
            syncShowBtn = FlatBtn(card.transform, "SYNC: SHOW MY SCREEN", new Color(1f, 1f, 1f, 0.1f), Palette.Cyan, new Vector2(0f, 1f), new Vector2(260f, -460f), new Vector2(420f, 84f), 26,
                () => { ClosePause(); NetGame.I.ShowMarker(15f); }).gameObject;
            syncScanBtn = FlatBtn(card.transform, "SYNC: SCAN A SCREEN", new Color(1f, 1f, 1f, 0.1f), Palette.Cyan, new Vector2(0f, 1f), new Vector2(260f, -560f), new Vector2(420f, 84f), 26,
                () => { ClosePause(); NetGame.I.BeginSyncScan(15f); }).gameObject;
            var tip = Txt(card.transform, "Hide behind real walls: enemies lose sight of you and their shots hit the wall.", 22, Dim60, TextAnchor.MiddleLeft, FontStyle.Normal);
            Place(tip.rectTransform, new Vector2(0f, 0f), new Vector2(50f, 45f), new Vector2(1000f, 40f), new Vector2(0f, 0.5f));
            pauseRoot.SetActive(false);
        }

        public void OpenPause()
        {
            if (pauseRoot == null) return;
            pauseRoot.SetActive(true);
            pauseRoot.transform.SetAsLastSibling();
            RefreshSettings();
            bool mp = GameManager.I.Mode == GameMode.Multiplayer && NetGame.Active;
            syncShowBtn.SetActive(mp && NetGame.I.Calibrated);
            syncScanBtn.SetActive(mp && !NetGame.I.IsHost);
            // Solo games freeze while paused; a multiplayer match keeps running for everyone else.
            if (GameManager.I.Mode != GameMode.Multiplayer) Time.timeScale = 0f;
        }

        public void ClosePause()
        {
            if (pauseRoot == null) return;
            pauseRoot.SetActive(false);
            Time.timeScale = 1f;
        }

        // ---------------- camera permission ----------------

        void BuildPermission()
        {
            permRoot = NewRect("Permission", root).gameObject;
            Stretch((RectTransform)permRoot.transform);
            var bgr = Raw(permRoot.transform, "Backdrop", Grad(new Color(0.015f, 0.025f, 0.06f, 0.98f), new Color(0.12f, 0.04f, 0.08f, 0.97f)), Color.white, true);
            Stretch(bgr.rectTransform);
            var icon = Img(permRoot.transform, "Icon", Palette.Gold);
            icon.sprite = ring;
            Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(150f, 150f));
            var excl = Txt(icon.transform, "!", 96, Palette.Gold);
            Stretch(excl.rectTransform);
            permTitle = Txt(permRoot.transform, "CAMERA ACCESS NEEDED", 64, Color.white);
            permTitle.fontStyle = FontStyle.BoldAndItalic;
            Place(permTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 100f), new Vector2(1600f, 90f));
            permBody = Txt(permRoot.transform, "", 30, Dim60, TextAnchor.UpperCenter, FontStyle.Normal);
            Place(permBody.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(1400f, 160f), new Vector2(0.5f, 1f));
            permAction = FlatBtn(permRoot.transform, "OPEN SETTINGS", Palette.Gold, Color.black, new Vector2(0.5f, 0.5f), new Vector2(-230f, -250f), new Vector2(420f, 100f), 34, ARRig.OpenAppSettings);
            FlatBtn(permRoot.transform, "CONTINUE ANYWAY", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(0.5f, 0.5f), new Vector2(230f, -250f), new Vector2(420f, 100f), 30,
                () => { permDismissed = true; permRoot.SetActive(false); });
            permRoot.SetActive(false);
            root.gameObject.AddComponent<PermissionWatcher>().ui = this;
        }

        /// <summary>Shows the permission screen while the camera is blocked or AR is missing.</summary>
        void UpdatePermission()
        {
            if (permRoot == null || ARRig.I == null || !ARRig.I.Ready) return;
            bool denied = ARRig.I.CameraDenied, unsupported = ARRig.I.ARUnsupported;
            bool show = (denied || unsupported) && !permDismissed;
            if (show != permRoot.activeSelf)
            {
                permRoot.SetActive(show);
                if (show) permRoot.transform.SetAsLastSibling();
            }
            if (!show) return;
            if (denied)
            {
                permTitle.text = "CAMERA ACCESS NEEDED";
                permBody.text = Application.platform == RuntimePlatform.IPhonePlayer
                    ? "Aronex AR shows enemies in your real room through the camera.\nTap OPEN SETTINGS, turn on <b>Camera</b>, then come back to the game."
                    : "Aronex AR shows enemies in your real room through the camera.\nTap OPEN SETTINGS, then Permissions > Camera > Allow, and come back.";
                permAction.gameObject.SetActive(true);
            }
            else
            {
                permTitle.text = "AR NOT AVAILABLE";
                permBody.text = "This phone does not support ARKit / ARCore, so enemies cannot be placed in your room.\nYou can still look around with the gyroscope and play on a virtual floor.";
                permAction.gameObject.SetActive(false);
            }
            permBody.text += "\n\n<size=20>" + ARRig.I.ARStatus + "</size>";
        }

        class PermissionWatcher : MonoBehaviour
        {
            public UIManager ui;
            float t;
            void Update()
            {
                t -= Time.unscaledDeltaTime;
                if (t > 0f) return;
                t = 0.5f;
                ui.UpdatePermission();
            }
        }
    }
}
