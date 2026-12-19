using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// A multiplayer pickup on the real floor: a first-aid box (+50 health) or an ammo can (2 magazines).
    /// A light beam shows where it is from across the room. Walk onto it (within 0.8 m) to take it; the host
    /// decides who got there first.
    /// </summary>
    public class MpPickup : MonoBehaviour
    {
        public const float Range = 0.8f;
        NetGame.Pickup data;
        Transform visual;
        float t, nextAsk, nextFullMsg;
        bool gone;

        public static MpPickup Create(NetGame.Pickup pk, Vector3 floorPos)
        {
            var go = new GameObject(pk.kind == NetGame.PickupKind.Health ? "HealthKit" : "AmmoCan");
            go.transform.position = floorPos;
            var m = go.AddComponent<MpPickup>();
            m.data = pk;
            m.Build();
            return m;
        }

        void Build()
        {
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            bool health = data.kind == NetGame.PickupKind.Health;
            Color tint = health ? new Color(0.2f, 1f, 0.45f) : new Color(1f, 0.8f, 0.2f);
            if (health)
            {
                var white = Mats.Lit(new Color(0.92f, 0.93f, 0.95f), 0f, 0.5f);
                var red = Mats.Lit(new Color(0.85f, 0.08f, 0.08f), 0f, 0.45f);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.09f, 0f), new Vector3(0.3f, 0.18f, 0.2f), white);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.185f, 0f), new Vector3(0.1f, 0.012f, 0.03f), red);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.185f, 0f), new Vector3(0.03f, 0.012f, 0.1f), red);
                foreach (float z in new[] { 0.1005f, -0.1005f })
                {
                    Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.09f, z), new Vector3(0.11f, 0.035f, 0.002f), red);
                    Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.09f, z), new Vector3(0.035f, 0.11f, 0.002f), red);
                }
            }
            else
            {
                var olive = Mats.Lit(new Color(0.27f, 0.31f, 0.19f), 0.15f, 0.35f);
                var dark = Mats.Lit(new Color(0.12f, 0.13f, 0.1f), 0.4f, 0.45f);
                var yellow = Mats.Lit(tint, 0f, 0.4f);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.09f, 0f), new Vector3(0.32f, 0.18f, 0.16f), olive);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.185f, 0f), new Vector3(0.335f, 0.025f, 0.17f), dark);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.1f, 0.0805f), new Vector3(0.26f, 0.04f, 0.002f), yellow);
                Prim.Make(PrimitiveType.Cube, visual, new Vector3(0f, 0.1f, -0.0805f), new Vector3(0.26f, 0.04f, 0.002f), yellow);
            }
            var beam = Prim.GlowQuad(transform, new Vector3(0f, 1.4f, 0f), 1f, new Color(tint.r, tint.g, tint.b, 0.4f), true);
            beam.transform.localScale = new Vector3(0.1f, 2.8f, 1f);
            Prim.GlowQuad(transform, new Vector3(0f, 0.12f, 0f), 0.55f, new Color(tint.r, tint.g, tint.b, 0.5f), true);
            VFX.BlobShadow(transform, 0.35f, false);
            VFX.Shockwave(transform.position, 0.5f, tint);
        }

        void Update()
        {
            if (gone) return;
            t += Time.deltaTime;
            visual.Rotate(0f, 35f * Time.deltaTime, 0f, Space.World);
            visual.localPosition = new Vector3(0f, 0.03f + Mathf.Sin(t * 2.5f) * 0.02f, 0f);
            // keep it on this phone's floor if the floor estimate moves
            var p = transform.position;
            if (GameManager.I != null && Mathf.Abs(p.y - GameManager.I.FloorY) > 0.01f) transform.position = new Vector3(p.x, GameManager.I.FloorY, p.z);

            var ng = NetGame.I;
            if (ng == null || !NetGame.Active || PlayerHealth.I == null || !PlayerHealth.I.Alive) return;
            var cam = ARRig.I.Cam.transform;
            Vector3 d = transform.position - cam.position; d.y = 0f;
            if (d.magnitude > Range || Time.time < nextAsk) return;
            bool full = data.kind == NetGame.PickupKind.Health ? PlayerHealth.I.HP >= PlayerHealth.Max - 0.5f : PlayerWeapon.I.AmmoFull;
            if (full)
            {
                if (Time.time > nextFullMsg) { nextFullMsg = Time.time + 3f; UIManager.I.Toast(data.kind == NetGame.PickupKind.Health ? "HEALTH FULL" : "AMMO FULL"); }
                return;
            }
            nextAsk = Time.time + 0.5f;
            ng.RequestTake(data.id);
        }

        public void Collected(bool byMe)
        {
            if (gone) return;
            gone = true;
            var c = data.kind == NetGame.PickupKind.Health ? new Color(0.2f, 1f, 0.45f) : Palette.Gold;
            VFX.Burst(transform.position + Vector3.up * 0.15f, c, byMe ? 18 : 10, 1.2f, 0.03f, 0.5f, radius: 0.08f);
            Destroy(gameObject);
        }
    }
}
