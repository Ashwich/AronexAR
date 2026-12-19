using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    /// <summary>RPG-7 round: flies straight, bursts on the first thing it meets and hurts every zombie nearby.</summary>
    public class Rocket : MonoBehaviour
    {
        const float Speed = 30f, Radius = 3.2f, Life = 3f;
        Vector3 vel;
        float dmg, age;

        public static void Launch(Vector3 from, Vector3 dir, float damage)
        {
            var go = new GameObject("Rocket");
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir));
            var r = go.AddComponent<Rocket>();
            r.vel = dir.normalized * Speed; r.dmg = damage;
            var body = Prim.Make(PrimitiveType.Capsule, go.transform, Vector3.zero, new Vector3(0.07f, 0.16f, 0.07f), Mats.Lit(new Color(0.25f, 0.3f, 0.18f)));
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            VFX.Trail(go.transform, new Color(1f, 0.55f, 0.15f), 70f, 0.07f, 0.35f, true);
        }

        void Update()
        {
            float step = vel.magnitude * Time.deltaTime;
            var hits = Physics.SphereCastAll(transform.position, 0.08f, vel.normalized, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            float best = float.MaxValue; Vector3 at = Vector3.zero; bool any = false;
            foreach (var h in hits)
            {
                if (h.collider.isTrigger && h.collider.GetComponentInParent<Enemy>() == null) continue;   // pickups, zones
                if (h.distance < best) { best = h.distance; at = h.point == Vector3.zero ? transform.position : h.point; any = true; }
            }
            if (any) { Explode(at); return; }
            transform.position += vel * Time.deltaTime;
            age += Time.deltaTime;
            if (age > Life) Explode(transform.position);
        }

        void Explode(Vector3 p)
        {
            VFX.Explosion(p, new Color(1f, 0.55f, 0.15f), 1.3f);
            Haptics.Light();
            var done = new HashSet<Enemy>();
            foreach (var c in Physics.OverlapSphere(p, Radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                var e = c.GetComponentInParent<Enemy>();
                if (e == null || e.Dead || !done.Add(e)) continue;
                float d = Vector3.Distance(p, c.ClosestPoint(p));
                float k = Mathf.Lerp(1f, 0.3f, d / Radius);
                e.TakeDamage(dmg * k, c.ClosestPoint(p), d < 1f);
            }
            if (done.Count > 0) { Sfx.Play("crit", 0.4f); UIManager.I?.HitMarker(true); }
            Destroy(gameObject);
        }
    }
}
