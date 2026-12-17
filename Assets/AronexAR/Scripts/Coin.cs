using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// A gold coin dropped by an enemy. It pops out, lands on the real floor and spins.
    /// Walk close to it (1.3 m) or shoot it to collect. Coins vanish after 25 seconds.
    /// </summary>
    public class Coin : MonoBehaviour, IDamageable
    {
        const float Life = 25f, PickupRange = 1.3f;

        Vector3 vel;
        float t, floorY, spin;
        bool landed, collecting;
        Transform visual;
        GameObject glow;

        public static void Drop(Vector3 pos, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Coin");
                go.transform.position = pos + Vector3.up * 0.5f;
                var c = go.AddComponent<Coin>();
                c.vel = new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(2.2f, 3f), Random.Range(-0.8f, 0.8f));
            }
        }

        void Start()
        {
            floorY = GameManager.I != null ? GameManager.I.FloorY : 0f;
            visual = PlayerWeapon.MakeProp("Coin", transform).transform;
            visual.localScale = Vector3.one * 2.2f; // easy to see across a room
            glow = Prim.GlowQuad(transform, Vector3.zero, 0.32f, new Color(1f, 0.8f, 0.25f, 0.8f), true);
            var col = gameObject.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.12f;
            spin = Random.Range(160f, 220f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            var cam = ARRig.I.Cam.transform;
            if (collecting)
            {
                transform.position = Vector3.MoveTowards(transform.position, cam.position - cam.up * 0.15f, dt * 6f);
                transform.localScale = Vector3.one * Mathf.Max(0.1f, transform.localScale.x - dt * 3f);
                if (Vector3.Distance(transform.position, cam.position) < 0.3f) Destroy(gameObject);
                return;
            }
            if (!landed)
            {
                vel += Physics.gravity * dt;
                transform.position += vel * dt;
                if (transform.position.y <= floorY + 0.09f && vel.y < 0f)
                {
                    transform.position = new Vector3(transform.position.x, floorY + 0.09f, transform.position.z);
                    vel = new Vector3(vel.x * 0.5f, -vel.y * 0.35f, vel.z * 0.5f);
                    if (vel.y < 0.4f) landed = true;
                    else Sfx.PlayAt("coin", transform.position, 0.25f, 1.6f);
                }
            }
            else
            {
                var p = transform.position;
                p.y = floorY + 0.14f + Mathf.Sin(t * 3f) * 0.03f;
                transform.position = p;
            }
            visual.Rotate(0f, spin * dt, 0f, Space.World);
            if (t > Life - 5f)
            {
                bool on = Mathf.Repeat(t * 6f, 1f) > 0.35f;
                visual.gameObject.SetActive(on);
                glow.SetActive(on);
            }
            if (t > Life) { Destroy(gameObject); return; }

            if (GameManager.I == null || GameManager.I.State != GameState.Playing) return;
            Vector3 d = transform.position - cam.position; d.y = 0f;
            if (d.magnitude < PickupRange) Collect();
        }

        public void TakeDamage(float amount, Vector3 point, bool crit) => Collect();

        void Collect()
        {
            if (collecting) return;
            collecting = true;
            Destroy(GetComponent<Collider>());
            visual.gameObject.SetActive(true);
            Sfx.Play("coin", 0.6f);
            VFX.Burst(transform.position, Palette.Gold, 16, 1.6f, 0.03f, 0.5f, radius: 0.05f);
            GameManager.I.CollectCoin(1);
        }
    }
}
