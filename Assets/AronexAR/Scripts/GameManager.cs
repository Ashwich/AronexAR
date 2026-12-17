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
        int returning;            // enemies that lost the player and will come back
        float nextReturn, nextCrate, crateRequestAt = -1f;

        /// <summary>An enemy lost the player's trail and left; it returns a little later, so running away buys time but doesn't win the wave.</summary>
        public void EnemyGaveUp(Enemy e)
        {
            Enemies.Remove(e);
            if (State != GameState.Playing) return;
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
                returning--;
                nextReturn = Time.time + Random.Range(2f, 4f);
                if (Mode == GameMode.ZombieSurvival) SpawnZombie(Random.Range(0, 5)); else SpawnDrone();
            }
            // Supply crates: one every ~40 s, sooner when nearly out of ammo.
            var pw = PlayerWeapon.I;
            bool low = pw.TotalAmmo < pw.Def.mag;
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
            returning = 0; crateRequestAt = -1f;
            PlayerWeapon.I.SetLoadout(Economy.Equipped);
            State = GameState.Scanning;
            UIManager.I.ShowScanning();
            ARRig.I.BeginFloorScan(OnFloorFound);
        }

        void OnFloorFound(float y)
        {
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
                                   zombies ? "THE DEAD ARE RISING" : "HOSTILE DRONES INBOUND");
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
                if (z) SpawnZombie(i); else SpawnDrone();
                yield return new WaitForSeconds(interval);
            }
        }

        /// <summary>A point on the floor in front of the player (within +/- arc degrees).</summary>
        Vector3 SpawnPoint(float minDist, float maxDist, float arc)
        {
            // Somewhere in front of the player that they can actually see: never behind a real wall or in furniture.
            var cam = ARRig.I.Cam.transform;
            Vector3 fwd = cam.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd = Quaternion.Euler(0f, Random.Range(-arc, arc), 0f) * fwd.normalized;
            return World.OpenPoint(cam.position, fwd, minDist, maxDist, FloorY, arc);
        }

        void SpawnZombie(int index)
        {
            var kind = ZombieKind.Walker;
            if (Wave >= 3 && index % 5 == 4) kind = ZombieKind.Brute;
            else if (Wave >= 2 && Random.value < 0.3f) kind = ZombieKind.Runner;
            Zombie.Spawn(SpawnPoint(3.5f, 6f, 70f), kind, Wave);
        }

        void SpawnDrone()
        {
            var p = SpawnPoint(4.5f, 7.5f, 80f);
            p.y = FloorY + Random.Range(1.8f, 2.6f);
            Drone.Spawn(p, Wave);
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
            foreach (var p in FindObjectsByType<Projectile>()) Destroy(p.gameObject);
            foreach (var c in FindObjectsByType<Coin>()) Destroy(c.gameObject);
            foreach (var a in FindObjectsByType<AmmoBox>()) Destroy(a.gameObject);
            returning = 0;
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
            Mode = GameMode.Multiplayer;
            State = GameState.Menu;
            UIManager.I.ShowLobby();
        }

        /// <summary>Host pressed START: scan the floor (once) then set the shared start point.</summary>
        public void MultiplayerSetup()
        {
            NetGame.I.StopBrowsing();
            Mode = GameMode.Multiplayer;
            Wave = 0; Score = 0; Kills = 0; Combo = 0; RunXP = 0; RunCoins = 0;
            PlayerWeapon.I.SetLoadout(Economy.Equipped);
            State = GameState.Scanning;
            UIManager.I.ShowScanning();
            ARRig.I.BeginFloorScan(OnFloorFound);
        }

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
