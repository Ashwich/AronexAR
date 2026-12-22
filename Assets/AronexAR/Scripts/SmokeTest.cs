#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Editor-only automated play-through, run with: Unity -batchmode -executeMethod AronexEditor.AronexSmoke.Run -aronexSmoke
    /// Visits every screen, fires every gun, throws a grenade, hosts a lobby, saves screenshots and counts errors.
    /// </summary>
    public class SmokeTest : MonoBehaviour
    {
        int errors;
        string outDir;
        RenderTexture rt;
        Camera uiCam;
        readonly System.Text.StringBuilder log = new System.Text.StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-aronexSmoke") < 0) return;
            new GameObject("SmokeTest").AddComponent<SmokeTest>();
        }

        void Awake()
        {
            outDir = Path.GetFullPath("Logs/smoke");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir)) File.Delete(f);
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    errors++;
                    log.AppendLine(type + ": " + msg + "\n" + stack);
                }
            };
        }

        void Start() => StartCoroutine(Run());

        IEnumerator Wait(float s)
        {
            float end = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        static readonly string[] StrKeys = { "aronex_owned", "aronex_gun", "aronex_skin", "aronex_name" };
        static readonly string[] IntKeys = { "aronex_coins", "aronex_coins_total", "aronex_level", "aronex_xp",
            "aronex_best_ZombieSurvival" };
        readonly System.Collections.Generic.Dictionary<string, object> saved = new System.Collections.Generic.Dictionary<string, object>();

        // The run buys guns and earns XP; put the developer's own editor progress back afterwards.
        void SnapshotPrefs()
        {
            foreach (var k in StrKeys) saved[k] = PlayerPrefs.HasKey(k) ? PlayerPrefs.GetString(k) : null;
            foreach (var k in IntKeys) saved[k] = PlayerPrefs.HasKey(k) ? (object)PlayerPrefs.GetInt(k) : null;
        }

        void RestorePrefs()
        {
            foreach (var kv in saved)
            {
                if (kv.Value == null) PlayerPrefs.DeleteKey(kv.Key);
                else if (kv.Value is int i) PlayerPrefs.SetInt(kv.Key, i);
                else PlayerPrefs.SetString(kv.Key, (string)kv.Value);
            }
            PlayerPrefs.Save();
        }

        void KillAll()
        {
            foreach (var e in GameManager.I.Enemies.ToArray())
                if (e != null) e.TakeDamage(99999f, e.transform.position + Vector3.up, false);
        }

        void Step(string s)
        {
            log.AppendLine("[step] " + s + "  (errors so far " + errors + ")");
            Debug.Log("[Smoke] " + s);
        }

        void SaveRT(RenderTexture r, string name)
        {
            if (r == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = r;
            var t = new Texture2D(r.width, r.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, r.width, r.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".jpg"), t.EncodeToJPG(90));
            Destroy(t);
        }

        IEnumerator KeepFakesAlive()
        {
            while (NetGame.I != null && NetGame.I.InSession)
            {
                foreach (var p in NetGame.I.Players.Values) if (p.id >= 70) { p.lastSeen = Time.time; p.poseAt = Time.time; }
                yield return null;
            }
        }

        void Shot(string name)
        {
            const int w = 1280, h = 720;
            if (rt == null) rt = new RenderTexture(w, h, 24);
            var canvas = FindAnyObjectByType<Canvas>();
            if (uiCam == null)
            {
                uiCam = new GameObject("SmokeUICam").AddComponent<Camera>();
                uiCam.clearFlags = CameraClearFlags.Depth;
                uiCam.cullingMask = 1 << 5;
                uiCam.enabled = false;
                uiCam.orthographic = false;
            }
            var prevMode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = uiCam;
            canvas.planeDistance = 1f;
            foreach (var c in canvas.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = 5;

            var cams = new System.Collections.Generic.List<Camera>(Camera.allCameras);
            cams.Sort((a, b) => a.depth.CompareTo(b.depth));
            foreach (var c in cams)
            {
                if (c == uiCam || c.targetTexture != null) continue;
                c.targetTexture = rt;
                c.Render();
                c.targetTexture = null;
            }
            uiCam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            uiCam.Render();
            uiCam.targetTexture = null;
            canvas.renderMode = prevMode;

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToJPG(85));
            Destroy(tex);
            log.AppendLine("[shot] " + name);
        }

        IEnumerator Run()
        {
            PlayerHealth.God = true;
            SnapshotPrefs();
            PlayerPrefs.DeleteKey("aronex_gun");
            yield return Wait(0.3f);
            Shot("00a_intro_reticle");
            yield return Wait(1.0f);
            Shot("00b_intro_logo");
            yield return Wait(0.8f);
            Shot("00c_intro_name");
            UIManager.I.SkipIntro();
            yield return Wait(1f);
            Step("menu");
            Economy.AddCoins(6000);
            UIManager.I.RefreshMenu();
            Shot("01_menu");

            Step("armory");
            float t00 = Time.realtimeSinceStartup;
            UIManager.I.ShowArmory();
            log.AppendLine("[speed] armory opened in " + (Time.realtimeSinceStartup - t00).ToString("0.00") + " s");
            yield return Wait(2.5f);
            Shot("02_armory");
            UIManager.I.ArmoryStripScrollForTest(0.6f);
            yield return Wait(0.3f);
            foreach (var gid in new[] { "apo", "asmg", "rpg", "hpmg" })
            {
                UIManager.I.ArmoryPreviewForTest(gid);
                yield return Wait(1.2f);
                Shot("02a_armory_" + gid);
            }
            float stripPos = UIManager.I.ArmoryStripPosForTest;
            log.AppendLine("[armory] strip position after picking guns: " + stripPos.ToString("0.00"));
            if (stripPos < 0.3f) { errors++; log.AppendLine("[armory] ERROR the card strip jumped back to the start"); }
            UIManager.I.ArmoryTab(1);
            yield return Wait(0.6f);
            Shot("02b_upgrades");
            UIManager.I.ArmoryTab(2);
            yield return Wait(0.6f);
            Shot("02c_skins");
            // Attachments: own them all for the test and fit a few, then look at the ATTACH tab.
            PlayerPrefs.SetString("aronex_att_owned", "rd,holo,sc2,sc4,sc6,sc8,vg,ag,sup,las");
            foreach (var (g, ids) in new[] { ("m4", "rd vg las"), ("scar", "sc6 ag sup"), ("ls", "sc8 sup"), ("n9", "rd sup las"),
                                              ("m248", "sc4 vg"), ("ar7", "holo ag sup"), ("vx9", "sc2 las"), ("de", "rd"), ("kr", "rd las") })
                foreach (var a in ids.Split(' ')) Attachments.Fit(Weapons.Get(g), Attachments.Get(a));
            foreach (var g in new[] { "n9", "b12", "scar", "ls" })
                log.AppendLine("[att] " + g + " optics: " + string.Join(",", Attachments.Options(Weapons.Get(g), AttSlot.Optic)));
            UIManager.I.ArmoryTab(3);
            yield return Wait(2.5f);
            Shot("02g_attach");
            UIManager.I.ArmoryTab(0);
            UIManager.I.ShowShop();
            yield return Wait(0.4f);
            Shot("02d_shop");
            UIManager.I.CloseShop();
            UIManager.I.ShowSettings();
            yield return Wait(0.4f);
            Shot("02e_settings");
            UIManager.I.OpenCredits();
            yield return Wait(0.3f);
            Shot("02f_credits");

            Step("controls editor");
            UIManager.I.ShowEditor();
            yield return Wait(0.5f);
            Shot("03_controls");

            Step("start zombies");
            UIManager.I.ShowMenu();
            GameManager.I.StartGame(GameMode.ZombieSurvival);
            yield return Wait(4f);
            Shot("04_hud_n9");
            var pw = PlayerWeapon.I;
            for (int i = 0; i < 4; i++) { pw.PressFire(); yield return Wait(0.03f); pw.ReleaseFire(); yield return Wait(0.25f); }
            pw.PressFire();
            yield return Wait(0.02f);
            Shot("05_n9_fire");
            pw.ReleaseFire();

            foreach (var id in new[] { "m4", "scar", "m248", "de", "n9", "ar7", "vx9", "b12", "ls", "kr", "ch", "tent", "sty", "leo", "asmg", "ak74", "apo", "m12", "blast", "sea", "aby", "rep", "flame", "sfr", "hpmg", "rpg" })
            {
                Step("gun " + id);
                var def = Weapons.Get(id);
                Economy.Buy(def);
                Economy.Equip(def);
                pw.SetLoadout(def);
                yield return Wait(1.6f);
                Shot("06_" + id + "_hip");
                pw.SetAim(true);
                yield return Wait(0.9f);
                Shot("07_" + id + "_ads");
                pw.PressFire();
                yield return Wait(0.05f);
                Shot("08_" + id + "_fire");
                yield return Wait(0.4f);
                pw.ReleaseFire();
                pw.SetAim(false);
                yield return Wait(1.4f);
                // Half-full reload is quick; the empty one is photographed all the way through.
                Time.timeScale = 1f;
                for (int guard = 0; pw.Ammo > 0 && guard < 600; guard++) { pw.PressFire(); yield return null; pw.ReleaseFire(); if (pw.Reloading) break; }
                if (pw.Ammo > 0 && !pw.Reloading) { errors++; log.AppendLine("[gun] ERROR " + id + " would not fire"); }
                pw.ReleaseFire();
                float len = def.shellReload ? 2.2f : def.reload * 1.35f, from = Time.time;
                while (!pw.Reloading && Time.time < from + 3f) yield return null;
                if (!pw.Reloading) { errors++; log.AppendLine("[gun] ERROR " + id + " did not reload by itself when empty"); }
                from = Time.time;
                int full0 = pw.Ammo;
                for (int s = 0; s < 5; s++)
                {
                    while (Time.time < from + len * (0.12f + s * 0.19f)) yield return null;
                    Shot("09_" + id + "_reload" + s);
                }
                from = Time.time;
                while (pw.Reloading && Time.time < from + 12f) yield return null;
                if (pw.Ammo != pw.Def.mag) { errors++; log.AppendLine("[gun] ERROR " + id + " ammo after reload " + pw.Ammo + "/" + pw.Def.mag); }
                log.AppendLine("[gun] " + id + " mag " + pw.Ammo + " spare " + pw.Reserve + " ammo " + pw.Def.ammo);
                // Holding the button: automatic guns keep firing, the others fire once.
                yield return Wait(1.2f);
                int b0 = pw.Ammo;
                pw.PressFire();
                yield return Wait(0.7f);
                pw.ReleaseFire();
                int fired = b0 - pw.Ammo;
                bool auto = def.mode == FireMode.Auto;
                log.AppendLine("[gun] " + id + " held 0.7 s: " + fired + " shots");
                if (auto ? fired < 2 : fired != 1) { errors++; log.AppendLine("[gun] ERROR " + id + " wrong fire mode"); }
                yield return Wait(0.6f);
            }

            Step("optics");
            foreach (var id in new[] { "scar", "m4", "ls", "n9", "ar7", "vx9", "kr" })
            {
                var def = Weapons.Get(id);
                Economy.Buy(def); Economy.Equip(def); pw.SetLoadout(def);
                yield return Wait(1.4f);
                Shot("20_" + id + "_att_hip");
                pw.SetAim(true);
                yield return Wait(1.3f);
                Shot("21_" + id + "_att_ads");
                log.AppendLine("[att] " + id + " optic " + (pw.Optic != null ? pw.Optic.id : "none") + " zoom " + ARRig.Zoom.ToString("0.00") + " fov " + ARRig.I.Cam.fieldOfView.ToString("0") +
                               " proj11 " + ARRig.I.Cam.projectionMatrix.m11.ToString("0.00"));
                pw.SetAim(false);
                yield return Wait(0.8f);
            }

            Step("bullet holes");
            {
                var def = Weapons.Get("m4");
                Economy.Equip(def); pw.SetLoadout(def);
                ARRig.I.DesktopLook(30f);
                yield return Wait(1f);
                for (int i = 0; i < 6; i++) { pw.PressFire(); yield return Wait(0.05f); pw.ReleaseFire(); yield return Wait(0.15f); }
                yield return Wait(0.3f);
                // Close-up: a few marks on a wall right in front of the camera.
                {
                    var ct = ARRig.I.Cam.transform;
                    var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    wall.name = "TestWall";
                    wall.transform.position = ct.position + ct.forward * 0.9f;
                    wall.transform.rotation = Quaternion.LookRotation(ct.forward);
                    wall.transform.localScale = new Vector3(1.2f, 1.2f, 1f);
                    wall.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(0.85f, 0.83f, 0.8f));
                    for (int i = 0; i < 5; i++)
                        VFX.BulletHole(wall.transform.position + ct.right * (i - 2) * 0.09f + ct.up * ((i % 2) * 0.07f - 0.03f), -ct.forward, null);
                    yield return Wait(0.2f);
                    Shot("22b_bullet_holes_close");
                    Destroy(wall);
                }
                Shot("22_bullet_holes");
                int holes = 0;
                foreach (var go in FindObjectsByType<BulletHoleMark>()) holes++;
                log.AppendLine("[holes] " + holes + " bullet holes after 6 shots at the floor (+5 test marks)");
                if (holes == 0) { errors++; log.AppendLine("[holes] ERROR no bullet holes"); }
                yield return Wait(12.5f);
                int left = 0;
                foreach (var go in FindObjectsByType<BulletHoleMark>()) left++;
                log.AppendLine("[holes] " + left + " left after 13 s");
                if (left > 0) { errors++; log.AppendLine("[holes] ERROR bullet holes did not fade away"); }
                ARRig.I.DesktopLook(0f);
                yield return Wait(0.5f);
            }

            Step("spawn places");
            {
                int outside = 0;
                for (int i = 0; i < 200; i++)
                {
                    if (!World.TrySpawnPoint(ARRig.I.Cam, 2.6f, 6f, GameManager.I.FloorY, 0, out var sp)) continue;
                    float vx = ARRig.I.Cam.WorldToViewportPoint(sp + Vector3.up).x;
                    if (vx < -0.35f || vx > 1.35f || World.Blocked(ARRig.I.Cam.transform.position, sp + Vector3.up)) outside++;
                }
                log.AppendLine("[spawn] points out of view or behind a wall: " + outside + " / 200");
                if (outside > 0) errors++;
            }

            Step("grenade");
            KillAll();
            yield return Wait(0.3f);
            KillAll();
            yield return Wait(3f);
            KillAll();
            pw.BeginGrenade();
            yield return Wait(0.9f);
            Shot("10_grenade_aim");
            {
                var arcLr = GameObject.Find("GrenadeArc").GetComponent<LineRenderer>();
                var cam = ARRig.I.Cam;
                log.AppendLine("[arc] count=" + arcLr.positionCount + " enabled=" + arcLr.enabled + " active=" + arcLr.gameObject.activeInHierarchy + " layer=" + arcLr.gameObject.layer + " camMask=" + cam.cullingMask);
                for (int i = 0; i < arcLr.positionCount; i += Mathf.Max(1, arcLr.positionCount / 8))
                {
                    var wp = arcLr.GetPosition(i);
                    log.AppendLine("[arc] " + i + " w=" + wp.ToString("F2") + " s=" + cam.WorldToScreenPoint(wp).ToString("F0"));
                }
                log.AppendLine("[arc] cam=" + cam.transform.position.ToString("F2") + " fwd=" + cam.transform.forward.ToString("F2") + " floor=" + GameManager.I.FloorY);
            }
            pw.ReleaseGrenade();
            yield return Wait(2.7f);
            KillAll();
            Shot("11_grenade_boom");
            yield return Wait(1.5f);
            Shot("12_smoke");

            Step("swap");
            pw.Swap();
            yield return Wait(1.2f);
            Shot("13_swap");

            Step("play a while");
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until)
            {
                pw.PressFire();
                yield return Wait(0.1f);
                pw.ReleaseFire();
                yield return Wait(0.3f);
            }
            Shot("14_combat");

            Step("zombie close-up");
            KillAll();
            yield return Wait(0.5f);
            KillAll();
            var camT = ARRig.I.Cam.transform;
            Vector3 fwd = camT.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float fy = GameManager.I.FloorY;
            var z1 = Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * 1.7f, ZombieKind.Walker, 1);
            yield return Wait(1.5f);
            Shot("14b_zombie_close");
            Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * 3.2f + right * 1.1f, ZombieKind.Runner, 1);
            Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * 3.6f - right * 1.2f, ZombieKind.Brute, 1);
            yield return Wait(1.6f);
            Shot("14c_zombies_group");

            Step("boss, attack and death");
            KillAll();
            yield return Wait(0.45f);
            Shot("14c2_zombies_falling");
            yield return Wait(1.0f);
            Shot("14c3_zombies_down");
            yield return Wait(3f);
            if (Object.FindObjectsByType<Zombie>().Length > GameManager.I.Enemies.Count) { errors++; log.AppendLine("[zombie] ERROR bodies were not removed"); }
            KillAll();
            var boss = Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * 3.4f, ZombieKind.Boss, 5);
            yield return Wait(1.1f);
            Shot("14c4_boss_rising");
            yield return Wait(1.6f);
            Shot("14c5_boss_walking");
            {
                float hp = PlayerHealth.I.HP, until2 = Time.realtimeSinceStartup + 7f;
                int n = 0;
                while (boss != null && Time.realtimeSinceStartup < until2)
                {
                    if (boss.Distance < 1.6f && n < 3) { Shot("14c6_boss_attack" + n++); yield return Wait(0.3f); }
                    yield return null;
                }
            }
            if (boss != null && !boss.Dead) boss.TakeDamage(99999f, boss.transform.position + Vector3.up, true);
            yield return Wait(1.8f);
            Shot("14c7_boss_down");
            {
                // Frame cost with a full wave on screen (editor, software or weak GPU: only good for comparing).
                for (int i = 0; i < 9; i++) Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * (2.5f + i % 3) + right * (i / 3 - 1) * 1.2f, (ZombieKind)(i % 3), 1);
                yield return Wait(2f);
                Shot("14c8_nine_zombies");
                int f0 = Time.frameCount; float tt = Time.realtimeSinceStartup;
                yield return Wait(2f);
                log.AppendLine("[speed] nine zombies: " + ((Time.frameCount - f0) / (Time.realtimeSinceStartup - tt)).ToString("0") + " fps in the editor");
                KillAll();
                yield return Wait(1f);
            }
            Zombie.Spawn(new Vector3(camT.position.x, fy, camT.position.z) + fwd * 2f, ZombieKind.Walker, 1);
            yield return Wait(1.7f);

            Step("run away (distance awareness)");
            float t0 = Time.realtimeSinceStartup;
            int lastSec = -1;
            while (Time.realtimeSinceStartup - t0 < 9f)
            {
                camT.localPosition -= fwd * 3.0f * Time.deltaTime;   // jogging away at 3 m/s
                int sec = (int)(Time.realtimeSinceStartup - t0);
                if (sec != lastSec)
                {
                    lastSec = sec;
                    var sb = new StringBuilder("[run] t=" + sec + " ");
                    foreach (var e in GameManager.I.Enemies) if (e != null) sb.Append(e.GetType().Name + ":" + e.Distance.ToString("0.0") + (e.Lost ? "(lost) " : " "));
                    log.AppendLine(sb.ToString());
                }
                yield return null;
            }
            Shot("14d_ran_away");
            t0 = Time.realtimeSinceStartup;
            lastSec = -1;
            while (Time.realtimeSinceStartup - t0 < 9f)
            {
                int sec = (int)(Time.realtimeSinceStartup - t0);
                if (sec != lastSec)
                {
                    lastSec = sec;
                    var sb = new StringBuilder("[hide] t=" + sec + " enemies=" + GameManager.I.Enemies.Count + " ");
                    foreach (var e in GameManager.I.Enemies) if (e != null) sb.Append(e.Distance.ToString("0.0") + (e.Lost ? "(lost) " : " "));
                    log.AppendLine(sb.ToString());
                }
                yield return null;
            }
            Shot("14e_lost_them");

            Step("limited ammo + crate");
            KillAll();
            log.AppendLine("[ammo] start " + pw.Def.id + " mag=" + pw.Ammo + " reserve=" + pw.Reserve + " total=" + pw.TotalAmmo);
            pw.StartReload();
            yield return Wait(pw.Def.reload * 1.4f + 0.6f);
            int before = pw.Reserve;
            for (int i = 0; i < 6; i++) { pw.PressFire(); yield return Wait(0.05f); pw.ReleaseFire(); yield return Wait(Mathf.Max(0.12f, pw.Def.interval + 0.05f)); }
            pw.StartReload();
            yield return Wait(pw.Def.shellReload ? 5f : pw.Def.reload * 1.4f + 0.6f);
            log.AppendLine("[ammo] after 6 shots + reload: mag=" + pw.Ammo + " reserve=" + pw.Reserve + " (was " + before + ")");
            if (pw.Reserve >= before) { errors++; log.AppendLine("[ammo] ERROR reserve did not go down"); }
            GameManager.I.RequestAmmoCrate();
            yield return Wait(5f);
            Shot("14f_ammo_crate");
            AmmoBox crate = null;
            foreach (var a in Object.FindObjectsByType<AmmoBox>()) if (a.Crate) crate = a;
            if (crate == null) { errors++; log.AppendLine("[ammo] ERROR no crate spawned"); }
            else
            {
                var cp = crate.transform.position;
                log.AppendLine("[ammo] crate at " + (new Vector2(cp.x - camT.position.x, cp.z - camT.position.z)).magnitude.ToString("0.0") + " m, age " + crate.Age.ToString("0") + "s landed=" + crate.Landed);
                int r0 = pw.Reserve;
                yield return Wait(1f);
                camT.position = new Vector3(cp.x, camT.position.y, cp.z) - fwd * 0.5f;
                log.AppendLine("[ammo] moved camera to " + camT.position.ToString("F1") + " crate " + cp.ToString("F1"));
                yield return Wait(0.6f);
                log.AppendLine("[ammo] after: camera " + camT.position.ToString("F1") + " crate alive=" + (crate != null) + " reserve " + r0 + " -> " + pw.Reserve);
                if (pw.Reserve <= r0) { errors++; log.AppendLine("[ammo] ERROR crate gave no ammo"); }
                Shot("14g_ammo_picked");
            }

            Step("multiplayer lobby");
            GameManager.I.Quit();
            yield return Wait(0.5f);
            GameManager.I.OpenMultiplayer();
            yield return Wait(1f);
            Shot("15a_lobby_browse");
            NetGame.I.Host();
            yield return Wait(1.5f);
            // 4v4: seven pretend players join, team mode on
            for (byte id = 80; id < 87; id++)
                NetGame.I.Players[id] = new NetGame.Player { id = id, name = "Bot" + (id - 79), lastSeen = Time.time };
            StartCoroutine(KeepFakesAlive());
            NetGame.I.HostSetTeams(true);
            yield return Wait(0.6f);
            {
                int b0 = 0, b1 = 0;
                foreach (var p in NetGame.I.Players.Values) if (p.team == 0) b0++; else b1++;
                log.AppendLine("[teams] 8 players: blue " + b0 + ", pink " + b1);
                if (b0 != 4 || b1 != 4) { errors++; log.AppendLine("[teams] ERROR teams not 4v4"); }
            }
            Shot("15_lobby_host");
            NetGame.I.HostStartSetup();
            yield return Wait(2f);
            Shot("16_countdown_can_cancel");
            if (!NetGame.I.CanCancel) { errors++; log.AppendLine("[mp] ERROR host cannot cancel at 8 s"); }
            NetGame.I.HostCancelCountdown();
            yield return Wait(1f);
            if (NetGame.I.CurPhase != NetGame.Phase.Lobby) { errors++; log.AppendLine("[mp] ERROR cancel did not return to the lobby"); }
            Shot("16b_cancelled_lobby");
            NetGame.I.HostStartSetup();
            yield return Wait(8f);
            Shot("16c_countdown_locked");
            log.AppendLine("[mp] at " + NetGame.I.CountdownLeft.ToString("0.0") + " s left: can cancel = " + NetGame.I.CanCancel);
            if (NetGame.I.CanCancel) { errors++; log.AppendLine("[mp] ERROR host can still cancel in the last 3 s"); }
            NetGame.I.HostCancelCountdown();
            yield return Wait(4f);
            log.AppendLine("[mp] phase after countdown: " + NetGame.I.CurPhase + ", start point set: " + NetGame.I.Calibrated);
            if (NetGame.I.CurPhase != NetGame.Phase.Match) { errors++; log.AppendLine("[mp] ERROR match did not start after the countdown"); }
            Shot("17_mp_hud");

            Step("body tracking (BlazePose) on a test photo");
            {
                PeopleTracker.Create();
                yield return Wait(0.5f);
                log.AppendLine("[pose] tracker: " + PeopleTracker.I.Info + "  working " + PeopleTracker.I.Working);
                var photo = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                photo.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath, "../Tools/test/pose.jpg")));
                // a pretend opponent standing in front of the camera, so the tag and hits have someone to belong to
                var cam = ARRig.I.Cam.transform;
                var fake = new NetGame.Player { id = 77, name = "Rahul", hp = NetGame.MaxHp, alive = true, team = (byte)(1 - NetGame.I.Me.team), lastSeen = Time.time };
                NetGame.I.Players[77] = fake;
                fake.avatar = RemotePlayer.Create(fake);
                fake.avatar.SetPose(cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 3f, 180f, 0f);
                PeopleTracker.I.TestImage = photo;
                float until2 = Time.realtimeSinceStartup + 25f;
                while (PeopleTracker.I.Seen == null && Time.realtimeSinceStartup < until2 && PeopleTracker.I.Working)
                { fake.lastSeen = Time.time; yield return Wait(0.2f); }
                yield return Wait(0.5f);
                fake.lastSeen = Time.time;
                var b = PeopleTracker.I.Seen;
                log.AppendLine("[pose] after run: " + PeopleTracker.I.Info + "  last run " + PeopleTracker.I.LastMs.ToString("0") + " ms");
                var tr = PeopleTracker.I;
                log.AppendLine("[pose] runs " + tr.DbgRuns + ", detections " + tr.DbgDetections + ", best detector score " + tr.DbgScore.ToString("0.000") + ", body flag " + tr.DbgFlag.ToString("0.000") + ", last stage " + tr.DbgStage);
                SaveRT(tr.DbgFrame, "23x_frame"); SaveRT(tr.DbgDet, "23y_detector_input"); SaveRT(tr.DbgLm, "23z_body_input");
                if (b == null) { errors++; log.AppendLine("[pose] ERROR no person found in the test photo"); }
                else
                {
                    string P(int i) => i + ":" + b.pt[i].x.ToString("0.00") + "," + b.pt[i].y.ToString("0.00") + "(" + b.vis[i].ToString("0.0") + ")";
                    log.AppendLine("[pose] score " + b.score.ToString("0.00") + "  nose " + P(0) + "  shoulders " + P(11) + " " + P(12) +
                                   "  hips " + P(23) + " " + P(24) + "  knees " + P(25) + " " + P(26) + "  ankles " + P(27) + " " + P(28));
                    var zHead = PeopleTracker.HitTest(b, b.pt[0]);
                    var zBody = PeopleTracker.HitTest(b, (b.pt[11] + b.pt[12] + b.pt[23] + b.pt[24]) * 0.25f);
                    var zLegs = PeopleTracker.HitTest(b, Vector2.Lerp(b.pt[25], b.pt[27], 0.3f));
                    var zNone = PeopleTracker.HitTest(b, new Vector2(0.02f, 0.98f));
                    log.AppendLine("[pose] zones: nose " + zHead + ", chest " + zBody + ", shin " + zLegs + ", corner " + zNone +
                                   ", screen middle " + PeopleTracker.HitTest(b, new Vector2(0.5f, 0.5f)) + "; distance " + PeopleTracker.Distance(b, ARRig.I.Cam).ToString("0.0") + " m");
                    if (zHead != PeopleTracker.Zone.Head || zBody != PeopleTracker.Zone.Body || zLegs != PeopleTracker.Zone.Legs || zNone != PeopleTracker.Zone.None)
                    { errors++; log.AppendLine("[pose] ERROR hit zones wrong"); }
                    // Peeking round a wall: only the head shows, the rest is the model's guess behind the wall.
                    var peek = new PeopleTracker.Body { score = b.score, time = b.time };
                    for (int i = 0; i < 33; i++) { peek.pt[i] = b.pt[i]; peek.vis[i] = i <= 10 ? 0.95f : 0.1f; }
                    var pHead = PeopleTracker.HitTest(peek, b.pt[0]);
                    var pBody = PeopleTracker.HitTest(peek, (b.pt[11] + b.pt[12] + b.pt[23] + b.pt[24]) * 0.25f);
                    var pLegs = PeopleTracker.HitTest(peek, Vector2.Lerp(b.pt[25], b.pt[27], 0.3f));
                    log.AppendLine("[pose] peeking (only the head seen): head " + pHead + ", chest " + pBody + ", shin " + pLegs);
                    if (pHead != PeopleTracker.Zone.Head || pBody != PeopleTracker.Zone.None || pLegs != PeopleTracker.Zone.None)
                    { errors++; log.AppendLine("[pose] ERROR hidden body parts behind a wall took a hit, or the part showing did not"); }
                    // picture of what it found
                    var dbg = new Texture2D(photo.width, photo.height, TextureFormat.RGB24, false);
                    dbg.SetPixels(photo.GetPixels());
                    for (int i = 0; i < 33; i++)
                    {
                        int cx = Mathf.RoundToInt(b.pt[i].x * photo.width), cy = Mathf.RoundToInt(b.pt[i].y * photo.height);
                        var col = b.vis[i] > 0.5f ? Color.green : Color.red;
                        for (int dy = -5; dy <= 5; dy++) for (int dx = -5; dx <= 5; dx++)
                            if (dx * dx + dy * dy <= 25) dbg.SetPixel(cx + dx, cy + dy, col);
                    }
                    dbg.Apply();
                    File.WriteAllBytes(Path.Combine(outDir, "23_pose_points.jpg"), dbg.EncodeToJPG(85));
                    log.AppendLine("[shot] 23_pose_points");

                    // A real shot through the game at a spot on the body -> damage reaches the host's game
                    UIManager.I.PersonHit(false, new Vector2(0.5f, 0.5f));
                    UIManager.I.Blood(cam.position + cam.right * 3f, 30f, false);
                    UIManager.I.Blood(null, 60f, true);
                    UIManager.I.ShowShield(2f);
                    yield return Wait(0.08f);
                    Shot("23b_person_tag_blood");
                    log.AppendLine("[pose] tag on player id " + UIManager.I.TrackedId);
                    if (UIManager.I.TrackedId != 77) { errors++; log.AppendLine("[pose] ERROR the person on screen was not matched to the player"); }
                    if (PeopleTracker.HitTest(b, new Vector2(0.5f, 0.5f)) != PeopleTracker.Zone.None)
                    {
                        float hp0 = fake.hp;
                        pw.PressFire(); yield return Wait(0.05f); pw.ReleaseFire(); yield return Wait(0.4f);
                        log.AppendLine("[pose] shot at the middle of the screen: opponent hp " + hp0.ToString("0") + " -> " + fake.hp.ToString("0"));
                        if (fake.hp >= hp0) { errors++; log.AppendLine("[pose] ERROR shooting the person did no damage"); }
                        Shot("23c_after_person_shot");
                    }
                    else log.AppendLine("[pose] (the screen middle is not on the person in this photo; shot test skipped)");
                }
                PeopleTracker.I.TestImage = null;
                NetGame.I.Players.Remove(77);
                if (fake.avatar != null) Destroy(fake.avatar.gameObject);
            }

            Step("team rules, host checks, pickups, sync");
            {
                var ng = NetGame.I;
                var me = ng.Me;
                var cam = ARRig.I.Cam.transform;
                NetGame.Player mate = null, foe = null;
                foreach (var p in ng.Players.Values)
                {
                    if (p.id < 80) continue;
                    if (p.team == me.team && mate == null) mate = p;
                    if (p.team != me.team && foe == null) foe = p;
                }
                yield return Wait(0.3f);   // our pose gets recorded
                Vector3 front = ng.ToArena(cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 3f);
                Vector3 behind = ng.ToArena(cam.position - Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 3f);
                foreach (var p in new[] { mate, foe }) { p.synced = true; p.poseAt = Time.time; p.arenaPos = front; p.alive = true; p.hp = NetGame.MaxHp; p.shieldUntil = 0f; }
                me.synced = true;

                bool friendly = ng.ShootPerson(mate, 30f);
                ng.ReportHit(mate.id, 30f, false);
                yield return Wait(0.2f);
                log.AppendLine("[teams] shot teammate " + mate.name + ": counted " + friendly + ", hp " + mate.hp.ToString("0"));
                if (friendly || mate.hp < NetGame.MaxHp) { errors++; log.AppendLine("[teams] ERROR teammate took damage"); }

                bool hit = ng.ShootPerson(foe, 30f);
                yield return Wait(0.2f);
                log.AppendLine("[teams] shot enemy " + foe.name + " in front: counted " + hit + ", hp " + foe.hp.ToString("0"));
                if (!hit || foe.hp > NetGame.MaxHp - 29.5f) { errors++; log.AppendLine("[teams] ERROR enemy in front took no damage"); }

                int rej0 = ng.RejectedHits;
                foe.arenaPos = behind; foe.poseAt = Time.time;
                yield return Wait(1.1f);   // new fire-rate window
                foe.poseAt = Time.time;
                float hpB = foe.hp;
                ng.ReportHit(foe.id, 30f, false);
                yield return Wait(0.2f);
                log.AppendLine("[check] hit on an enemy standing BEHIND the shooter: hp " + hpB.ToString("0") + " -> " + foe.hp.ToString("0") + ", rejected " + (ng.RejectedHits - rej0));
                if (foe.hp < hpB) { errors++; log.AppendLine("[check] ERROR impossible hit (target behind) was accepted"); }

                foe.arenaPos = front; foe.poseAt = Time.time; foe.hp = 2000f;   // stays alive through the burst
                yield return Wait(1.1f);
                foe.poseAt = Time.time;
                int rej1 = ng.RejectedHits;
                for (int i = 0; i < 25; i++) ng.ReportHit(foe.id, 60f, false);   // 1500 damage at once: more than any gun can fire in a second
                float dealt = 2000f - foe.hp;
                var gdef = Weapons.Get(me.gun);
                log.AppendLine("[check] 25 x 60 damage in one frame (gun " + gdef.name + ", " + gdef.Dps.ToString("0") + " dps): accepted " + dealt.ToString("0") + ", rejected " + (ng.RejectedHits - rej1));
                if (ng.RejectedHits - rej1 == 0 || dealt >= 1499f) { errors++; log.AppendLine("[check] ERROR fire-rate check let everything through"); }

                // kill -> team score
                yield return Wait(1.1f);
                foe.poseAt = Time.time;
                foe.hp = 150f;
                int score0 = ng.TeamScore(me.team);
                if (foe.alive) { ng.ReportHit(foe.id, 200f, true); }
                yield return Wait(0.3f);
                log.AppendLine("[teams] after the kill: enemy alive " + foe.alive + ", my team score " + score0 + " -> " + ng.TeamScore(me.team));
                if (ng.TeamScore(me.team) <= score0 && foe.alive) { errors++; log.AppendLine("[teams] ERROR kill not counted"); }

                // multiplayer damage table: body hits to take a full-health player down
                foreach (var w in Weapons.All)
                    log.AppendLine("[mpdmg] " + w.id + ": " + Weapons.MpDamage(w).ToString("0.0") + " per hit x" + w.pellets + ", body " + Mathf.CeilToInt(NetGame.MaxHp / (Weapons.MpDamage(w) * w.pellets)) + ", head " + Mathf.CeilToInt(NetGame.MaxHp / (Weapons.MpDamage(w) * w.pellets * Weapons.HeadMult)));

                // health kit: hurt ourselves, put a kit under our feet
                ng.ReportHit(me.id, 245f, false);
                yield return Wait(0.6f);
                Shot("24_pubg_health_hurt");
                float hp0 = PlayerHealth.I.HP;
                ng.HostSpawnPickupAt(NetGame.PickupKind.Health, ng.ToArena(cam.position));
                yield return Wait(1.2f);
                log.AppendLine("[pickup] health kit: hp " + hp0.ToString("0") + " -> " + PlayerHealth.I.HP.ToString("0") + ", pickups left " + ng.Pickups.Count);
                if (PlayerHealth.I.HP <= hp0) { errors++; log.AppendLine("[pickup] ERROR health kit did not heal"); }
                Shot("24b_pubg_health_healed");
                ng.HostSpawnPickupAt(NetGame.PickupKind.Ammo, ng.ToArena(cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 1.6f));
                yield return Wait(0.8f);
                Shot("24c_ammo_can_in_room");
                pw.EmptyReserveForTest();
                int ammoBefore = ng.Pickups.Count;
                cam.parent.position += Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 1.6f;   // walk onto it
                yield return Wait(1f);
                log.AppendLine("[pickup] ammo can: pickups " + ammoBefore + " -> " + ng.Pickups.Count);
                if (ng.Pickups.Count >= ammoBefore) { errors++; log.AppendLine("[pickup] ERROR walking onto the ammo can did not take it"); }

                // screens
                ng.ShowMarker(3f);
                yield return Wait(0.3f);
                Shot("25_sync_picture");
                ng.StopMarker();
                ng.BeginSyncScan(3f);
                yield return Wait(0.3f);
                Shot("25b_sync_scanning");

                // sync maths: pretend we see a teammate's screen; our room must line up with theirs
                float trueYaw = 37f; Vector3 trueOrigin = new Vector3(1.2f, 0f, -0.7f);
                mate.arenaPos = new Vector3(2f, 1.4f, 3f); mate.arenaYaw = 200f; mate.poseAt = Time.time; mate.showingMarker = true;
                Vector3 markerWorld = trueOrigin + Quaternion.Euler(0f, trueYaw, 0f) * new Vector3(2f, 0f, 3f) + Vector3.up * 1.4f;
                Vector3 normalWorld = Quaternion.Euler(0f, trueYaw + 200f + 180f, 0f) * Vector3.forward;
                for (int i = 0; i < 25; i++) ng.AddSyncSample(markerWorld + Random.insideUnitSphere * 0.01f, normalWorld, mate);
                Vector3 back = ng.ToArena(markerWorld);
                float yawBack = ng.YawToArena(Quaternion.LookRotation(normalWorld).eulerAngles.y);
                log.AppendLine("[sync] synced " + ng.Synced + ", teammate screen maps to " + back.ToString("F3") + " (want 2,_,3), facing " + Mathf.Repeat(yawBack, 360f).ToString("0.0") + " (want 20)");
                if (!ng.Synced || new Vector2(back.x - 2f, back.z - 3f).magnitude > 0.03f || Mathf.Abs(Mathf.DeltaAngle(yawBack, 20f)) > 1f)
                { errors++; log.AppendLine("[sync] ERROR sync maths wrong"); }
                ng.EndSyncScan();
            }
            NetGame.I.Leave();
            GameManager.I.GoToMenu();
            yield return Wait(1f);

            Step("done");
            File.WriteAllText(Path.Combine(outDir, "report.txt"), "ERRORS: " + errors + "\n\n" + log);
            RestorePrefs();
            Debug.Log("[Smoke] finished with " + errors + " errors");
            UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 3);
        }
    }
}
#endif
