using UnityEngine;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>Drone plasma orb. Flies at the player; can be shot down for bonus points.</summary>
    public class Projectile : MonoBehaviour, IDamageable
    {
        Vector3 dir;
        float speed, damage, life;

        public static Projectile Spawn(Vector3 pos, Vector3 dir, float speed, float damage)
        {
            var core = new Color(1f, 0.35f, 0.15f);
            var go = Prim.Make(PrimitiveType.Sphere, null, pos, Vector3.one * 0.08f, Mats.Glow(core, 5f), true);
            go.name = "PlasmaOrb";
            var col = go.GetComponent<SphereCollider>();
            col.radius = 1.6f; // generous hitbox so it can be shot down
            col.isTrigger = true;

            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.25f;
            tr.startWidth = 0.07f;
            tr.endWidth = 0f;
            tr.sharedMaterial = Mats.BeamMat;
            tr.startColor = new Color(1f, 0.45f, 0.2f, 1f);
            tr.endColor = new Color(1f, 0.1f, 0.1f, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;

            Prim.GlowQuad(go.transform, Vector3.zero, 3.2f, new Color(1f, 0.3f, 0.15f, 1f), true);

            var lg = new GameObject("Light");
            lg.transform.SetParent(go.transform, false);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = core;
            l.range = 0.9f;
            l.intensity = 2f;

            var p = go.AddComponent<Projectile>();
            p.dir = dir;
            p.speed = speed;
            p.damage = damage;
            return p;
        }

        void Update()
        {
            if (GameManager.I.State != GameState.Playing) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;
            life += dt;
            Vector3 was = transform.position;
            transform.position += dir * (speed * dt);
            // Real walls and tables stop drone shots.
            if (World.Blocked(was, transform.position, out var wall))
            {
                VFX.Impact(wall.point, wall.normal);
                VFX.Burst(wall.point, Palette.Orange, 10, 1.5f, 0.04f, 0.4f, radius: 0.02f);
                Destroy(gameObject);
                return;
            }

            var cam = ARRig.I.Cam.transform.position;
            if ((transform.position - cam).sqrMagnitude < 0.3f * 0.3f)
            {
                PlayerHealth.I.TakeDamage(damage);
                VFX.Flash(transform.position, Palette.Red, 0.3f, 0.15f);
                Destroy(gameObject);
                return;
            }
            if (life > 7f || transform.position.y < GameManager.I.FloorY)
            {
                VFX.Burst(transform.position, Palette.Orange, 10, 1.5f, 0.04f, 0.4f, radius: 0.02f);
                Destroy(gameObject);
            }
        }

        public void TakeDamage(float amount, Vector3 point, bool crit)
        {
            VFX.Flash(transform.position, new Color(1f, 0.6f, 0.2f), 0.3f, 0.15f);
            VFX.Burst(transform.position, Palette.Orange, 16, 2.5f, 0.03f, 0.4f, stretch: true, radius: 0.02f);
            VFX.DamageNumber(transform.position, 25, true);
            Sfx.Play("crit", 0.5f, 1.3f);
            GameManager.I.AddBonus(25, 1);
            Destroy(gameObject);
        }
    }
}
