using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Multiplayer AR laser tag over local Wi-Fi or a phone hotspot (no internet, no accounts).
    /// One phone hosts; the others find it automatically or join by IP. The host keeps the score and health.
    /// Shared space: the host taps START and a 10 s countdown runs on every phone. Everyone stands next to the
    /// host facing the same way; when it ends each phone takes where it is as the shared start point.
    /// </summary>
    public partial class NetGame : MonoBehaviour
    {
        public static NetGame I { get; private set; }
        public const int Proto = 8;
        public const float CountdownSeconds = 10f, CancelLock = 3f, DropAfter = 15f;
        public const float RespawnDelay = 5f, SpawnShield = 2f;
        /// <summary>Multiplayer health: high, so a fight lasts (about 45 rifle hits to the body).</summary>
        public const float MaxHp = 1000f;

        /// <summary>Seconds between position updates sent to the others (30 per second).</summary>
        public const float PoseInterval = 1f / 30f;
        /// <summary>Match clock: long enough for the kill target (team deathmatch to 40 gets 10 minutes).</summary>
        public float MatchSeconds => Mathf.Clamp(KillLimit * 15f, 300f, 1200f);

        public enum Phase : byte { Lobby, Setup, Countdown, Match, Results }

        public class Player
        {
            public byte id, team;
            public string name = "", gun = Weapons.Sidearm;
            public int kills, deaths;
            public float hp = MaxHp;
            public bool alive = true, ready;
            public IPEndPoint ep;
            public float lastSeen, respawnAt, shieldUntil;
            public RemotePlayer avatar;
            public byte hitBy = 255;    // who hit this player last (for the "shot from there" arrow)
            public bool hitHead;
            // where they are in the shared room (arena) space, from their pose messages
            public Vector3 arenaPos; public float arenaYaw, arenaPitch, poseAt = -99f;
            public bool showingMarker, synced;
            // our own shots, shown at once before the host confirms (instant hits)
            public float predHp = 999f, predUntil;
            // host: damage this shooter dealt in the last second (fire-rate check)
            public float dmgWindow, dmgWindowStart;
            public float ShownHp => Time.time < predUntil ? Mathf.Min(hp, predHp) : hp;
        }

        public class Room
        {
            public IPEndPoint ep;
            public string name;
            public int count;
            public bool open;
            public float seen;
        }

        public static bool Active => I != null && I.InSession && GameManager.I != null &&
                                     GameManager.I.Mode == GameMode.Multiplayer && GameManager.I.State == GameState.Playing;

        public bool InSession { get; private set; }
        public bool IsHost { get; private set; }
        public byte MyId { get; private set; }
        public Phase CurPhase { get; private set; }
        public bool Teams { get; private set; }
        public int KillLimit { get; private set; } = 30;
        public float TimeLeft { get; private set; }
        public bool Calibrated { get; private set; }
        public string Status { get; set; } = "";
        public string MyName { get; set; }
        public string RoomCode => NetTransport.RoomCode(NetTransport.LocalIP());
        public float CountdownEnd { get; private set; }
        public readonly SortedDictionary<byte, Player> Players = new SortedDictionary<byte, Player>();
        public readonly List<Room> Rooms = new List<Room>();
        public readonly List<string> Feed = new List<string>();

        NetTransport game, disc;
        float lastProbe = -99f;
        List<IPAddress> sweep;
        int sweepIdx;
        IPEndPoint hostEp;
        ushort seq = 1;
        float lastLobby, lastPose, lastBeacon, lastFromHost, matchEndAt, lastAlive;
        readonly HashSet<int> seen = new HashSet<int>();
        readonly Queue<int> seenOrder = new Queue<int>();
        struct Resend { public byte[] data; public IPEndPoint ep; public float at; public int left; }
        readonly List<Resend> resends = new List<Resend>();
        Vector3 originPos;
        float originYaw;
        byte nextId = 1;

        void Awake()
        {
            I = this;
            MyName = PlayerPrefs.GetString("aronex_name", "Player" + Random.Range(100, 999));
        }

        // ================= arena space =================

        public void SetStartPoint()
        {
            var cam = ARRig.I.Cam.transform;
            originPos = cam.position;
            Vector3 f = cam.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.001f) f = Vector3.forward;
            originYaw = Quaternion.LookRotation(f.normalized).eulerAngles.y;
            Calibrated = true;
            if (IsHost && Me != null) Me.synced = true;   // the host's room space is the shared one
            VFX.FloorPulse(new Vector3(originPos.x, GameManager.I.FloorY, originPos.z));
            RefreshPickupViews();
            SendReady();
        }

        public Vector3 ToArena(Vector3 w)
        {
            Vector3 d = Quaternion.Euler(0f, -originYaw, 0f) * (w - originPos);
            d.y = w.y - GameManager.I.FloorY;
            return d;
        }

        public Vector3 FromArena(Vector3 a)
        {
            Vector3 d = Quaternion.Euler(0f, originYaw, 0f) * new Vector3(a.x, 0f, a.z);
            Vector3 w = originPos + d;
            w.y = GameManager.I.FloorY + a.y;
            return w;
        }

        public Vector3 DirToArena(Vector3 v) => Quaternion.Euler(0f, -originYaw, 0f) * v;
        public Vector3 DirFromArena(Vector3 v) => Quaternion.Euler(0f, originYaw, 0f) * v;
        public float YawToArena(float y) => y - originYaw;
        public float YawFromArena(float y) => y + originYaw;

        // ================= session control =================

        public void SaveName(string n)
        {
            n = (n ?? "").Trim();
            if (n.Length == 0) return;
            if (n.Length > 14) n = n.Substring(0, 14);
            MyName = n;
            PlayerPrefs.SetString("aronex_name", n);
        }

        public void StartBrowsing()
        {
            if (disc != null) return;
            NetTransport.AcquireMulticast();
            disc = new NetTransport();
            if (!disc.Open(NetTransport.DiscoveryPort) && !disc.Open(0)) { disc = null; Status = "Room search unavailable. Enter the room code instead."; }
            else Status = "Looking for games near you...";
            lastProbe = -99f;
        }

        public void StopBrowsing()
        {
            disc?.Dispose();
            disc = null;
            Rooms.Clear();
        }

        public bool Host()
        {
            Leave();
            game = new NetTransport();
            if (!game.Open(NetTransport.GamePort)) { game = null; Status = "Could not open the game port. Close other apps and try again."; return false; }
            IsHost = true;
            InSession = true;
            MyId = 0;
            nextId = 1;
            Players.Clear();
            Players[0] = new Player { id = 0, name = MyName, gun = Economy.Equipped.id, lastSeen = Time.time };
            CurPhase = Phase.Lobby;
            Calibrated = false;
            Status = "Your game is open. Friends on the same Wi-Fi, or connected to your hotspot, will see \"" + MyName + "\" and can tap JOIN.";
            Feed.Clear();
            return true;
        }

        public void Join(IPEndPoint ep)
        {
            Leave();
            game = new NetTransport();
            if (!game.Open(0)) { game = null; Status = "Network error."; return; }
            IsHost = false;
            hostEp = ep;
            MyId = 255;
            Players.Clear();
            Calibrated = false;
            Feed.Clear();
            lastFromHost = Time.time;
            var room = Rooms.Find(x => x.ep.Equals(ep));
            Status = "Joining " + (room != null ? room.name : "game") + "...";
            var p = new Pkt(Msg.Join, 255, NextSeq());
            p.W.Write(Proto); p.W.Write(MyName); p.W.Write(Economy.Equipped.id);
            SendReliable(p.Bytes, ep);
        }

        public bool JoinIP(string text)
        {
            var ip = NetTransport.FromRoomCode(text);
            if (ip == null) { Status = "That room code isn't right. It has 4 letters/numbers, shown on the host's screen."; return false; }
            Join(new IPEndPoint(ip, NetTransport.GamePort));
            return true;
        }

        public void Leave()
        {
            if (game != null && InSession)
            {
                var p = new Pkt(Msg.Leave, MyId, 0).Bytes;
                if (IsHost) foreach (var pl in Players.Values) { if (pl.id != 0) game.Send(pl.ep, p); }
                else game.Send(hostEp, p);
            }
            game?.Dispose();
            game = null;
            foreach (var pl in Players.Values) if (pl.avatar != null) Destroy(pl.avatar.gameObject);
            Players.Clear();
            InSession = false;
            IsHost = false;
            resends.Clear();
            CurPhase = Phase.Lobby;
        }

        void OnDestroy() { Leave(); StopBrowsing(); NetTransport.ReleaseMulticast(); }
        void OnApplicationQuit() { Leave(); StopBrowsing(); }

        public Player Me => Players.TryGetValue(MyId, out var p) ? p : null;
        public bool SameTeam(Player other) => Teams && Me != null && other != null && other.team == Me.team;
        public static Color TeamColor(int team) => team == 0 ? Palette.Cyan : Palette.Magenta;

        // ================= host commands =================

        public void HostSetTeams(bool on)
        {
            if (!IsHost || CurPhase != Phase.Lobby) return;
            Teams = on;
            AssignTeams();
            SendLobby();
        }

        public void HostCycleKillLimit()
        {
            if (!IsHost) return;
            int[] steps = { 10, 20, 30, 40, 50, 75, 100 };
            int i = System.Array.FindIndex(steps, x => x > KillLimit);
            KillLimit = i < 0 ? steps[0] : steps[i];
            SendLobby();
        }

        /// <summary>Host: kill target up or down by 5 (team deathmatch: the first team to reach it wins).</summary>
        public void HostStepKillLimit(int d)
        {
            if (!IsHost) return;
            KillLimit = Mathf.Clamp(KillLimit + d, 5, 150);
            SendLobby();
        }

        /// <summary>Splits everyone evenly (host "BALANCE" and when team mode is switched on).</summary>
        void AssignTeams()
        {
            int i = 0;
            foreach (var p in Players.Values) p.team = (byte)(Teams ? i++ % 2 : 0);
        }

        int TeamCount(int team) { int n = 0; foreach (var p in Players.Values) if (p.team == team) n++; return n; }

        public const int TeamMax = 4;

        public void HostBalance() { if (IsHost && CurPhase == Phase.Lobby) { AssignTeams(); SendLobby(); } }

        void HostSetTeam(Player p, byte team)
        {
            if (!Teams || CurPhase != Phase.Lobby || team > 1 || p.team == team) return;
            if (TeamCount(team) >= TeamMax) return;
            p.team = team;
            SendLobby();
        }

        /// <summary>Ask to play on the other team (lobby, team mode).</summary>
        public void SwitchTeam()
        {
            var me = Me;
            if (me == null || !Teams) return;
            byte want = (byte)(1 - me.team);
            if (IsHost) { HostSetTeam(me, want); return; }
            var p = new Pkt(Msg.Team, MyId, NextSeq());
            p.W.Write(want);
            SendReliable(p.Bytes, hostEp);
        }

        /// <summary>Lobby -> a 10 second countdown on every phone, then the match.</summary>
        public void HostStartSetup()
        {
            if (!IsHost || CurPhase == Phase.Countdown || CurPhase == Phase.Match) return;
            foreach (var p in Players.Values) { p.kills = p.deaths = 0; p.hp = MaxHp; p.alive = true; p.ready = false; }
            CountdownEnd = Time.time + CountdownSeconds;
            SetPhase(Phase.Countdown);
        }

        /// <summary>Seconds left before the match starts (0 when no countdown is running).</summary>
        public float CountdownLeft => CurPhase == Phase.Countdown ? Mathf.Max(0f, CountdownEnd - Time.time) : 0f;

        /// <summary>The host can stop the countdown until its last 3 seconds.</summary>
        public bool CanCancel => IsHost && CurPhase == Phase.Countdown && CountdownLeft > CancelLock;

        public void HostCancelCountdown()
        {
            if (!CanCancel) return;
            SetPhase(Phase.Lobby);
        }

        /// <summary>Results -> back to the lobby so players can change settings, join or leave.</summary>
        public void HostBackToLobby()
        {
            if (!IsHost) return;
            foreach (var p in Players.Values) { p.kills = p.deaths = 0; p.ready = false; }
            SetPhase(Phase.Lobby);
        }

        /// <summary>Starts the countdown (kept for callers of the old two-step start).</summary>
        public void HostBeginMatch() => HostStartSetup();

        public bool AllReady
        {
            get
            {
                foreach (var p in Players.Values) if (!p.ready) return false;
                return true;
            }
        }

        void SetPhase(Phase ph)
        {
            CurPhase = ph;
            if (ph == Phase.Match) { matchEndAt = Time.time + MatchSeconds; TimeLeft = MatchSeconds; }
            var p = new Pkt(Msg.Phase, MyId, NextSeq());
            p.W.Write((byte)ph);
            p.W.Write(ph == Phase.Countdown ? CountdownEnd - Time.time : MatchSeconds);
            Broadcast(p.Bytes, true);
            SendLobby();
            OnPhase(ph, ph == Phase.Countdown ? CountdownEnd - Time.time : MatchSeconds);
        }

        void OnPhase(Phase ph, float t)
        {
            CurPhase = ph;
            switch (ph)
            {
                case Phase.Lobby:
                    ARRig.I.SetPeopleDetection(false);
                    StopMarker(); EndSyncScan(); ClearPickups(); Synced = false;
                    if (PeopleTracker.I != null) PeopleTracker.I.Active = false;
                    Calibrated = false;
                    GameManager.I.MultiplayerLobby();
                    break;
                case Phase.Setup:
                case Phase.Countdown:
                    ARRig.I.SetPeopleDetection(true);   // it takes a moment to start
                    PeopleTracker.Create();
                    PeopleTracker.I.Active = true;
                    CountdownEnd = Time.time + t;
                    Calibrated = false;
                    ClearPickups();
                    GameManager.I.MultiplayerCountdown();
                    // The host's room space is everyone's: the host fixes it now and shows the sync picture;
                    // everyone else points their phone at the host's screen for ~2 seconds.
                    if (IsHost) { SetStartPoint(); ShowMarker(t + 1f); }
                    else BeginSyncScan(t + 2f);
                    break;
                case Phase.Match:
                    ARRig.I.SetPeopleDetection(true);
                    PeopleTracker.Create();
                    PeopleTracker.I.Active = true;
                    if (!IsHost) { matchEndAt = Time.time + t; TimeLeft = t; }
                    Feed.Clear();
                    foreach (var p in Players.Values) { p.kills = p.deaths = 0; p.hp = MaxHp; p.alive = true; }
                    GameManager.I.MultiplayerFloorNow();
                    StopMarker();
                    if (!IsHost && !Synced)
                    {
                        EndSyncScan();
                        SetStartPoint();   // no sync: fall back to "this phone stands where the host started"
                        UIManager.I.Toast("NOT SYNCED  -  pause > SYNC and scan a teammate's screen");
                    }
                    GameManager.I.MultiplayerBegin();
                    break;
                case Phase.Results:
                    if (PeopleTracker.I != null) PeopleTracker.I.Active = false;
                    StopMarker(); EndSyncScan(); ClearPickups();
                    GameManager.I.MultiplayerEnd();
                    break;
            }
        }

        // ================= gameplay events (local -> network) =================

        public void SendShotFx(Vector3 from, Vector3 to)
        {
            if (!InSession) return;
            var p = new Pkt(Msg.Shot, MyId, 0);
            p.V(ToArena(from)).V(ToArena(to));
            p.W.Write(Economy.Equipped.id);
            ToOthers(p.Bytes, false);
        }

        public void SendGrenade(Vector3 pos, Vector3 vel)
        {
            if (!InSession) return;
            var p = new Pkt(Msg.Grenade, MyId, NextSeq());
            p.V(ToArena(pos)).V(DirToArena(vel));
            ToOthers(p.Bytes, true);
        }

        /// <summary>Our bullet hit another player's hitbox.</summary>
        public void ReportHit(byte target, float dmg, bool head)
        {
            if (!InSession || CurPhase != Phase.Match) return;
            if (IsHost) ApplyHit(MyId, target, dmg, head);
            else
            {
                var p = new Pkt(Msg.Hit, MyId, NextSeq());
                p.W.Write(MyId); p.W.Write(target); p.W.Write(dmg); p.W.Write(head);
                SendReliable(p.Bytes, hostEp);
            }
        }

        /// <summary>A grenade (ours or someone else's) exploded next to us.</summary>
        public void TakeGrenadeDamage(int owner, float dmg)
        {
            if (!InSession || CurPhase != Phase.Match || MyId == 255) return;
            byte shooter = owner >= 0 && owner < 255 ? (byte)owner : MyId;
            var sp = Players.TryGetValue(shooter, out var s) ? s : null;
            if (shooter != MyId && SameTeam(sp)) return;
            if (IsHost) ApplyHit(shooter, MyId, dmg, false);
            else
            {
                var p = new Pkt(Msg.Hit, MyId, NextSeq());
                p.W.Write(shooter); p.W.Write(MyId); p.W.Write(dmg); p.W.Write(false);
                SendReliable(p.Bytes, hostEp);
            }
        }

        void SendReady()
        {
            if (!InSession) return;
            if (IsHost) { if (Players.TryGetValue(0, out var me)) me.ready = true; SendLobby(); return; }
            var p = new Pkt(Msg.Ready, MyId, NextSeq());
            p.W.Write(Calibrated);
            p.W.Write(Synced);
            SendReliable(p.Bytes, hostEp);
        }

        /// <summary>
        /// The other player the shooter is most likely looking at: the alive opponent closest to the aim line
        /// (positions are only roughly shared, so the nearest by angle wins). Null if there is none.
        /// </summary>
        public Player TargetInView(Vector3 eye, Vector3 aim, float maxAngle = 180f)
        {
            Player best = null; float bestAng = maxAngle;
            foreach (var p in Players.Values)
            {
                if (p.id == MyId || !p.alive || SameTeam(p)) continue;
                float ang = p.avatar != null ? Vector3.Angle(aim, p.avatar.transform.position + Vector3.up * 1.2f - eye) : 90f;
                if (ang < bestAng) { bestAng = ang; best = p; }
            }
            return best;
        }

        /// <summary>A shot that the camera saw land on a real person. False if it can't count (dead, shielded...).</summary>
        public bool ShootPerson(Player target, float dmg, bool head = false)
        {
            if (target == null || !target.alive || CurPhase != Phase.Match) return false;
            if (SameTeam(target)) return false;
            if (Time.time < target.shieldUntil) return false;
            ReportHit(target.id, dmg, head);
            target.predHp = Mathf.Min(target.ShownHp, MaxHp * 2f) - dmg;   // show it at once; the host confirms
            target.predUntil = Time.time + 0.6f;
            return true;
        }

        /// <summary>The player who last hit this phone's player, or null.</summary>
        public Player HitByForMe(out bool head)
        {
            var me = Me; head = me != null && me.hitHead;
            return me != null && me.hitBy != 255 && me.hitBy != MyId && Players.TryGetValue(me.hitBy, out var p) ? p : null;
        }

        // ================= host authority =================

        void ApplyHit(byte shooter, byte target, float dmg, bool head)
        {
            if (!Players.TryGetValue(target, out var t) || !t.alive || Time.time < t.shieldUntil) return;
            Players.TryGetValue(shooter, out var s);
            if (s != null && shooter != target && Teams && s.team == t.team) return;
            if (s != null && shooter != target && !HitPlausible(s, t, dmg)) { RejectedHits++; return; }
            t.hp -= Mathf.Clamp(dmg, 0f, MaxHp);
            t.hitBy = shooter; t.hitHead = head;
            if (t.hp <= 0f)
            {
                t.hp = 0f;
                t.alive = false;
                t.deaths++;
                t.respawnAt = Time.time + RespawnDelay;
                if (s != null && shooter != target) s.kills++;
                var p = new Pkt(Msg.Kill, MyId, NextSeq());
                p.W.Write(shooter); p.W.Write(target); p.W.Write(head);
                Broadcast(p.Bytes, true);
                OnKill(shooter, target, head);
                if (s != null && s.kills >= KillLimit && !Teams) { SendLobby(); SetPhase(Phase.Results); return; }
                if (Teams)
                {
                    int score = 0;
                    foreach (var pl in Players.Values) if (s != null && pl.team == s.team) score += pl.kills;
                    if (score >= KillLimit) { SendLobby(); SetPhase(Phase.Results); return; }
                }
            }
            SendLobby();
        }

        void HostTick()
        {
            if (CurPhase == Phase.Countdown && Time.time >= CountdownEnd) SetPhase(Phase.Match);
            if (CurPhase == Phase.Match)
            {
                TimeLeft = Mathf.Max(0f, matchEndAt - Time.time);
                foreach (var p in Players.Values)
                {
                    if (!p.alive && Time.time >= p.respawnAt)
                    {
                        p.alive = true;
                        p.hp = MaxHp;
                        p.shieldUntil = Time.time + SpawnShield;
                        var r = new Pkt(Msg.Respawn, MyId, NextSeq());
                        r.W.Write(p.id);
                        Broadcast(r.Bytes, true);
                        OnRespawn(p.id);
                        SendLobby();
                    }
                }
                if (TimeLeft <= 0f) SetPhase(Phase.Results);
            }
            // Drop players we haven't heard from.
            var gone = new List<byte>();
            foreach (var p in Players.Values) if (p.id != 0 && Time.time - p.lastSeen > DropAfter) gone.Add(p.id);
            foreach (var id in gone) RemovePlayer(id, " lost connection");
            if (Time.time - lastLobby > (CurPhase == Phase.Match ? 0.5f : 1f)) SendLobby();
            if (Time.time - lastBeacon > 1f && CurPhase == Phase.Lobby) SendBeacon();
        }

        void SendBeacon()
        {
            lastBeacon = Time.time;
            var data = BeaconBytes();
            foreach (var a in NetTransport.BroadcastAddresses()) game.Send(new IPEndPoint(a, NetTransport.DiscoveryPort), data);
        }

        byte[] BeaconBytes()
        {
            var p = new Pkt(Msg.Beacon, 0, 0);
            p.W.Write("ARNX"); p.W.Write(Proto); p.W.Write(MyName); p.W.Write((byte)Players.Count);
            p.W.Write(CurPhase == Phase.Lobby);
            return p.Bytes;
        }

        /// <summary>Joiner side: ask the network who is hosting (broadcast + hotspot gateway + a sweep of this /24).</summary>
        void SendProbes()
        {
            lastProbe = Time.time;
            if (disc == null) return;
            var data = new Pkt(Msg.Probe, 255, 0).Bytes;
            foreach (var a in NetTransport.BroadcastAddresses()) disc.Send(new IPEndPoint(a, NetTransport.GamePort), data);
            var gw = NetTransport.Gateway();
            if (gw != null) disc.Send(new IPEndPoint(gw, NetTransport.GamePort), data);
            // The full sweep is 254 tiny packets; spread it over a few frames.
            if (sweep == null || sweepIdx >= sweep.Count) { sweep = NetTransport.Subnet(); sweepIdx = 0; }
        }

        void SweepTick()
        {
            if (disc == null || sweep == null) return;
            var data = new Pkt(Msg.Probe, 255, 0).Bytes;
            for (int n = 0; n < 40 && sweepIdx < sweep.Count; n++, sweepIdx++)
                disc.Send(new IPEndPoint(sweep[sweepIdx], NetTransport.GamePort), data);
        }

        void SendLobby()
        {
            if (!IsHost || game == null) return;
            lastLobby = Time.time;
            var p = new Pkt(Msg.Lobby, 0, 0);
            p.W.Write((byte)CurPhase); p.W.Write(Teams); p.W.Write((byte)KillLimit); p.W.Write(TimeLeft);
            p.W.Write((byte)Players.Count);
            foreach (var pl in Players.Values)
            {
                p.W.Write(pl.id); p.W.Write(pl.name); p.W.Write(pl.team); p.W.Write((short)pl.kills); p.W.Write((short)pl.deaths);
                p.W.Write((ushort)Mathf.CeilToInt(pl.hp)); p.W.Write(pl.alive); p.W.Write(pl.ready); p.W.Write(pl.gun);
                p.W.Write(pl.hitBy); p.W.Write(pl.hitHead); p.W.Write(pl.synced || pl.id == 0);
            }
            Broadcast(p.Bytes, false);
            SyncLocalHealth();
        }

        void RemovePlayer(byte id, string why)
        {
            if (!Players.TryGetValue(id, out var p)) return;
            if (p.avatar != null) Destroy(p.avatar.gameObject);
            Players.Remove(id);
            AddFeed(p.name + why);
            SendLobby();
        }

        // ================= send helpers =================

        ushort NextSeq() { seq++; if (seq == 0) seq = 1; return seq; }

        void SendReliable(byte[] d, IPEndPoint ep)
        {
            game?.Send(ep, d);
            resends.Add(new Resend { data = d, ep = ep, at = Time.unscaledTime + 0.06f, left = 2 });
        }

        void Broadcast(byte[] d, bool reliable)
        {
            if (!IsHost) return;
            foreach (var p in Players.Values)
            {
                if (p.id == 0 || p.ep == null) continue;
                if (reliable) SendReliable(d, p.ep); else game.Send(p.ep, d);
            }
        }

        /// <summary>From anyone to everyone else (clients go through the host).</summary>
        void ToOthers(byte[] d, bool reliable)
        {
            if (IsHost) Broadcast(d, reliable);
            else if (reliable) SendReliable(d, hostEp);
            else game?.Send(hostEp, d);
        }

        // ================= update / receive =================

        void Update()
        {
            for (int i = resends.Count - 1; i >= 0; i--)
            {
                var r = resends[i];
                if (Time.unscaledTime < r.at) continue;
                game?.Send(r.ep, r.data);
                r.left--;
                r.at = Time.unscaledTime + 0.09f;
                if (r.left <= 0) resends.RemoveAt(i); else resends[i] = r;
            }

            if (disc != null)
            {
                while (disc.Inbox.TryDequeue(out var kv)) HandleBeacon(kv.Key, kv.Value);
                Rooms.RemoveAll(r => Time.time - r.seen > 6f);
                if (!InSession && Time.time - lastProbe > 2.5f) SendProbes();
                SweepTick();
            }
            if (game == null) return;
            int guard = 0;
            while (guard++ < 400 && game != null && game.Inbox.TryDequeue(out var kv))
            {
                try { Handle(kv.Key, kv.Value); }
                catch (System.Exception e) { Debug.LogWarning("[Aronex] Bad packet: " + e.Message); }
            }
            if (!InSession) return;

            if (IsHost) HostTick();
            else
            {
                if (CurPhase == Phase.Match) TimeLeft = Mathf.Max(0f, matchEndAt - Time.time);
                // "Still here" once a second, in every phase: the host drops players it stops hearing from.
                if (MyId != 255 && hostEp != null && Time.unscaledTime - lastAlive > 1f)
                {
                    lastAlive = Time.unscaledTime;
                    var hb = new Pkt(Msg.Ready, MyId, 0);
                    hb.W.Write(Calibrated);
                    game?.Send(hostEp, hb.Bytes);
                }
                if (MyId != 255 && Time.time - lastFromHost > DropAfter)
                {
                    Leave();
                    Status = "Lost connection to the host.";
                    GameManager.I.MultiplayerDisconnected();
                    return;
                }
            }

            // Our pose, 30 times a second (also during the countdown, so others can sync to our screen).
            bool posing = GameManager.I.State == GameState.Playing || CurPhase == Phase.Countdown;
            if (MyId != 255 && Calibrated && posing && Time.time - lastPose >= PoseInterval - 0.004f)
            {
                lastPose = Time.time - lastPose < PoseInterval * 2f ? lastPose + PoseInterval : Time.time;   // steady rate, no drift
                var cam = ARRig.I.Cam.transform;
                var p = new Pkt(Msg.Pose, MyId, 0);
                p.W.Write(MyId);
                p.V(ToArena(cam.position));
                p.W.Write(YawToArena(cam.eulerAngles.y));
                p.W.Write(cam.eulerAngles.x);
                p.W.Write(ShowingMarker);
                ToOthers(p.Bytes, false);
                var me = Me;
                if (me != null) { me.arenaPos = ToArena(cam.position); me.arenaYaw = YawToArena(cam.eulerAngles.y); me.arenaPitch = cam.eulerAngles.x; me.poseAt = Time.time; }
                if (CurPhase == Phase.Match && IsHost) RecordVisited(ToArena(cam.position));
            }
            SyncUpdate();
            if (IsHost && CurPhase == Phase.Match) PickupsHostTick();
        }

        void HandleBeacon(IPEndPoint from, byte[] d)
        {
            var r = new BinaryReader(new MemoryStream(d));
            if ((Msg)r.ReadByte() != Msg.Beacon) return;
            r.ReadByte(); r.ReadUInt16();
            if (r.ReadString() != "ARNX" || r.ReadInt32() != Proto) return;
            string name = r.ReadString();
            int count = r.ReadByte();
            bool open = r.ReadBoolean();
            var ep = new IPEndPoint(from.Address, NetTransport.GamePort);
            var room = Rooms.Find(x => x.ep.Equals(ep));
            if (room == null) { room = new Room { ep = ep }; Rooms.Add(room); }
            room.name = name; room.count = count; room.open = open; room.seen = Time.time;
        }

        bool Dup(byte sender, ushort s)
        {
            if (s == 0) return false;
            int key = (sender << 16) | s;
            if (seen.Contains(key)) return true;
            seen.Add(key);
            seenOrder.Enqueue(key);
            if (seenOrder.Count > 600) seen.Remove(seenOrder.Dequeue());
            return false;
        }

        void Handle(IPEndPoint from, byte[] d)
        {
            var r = new BinaryReader(new MemoryStream(d));
            var type = (Msg)r.ReadByte();
            byte sender = r.ReadByte();
            ushort s = r.ReadUInt16();
            if (type == Msg.Beacon) return;
            if (type == Msg.Probe)
            {
                // A phone looking for games: answer it directly (works on hotspots and on iOS, where broadcast is limited).
                if (IsHost && CurPhase == Phase.Lobby) game.Send(from, BeaconBytes());
                return;
            }
            if (type == Msg.Join) { if (IsHost) HostJoin(from, r, s); return; }
            if (Dup(sender, s)) return;

            if (IsHost)
            {
                if (!Players.TryGetValue(sender, out var src) || src.ep == null || !src.ep.Equals(from)) return;
                src.lastSeen = Time.time;
                switch (type)
                {
                    case Msg.Pose: Broadcast(d, false); ReadPose(r); break;
                    case Msg.Shot: Broadcast(d, false); ReadShot(sender, r); break;
                    case Msg.Grenade: Broadcast(d, true); ReadGrenade(sender, r); break;
                    case Msg.Hit:
                    {
                        byte shooter = r.ReadByte(), target = r.ReadByte();
                        float dmg = r.ReadSingle(); bool head = r.ReadBoolean();
                        ApplyHit(shooter, target, dmg, head);
                        break;
                    }
                    case Msg.Ready:
                        src.ready = r.ReadBoolean();
                        if (r.BaseStream.Position < r.BaseStream.Length) src.synced = r.ReadBoolean();
                        SendLobby();
                        break;
                    case Msg.Team: HostSetTeam(src, r.ReadByte()); break;
                    case Msg.Take: HostTake(src, r.ReadInt32()); break;
                    case Msg.Leave: RemovePlayer(sender, " left"); break;
                }
                return;
            }

            // ----- client -----
            if (hostEp == null || !from.Address.Equals(hostEp.Address)) return;
            lastFromHost = Time.time;
            switch (type)
            {
                case Msg.Welcome:
                    MyId = r.ReadByte();
                    CurPhase = (Phase)r.ReadByte();
                    InSession = true;
                    Status = "Connected to " + hostEp.Address;
                    GameManager.I.MultiplayerLobby();
                    break;
                case Msg.Deny:
                    Status = r.ReadString();
                    Leave();
                    break;
                case Msg.Lobby: ReadLobby(r); break;
                case Msg.Pose: ReadPose(r); break;
                case Msg.Shot: ReadShot(sender, r); break;
                case Msg.Grenade: ReadGrenade(sender, r); break;
                case Msg.Phase:
                {
                    var ph = (Phase)r.ReadByte();
                    float t = r.ReadSingle();
                    if (ph != CurPhase) OnPhase(ph, t);
                    break;
                }
                case Msg.Kill:
                {
                    byte k = r.ReadByte(), v = r.ReadByte(); bool head = r.ReadBoolean();
                    OnKill(k, v, head);
                    break;
                }
                case Msg.Respawn: OnRespawn(r.ReadByte()); break;
                case Msg.Pickup: ReadPickup(r); break;
                case Msg.PickupGone: ReadPickupGone(r); break;
                case Msg.Leave:
                    Leave();
                    Status = "The host ended the game.";
                    GameManager.I.MultiplayerDisconnected();
                    break;
            }
        }

        void HostJoin(IPEndPoint from, BinaryReader r, ushort s)
        {
            int proto = r.ReadInt32();
            string name = r.ReadString();
            string gun = r.ReadString();
            foreach (var p in Players.Values)
                if (p.ep != null && p.ep.Equals(from)) { SendWelcome(p); return; } // repeated join packet
            if (proto != Proto) { Deny(from, "Different game version. Update Aronex AR on both phones."); return; }
            if (Players.Count >= 8) { Deny(from, "Room is full (8 players)."); return; }
            if (CurPhase != Phase.Lobby) { Deny(from, "That match already started. Wait for the next round."); return; }
            var pl = new Player { id = nextId++, name = name, gun = gun, ep = from, lastSeen = Time.time };
            pl.team = (byte)(Teams && TeamCount(1) < TeamCount(0) ? 1 : 0);
            Players[pl.id] = pl;
            AddFeed(name + " joined");
            Sfx.Play("beep", 0.5f, 1.3f);
            SendWelcome(pl);
            SendLobby();
        }

        void SendWelcome(Player pl)
        {
            var p = new Pkt(Msg.Welcome, 0, NextSeq());
            p.W.Write(pl.id); p.W.Write((byte)CurPhase);
            SendReliable(p.Bytes, pl.ep);
        }

        void Deny(IPEndPoint to, string why)
        {
            var p = new Pkt(Msg.Deny, 0, NextSeq());
            p.W.Write(why);
            game.Send(to, p.Bytes);
        }

        void ReadLobby(BinaryReader r)
        {
            var ph = (Phase)r.ReadByte();
            Teams = r.ReadBoolean();
            KillLimit = r.ReadByte();
            float tl = r.ReadSingle();
            if (CurPhase == Phase.Match && ph == Phase.Match) matchEndAt = Time.time + tl;
            int n = r.ReadByte();
            var keep = new HashSet<byte>();
            for (int i = 0; i < n; i++)
            {
                byte id = r.ReadByte();
                keep.Add(id);
                if (!Players.TryGetValue(id, out var p)) { p = new Player { id = id }; Players[id] = p; }
                p.name = r.ReadString(); p.team = r.ReadByte(); p.kills = r.ReadInt16(); p.deaths = r.ReadInt16();
                p.hp = r.ReadUInt16(); p.alive = r.ReadBoolean(); p.ready = r.ReadBoolean(); p.gun = r.ReadString();
                p.hitBy = r.ReadByte(); p.hitHead = r.ReadBoolean(); p.synced = r.ReadBoolean();
                p.lastSeen = Time.time;
            }
            var gone = new List<byte>();
            foreach (var id in Players.Keys) if (!keep.Contains(id)) gone.Add(id);
            foreach (var id in gone)
            {
                if (Players[id].avatar != null) Destroy(Players[id].avatar.gameObject);
                Players.Remove(id);
            }
            if (MyId != 255 && !keep.Contains(MyId))
            {
                Leave();
                Status = "The host lost contact with this phone. Join again.";
                GameManager.I.MultiplayerDisconnected();
                return;
            }
            if (ph != CurPhase && (ph == Phase.Lobby || ph == Phase.Results)) OnPhase(ph, 0f);
            else if (ph == Phase.Match && CurPhase != Phase.Match) OnPhase(ph, tl);   // missed the start message
            SyncLocalHealth();
        }

        void SyncLocalHealth()
        {
            var me = Me;
            if (me == null || GameManager.I.Mode != GameMode.Multiplayer) return;
            PlayerHealth.I.SetFromNetwork(me.hp, me.alive);
        }

        void ReadPose(BinaryReader r)
        {
            byte id = r.ReadByte();
            Vector3 pos = Pkt.ReadV(r);
            float yaw = r.ReadSingle(), pitch = r.ReadSingle();
            bool marker = r.BaseStream.Position < r.BaseStream.Length && r.ReadBoolean();
            if (id == MyId || !Players.TryGetValue(id, out var p)) return;
            p.arenaPos = pos; p.arenaYaw = yaw; p.arenaPitch = pitch; p.poseAt = Time.time; p.showingMarker = marker;
            if (CurPhase == Phase.Match) RecordVisited(pos);
            if (!Calibrated) return;
            if (p.avatar == null) p.avatar = RemotePlayer.Create(p);
            p.avatar.SetPose(FromArena(pos), YawFromArena(yaw), pitch);
        }

        void ReadShot(byte sender, BinaryReader r)
        {
            Vector3 a = Pkt.ReadV(r), b = Pkt.ReadV(r);
            string gun = r.ReadString();
            if (sender == MyId || !Calibrated) return;
            Vector3 wa = FromArena(a), wb = FromArena(b);
            Color c = Players.TryGetValue(sender, out var p) && Teams ? TeamColor(p.team) : PlayerWeapon.FlashColor;
            VFX.Tracer(wa, wb, c);
            VFX.Flash(wa, c, 0.15f, 0.08f);
            Sfx.PlayAt(Weapons.Get(gun).sound, wa, 1f);
        }

        void ReadGrenade(byte sender, BinaryReader r)
        {
            Vector3 pos = Pkt.ReadV(r), vel = Pkt.ReadV(r);
            if (sender == MyId || !Calibrated) return;
            Grenade.Throw(FromArena(pos), DirFromArena(vel), sender, false);
        }

        void OnKill(byte killer, byte victim, bool head)
        {
            string kn = Players.TryGetValue(killer, out var k) ? k.name : "?";
            string vn = Players.TryGetValue(victim, out var v) ? v.name : "?";
            if (v != null) { v.alive = false; v.hp = 0f; }
            AddFeed(killer == victim ? vn + " blew themselves up" : kn + (head ? "  [HEADSHOT]  " : "  >  ") + vn);
            if (v != null && v.avatar != null) v.avatar.Die();
            if (victim != MyId && UIManager.I.TrackedId == victim) UIManager.I.PersonDissolve();
            if (killer == MyId && victim != MyId)
            {
                Sfx.Play("crit", 0.6f);
                UIManager.I.Banner("ELIMINATED " + vn.ToUpper(), head ? "HEADSHOT" : "");
                GameManager.I.AddBonus(100, 10);
            }
            if (victim == MyId)
            {
                PlayerHealth.I.SetFromNetwork(0f, false);
                Haptics.Heavy();
                UIManager.I.ShowDeath(killer == victim ? "You blew yourself up" : "Eliminated by " + kn, RespawnDelay);
            }
        }

        void OnRespawn(byte id)
        {
            if (!Players.TryGetValue(id, out var p)) return;
            p.alive = true;
            p.hp = MaxHp;
            if (p.avatar != null) p.avatar.Respawn();
            if (id == MyId)
            {
                PlayerHealth.I.SetFromNetwork(MaxHp, true);
                PlayerWeapon.I.Refill();
                PlayerWeapon.I.Grenades = 2;
                UIManager.I.HideDeath();
                UIManager.I.ShowShield(SpawnShield);
                Sfx.Play("levelup", 0.4f);
            }
        }

        void AddFeed(string s)
        {
            Feed.Add(s);
            if (Feed.Count > 5) Feed.RemoveAt(0);
            if (UIManager.I != null) UIManager.I.RefreshFeed();
        }

        /// <summary>Players sorted for the scoreboard (team score first in team mode).</summary>
        public List<Player> Ranked()
        {
            var l = new List<Player>(Players.Values);
            l.Sort((a, b) => b.kills != a.kills ? b.kills.CompareTo(a.kills) : a.deaths.CompareTo(b.deaths));
            return l;
        }

        public int TeamScore(int team)
        {
            int s = 0;
            foreach (var p in Players.Values) if (p.team == team) s += p.kills;
            return s;
        }
    }
}
