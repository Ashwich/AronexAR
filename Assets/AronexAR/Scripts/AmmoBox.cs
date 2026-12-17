using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Ammo pickups. Every gun takes its own kind of ammo (pistol, rifle, heavy, belt, shells), colour-coded:
    ///  - Supply crates appear somewhere 5-12 m away every ~40 s (and quickly when you are nearly out), with a tall
    ///    light beam so you can find them across a room. They carry the kind you are shortest of: 2 magazines.
    ///  - Enemies sometimes drop a small ammo box (1 magazine), usually for the gun in your hands.
    /// Walk within 1.2 m to pick up. Shooting does not collect ammo.
    /// </summary>
    public class AmmoBox : MonoBehaviour
    {
        public const float PickupRange = 1.2f, CrateLife = 90f, SmallLife = 25f;

        public bool Crate { get; private set; }
        public AmmoType Type { get; private set; }
        public float Age => t;
        public bool Landed => landed;
        float t, life, floorY;
        Vector3 vel;
        bool landed, taken;
        Transform visual;
        GameObject beam, glow;

        public static AmmoBox SpawnCrate(Vector3 floorPos)
        {
            var go = new GameObject("AmmoCrate");
            go.transform.position = floorPos + Vector3.up * 2.5f;
            var a = go.AddComponent<AmmoBox>();
            a.Crate = true;
            a.Type = PlayerWeapon.I.NeededAmmo;
            a.life = CrateLife;
            a.vel = Vector3.zero;
            return a;
        }

        public static void DropSmall(Vector3 pos)
        {
            var go = new GameObject("AmmoBox");
            go.transform.position = pos;
            var a = go.AddComponent<AmmoBox>();
            a.Crate = false;
            a.Type = Random.value < 0.65f ? PlayerWeapon.I.Def.ammo : PlayerWeapon.I.NeededAmmo;
            a.life = SmallLife;
            a.vel = new Vector3(Random.Range(-0.7f, 0.7f), Random.Range(1.8f, 2.6f), Random.Range(-0.7f, 0.7f));
        }

        void Start()
        {
            floorY = GameManager.I != null ? GameManager.I.FloorY : 0f;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            float k = Crate ? 1f : 0.55f;
            var olive = Mats.Lit(new Color(0.27f, 0.31f, 0.19f), 0.15f, 0.35f);
            var dark = Mats.Lit(new Color(0.12f, 0.13f, 0.1f), 0.4f, 0.45f);
            var tint = AmmoInfo.Colour(Type);
            var yellow = Mats.Lit(tint, 0f, 0.4f);
            var brass = Mats.Lit(new Color(0.85f, 0.65f, 0.3f), 0.9f, 0.65f);
            // Military ammo can: body, lid, handle, stencil stripe, and a few rounds on top.
            Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.09f, 0f) * k, new Vector3(0.32f, 0.18f, 0.16f) * k, olive);
            Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.185f, 0f) * k, new Vector3(0.335f, 0.025f, 0.17f) * k, dark);
            Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.215f, 0f) * k, new Vector3(0.12f, 0.018f, 0.025f) * k, dark);
            Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.1f, 0.0805f) * k, new Vector3(0.26f, 0.04f, 0.002f) * k, yellow);
            Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.1f, -0.0805f) * k, new Vector3(0.26f, 0.04f, 0.002f) * k, yellow);
            if (Crate)
            {
                for (int i = 0; i < 5; i++)
                {
                    bool shell = Type == AmmoType.Shell, big = Type == AmmoType.Heavy || Type == AmmoType.Belt;
                    var r = Prim.Make(PrimitiveType.Cylinder, visual, new Vector3(-0.09f + i * 0.045f, 0.235f, 0.035f),
                        new Vector3(shell ? 0.028f : 0.018f, big ? 0.05f : 0.035f, shell ? 0.028f : 0.018f), shell ? yellow : brass);
                    r.transform.localRotation = Quaternion.Euler(0f, 0f, 8f * (i - 2));
                }
                // Tall beacon of light, visible from anywhere in the room.
                beam = Prim.GlowQuad(transform, new Vector3(0f, 1.6f, 0f), 1f, new Color(tint.r, tint.g, tint.b, 0.45f), true);
                beam.transform.localScale = new Vector3(0.12f, 3.2f, 1f);
            }
            glow = Prim.GlowQuad(transform, new Vector3(0f, 0.12f * k, 0f), 0.55f * k, new Color(tint.r, tint.g, tint.b, 0.5f), true);
            VFX.BlobShadow(transform, 0.35f * k, false);
            if (Crate)
            {
                Sfx.Play("beep", 0.5f, 0.9f);
                UIManager.I?.Toast(AmmoInfo.Name(Type) + " AMMO DROPPED  -  follow the light beam (see radar)");
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            if (taken) return;

            if (!landed)
            {
                vel += Physics.gravity * (Crate ? 0.35f : 1f) * dt;   // crates parachute down slowly
                transform.position += vel * dt;
                if (transform.position.y <= floorY && vel.y < 0f)
                {
                    transform.position = new Vector3(transform.position.x, floorY, transform.position.z);
                    if (!Crate && -vel.y > 1f) vel = new Vector3(vel.x * 0.4f, -vel.y * 0.3f, vel.z * 0.4f);
                    else { landed = true; if (Crate) VFX.Shockwave(transform.position, 0.6f, Palette.Gold); }
                }
            }
            visual.Rotate(0f, (Crate ? 25f : 60f) * dt, 0f, Space.World);
            if (beam != null) beam.transform.localScale = new Vector3(0.12f + Mathf.Sin(t * 3f) * 0.02f, 3.2f, 1f);

            if (t > life - 5f)
            {
                bool on = Mathf.Repeat(t * 5f, 1f) > 0.3f;
                visual.gameObject.SetActive(on);
                if (glow != null) glow.SetActive(on);
            }
            if (t > life) { Destroy(gameObject); return; }

            var gm = GameManager.I;
            if (gm == null || gm.State != GameState.Playing || PlayerHealth.I == null || !PlayerHealth.I.Alive) return;
            var cam = ARRig.I.Cam.transform;
            Vector3 d = transform.position - cam.position; d.y = 0f;
            if (d.magnitude < PickupRange) Take();
        }

        void Take()
        {
            var pw = PlayerWeapon.I;
            int got = pw.AddAmmo(Type, Crate ? 2f : 1f);
            if (got <= 0)
            {
                // Already full: leave it for later.
                if (Time.frameCount % 90 == 0) UIManager.I.Toast(pw.Uses(Type) ? "AMMO FULL" : AmmoInfo.Name(Type) + " AMMO  -  not for your guns");
                return;
            }
            taken = true;
            Sfx.Play("magin", 0.8f);
            Sfx.Play("coin", 0.35f, 0.7f);
            VFX.Burst(transform.position + Vector3.up * 0.15f, Palette.Gold, 14, 1.2f, 0.03f, 0.5f, radius: 0.08f);
            UIManager.I.Toast("+" + got + " " + AmmoInfo.Name(Type) + (Type == AmmoType.Shell ? "S" : " ROUNDS"));
            Destroy(gameObject);
        }
    }
}
