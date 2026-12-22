using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Aronex
{
    /// <summary>
    /// Multiplayer extras on top of NetGame:
    ///  - Start scan: the host's phone shows a sync picture; the other phones point their camera at it for ~2 s.
    ///    From where they see the picture and where the host's phone says it is, each phone lines up its room
    ///    space with the host's, so every phone agrees where every player stands (to ~20-30 cm). After that
    ///    everyone moves freely: each phone tracks itself and shares its position 20 times a second.
    ///    Any synced player can show the picture later so someone can re-sync.
    ///  - Host checks on every hit (team, shield, aim direction, fire rate).
    ///  - Health kits and ammo crates the host places around the room, at spots players have walked.
    /// </summary>
    public partial class NetGame
    {
        // ================= start scan (sync) =================

        public const float MarkerWidth = 0.05f;   // shown 5 cm wide on every phone
        public bool Synced { get; private set; }
        public bool ShowingMarker => Time.time < markerUntil;
        public bool Scanning => Time.time < scanUntil;
        public float SyncProgress => Mathf.Clamp01(syncSamples / (float)SyncNeeded);
        public string SyncFrom { get; private set; } = "";
        public int RejectedHits { get; private set; }

        const int SyncNeeded = 20;
        float markerUntil, scanUntil;
        int syncSamples;
        Vector2 yawSum;
        Vector3 originSum;
        ARTrackedImageManager images;
        bool libraryReady;
        static Texture2D markerTex;

        /// <summary>The sync picture: a fixed, high-contrast block pattern that image tracking locks on to well.</summary>
        public static Texture2D MarkerTexture()
        {
            if (markerTex != null) return markerTex;
            const int n = 512, cells = 12;
            var rnd = new System.Random(20261219);
            var grid = new bool[cells, cells];
            for (int y = 0; y < cells; y++) for (int x = 0; x < cells; x++) grid[x, y] = rnd.NextDouble() < 0.5;
            var px = new Color32[n * n];
            int border = n / 14;
            float cs = (n - 2f * border) / cells;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool black;
                    if (x < border || y < border || x >= n - border || y >= n - border) black = true;
                    else
                    {
                        int gx = Mathf.Min(cells - 1, (int)((x - border) / cs)), gy = Mathf.Min(cells - 1, (int)((y - border) / cs));
                        black = grid[gx, gy];
                        // corner rings make the picture's orientation obvious
                        float cx = (x - border) / cs, cy = (y - border) / cs;
                        float d = new Vector2(cx - 1.5f, cy - 1.5f).magnitude;
                        if (d < 1.5f) black = d > 0.7f && d < 1.2f ? false : true;
                    }
                    byte v = black ? (byte)0 : (byte)255;
                    px[y * n + x] = new Color32(v, v, v, 255);
                }
            markerTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = "AronexSync" };
            markerTex.SetPixels32(px);
            markerTex.Apply(false, false);
            return markerTex;
        }

        /// <summary>Show the sync picture on this phone for a while (host at the start, or anyone synced on request).</summary>
        public void ShowMarker(float seconds)
        {
            if (!Calibrated) return;
            markerUntil = Time.time + seconds;
        }

        public void StopMarker() => markerUntil = 0f;

        /// <summary>Look for another phone's sync picture with the camera.</summary>
