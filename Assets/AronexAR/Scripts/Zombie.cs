using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum ZombieKind { Walker, Runner, Brute, Boss }

    /// <summary>
    /// Animated AR zombie (RigModel file): climbs out of a floor portal, walks or runs at the player, swings,
    /// flinches when shot, falls down when killed and sinks away. Three bodies: z1 (walkers and runners),
    /// z2 (walkers and the tougher brutes) and the new bodies; a boss (Silverback, Gorethax or Patient Zero) every third wave.
    /// </summary>
    public class Zombie : Enemy
    {
        enum State { Rising, Chasing, Attacking, Searching, Burrowing, Dying }

        State state;
        ZombieKind kind;
        float speed, damage = 12f, scale = 1f, reach = 0.75f, hitReach = 1.15f, radius = 0.22f;
        float riseT, attackT, hitTilt, groanT, seed, stamina = 1f, burrowT, deadT, loopT;
        bool tired;
        // Real-world speeds (m/s). A person walks ~1.4: walkers (0.4-0.8) and brutes (0.38) are easy to out-walk,
        // runners jog at ~1.2-1.45 in bursts and then tire to 0.55, so walking briskly away always works.
        // They follow you for this many metres (or until a wall hides you), search 6 s, then give up.
        public const float WalkerTrack = 10f, RunnerTrack = 14f, BruteTrack = 8f, SearchTime = 6f;
        bool struck;
        RigModel rig;
        string body;
        Transform head;
        int spine = -1, headBone = -1;
        readonly List<int> upper = new List<int>();   // bones above the hips: they jerk back when hit
        Material[] solidMats, cutMats;                // cut = hidden below the real floor (climbing out, sinking in)
        Renderer skin;

        public ZombieKind Kind => kind;

        /// <summary>Bosses come every third wave and take turns: the Silverback, Gorethax, then Patient Zero (a giant).</summary>
        static readonly string[] BossBodies = { "zape", "gore", "zvir" };
        static readonly string[] BossNames = { "THE SILVERBACK", "GORETHAX", "PATIENT ZERO" };
        static int BossIndex(int wave) => Mathf.Max(0, wave / 3 - 1) % BossBodies.Length;
        public static string BossName(int wave) => BossNames[BossIndex(wave)];

        static string Pick(params string[] ids) => ids[Random.Range(0, ids.Length)];

        public static Zombie Spawn(Vector3 floorPos, ZombieKind kind, int wave)
        {
            var go = new GameObject("Zombie_" + kind);
            go.transform.position = floorPos;
            var z = go.AddComponent<Zombie>();
            z.Init(kind, wave);
            return z;
        }

        /// <summary>Loads the models before the first wave so nothing hitches when a zombie appears.</summary>
        public static void Preload()
        {
            foreach (var id in new[] { "z1", "z2", "gore", "zwar", "zmale", "zvir", "zape" })
            {
                var f = RigFile.Load(id);
                if (f == null) continue;
                foreach (var m in f.parts[0].mats) { RigMats.Get(m.Substring(2)); RigMats.Get(m.Substring(2), null, true); }
            }
        }

        void Init(ZombieKind k, int wave)
        {
            kind = k;
            seed = Random.value * 10f;
            switch (k)
            {
                case ZombieKind.Runner:
                    MaxHP = 50f + wave * 4f; speed = Mathf.Min(1.15f + wave * 0.02f, 1.45f); scale = 0.96f; Points = 120; XP = 6; damage = 8f;
                    CoinChance = 0.15f; AmmoChance = 0.12f; TrackRange = RunnerTrack; body = Pick("z1", "zvir", "zwar");
                    break;
                case ZombieKind.Brute:
                    MaxHP = 260f + wave * 20f; speed = 0.38f; scale = 1.16f; Points = 300; XP = 15; damage = 22f;
                    CoinChance = 0.6f; CoinMax = 2; AmmoChance = 0.5f; TrackRange = BruteTrack; body = Pick("z2", "zmale");
                    break;
                case ZombieKind.Boss:
                    MaxHP = 900f + wave * 90f; speed = 0.55f; scale = 1.1f; Points = 1500; XP = 60; damage = 30f;
                    CoinChance = 1f; CoinMax = 5; AmmoChance = 1f; TrackRange = RunnerTrack; body = BossBodies[BossIndex(wave)];
                    reach = 1.15f; hitReach = 1.7f; radius = 0.42f;
                    if (body == "zape") { scale = 1f; speed = 0.7f; damage = 34f; }            // already 2.35 m tall, faster
                    else if (body == "zvir") { scale = 1.45f; MaxHP *= 1.15f; }               // a giant of an ordinary zombie
                    break;
                default:
                    MaxHP = 75f + wave * 5f; speed = Mathf.Min(Random.Range(0.4f, 0.55f) + wave * 0.015f, 0.8f); scale = Random.Range(0.95f, 1.05f);
                    Points = 100; XP = 5; CoinChance = 0.12f; AmmoChance = 0.15f; TrackRange = WalkerTrack; body = Pick("z1", "z1", "z2", "zmale", "zwar", "zvir");
                    break;
            }
            speed = Mathf.Min(speed, 1.45f);   // a walking person (~1.4 m/s) can always get away
            BuildBody();
            Register();

            var to = Player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to);
            transform.localScale = Vector3.one * scale;
            state = State.Rising;
            SetCut(true);
            Pose("rise", 0f, 0f, 0f);
            float w = kind == ZombieKind.Boss ? 2.4f : 1.6f;
            VFX.Portal(transform.position, kind >= ZombieKind.Brute ? Palette.Red : Palette.Lime, w * scale);
            VFX.BlobShadow(transform, (kind == ZombieKind.Boss ? 1.5f : 0.75f) * scale, false);
            Sfx.PlayAt("portal", transform.position, 0.8f);
            if (kind == ZombieKind.Boss) Sfx.Play("groan", 1f, 0.45f);
            groanT = Random.Range(1f, 4f);
        }

        void BuildBody()
        {
            rig = RigModel.Create(body, transform, "Body");
            var f = rig.File;
            skin = rig.Renderers[0];
            var names = f.parts[0].mats;
            solidMats = new Material[names.Length];
            cutMats = new Material[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                solidMats[i] = RigMats.Get(names[i].Substring(2));
                cutMats[i] = RigMats.Get(names[i].Substring(2), null, true);
            }
            skin.sharedMaterials = solidMats;
            flashTargets.Add(skin);

            spine = rig.BoneIndex("Spine");
            headBone = rig.BoneIndex("Head");
            for (int i = 0; i < rig.BoneNames.Length; i++)
                if (i == spine || i == headBone || rig.BoneNames[i].StartsWith("U_")) upper.Add(i);

            // Hitboxes: body capsule, and a head box that rides on the head bone (x2 damage).
            float h = f.Marker("height").y;
            bool big = kind == ZombieKind.Boss;
            var col = gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, h * 0.46f, 0.06f);
            col.height = h * 0.9f;
            col.radius = big ? 0.5f : 0.3f;
            gameObject.AddComponent<Hitbox>().owner = this;

            head = new GameObject("HeadBox").transform;
            head.SetParent(rig.Bones[headBone], false);
            head.localRotation = Quaternion.Inverse(RigFile.Rot(f.rest, headBone * 7));
            Vector3 lo = f.Marker("headlo"), hi = f.Marker("headhi"), at = RigFile.Pos(f.rest, headBone * 7);
            var headCol = head.gameObject.AddComponent<BoxCollider>();
            headCol.center = (lo + hi) * 0.5f - at;
            headCol.size = (hi - lo) + Vector3.one * 0.07f;
            var hh = head.gameObject.AddComponent<Hitbox>();
            hh.owner = this;
            hh.isHead = true;
            hh.multiplier = 2f;

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
        }

        void SetCut(bool on)
        {
            if (on) Shader.SetGlobalFloat("_AronexFloorY", transform.position.y);
            skin.sharedMaterials = on ? cutMats : solidMats;
        }

        /// <summary>Poses the body and adds the flinch from being shot.</summary>
        void Pose(string clip, float t, float dt, float fade = 0.2f)
        {
            rig.Play(clip, fade);
            rig.Sample(t, dt);
            hitTilt = Mathf.Lerp(hitTilt, 0f, 1f - Mathf.Exp(-8f * dt));
            if (Mathf.Abs(hitTilt) < 0.2f || spine < 0) return;
            var c = rig.Bones[spine].localPosition;
            var r = Quaternion.Euler(hitTilt, hitTilt * 0.3f, 0f);
            foreach (int i in upper)
            {
                var b = rig.Bones[i];
                b.localPosition = c + r * (b.localPosition - c);
                b.localRotation = r * b.localRotation;
            }
        }

        /// <summary>Walks or runs in step with the real speed, so the feet do not slide.</summary>
        void Stride(float v, float dt)
        {
            string clip = kind == ZombieKind.Runner && v > 0.8f ? "run" : "walk";
            var c = rig.File.Get(clip);
            loopT = Mathf.Repeat(loopT + dt * v / Mathf.Max(0.05f, c.move * scale), 1f);
            Pose(clip, loopT, dt);
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            if (state == State.Dying) { Dying(dt); return; }
            if (GameManager.I.State != GameState.Playing) return;

            switch (state)
            {
                case State.Rising:
                    riseT += dt / (kind == ZombieKind.Boss ? 2.2f : 1.5f);
                    Pose("rise", riseT, dt, 0f);
                    if (riseT >= 1f) { state = State.Chasing; SetCut(false); }
                    break;
                case State.Chasing: Chase(dt); break;
                case State.Attacking: Attack(dt); break;
                case State.Searching: Search(dt); break;
                case State.Burrowing: Burrow(dt); break;
            }
            if (state == State.Chasing || state == State.Attacking || state == State.Searching) UpdateAwareness(dt);

            groanT -= dt;
            if (groanT <= 0f)
            {
                groanT = Random.Range(3f, 7f);
                Sfx.PlayAt("groan", head.position, 0.7f, Voice);
            }
        }

        float Voice => kind == ZombieKind.Boss ? 0.5f : kind == ZombieKind.Brute ? 0.7f : kind == ZombieKind.Runner ? 1.25f : Random.Range(0.9f, 1.1f);

        Vector3 FlatToPlayer()
        {
            var p = Player.position;
            p.y = transform.position.y;
            return p - transform.position;
        }

        void Chase(float dt)
        {
            var to = FlatToPlayer();
            float dist = to.magnitude;
            if (dist < reach * scale && CanSee)
            {
                state = State.Attacking;
                attackT = 0f;
                struck = false;
                return;
            }
            var look = Quaternion.LookRotation(to / Mathf.Max(0.001f, dist));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, dt * (kind == ZombieKind.Runner ? 240f : 120f));

            // Keep zombies from stacking on top of each other.
            Vector3 sep = Vector3.zero;
            foreach (var other in GameManager.I.Enemies)
            {
                if (other == this || !(other is Zombie oz)) continue;
                var d = transform.position - other.transform.position; d.y = 0f;
                float m = d.magnitude, room = radius + oz.radius + 0.16f;
                if (m < room && m > 0.001f) sep += d / m * (room - m);
            }
            float v = speed;
            if (kind == ZombieKind.Runner)
            {
                // Sprints ~4 s, then has to slow down to a walk for ~2.5 s.
                stamina = Mathf.Clamp01(stamina + (tired ? dt / 2.5f : -dt / 4f));
                if (stamina <= 0f) tired = true;
                if (tired && stamina >= 1f) tired = false;
                if (tired) v = 0.55f;
            }
            var pos = World.Slide(transform.position, (transform.forward * v + sep * 2f) * dt, radius * scale, 0.9f * scale);
            pos.y = GameManager.I.FloorY;
            transform.position = World.Depenetrate(pos, radius * scale, 0.9f * scale);
            Stride(v, dt);
        }

        protected override void OnLostPlayer()
        {
            if (state == State.Chasing || state == State.Attacking) state = State.Searching;
        }

        protected override void OnFoundPlayer()
        {
            if (state == State.Searching || state == State.Burrowing)
            {
                state = State.Chasing;
                burrowT = 0f;
                SetCut(false);
                Sfx.PlayAt("groan", head.position, 0.9f, Voice);
            }
        }

        /// <summary>Lost the player: shuffle to where they were last seen, look around, then give up.</summary>
        void Search(float dt)
        {
            var to = lastSeen - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > 0.5f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to / d), dt * 90f);
                float v = Mathf.Min(speed, 0.6f) * 0.7f;
                var pos = World.Slide(transform.position, transform.forward * v * dt, radius * scale, 0.9f * scale);
                pos.y = GameManager.I.FloorY;
                transform.position = pos;
                Stride(v, dt);
            }
            else
            {
                transform.Rotate(0f, Mathf.Sin((Time.time + seed) * 0.9f) * 50f * dt, 0f);   // looking around
                loopT = Mathf.Repeat(loopT + dt / rig.File.Get("idle").dur, 1f);
                Pose("idle", loopT, dt, 0.3f);
            }
            if (lostFor > SearchTime)
            {
                state = State.Burrowing;
                burrowT = 0f;
                SetCut(true);
                VFX.Portal(transform.position, Palette.Lime, 1.4f * scale);
                Sfx.PlayAt("portal", transform.position, 0.6f, 0.8f);
            }
        }

        /// <summary>Sinks back into the floor portal and leaves (it will come back later).</summary>
        void Burrow(float dt)
        {
            burrowT += dt / 1.4f;
            Pose("rise", 1f - burrowT, dt, 0.15f);
            if (burrowT >= 1f) GiveUp();
        }

        void Attack(float dt)
        {
            var to = FlatToPlayer();
            if (to.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to.normalized), dt * 6f);

            attackT += dt;
            float k = attackT / (rig.File.Get("attack").dur * (kind == ZombieKind.Brute ? 1.35f : 1f));
            Pose("attack", k, dt, 0.12f);

            if (!struck && k >= 0.5f)
            {
                struck = true;
                if (to.magnitude < hitReach * scale)
                {
                    PlayerHealth.I.TakeDamage(damage);
                    Sfx.PlayAt("squish", head.position, 0.6f, 1.3f);
                }
            }
            if (k >= 1f)
            {
                attackT = 0f;
                struck = false;
                if (to.magnitude > reach * 1.2f * scale) state = State.Chasing;
            }
        }

        protected override void OnHit(Vector3 point, bool crit)
        {
            hitTilt = kind == ZombieKind.Boss ? -4f : kind == ZombieKind.Brute ? -8f : crit ? -32f : -20f;
            VFX.Goo(point, crit ? 14 : 6);
            if (kind < ZombieKind.Brute && state == State.Chasing)
                transform.position -= transform.forward * 0.05f;
        }

        protected override void Die(Vector3 point)
        {
            state = State.Dying;
            deadT = 0f;
            SetCut(false);
            VFX.Goo(point, 24);
            Sfx.PlayAt("squish", transform.position + Vector3.up, 0.9f);
            Sfx.PlayAt("groan", head.position, 0.9f, Voice * 0.7f);
            if (kind == ZombieKind.Boss) VFX.LightFlash(transform.position + Vector3.up, Palette.Red, 2f, 3f, 0.4f);
            foreach (var c in GetComponentsInChildren<Collider>()) Destroy(c);
        }

        /// <summary>Falls over, lies there for a moment, then sinks into the floor.</summary>
        void Dying(float dt)
        {
            float was = deadT;
            deadT += dt;
            float fall = rig.File.Get("death").dur * (kind == ZombieKind.Boss ? 1.3f : 1f), lie = fall + 1.4f;
            Pose("death", deadT / fall, dt, 0.12f);
            if (was < fall * 0.7f && deadT >= fall * 0.7f) Sfx.PlayAt("bounce", transform.position, 0.6f, 0.45f);
            if (deadT < lie) return;
            if (was < lie) SetCut(true);
            transform.position += Vector3.down * dt * 0.5f * (kind == ZombieKind.Boss ? 1.6f : 1f);
            if (deadT > lie + 1.3f) Destroy(gameObject);
        }
    }
}
