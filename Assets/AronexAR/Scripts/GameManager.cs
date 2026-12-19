using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aronex
{
    /// <summary>Runs a match: floor scan, waves, scoring, combo, coins, grenades, game over, and the multiplayer flow.</summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }

        public const int DroneWaves = 10, StartGrenades = 3, MaxGrenades = 5;

        public GameState State { get; private set; } = GameState.Menu;
        public GameMode Mode { get; private set; }
        public float FloorY { get; private set; }
        public int Wave { get; private set; }
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int Combo { get; private set; }
        public int RunXP { get; private set; }
        public int RunCoins { get; private set; }
        public readonly List<Enemy> Enemies = new List<Enemy>();

        float comboTimer;
        bool bossReturning;
        int returning;            // enemies that lost the player and will come back
        float nextReturn, nextCrate, crateRequestAt = -1f;

        /// <summary>An enemy lost the player's trail and left; it returns a little later, so running away buys time but doesn't win the wave.</summary>
        public void EnemyGaveUp(Enemy e)
        {
            Enemies.Remove(e);
            if (State != GameState.Playing) return;
            if (e is Zombie z && z.Kind == ZombieKind.Boss) bossReturning = true;
            returning++;
            nextReturn = Time.time + Random.Range(6f, 10f);
            UIManager.I.Toast(e is Drone ? "A DRONE LOST YOU  -  it will be back" : "A ZOMBIE LOST YOUR TRAIL  -  it will be back");
        }

        /// <summary>Asks for an ammo crate soon (used when the player runs dry).</summary>
        public void RequestAmmoCrate()
        {
            if (FindAnyObjectByType<AmmoBox>() != null) return;
            if (crateRequestAt < 0f) crateRequestAt = Time.time + 3f;
        }

        void TickSupplies()
        {
            if (State != GameState.Playing) return;
            // Returning enemies come back near the player.
            if (returning > 0 && Time.time >= nextReturn && Mode != GameMode.Multiplayer)
            {
                bool back = Mode == GameMode.ZombieSurvival ? SpawnZombie(Random.Range(0, 5)) : SpawnDrone();
                if (back) returning--;
                nextReturn = Time.time + (back ? Random.Range(2f, 4f) : 0.4f);
            }
            // Supply crates: one every ~40 s, sooner when nearly out of ammo.
            // (Multiplayer: the host places shared health kits and ammo instead.)
            if (Mode == GameMode.Multiplayer) return;
            var pw = PlayerWeapon.I;
            bool low = pw.LowAmmo;
            bool crateExists = false;
            foreach (var a in FindObjectsByType<AmmoBox>()) if (a.Crate) { crateExists = true; break; }
            if (low && !crateExists && crateRequestAt < 0f) crateRequestAt = Time.time + 4f;
            if ((Time.time >= nextCrate && !crateExists) || (crateRequestAt >= 0f && Time.time >= crateRequestAt))
            {
                crateRequestAt = -1f;
                nextCrate = Time.time + Random.Range(35f, 50f);
                if (!crateExists) AmmoBox.SpawnCrate(CratePoint(low));
            }
        }

        /// <summary>Somewhere you have to walk to: 5-12 m away (4-7 m when you're out), any direction.</summary>
        Vector3 CratePoint(bool urgent)
        {
            var cam = ARRig.I.Cam.transform;
            if (!ARRig.I.Desktop && World.HasFloorMap(FloorY))
            {
                // On floor the phone has scanned, so it is never in the next room or inside a wall.
                for (int i = 0; i < 60; i++)
                {
                    float dist = i < 30 ? Random.Range(3f, urgent ? 6f : 9f) : Random.Range(1.2f, 3f);
                    var p = cam.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * dist;
                    p.y = FloorY;
                    if (World.OnSeenFloor(p, FloorY) && !World.Blocked(cam.position, p + Vector3.up * 0.5f)) return p;
                }
                var near = cam.forward; near.y = 0f;
                return World.OpenPoint(cam.position, near, 1.2f, 2f, FloorY, 20f);
            }
            Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            return urgent ? World.OpenPoint(cam.position, dir, 3f, 6f, FloorY, 180f)
                          : World.OpenPoint(cam.position, dir, 4f, 9f, FloorY, 180f);
        }

        /// <summary>Distance from the player to the nearest enemy, in metres (or -1).</summary>
        public float NearestEnemyDistance()
        {
            float best = -1f;
            foreach (var e in Enemies)
            {
                if (e == null || e.Dead) continue;
                float d = e.Distance;
                if (best < 0f || d < best) best = d;
            }
            return best;
        }

        void Awake() => I = this;

        public void StartGame(GameMode mode)
        {
            StopAllCoroutines();
            ClearWorld();
            Mode = mode;
            Wave = 0; Score = 0; Kills = 0; Combo = 0; RunXP = 0; RunCoins = 0;
            returning = 0; crateRequestAt = -1f; noRoomSince = -1f;
            PlayerWeapon.I.SetLoadout(Economy.Equipped);
            State = GameState.Scanning;
            if (mode == GameMode.ZombieSurvival) Zombie.Preload();
            UIManager.I.ShowScanning();
            ARRig.I.BeginFloorScan(OnFloorFound);
        }

        void OnFloorFound(float y)
        {
            ARRig.I.FloorChanged -= OnFloorMoved;
            ARRig.I.FloorChanged += OnFloorMoved;
            if (State != GameState.Scanning) return;
            FloorY = y;
            if (Mode == GameMode.Multiplayer) { UIManager.I.ShowCalibrate(); return; }
            State = GameState.Playing;
            PlayerHealth.I.ResetHealth();
            PlayerWeapon.I.Refill();
            PlayerWeapon.I.Grenades = StartGrenades;
            nextCrate = Time.time + Random.Range(30f, 40f);
            UIManager.I.ShowHUD();
            StartCoroutine(WaveLoop());
        }

        IEnumerator WaveLoop()
        {
            yield return new WaitForSeconds(0.8f);
            while (State == GameState.Playing)
            {
                Wave++;
                bool zombies = Mode == GameMode.ZombieSurvival;
                UIManager.I.Banner(zombies ? "WAVE " + Wave : "WAVE " + Wave + " / " + DroneWaves,
                                   !zombies ? "HOSTILE DRONES INBOUND" : BossWave ? Zombie.BossName(Wave) + " IS COMING" : "THE DEAD ARE RISING");
                Sfx.Play("wave", 0.8f);
                yield return new WaitForSeconds(2.2f);
                yield return StartCoroutine(SpawnWave());
                while (State == GameState.Playing && (Enemies.Count > 0 || returning > 0)) yield return null;
                if (State != GameState.Playing) yield break;

                int bonus = 10 * Wave;
                RunXP += bonus;
                Score += 250 * Wave;
                if (Mode == GameMode.DroneAssault && Wave >= DroneWaves)
                {
                    CollectCoin(3);
                    EndGame(true);
                    yield break;
                }
                var pw = PlayerWeapon.I;
                bool nade = pw.Grenades < MaxGrenades;
                if (nade) pw.Grenades++;
                bool coin = Wave % 3 == 0;
                if (coin) CollectCoin(1);
                UIManager.I.Banner("WAVE CLEAR", "+" + bonus + " XP   +25 HP" + (nade ? "   +1 GRENADE" : "") + (coin ? "   +1 COIN" : ""));
                Sfx.Play("levelup", 0.5f);
                PlayerHealth.I.Heal(25f);
                yield return new WaitForSeconds(2.5f);
            }
        }

        /// <summary>Every third zombie wave ends with a boss.</summary>
        bool BossWave => Mode == GameMode.ZombieSurvival && Wave % 3 == 0;

        /// <summary>The guessed floor was replaced by the real one: everything standing on it moves with it.</summary>
        void OnFloorMoved(float y)
        {
            float dy = y - FloorY;
            FloorY = y;
            foreach (var en in Enemies) if (en is Zombie) en.transform.position += Vector3.up * dy;
        }

        IEnumerator SpawnWave()
        {
            bool z = Mode == GameMode.ZombieSurvival;
            int total = z ? 3 + Wave * 2 : 1 + Wave;
            int maxAlive = z ? Mathf.Min(4 + Wave, 9) : Mathf.Min(2 + Wave / 2, 5);
            float interval = z ? Mathf.Max(0.6f, 2.2f - Wave * 0.15f) : Mathf.Max(0.8f, 1.8f - Wave * 0.08f);
            for (int i = 0; i < total; i++)
            {
                while (State == GameState.Playing && Enemies.Count >= maxAlive) yield return null;
                if (State != GameState.Playing) yield break;
                while (State == GameState.Playing && !(z ? SpawnZombie(i) : SpawnDrone())) yield return new WaitForSeconds(0.3f);
                yield return new WaitForSeconds(interval);
            }
        }

        float noRoomSince = -1f;

        /// <summary>
        /// Somewhere the player can see right now. Asks less and less the longer nothing fits, so a cluttered or
        /// half-scanned room never stops the game: scanned floor first; after 1.5 s floor that is not scanned yet;
        /// after 4 s anything in view that is not inside a known wall; after 7 s a spot right in front.
        /// </summary>
        bool SpawnPoint(float minDist, float maxDist, out Vector3 p)
        {
            var cam = ARRig.I.Cam;
            p = Vector3.zero;
            if (noRoomSince < 0f) noRoomSince = Time.time;
            float waited = Time.time - noRoomSince;
            int relax = waited < 1.5f ? 0 : waited < 4f ? 1 : waited < 7f ? 2 : 3;
            if (relax < 3 && World.TrySpawnPoint(cam, relax == 0 ? minDist : Mathf.Min(minDist, 2f), maxDist, FloorY, relax, out p))
            {
                noRoomSince = -1f;
                return true;
            }
            if (relax < 3) return false;
            var f = cam.transform.forward; f.y = 0f;
            p = World.OpenPoint(cam.transform.position, f, 1.6f, 2.6f, FloorY, 25f);
            noRoomSince = -1f;
            return true;
        }


        bool SpawnZombie(int index)
        {
            if (!SpawnPoint(2.6f, 6f, out var p)) return false;   // index: place in the wave
            var kind = ZombieKind.Walker;
            if (bossReturning) { kind = ZombieKind.Boss; bossReturning = false; }
            else if (BossWave && index == 2 + Wave * 2) kind = ZombieKind.Boss;   // last one of the wave
            else if (Wave >= 3 && index % 5 == 4) kind = ZombieKind.Brute;
            else if (Wave >= 2 && Random.value < 0.3f) kind = ZombieKind.Runner;
            Zombie.Spawn(p, kind, Wave);
            return true;
        }

        bool SpawnDrone()
        {
            if (!SpawnPoint(3f, 7f, out var p)) return false;
            p.y = FloorY + Random.Range(1.5f, 2.1f);   // under a normal ceiling
            Drone.Spawn(p, Wave);
            return true;
        }

        public void RegisterKill(Enemy e)
        {
            Kills++;
            Combo++;
            comboTimer = 3f;
            int mult = 1 + Combo / 5;
            Score += e.Points * mult;
            RunXP += e.XP;
            UIManager.I.OnKill(Combo);
        }

        public void AddBonus(int points, int xp)
        {
            Score += points;
            RunXP += xp;
        }

        /// <summary>Coins are saved straight away so they are never lost.</summary>
        public void CollectCoin(int n)
        {
            RunCoins += n;
            Economy.AddCoins(n);
            UIManager.I.CoinPop(n);
        }

        public void EndGame(bool victory)
        {
            if (State != GameState.Playing && State != GameState.Scanning) return;
            State = GameState.GameOver;
            StopAllCoroutines();
            ARRig.I.CancelScan();
            ClearWorld();
            int prevLevel = Progression.Level;
            int xp = RunXP;
            var unlocked = Progression.AddXP(xp);
            bool newBest = Progression.SubmitBestWave(Mode, Wave);
            if (Progression.Level > prevLevel || victory) Sfx.Play("levelup", 0.8f);
            UIManager.I.ShowGameOver(victory, Mode, Wave, Kills, Score, xp, RunCoins, prevLevel, Progression.Level, unlocked, newBest);
        }

        /// <summary>Quit button: in a match it ends the run (XP still counts); while scanning it just goes back.</summary>
        public void Quit()
        {
            if (Mode == GameMode.Multiplayer)
            {
                NetGame.I.Leave();
                GoToMenu();
                return;
            }
            if (State == GameState.Playing) { EndGame(false); return; }
            GoToMenu();
        }

        public void GoToMenu()
        {
            StopAllCoroutines();
            ARRig.I.CancelScan();
            ClearWorld();
            State = GameState.Menu;
            UIManager.I.ShowMenu();
        }

        void ClearWorld()
        {
            foreach (var e in Enemies.ToArray()) if (e != null) Destroy(e.gameObject);
            Enemies.Clear();
            foreach (var z in FindObjectsByType<Zombie>()) Destroy(z.gameObject);   // bodies still on the floor
            VFX.ClearHoles();
            foreach (var p in FindObjectsByType<Projectile>()) Destroy(p.gameObject);
            foreach (var c in FindObjectsByType<Coin>()) Destroy(c.gameObject);
            foreach (var a in FindObjectsByType<AmmoBox>()) Destroy(a.gameObject);
            returning = 0;
            bossReturning = false;
            foreach (var g in FindObjectsByType<Grenade>()) Destroy(g.gameObject);
            Grenade.HideArc();
            if (PlayerWeapon.I != null) PlayerWeapon.I.CancelGrenade();
        }

        // ================= multiplayer flow (driven by NetGame) =================

        public void OpenMultiplayer()
        {
            StopAllCoroutines();
            ClearWorld();
            Mode = GameMode.Multiplayer;
            State = GameState.Menu;
            NetGame.I.StartBrowsing();
            UIManager.I.ShowLobby();
        }

        public void MultiplayerLobby()
        {
            StopAllCoroutines();
            ClearWorld();
            ARRig.I.CancelScan();
            Mode = GameMode.Multiplayer;
            State = GameState.Menu;
            UIManager.I.ShowLobby();
        }

        /// <summary>Host pressed START: the countdown screen, while the floor is found in the background.</summary>
        public void MultiplayerCountdown()
        {
            NetGame.I.StopBrowsing();
            Mode = GameMode.Multiplayer;
            Wave = 0; Score = 0; Kills = 0; Combo = 0; RunXP = 0; RunCoins = 0;
            PlayerWeapon.I.SetLoadout(Economy.Equipped);
            State = GameState.Scanning;
            UIManager.I.ShowCalibrate();
            mpFloor = false;
            ARRig.I.FloorChanged -= OnFloorMoved;
            ARRig.I.FloorChanged += OnFloorMoved;
            ARRig.I.BeginFloorScan(y => { FloorY = y; mpFloor = true; });
        }

        bool mpFloor;

        /// <summary>The match is starting: if the floor was not found yet, use the best guess (it is corrected later).</summary>
        public void MultiplayerFloorNow()
        {
            if (mpFloor) return;
            ARRig.I.UseEstimatedFloor();   // finds the floor through the scan callback above
            mpFloor = true;
        }

        public void MultiplayerSetup() => MultiplayerCountdown();

        public void MultiplayerBegin()
        {
            State = GameState.Playing;
            PlayerHealth.I.ResetHealth();
            PlayerWeapon.I.Refill();
            PlayerWeapon.I.Grenades = 2;
            nextCrate = Time.time + Random.Range(40f, 55f);
            UIManager.I.ShowHUD();
            UIManager.I.Banner("FIGHT!", NetGame.I.Teams ? "TEAM DEATHMATCH" : "FREE FOR ALL");
            Sfx.Play("wave", 0.8f);
        }

        public void MultiplayerEnd()
        {
            if (State == GameState.GameOver) return;
            State = GameState.GameOver;
            ClearWorld();
            var ng = NetGame.I;
            var me = ng.Me;
            var ranked = ng.Ranked();
            bool won;
            if (ng.Teams) won = me != null && ng.TeamScore(me.team) >= ng.TeamScore(1 - me.team);
            else won = me != null && ranked.Count > 0 && ranked[0].id == me.id;
            int kills = me != null ? me.kills : 0;
            int coins = Mathf.Min(5, kills / 2) + (won ? 2 : 0);
            if (coins > 0) CollectCoin(coins);
            int prevLevel = Progression.Level;
            var unlocked = Progression.AddXP(RunXP + kills * 10 + (won ? 50 : 0));
            Sfx.Play(won ? "levelup" : "wave", 0.8f);
            UIManager.I.ShowMatchResults(won, coins, prevLevel, Progression.Level, unlocked);
        }

        public void MultiplayerDisconnected()
        {
            ClearWorld();
            State = GameState.Menu;
            UIManager.I.ShowLobby();
        }

        void Update()
        {
            TickSupplies();
            if (Combo > 0)
            {
                comboTimer -= Time.deltaTime;
                if (comboTimer <= 0f)
                {
                    Combo = 0;
                    UIManager.I.OnComboEnd();
                }
            }
#if UNITY_EDITOR
            // Editor test shortcuts: F9 = +1000 XP, F10 = +100 coins.
            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
            {
                Progression.AddXP(1000);
                UIManager.I.RefreshMenu();
                Debug.Log("[Aronex] +1000 XP. Level " + Progression.Level);
            }
            if (Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame)
            {
                Economy.AddCoins(100);
                UIManager.I.RefreshMenu();
                Debug.Log("[Aronex] +100 coins. Total " + Economy.Coins);
            }
#endif
        }
    }
}
