using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Hovering attack drone: strafes around the player, tilts with its motion, charges its eye and fires
    /// slow plasma orbs (which the player can shoot down). Crashes in flames and explodes on death.
    /// </summary>
    public class Drone : Enemy
    {
        public override Vector3 Center => transform.position;
        Transform body, eye;
        Light eyeLight;
        Material eyeMat;
        readonly List<Transform> rotors = new List<Transform>();
        Vector3 target, vel;
        float retargetT, attackT, chargeT = -1f, seed, maxSpeed, leaveT;
        int wave;
        // Real-world limits: drones patrol a zone around where they appeared and can't out-fly a running person.
        public const float Leash = 10f, Track = 12f, FireRange = 8f, GiveUpTime = 8f;

        public static Drone Spawn(Vector3 pos, int wave)
        {
            var go = new GameObject("Drone");
            go.transform.position = pos;
            var d = go.AddComponent<Drone>();
            d.Init(wave);
            return d;
        }

        void Init(int w)
        {
            wave = w;
            MaxHP = 60f + w * 6f;
            Points = 150;
            XP = 8;
            CoinChance = 0.3f;
            AmmoChance = 0.25f;
            TrackRange = Track;
            maxSpeed = Mathf.Min(1.0f + w * 0.05f, 1.5f);   // m/s; slower than a walking player (~1.4) until late waves
            seed = Random.value * 10f;
            Build();
            Register();
            attackT = Random.Range(2.5f, 4f);
            PickTarget();
            VFX.BlobShadow(transform, 0.45f, true);
            VFX.Flash(transform.position, Palette.Cyan, 0.5f, 0.4f, 3f);
            Sfx.PlayAt("beep", transform.position, 0.6f, 0.8f);
        }

        void Build()
        {
            body = Prim.Pivot("Body", transform, Vector3.zero);
            var shell = Mats.Lit(new Color(0.82f, 0.85f, 0.9f), 0.7f, 0.8f);
            var dark = Mats.Lit(new Color(0.22f, 0.25f, 0.3f), 0.5f, 0.6f);
            var glow = Mats.Glow(Palette.Cyan, 3f);

            Add(Prim.Make(PrimitiveType.Sphere, body, Vector3.zero, new Vector3(0.34f, 0.13f, 0.34f), shell));
            Add(Prim.Make(PrimitiveType.Sphere, body, new Vector3(0f, 0.05f, 0f), new Vector3(0.2f, 0.12f, 0.2f), dark));
            Add(Prim.Make(PrimitiveType.Cylinder, body, new Vector3(0f, -0.045f, 0f), new Vector3(0.3f, 0.008f, 0.3f), glow));
            Add(Prim.Make(PrimitiveType.Cube, body, new Vector3(0f, -0.07f, 0.06f), new Vector3(0.06f, 0.05f, 0.12f), dark));

            eyeMat = new Material(Mats.Glow(Palette.Red, 4f));
            var e = Prim.Make(PrimitiveType.Sphere, body, new Vector3(0f, -0.01f, 0.16f), Vector3.one * 0.09f, eyeMat);
            eye = e.transform;
            var lg = new GameObject("EyeLight");
            lg.transform.SetParent(eye, false);
            eyeLight = lg.AddComponent<Light>();
            eyeLight.type = LightType.Point;
            eyeLight.color = Palette.Red;
            eyeLight.range = 1.2f;
            eyeLight.intensity = 1f;

            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, 45f + 90f * i, 0f) * Vector3.forward;
                var arm = Prim.Make(PrimitiveType.Cube, body, dir * 0.2f, new Vector3(0.035f, 0.025f, 0.22f), dark);
                arm.transform.localRotation = Quaternion.LookRotation(dir);
                Add(arm);
                var rp = Prim.Pivot("Rotor", body, dir * 0.32f + Vector3.up * 0.035f);
                Add(Prim.Make(PrimitiveType.Cylinder, rp, Vector3.zero, new Vector3(0.05f, 0.02f, 0.05f), dark));
                var blades = Prim.Pivot("Blades", rp, Vector3.up * 0.025f);
                Add(Prim.Make(PrimitiveType.Cube, blades, Vector3.zero, new Vector3(0.2f, 0.004f, 0.025f), shell));
                Add(Prim.Make(PrimitiveType.Cube, blades, Vector3.zero, new Vector3(0.025f, 0.004f, 0.2f), shell));
                rotors.Add(blades);
                var blur = Prim.GlowQuad(rp, Vector3.up * 0.026f, 0.24f, new Color(0.6f, 0.9f, 1f, 0.35f), false);
                blur.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            var sc = gameObject.AddComponent<SphereCollider>();
            sc.radius = 0.26f;
            gameObject.AddComponent<Hitbox>().owner = this;
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        void Add(GameObject go) => flashTargets.Add(go.GetComponent<Renderer>());

        void PickTarget()
        {
            var p = Player.position;
            if (Lost)
            {
                // Patrol a slow circle around home while it can't see the player.
                float a = Random.Range(0f, Mathf.PI * 2f);
                target = Home + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(1f, 3f);
                target.y = Home.y + Random.Range(-0.3f, 0.3f);
                retargetT = Random.Range(2.5f, 4f);
                return;
            }
            // Hold a stand-off position on ITS side of the player (it has to fly there; no cutting in front).
            Vector3 from = transform.position - p; from.y = 0f;
            if (from.sqrMagnitude < 0.01f) from = Vector3.forward;
            from.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, from);
            target = p + from * Random.Range(3.5f, 5.5f) + side * Random.Range(-1.8f, 1.8f);
            // Never leave its patrol zone.
            Vector3 off = target - Home; off.y = 0f;
            if (off.magnitude > Leash) target = Home + off.normalized * Leash + Vector3.up * (target.y - Home.y);
            target.y = Mathf.Max(GameManager.I.FloorY + 0.9f, p.y + Random.Range(-0.4f, 0.8f));
            // Stay on the player's side of any wall (in the open, where it can see and be seen).
            if (World.Blocked(p, target, out var wallHit))
                target = wallHit.point - (target - p).normalized * 0.6f;
            // Over floor the phone has seen; anything else may be behind a wall AR has not recognised.
            float fy = GameManager.I.FloorY;
            if (!ARRig.I.Desktop && World.HasFloorMap(fy))
                for (int i = 0; i < 5 && !World.OnSeenFloor(target, fy); i++)
                    target = new Vector3(Mathf.Lerp(target.x, p.x, 0.22f), target.y, Mathf.Lerp(target.z, p.z, 0.22f));
            retargetT = Random.Range(1.8f, 3.5f);
        }

        protected override void OnLostPlayer()
        {
            chargeT = -1f;
            retargetT = 0f;
            Sfx.PlayAt("beep", transform.position, 0.4f, 0.6f);
        }

        protected override void OnFoundPlayer()
        {
            retargetT = 0f;
            leaveT = 0f;
            Sfx.PlayAt("charge", transform.position, 0.4f, 1.4f);
        }

        protected override void Update()
        {
            base.Update();
            if (Dead) return;
            float dt = Time.deltaTime, t = Time.time + seed;
            foreach (var r in rotors) r.Rotate(0f, 2000f * dt, 0f, Space.Self);
            if (GameManager.I.State != GameState.Playing) return;

            UpdateAwareness(dt);
            if (Lost && lostFor > GiveUpTime)
            {
                // Gave up: climb away and leave (it comes back later).
                leaveT += dt;
                transform.position += new Vector3(0f, 1.2f, 0f) * dt + transform.forward * -0.6f * dt;
                transform.localScale = Vector3.one * Mathf.Max(0.05f, 1f - leaveT / 2.5f);
                foreach (var r in rotors) r.Rotate(0f, 1500f * dt, 0f, Space.Self);
                if (leaveT > 2.5f) GiveUp();
                return;
            }
            retargetT -= dt;
            if (retargetT <= 0f) PickTarget();
            bool charging = chargeT >= 0f;
            Vector3 goal = target + Vector3.up * (Mathf.Sin(t * 2f) * 0.08f);
            float cap = maxSpeed * (charging ? 0.3f : Lost ? 0.6f : 1f);
            Vector3 was = transform.position;
            Vector3 next = Vector3.SmoothDamp(was, goal, ref vel, 1.0f, cap, dt);
            // Fly around walls, never through them.
            Vector3 slid = World.Slide(was, next - was, 0.25f, 0f);
            if ((slid - next).sqrMagnitude > 1e-6f) vel = (slid - was) / Mathf.Max(dt, 1e-4f);
            transform.position = slid;

            // Face the player and bank into the direction of travel.
            Vector3 toP = Player.position - transform.position;
            var look = Quaternion.LookRotation(toP.normalized);
            Vector3 localVel = Quaternion.Inverse(look) * vel;
            var tilt = Quaternion.Euler(localVel.z * 12f, 0f, -localVel.x * 14f);
            transform.rotation = Quaternion.Slerp(transform.rotation, look * tilt, dt * 5f);

            if (charging)
            {
                chargeT += dt;
                float k = chargeT / 0.7f;
                eye.localScale = Vector3.one * (0.09f * (1f + k * 0.8f));
                eyeLight.intensity = 1f + k * 6f;
                eyeMat.SetColor("_EmissionColor", Palette.Red * (4f + k * 10f));
                if (k >= 1f)
                {
                    Fire();
                    chargeT = -1f;
                    eye.localScale = Vector3.one * 0.09f;
                    eyeLight.intensity = 1f;
                    eyeMat.SetColor("_EmissionColor", Palette.Red * 4f);
                }
            }
            else
            {
                attackT -= dt;
                if (attackT <= 0f && !Lost && CanSee && toP.magnitude < FireRange)
                {
                    chargeT = 0f;
                    Sfx.PlayAt("charge", transform.position, 0.7f);
                    attackT = Mathf.Max(1.4f, Random.Range(2.4f, 4f) - wave * 0.15f);
                }
            }
        }

        void Fire()
        {
            Vector3 aim = (Player.position + Vector3.down * 0.05f - eye.position).normalized;
            Projectile.Spawn(eye.position + aim * 0.08f, aim, 3.2f + wave * 0.15f, 8f + wave * 0.5f);
            VFX.Flash(eye.position, Palette.Red, 0.15f, 0.12f);
            Sfx.PlayAt("laser", transform.position, 0.6f, 0.6f);
            vel -= aim * 0.6f; // recoil
        }

        protected override void OnHit(Vector3 point, bool crit)
        {
            VFX.Sparks(point, (point - transform.position).normalized, new Color(1f, 0.7f, 0.3f));
            vel += (transform.position - Player.position).normalized * 0.8f;
        }

        protected override void Die(Vector3 point)
        {
            VFX.Explosion(transform.position, Palette.Cyan, 0.5f);
            eyeMat.SetColor("_EmissionColor", Color.black);
            eyeLight.enabled = false;
            VFX.Trail(transform, new Color(0.3f, 0.3f, 0.32f, 0.8f), 40f, 0.18f, 1f, false);
            VFX.Trail(transform, Palette.Orange, 30f, 0.1f, 0.3f, true);
            VFX.Smoke(transform.position, 0.6f, true, 0.4f);
            VFX.Embers(transform.position, 0.6f);

            Destroy(GetComponent<Hitbox>());
            gameObject.layer = 2;
            GetComponent<SphereCollider>().radius = 0.18f;
            var rb = GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.linearVelocity = vel + Vector3.up * 0.5f;
            rb.angularVelocity = Random.insideUnitSphere * 8f;
            gameObject.AddComponent<DroneWreck>();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (eyeMat != null) Destroy(eyeMat);
        }
    }

    /// <summary>A falling drone: explodes when it hits the floor (or after a moment).</summary>
    public class DroneWreck : MonoBehaviour
    {
        float t;
        bool done;

        void Update()
        {
            t += Time.deltaTime;
            if (t > 1.8f) Boom();
        }

        void OnCollisionEnter(Collision c)
        {
            if (t > 0.15f) Boom();
        }

        void Boom()
        {
            if (done) return;
            done = true;
            VFX.Explosion(transform.position, Palette.Orange, 1.2f);
            VFX.Burst(transform.position, new Color(0.25f, 0.27f, 0.3f, 1f), 12, 3f, 0.05f, 1f, gravity: 1.5f, additive: false, radius: 0.1f);
            // Burning wreck: a thick smoke column with embers that lingers for a few seconds.
            float floor = GameManager.I != null ? GameManager.I.FloorY : transform.position.y;
            var ground = new Vector3(transform.position.x, Mathf.Max(floor + 0.05f, transform.position.y - 0.3f), transform.position.z);
            VFX.Smoke(ground, 1.5f, true, 3.5f);
            VFX.Smoke(ground + Vector3.up * 0.2f, 0.9f, false, 1f);
            VFX.Embers(ground, 1.2f);
            VFX.Shockwave(new Vector3(ground.x, floor, ground.z), 1.2f, Palette.Orange);
            Destroy(gameObject);
        }
    }
}
