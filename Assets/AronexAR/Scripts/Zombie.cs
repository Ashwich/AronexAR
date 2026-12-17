using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum ZombieKind { Walker, Runner, Brute }

    /// <summary>
    /// Procedurally built and animated AR zombie: climbs out of a floor portal, shambles toward the player,
    /// lunges, flinches when shot, and bursts apart into physics debris when killed.
    /// </summary>
    public class Zombie : Enemy
    {
        enum State { Rising, Chasing, Attacking, Searching, Burrowing, Dying }

        State state;
        ZombieKind kind;
        float speed, damage = 12f, scale = 1f;
        float phase, riseT, attackT, hitTilt, groanT, seed, stamina = 1f, burrowT;
        bool tired;
        // Real-world speeds (m/s). A person walks ~1.4: walkers (0.4-0.8) and brutes (0.38) are easy to out-walk,
        // runners jog at ~1.2-1.45 in bursts and then tire to 0.55, so walking briskly away always works.
        // They follow you for this many metres (or until a wall hides you), search 6 s, then give up.
        public const float WalkerTrack = 10f, RunnerTrack = 14f, BruteTrack = 8f, SearchTime = 6f;
        bool struck;
        Transform hips, torso, head, armL, armR, legL, legR;
        readonly List<GameObject> parts = new List<GameObject>();

        public static Zombie Spawn(Vector3 floorPos, ZombieKind kind, int wave)
        {
            var go = new GameObject("Zombie_" + kind);
            go.transform.position = floorPos;
            var z = go.AddComponent<Zombie>();
            z.Init(kind, wave);
            return z;
        }

        void Init(ZombieKind k, int wave)
        {
            kind = k;
            seed = Random.value * 10f;
            switch (k)
            {
                case ZombieKind.Runner:
                    MaxHP = 50f + wave * 4f; speed = Mathf.Min(1.15f + wave * 0.02f, 1.45f); scale = 0.9f; Points = 120; XP = 6; damage = 8f;
                    CoinChance = 0.15f; AmmoChance = 0.12f; TrackRange = RunnerTrack;
                    break;
                case ZombieKind.Brute:
                    MaxHP = 260f + wave * 20f; speed = 0.38f; scale = 1.35f; Points = 300; XP = 15; damage = 22f;
                    CoinChance = 0.6f; CoinMax = 2; AmmoChance = 0.5f; TrackRange = BruteTrack;
                    break;
                default:
                    MaxHP = 75f + wave * 5f; speed = Mathf.Min(Random.Range(0.4f, 0.55f) + wave * 0.015f, 0.8f); scale = Random.Range(0.95f, 1.05f);
                    Points = 100; XP = 5; CoinChance = 0.12f; AmmoChance = 0.15f; TrackRange = WalkerTrack;
                    break;
            }
            speed = Mathf.Min(speed, 1.45f);   // a walking person (~1.4 m/s) can always get away
            BuildBody();
            Register();

            var to = Player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to);
            state = State.Rising;
            transform.localScale = new Vector3(scale, 0.01f, scale);
            VFX.Portal(transform.position, kind == ZombieKind.Brute ? Palette.Red : Palette.Lime, 1.6f * scale);
            VFX.BlobShadow(transform, 0.75f * scale, false);
            Sfx.PlayAt("portal", transform.position, 0.8f);
            groanT = Random.Range(1f, 4f);
        }

        void BuildBody()
        {
            Color skin = kind == ZombieKind.Brute
                ? new Color(0.5f, 0.55f, 0.42f)
                : new Color(Random.Range(0.44f, 0.54f), Random.Range(0.5f, 0.58f), Random.Range(0.4f, 0.45f));
            Color[] shirts =
            {
                new Color(0.35f, 0.42f, 0.55f), new Color(0.55f, 0.32f, 0.28f),
                new Color(0.6f, 0.58f, 0.5f), new Color(0.3f, 0.45f, 0.35f)
            };
            Color shirt = kind == ZombieKind.Runner ? new Color(0.78f, 0.45f, 0.2f) : shirts[Random.Range(0, shirts.Length)];
            if (kind == ZombieKind.Brute) shirt = new Color(0.3f, 0.3f, 0.34f);

            Color pants = new[] { new Color(0.2f, 0.22f, 0.3f), new Color(0.3f, 0.27f, 0.2f), new Color(0.15f, 0.15f, 0.16f) }[Random.Range(0, 3)];
            Color eye = kind == ZombieKind.Brute ? Palette.Red : new Color(0.8f, 1f, 0.2f);

            hips = Prim.Pivot("Hips", transform, new Vector3(0f, 0.92f, 0f));
            legL = Prim.Pivot("LegL", hips, new Vector3(-0.105f, 0.02f, 0f));
            legR = Prim.Pivot("LegR", hips, new Vector3(0.105f, 0.02f, 0f));
            torso = Prim.Pivot("Torso", hips, new Vector3(0f, 0.02f, 0f));
            head = Prim.Pivot("Head", torso, new Vector3(0f, 0.66f, 0f));
            armL = Prim.Pivot("ArmL", torso, new Vector3(-0.215f, 0.51f, -0.015f));
            armR = Prim.Pivot("ArmR", torso, new Vector3(0.215f, 0.51f, -0.015f));

            // Organic Blender body (Tools/blender/make_zombie.py), one mesh per animated joint.
            var src = ZombieModel;
            if (src != null)
            {
                foreach (var (name, pivot) in new[] { ("LegL", legL), ("LegR", legR), ("Torso", torso), ("Head", head), ("ArmL", armL), ("ArmR", armR) })
                {
                    var t = src.transform.Find(name);
                    if (t == null) continue;
                    var go = Instantiate(t.gameObject, pivot, false);
                    go.name = name + "Mesh";
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    var r = go.GetComponent<Renderer>();
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string n = mats[i] != null ? mats[i].name.Replace(" (Instance)", "") : "";
                        int dot = n.IndexOf('.');
                        if (dot > 0) n = n.Substring(0, dot);
                        mats[i] = ZombieMat(n, skin, shirt, pants, eye);
                    }
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    parts.Add(go);
                    flashTargets.Add(r);
                }
            }
            else
            {
                // Fallback if the model is missing: simple blocks.
                var m = Mats.Lit(skin, 0f, 0.25f);
                Add(PrimitiveType.Cube, torso, new Vector3(0f, 0.3f, 0f), new Vector3(0.42f, 0.6f, 0.24f), Mats.Lit(shirt));
                Add(PrimitiveType.Cube, head, new Vector3(0f, 0.14f, 0f), new Vector3(0.22f, 0.27f, 0.24f), m);
                foreach (var a in new[] { armL, armR }) Add(PrimitiveType.Cube, a, new Vector3(0f, -0.3f, 0f), new Vector3(0.11f, 0.6f, 0.11f), m);
                foreach (var l in new[] { legL, legR }) Add(PrimitiveType.Cube, l, new Vector3(0f, -0.45f, 0f), new Vector3(0.15f, 0.9f, 0.15f), Mats.Lit(pants));
            }

            if (kind == ZombieKind.Brute)
            {
                // Shoulder plates make the brute read as armoured.
                Add(PrimitiveType.Cube, torso, new Vector3(-0.22f, 0.56f, -0.01f), new Vector3(0.17f, 0.07f, 0.2f), Mats.Lit(new Color(0.45f, 0.45f, 0.5f), 0.7f, 0.6f));
                Add(PrimitiveType.Cube, torso, new Vector3(0.22f, 0.56f, -0.01f), new Vector3(0.17f, 0.07f, 0.2f), Mats.Lit(new Color(0.45f, 0.45f, 0.5f), 0.7f, 0.6f));
            }

            // Hitboxes: body capsule + head box (x2 damage).
            var body = gameObject.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0f, 0.85f, 0f);
            body.height = 1.55f;
            body.radius = 0.3f;
            gameObject.AddComponent<Hitbox>().owner = this;

            var headCol = head.gameObject.AddComponent<BoxCollider>();
            headCol.center = new Vector3(0f, 0.14f, 0.02f);
            headCol.size = new Vector3(0.3f, 0.32f, 0.3f);
            var hh = head.gameObject.AddComponent<Hitbox>();
            hh.owner = this;
            hh.isHead = true;
            hh.multiplier = 2f;

            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
        }

        static GameObject zombieModel;
        static GameObject ZombieModel
        {
            get
            {
                if (zombieModel == null) zombieModel = Resources.Load<GameObject>("Zombies/zombie");
                return zombieModel;
            }
        }

        static readonly Dictionary<string, Material> zmats = new Dictionary<string, Material>();
        static Texture2D skinDetail, clothDetail;

        /// <summary>Vertex-coloured materials, shared per colour so batching still works.</summary>
        static Material ZombieMat(string n, Color skin, Color shirt, Color pants, Color eye)
        {
            switch (n)
            {
                case "Eye": return Mats.Glow(eye, 5f);
                case "Teeth": return VC("teeth", new Color(0.85f, 0.8f, 0.65f), 0.45f, null);
                case "Shoe": return VC("shoe", new Color(0.16f, 0.14f, 0.12f), 0.45f, ClothDetail());
                case "Shirt": return VC("shirt" + shirt, shirt, 0.08f, ClothDetail());
                case "Pants": return VC("pants" + pants, pants, 0.08f, ClothDetail());
                default: return VC("skin" + skin, skin, 0.32f, SkinDetail());
            }
        }

        static Material VC(string key, Color c, float smooth, Texture2D detail)
        {
            if (zmats.TryGetValue(key, out var m) && m != null) return m;
            var sh = Shader.Find("Aronex/ZombieVC");
            m = sh != null ? new Material(sh) : new Material(Mats.Lit(c));
            m.color = c;
            m.SetFloat("_Glossiness", smooth);
            if (detail != null) { m.mainTexture = detail; m.mainTextureScale = new Vector2(1.5f, 1.5f); }
            zmats[key] = m;
            return m;
        }

        /// <summary>Pores, veins and blotches (tiling, light grey around 1.0).</summary>
        static Texture2D SkinDetail()
        {
            if (skinDetail != null) return skinDetail;
            const int N = 128;
            skinDetail = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "ZombieSkinDetail" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N;
                    float n = Tile(u, v, 8f, 3f) * 0.6f + Tile(u, v, 24f, 7f) * 0.4f;
                    float vein = Mathf.Clamp01(1f - Mathf.Abs(Tile(u, v, 5f, 11f) - 0.5f) / 0.012f);
                    float g = 0.82f + n * 0.3f;
                    var c = new Color(g, g, g);
                    c = Color.Lerp(c, new Color(0.7f, 0.55f, 0.7f), vein * 0.25f);
                    px[y * N + x] = c;
                }
            skinDetail.SetPixels(px);
            skinDetail.Apply(true);
            return skinDetail;
        }

        static Texture2D ClothDetail()
        {
            if (clothDetail != null) return clothDetail;
            const int N = 64;
            clothDetail = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "ZombieClothDetail" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float weave = ((x + y) % 4 < 2 ? 0.94f : 1.04f);
                    float n = Tile((float)x / N, (float)y / N, 6f, 5f);
                    float g = weave * (0.85f + n * 0.25f);
                    px[y * N + x] = new Color(g, g, g);
                }
            clothDetail.SetPixels(px);
            clothDetail.Apply(true);
            return clothDetail;
        }

        static float Tile(float u, float v, float f, float seed)
        {
            float a = u * Mathf.PI * 2f, b = v * Mathf.PI * 2f, r = f / (Mathf.PI * 2f);
            return Mathf.PerlinNoise(seed + Mathf.Cos(a) * r + Mathf.Cos(b) * r * 0.7f, seed * 1.3f + Mathf.Sin(a) * r + Mathf.Sin(b) * r * 0.7f);
        }

        void Add(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = Prim.Make(t, parent, pos, scale, m);
            parts.Add(go);
            flashTargets.Add(go.GetComponent<Renderer>());
        }

        protected override void Update()
        {
            base.Update();
            if (state == State.Dying) return;
            float dt = Time.deltaTime, t = Time.time + seed;
            if (GameManager.I.State != GameState.Playing) return;

            switch (state)
            {
                case State.Rising:
                    riseT += dt / 1.3f;
                    float k = Mathf.Clamp01(riseT);
                    float e = 1f - Mathf.Pow(1f - k, 3f);
                    transform.localScale = new Vector3(scale, scale * Mathf.Max(0.01f, e), scale);
                    phase += dt * 3f;
                    WalkPose(t, 1f - k);
                    if (k >= 1f) state = State.Chasing;
                    break;
                case State.Chasing:
                    Chase(dt, t);
                    break;
                case State.Attacking:
                    Attack(dt);
                    break;
                case State.Searching:
                    Search(dt, t);
                    break;
                case State.Burrowing:
                    Burrow(dt, t);
                    break;
            }
            if (state == State.Chasing || state == State.Attacking || state == State.Searching) UpdateAwareness(dt);

            groanT -= dt;
            if (groanT <= 0f)
            {
                groanT = Random.Range(3f, 7f);
                float pitch = kind == ZombieKind.Brute ? 0.7f : kind == ZombieKind.Runner ? 1.25f : Random.Range(0.9f, 1.1f);
                Sfx.PlayAt("groan", head.position, 0.7f, pitch);
            }
        }

        Vector3 FlatToPlayer()
        {
            var p = Player.position;
            p.y = transform.position.y;
            return p - transform.position;
        }

        void Chase(float dt, float t)
        {
            var to = FlatToPlayer();
            float dist = to.magnitude;
            if (dist < 0.75f * scale && CanSee)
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
                if (other == this || !(other is Zombie)) continue;
                var d = transform.position - other.transform.position; d.y = 0f;
                float m = d.magnitude;
                if (m < 0.6f && m > 0.001f) sep += d / m * (0.6f - m);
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
            var pos = World.Slide(transform.position, (transform.forward * v + sep * 2f) * dt, 0.22f * scale, 0.9f * scale);
            pos.y = GameManager.I.FloorY;
            transform.position = World.Depenetrate(pos, 0.22f * scale, 0.9f * scale);

            phase += dt * v * (kind == ZombieKind.Runner ? 7f : 5.5f);
            WalkPose(t, 0f);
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
                transform.localScale = Vector3.one * scale;
                Sfx.PlayAt("groan", head.position, 0.9f, kind == ZombieKind.Runner ? 1.3f : 0.9f);
            }
        }

        /// <summary>Lost the player: shuffle to where they were last seen, look around, then give up.</summary>
        void Search(float dt, float t)
        {
            var to = lastSeen - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > 0.5f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to / d), dt * 90f);
                var pos = World.Slide(transform.position, transform.forward * Mathf.Min(speed, 0.6f) * 0.7f * dt, 0.22f * scale, 0.9f * scale);
                pos.y = GameManager.I.FloorY;
                transform.position = pos;
                phase += dt * 3f;
            }
            else transform.Rotate(0f, Mathf.Sin(t * 0.9f) * 50f * dt, 0f);   // looking around
            WalkPose(t, 0.15f);
            head.localRotation = Quaternion.Euler(-5f, Mathf.Sin(t * 1.4f) * 45f, 0f);
            if (lostFor > SearchTime)
            {
                state = State.Burrowing;
                burrowT = 0f;
                VFX.Portal(transform.position, Palette.Lime, 1.4f * scale);
                Sfx.PlayAt("portal", transform.position, 0.6f, 0.8f);
            }
        }

        /// <summary>Sinks back into the floor portal and leaves (it will come back later).</summary>
        void Burrow(float dt, float t)
        {
            burrowT += dt / 1.2f;
            float k = Mathf.Clamp01(burrowT);
            transform.localScale = new Vector3(scale, scale * Mathf.Max(0.01f, 1f - k * k), scale);
            WalkPose(t, k);
            if (k >= 1f) GiveUp();
        }

        void WalkPose(float t, float slump)
        {
            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            float stride = kind == ZombieKind.Runner ? 40f : 28f;
            legL.localRotation = Quaternion.Euler(s * stride, 0f, 0f);
            legR.localRotation = Quaternion.Euler(-s * stride, 0f, 0f);
            hips.localPosition = new Vector3(0f, 0.92f + Mathf.Abs(c) * 0.03f, 0f);

            float lean = (kind == ZombieKind.Runner ? 25f : 12f) + slump * 40f;
            torso.localRotation = Quaternion.Euler(lean + Mathf.Sin(phase * 2f) * 3f + hitTilt, Mathf.Sin(phase) * 8f, Mathf.Sin(phase) * 5f);
            float reach = -85f + Mathf.Sin(t * 2.1f) * 6f + slump * 60f;
            armL.localRotation = Quaternion.Euler(reach + s * 8f, 0f, -6f + Mathf.Sin(t * 1.7f) * 4f);
            armR.localRotation = Quaternion.Euler(reach - s * 8f + 10f, 0f, 6f);
            head.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * 10f - lean * 0.5f, Mathf.Sin(t * 0.7f) * 18f, Mathf.Sin(t * 0.9f) * 14f);
            hitTilt = Mathf.Lerp(hitTilt, 0f, Time.deltaTime * 8f);
        }

        void Attack(float dt)
        {
            var to = FlatToPlayer();
            if (to.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to.normalized), dt * 6f);

            attackT += dt;
            float dur = kind == ZombieKind.Brute ? 1.1f : 0.8f;
            float k = attackT / dur;
            // Wind up (arms high), strike down, recover.
            float arm = k < 0.45f ? Mathf.Lerp(-85f, -160f, k / 0.45f)
                      : k < 0.6f ? Mathf.Lerp(-160f, -30f, (k - 0.45f) / 0.15f)
                      : Mathf.Lerp(-30f, -85f, (k - 0.6f) / 0.4f);
            armL.localRotation = Quaternion.Euler(arm, 0f, -6f);
            armR.localRotation = Quaternion.Euler(arm, 0f, 6f);
            float lean = k < 0.45f ? Mathf.Lerp(12f, -8f, k / 0.45f) : Mathf.Lerp(30f, 12f, Mathf.Clamp01((k - 0.45f) / 0.55f));
            torso.localRotation = Quaternion.Euler(lean + hitTilt, 0f, 0f);
            head.localRotation = Quaternion.Euler(-lean * 0.5f, 0f, Mathf.Sin(Time.time * 9f) * 6f);
            legL.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            legR.localRotation = Quaternion.Euler(15f, 0f, 0f);
            hitTilt = Mathf.Lerp(hitTilt, 0f, dt * 8f);

            if (!struck && k >= 0.5f)
            {
                struck = true;
                if (to.magnitude < 1.15f * scale)
                {
                    PlayerHealth.I.TakeDamage(damage);
                    Sfx.PlayAt("squish", head.position, 0.6f, 1.3f);
                }
            }
            if (k >= 1f)
            {
                attackT = 0f;
                struck = false;
                if (to.magnitude > 0.9f * scale) state = State.Chasing;
            }
        }

        protected override void OnHit(Vector3 point, bool crit)
        {
            hitTilt = kind == ZombieKind.Brute ? -8f : -22f;
            VFX.Goo(point, crit ? 14 : 6);
            if (kind != ZombieKind.Brute && state == State.Chasing)
                transform.position -= transform.forward * 0.05f;
            if (crit) head.localRotation *= Quaternion.Euler(-25f, 0f, 0f);
        }

        protected override void Die(Vector3 point)
        {
            state = State.Dying;
            VFX.Goo(point, 30);
            VFX.Burst(transform.position + Vector3.up * scale, Palette.Lime, 24, 2f, 0.06f, 0.6f, gravity: 1.2f, radius: 0.2f);
            VFX.LightFlash(transform.position + Vector3.up, Palette.Lime, 2f, 2f, 0.3f);
            Sfx.PlayAt("squish", transform.position + Vector3.up, 0.9f);
            Sfx.PlayAt("groan", head.position, 0.8f, 0.6f);

            foreach (var c in GetComponentsInChildren<Collider>()) Destroy(c);

            // Burst into physics debris that tumbles onto the real floor, then shrinks away.
            float force = kind == ZombieKind.Brute ? 1.8f : 1.3f;
            foreach (var p in parts)
            {
                if (p == null) continue;
                p.transform.SetParent(null, true);
                p.layer = 2; // Ignore Raycast, so debris never blocks shots
                p.AddComponent<BoxCollider>();
                var rb = p.AddComponent<Rigidbody>();
                rb.mass = 0.4f;
                rb.AddExplosionForce(force, point + Random.insideUnitSphere * 0.2f, 2f, 0.4f, ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * 0.4f, ForceMode.Impulse);
                p.AddComponent<Shrinker>().delay = Random.Range(1.6f, 2.6f);
            }
            Destroy(gameObject, 0.05f);
        }
    }
}