#pragma warning disable CS0618   // CreateRuntimeLibrary / referenceLibrary setter: still supported in 6.7
        public void BeginSyncScan(float seconds)
        {
            scanUntil = Time.time + seconds;
            syncSamples = 0; yawSum = Vector2.zero; originSum = Vector3.zero;
            SyncFrom = "";
            if (ARRig.I == null || ARRig.I.Desktop) return;
            if (images == null)
            {
                var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
                if (origin == null) return;
                images = origin.GetComponent<ARTrackedImageManager>();
                // Without a picture library the manager switches itself off; it is turned on below once it has one.
                if (images == null) images = origin.gameObject.AddComponent<ARTrackedImageManager>();
            }
            if (!libraryReady)
            {
                try
                {
                    var lib = images.CreateRuntimeLibrary();
                    if (lib is MutableRuntimeReferenceImageLibrary m)
                    {
                        m.ScheduleAddImageWithValidationJob(MarkerTexture(), "aronex-sync", MarkerWidth);
                        images.referenceLibrary = m;
                        images.requestedMaxNumberOfMovingImages = 1;
                        libraryReady = true;
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("Sync picture tracking unavailable: " + e.Message); }
            }
            if (libraryReady) images.enabled = true;
        }

#pragma warning restore CS0618

        public void EndSyncScan()
        {
            scanUntil = 0f;
            if (images != null) images.enabled = false;
        }

        void SyncUpdate()
        {
            if (Scanning && images != null && images.enabled)
            {
                foreach (var img in images.trackables)
                {
                    if (img.trackingState != TrackingState.Tracking) continue;
                    // Whose screen is it? The player showing the picture (the host first).
                    Player shower = null;
                    foreach (var p in Players.Values)
                        if (p.id != MyId && p.showingMarker && Time.time - p.poseAt < 0.5f && (shower == null || p.id == 0)) shower = p;
                    if (shower == null) continue;
                    AddSyncSample(img.transform.position, img.transform.up, shower);
                }
            }
            else if (images != null && images.enabled && !Scanning) images.enabled = false;
        }

        /// <summary>
        /// One look at another phone's screen. The picture faces out of their screen, opposite their camera, so
        /// its direction in our room plus their camera direction in the shared room gives the turn between the two
        /// spaces; its position plus their position gives the offset.
        /// </summary>
        public void AddSyncSample(Vector3 markerWorld, Vector3 markerNormalWorld, Player shower)
        {
            Vector3 n = Vector3.ProjectOnPlane(markerNormalWorld, Vector3.up);
            if (n.sqrMagnitude < 0.05f) return;   // phone held flat: direction unclear
            float worldYaw = Quaternion.LookRotation(n.normalized).eulerAngles.y;
            float arenaYaw = shower.arenaYaw + 180f;
            float oy = worldYaw - arenaYaw;
            Vector3 A = new Vector3(shower.arenaPos.x, 0f, shower.arenaPos.z);
            Vector3 op = markerWorld - Quaternion.Euler(0f, oy, 0f) * A;
            yawSum += new Vector2(Mathf.Cos(oy * Mathf.Deg2Rad), Mathf.Sin(oy * Mathf.Deg2Rad));
            originSum += new Vector3(op.x, 0f, op.z);
            syncSamples++;
            SyncFrom = shower.name;
            if (syncSamples >= SyncNeeded)
            {
                originYaw = Mathf.Atan2(yawSum.y, yawSum.x) * Mathf.Rad2Deg;
                originPos = originSum / syncSamples;
                Calibrated = true;
                Synced = true;
                if (Me != null) Me.synced = true;
                EndSyncScan();
                RefreshPickupViews();
                Sfx.Play("levelup", 0.6f);
                Haptics.Medium();
                UIManager.I?.Toast("SYNCED WITH " + shower.name.ToUpper());
                SendReady();
            }
        }

        // ================= which player is that body on screen? =================

        /// <summary>
        /// The player whose shared position lines up best with the body seen on screen (teammates included, so
        /// they can be marked FRIENDLY and never hurt). Positions are shared only roughly, so when nobody lines up
        /// closely the player nearest in direction is taken, unless that is too far off to be them.
        /// </summary>
        public Player PlayerForBody(PeopleTracker.Body b, Camera cam)
        {
            Vector2 torso = (b.pt[PeopleTracker.LShoulder] + b.pt[PeopleTracker.RShoulder] + b.pt[PeopleTracker.LHip] + b.pt[PeopleTracker.RHip]) * 0.25f;
            Vector2 tPx = new Vector2(torso.x * Screen.width, torso.y * Screen.height);
            float L = PeopleTracker.TorsoPx(b);
            Vector3 rayDir = cam.ViewportPointToRay(new Vector3(torso.x, torso.y, 0f)).direction;
            float seenDist = PeopleTracker.Distance(b, cam);
            Player best = null, only = null, nearest = null;
            float bestD = float.MaxValue, nearestAng = float.MaxValue; int count = 0;
            foreach (var p in Players.Values)
            {
                if (p.id == MyId || !p.alive || p.avatar == null) continue;
                count++; only = p;
                Vector3 chest = p.avatar.transform.position + Vector3.down * 0.35f;   // phone is at eye height
                Vector3 v = cam.WorldToViewportPoint(chest);
                float d = v.z > 0.1f ? (new Vector2(v.x * Screen.width, v.y * Screen.height) - tPx).magnitude : 1e6f;
                // also consider the angle, for when the projected point is far off-screen
                float ang = Vector3.Angle(rayDir, chest - cam.transform.position);
                d = Mathf.Min(d, ang / Mathf.Max(1f, cam.fieldOfView) * Screen.height);
                // two players in the same direction: the one at the distance the body appears to be
                float far = Mathf.Abs(Vector3.Distance(cam.transform.position, chest) - seenDist);
                d += Mathf.Max(0f, far - 1f) * 0.05f * Screen.height;
                if (d < bestD) { bestD = d; best = p; }
                if (ang < nearestAng) { nearestAng = ang; nearest = p; }
            }
            if (count == 1) return nearestAng < 75f || !only.synced ? only : null;
            float allow = Mathf.Max(3f * L, 0.35f * Screen.height);
            if (best != null && bestD < allow) return best;
            return nearest != null && nearestAng < 50f ? nearest : null;
        }

        // ================= host: is this hit believable? =================

        bool HitPlausible(Player s, Player t, float dmg)
        {
            // Fire rate: no more damage per second than the shooter's guns can deal (with headshots and margin).
            if (Time.time - s.dmgWindowStart > 1f) { s.dmgWindowStart = Time.time; s.dmgWindow = 0f; }
            // (one second of the faster gun, all headshots, +20%, plus one extra shot for timing)
            var g = Weapons.Get(s.gun); var side = Weapons.Get(Weapons.Sidearm);
            float maxDps = (Mathf.Max(Weapons.MpDps(g), Weapons.MpDps(side)) * 1.5f + Mathf.Max(Weapons.MpDamage(g) * g.pellets, Weapons.MpDamage(side) * side.pellets)) * Weapons.HeadMult;
            if (s.dmgWindow + dmg > maxDps) return false;
            // Aim: the target must be roughly in front of the shooter (generous: positions are shared roughly).
            if (s.synced && t.synced && Time.time - s.poseAt < 1f && Time.time - t.poseAt < 1f)
            {
                Vector3 to = t.arenaPos - s.arenaPos; to.y = 0f;
                if (to.magnitude > 1.2f)
                {
                    float bearing = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(bearing, s.arenaYaw)) > 80f) return false;
                }
            }
            s.dmgWindow += dmg;
            return true;
        }

        // ================= pickups (health kits and ammo around the room) =================

        public enum PickupKind : byte { Health, Ammo }

        public class Pickup
        {
            public int id;
            public PickupKind kind;
            public Vector3 arena;
            public MpPickup view;
        }

        public readonly Dictionary<int, Pickup> Pickups = new Dictionary<int, Pickup>();
        readonly List<Vector3> visited = new List<Vector3>();   // host: spots players have stood (walkable)
        int nextPickupId = 1;
        float nextPickupCheck;
        public const float HealAmount = MaxHp * 0.5f;

        void RecordVisited(Vector3 arena)
        {
            if (!IsHost) return;
            arena.y = 0f;
            foreach (var v in visited) if ((v - arena).sqrMagnitude < 0.36f) return;   // keep points 60 cm apart
            visited.Add(arena);
            if (visited.Count > 300) visited.RemoveAt(0);
        }

        void PickupsHostTick()
        {
            if (Time.time < nextPickupCheck) return;
            nextPickupCheck = Time.time + 4f;
            int players = Players.Count;
            int wantEach = players <= 2 ? 1 : players <= 4 ? 2 : 3;
            int health = 0, ammo = 0;
            foreach (var p in Pickups.Values) if (p.kind == PickupKind.Health) health++; else ammo++;
            if (health < wantEach) HostSpawnPickup(PickupKind.Health);
            else if (ammo < wantEach) HostSpawnPickup(PickupKind.Ammo);
        }

        /// <summary>A spot players have walked, at least 2 m from everyone, so you have to go and get it.</summary>
        bool PickSpot(out Vector3 spot)
        {
            spot = Vector3.zero;
            if (visited.Count < 4) return false;
            float best = -1f;
            for (int k = 0; k < 24; k++)
            {
                var v = visited[Random.Range(0, visited.Count)];
                float nearest = 99f;
                foreach (var p in Players.Values) if (Time.time - p.poseAt < 2f) nearest = Mathf.Min(nearest, Vector2.Distance(new Vector2(v.x, v.z), new Vector2(p.arenaPos.x, p.arenaPos.z)));
                foreach (var pk in Pickups.Values) nearest = Mathf.Min(nearest, Vector3.Distance(v, pk.arena) + 0.5f);
                if (nearest > best) { best = nearest; spot = v; }
            }
            return best >= 1.2f;
        }

        void HostSpawnPickup(PickupKind kind)
        {
            if (!PickSpot(out var spot)) return;
            var pk = new Pickup { id = nextPickupId++, kind = kind, arena = spot };
            Pickups[pk.id] = pk;
            ShowPickup(pk);
            var p = new Pkt(Msg.Pickup, MyId, NextSeq());
            p.W.Write(pk.id); p.W.Write((byte)kind); p.V(spot);
            Broadcast(p.Bytes, true);
        }

        /// <summary>Play-test hook: put a pickup at an exact spot.</summary>
        public void HostSpawnPickupAt(PickupKind kind, Vector3 arena)
        {
            if (!IsHost) return;
            var pk = new Pickup { id = nextPickupId++, kind = kind, arena = arena };
            Pickups[pk.id] = pk;
            ShowPickup(pk);
            var p = new Pkt(Msg.Pickup, MyId, NextSeq());
            p.W.Write(pk.id); p.W.Write((byte)kind); p.V(arena);
            Broadcast(p.Bytes, true);
        }

        void ReadPickup(BinaryReader r)
        {
            int id = r.ReadInt32(); var kind = (PickupKind)r.ReadByte(); var pos = Pkt.ReadV(r);
            if (Pickups.ContainsKey(id)) return;
            var pk = new Pickup { id = id, kind = kind, arena = pos };
            Pickups[id] = pk;
            ShowPickup(pk);
        }

        void ShowPickup(Pickup pk)
        {
            if (!Calibrated) return;
            pk.view = MpPickup.Create(pk, FromArena(new Vector3(pk.arena.x, 0f, pk.arena.z)));
        }

        /// <summary>We walked onto a pickup: ask the host (first one there gets it).</summary>
        public void RequestTake(int id)
        {
            if (IsHost) { HostTake(Me, id); return; }
            var p = new Pkt(Msg.Take, MyId, NextSeq());
            p.W.Write(id);
            SendReliable(p.Bytes, hostEp);
        }

        void HostTake(Player taker, int id)
        {
            if (taker == null || !taker.alive || !Pickups.TryGetValue(id, out var pk)) return;
            if (pk.kind == PickupKind.Health)
            {
                if (taker.hp >= MaxHp - 0.5f) return;   // full health: leave it for someone else
                taker.hp = Mathf.Min(MaxHp, taker.hp + HealAmount);
            }
            Pickups.Remove(id);
            var p = new Pkt(Msg.PickupGone, MyId, NextSeq());
            p.W.Write(id); p.W.Write(taker.id); p.W.Write((byte)pk.kind);
            Broadcast(p.Bytes, true);
            OnPickupGone(pk, taker.id);
            SendLobby();
        }

        void ReadPickupGone(BinaryReader r)
        {
            int id = r.ReadInt32(); byte taker = r.ReadByte(); var kind = (PickupKind)r.ReadByte();
            if (!Pickups.TryGetValue(id, out var pk)) pk = new Pickup { id = id, kind = kind };
            Pickups.Remove(id);
            OnPickupGone(pk, taker);
        }

        void OnPickupGone(Pickup pk, byte taker)
        {
            if (pk.view != null) pk.view.Collected(taker == MyId);
            if (taker != MyId) return;
            if (pk.kind == PickupKind.Ammo)
            {
                var pw = PlayerWeapon.I;
                int got = pw.AddAmmo(pw.NeededAmmo, 2f);
                got += pw.AddAmmo(pw.Def.ammo, 1f);
                UIManager.I.Toast("+" + got + " ROUNDS");
                Sfx.Play("magin", 0.8f);
            }
            else
            {
                UIManager.I.Toast("+" + (int)HealAmount + " HEALTH");
                UIManager.I.HealFlash();
                Sfx.Play("levelup", 0.5f, 1.2f);
            }
            Haptics.Light();
        }

        /// <summary>Put every pickup where it belongs in this phone's room space (after syncing).</summary>
        void RefreshPickupViews()
        {
            foreach (var pk in Pickups.Values)
            {
                if (pk.view != null) pk.view.transform.position = FromArena(new Vector3(pk.arena.x, 0f, pk.arena.z));
                else ShowPickup(pk);
            }
        }

        void ClearPickups()
        {
            foreach (var pk in Pickups.Values) if (pk.view != null) Destroy(pk.view.gameObject);
            Pickups.Clear();
            visited.Clear();
        }
    }
}
