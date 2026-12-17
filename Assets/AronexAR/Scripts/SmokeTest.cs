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
            "aronex_best_ZombieSurvival", "aronex_best_DroneAssault" };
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
            Economy.AddCoins(600);
            UIManager.I.RefreshMenu();
            Shot("01_menu");

            Step("armory");
            UIManager.I.ShowArmory();
            yield return Wait(1.5f);
            Shot("02_armory");
            UIManager.I.ArmoryTab(1);
            yield return Wait(0.6f);
            Shot("02b_upgrades");
            UIManager.I.ArmoryTab(2);
            yield return Wait(0.6f);
            Shot("02c_skins");
            UIManager.I.ArmoryTab(0);
            UIManager.I.ShowShop();
            yield return Wait(0.4f);
            Shot("02d_shop");
            UIManager.I.CloseShop();
            UIManager.I.ShowSettings();
            yield return Wait(0.4f);
            Shot("02e_settings");

            Step("controls editor");
            UIManager.I.ShowEditor();
            yield return Wait(0.5f);
            Shot("03_controls");

            Step("start zombies");
            UIManager.I.ShowMenu();
            GameManager.I.StartGame(GameMode.ZombieSurvival);
            yield return Wait(4f);
            Shot("04_hud_p9");
            var pw = PlayerWeapon.I;
            for (int i = 0; i < 4; i++) { pw.PressFire(); yield return Wait(0.03f); pw.ReleaseFire(); yield return Wait(0.25f); }
            pw.PressFire();
            yield return Wait(0.02f);
            Shot("05_p9_fire");
            pw.ReleaseFire();

            foreach (var id in new[] { "ar7", "vx9", "b12", "ls", "kr", "ch" })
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
                pw.StartReload();
                yield return Wait(def.shellReload ? 0.5f : def.reload * 0.35f);
                Shot("09_" + id + "_reload");
                yield return Wait(def.shellReload ? 3.5f : def.reload);
            }

            Step("spawn places");
            {
                int outside = 0;
                for (int i = 0; i < 200; i++)
                {
                    if (!World.TrySpawnPoint(ARRig.I.Cam, 2.6f, 6f, GameManager.I.FloorY, out var sp)) continue;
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
            yield return Wait(pw.Def.reload + 0.6f);
            int before = pw.Reserve;
            for (int i = 0; i < 6; i++) { pw.PressFire(); yield return Wait(0.05f); pw.ReleaseFire(); yield return Wait(Mathf.Max(0.12f, pw.Def.interval + 0.05f)); }
            pw.StartReload();
            yield return Wait(pw.Def.shellReload ? 4f : pw.Def.reload + 0.6f);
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
            Shot("15_lobby_host");
            NetGame.I.HostStartSetup();
            yield return Wait(2f);
            Shot("16_setup");
            NetGame.I.SetStartPoint();
            NetGame.I.HostBeginMatch();
            yield return Wait(5f);
            Shot("17_mp_hud");
            NetGame.I.Leave();
            GameManager.I.GoToMenu();
            yield return Wait(1f);

            Step("drones");
            GameManager.I.StartGame(GameMode.DroneAssault);
            yield return Wait(6f);
            Shot("18_drones");
            KillAll();
            yield return Wait(0.6f);
            Shot("18b_drone_burst_smoke");
            yield return Wait(1.2f);
            Shot("18c_drone_smoke_later");
            until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until) { pw.PressFire(); yield return Wait(0.12f); }
            pw.ReleaseFire();
            Shot("19_drone_fight");

            Step("done");
            File.WriteAllText(Path.Combine(outDir, "report.txt"), "ERRORS: " + errors + "\n\n" + log);
            RestorePrefs();
            Debug.Log("[Smoke] finished with " + errors + " errors");
            UnityEditor.EditorApplication.Exit(errors == 0 ? 0 : 3);
        }
    }
}
#endif
