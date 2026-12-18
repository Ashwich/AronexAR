using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>Code-built particle effects: sparks, explosions, portals, beams, damage numbers.</summary>
    public static class VFX
    {
        static Font font;

        public static ParticleSystem Burst(Vector3 pos, Color color, int count, float speed, float size, float life,
            float gravity = 0f, bool additive = true, bool stretch = false, float radius = 0.05f,
            Vector3? dir = null, float coneAngle = 0f, Transform follow = null)
        {
            var go = new GameObject("FX");
            go.transform.position = pos;
            if (dir.HasValue && dir.Value.sqrMagnitude > 0.0001f) go.transform.rotation = Quaternion.LookRotation(dir.Value);
            if (follow != null) go.transform.SetParent(follow, true);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 10;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var sh = ps.shape;
            if (dir.HasValue)
            {
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = coneAngle;
                sh.radius = Mathf.Max(0.001f, radius);
            }
            else
            {
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = Mathf.Max(0.001f, radius);
            }

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = additive ? Mats.ParticlesAdditive : Mats.ParticlesAlpha;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (stretch)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.06f;
                r.lengthScale = 1.5f;
            }

            ps.Play();
            Object.Destroy(go, life + 0.5f);
            return ps;
        }

        /// <summary>A continuous emitter attached to a moving object (e.g. a burning drone).</summary>
        public static ParticleSystem Trail(Transform follow, Color color, float rate, float size, float life, bool additive)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(follow, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.05f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = additive ? Mats.ParticlesAdditive : Mats.ParticlesAlpha;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        public static void Flash(Vector3 pos, Color c, float size, float duration, float endScale = 2.2f)
        {
            var q = Prim.GlowQuad(null, pos, size, c, true);
            var f = q.AddComponent<ScaleFade>();
            f.duration = duration;
            f.endScale = endScale;
        }

        public static void LightFlash(Vector3 pos, Color c, float intensity, float range, float duration)
        {
            var go = new GameObject("LightFlash");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            go.AddComponent<FadeLight>().duration = duration;
        }

        public static void Sparks(Vector3 pos, Vector3 normal, Color c)
        {
            Burst(pos, c, 14, 3.2f, 0.035f, 0.35f, gravity: 1f, stretch: true, radius: 0.01f, dir: normal, coneAngle: 55f);
            Flash(pos, c, 0.12f, 0.1f, 1.8f);
        }

        public static void Explosion(Vector3 pos, Color c, float scale = 1f)
        {
            Flash(pos, c, 0.45f * scale, 0.3f, 2.6f);
            Flash(pos, Color.white, 0.25f * scale, 0.14f, 2f);
            Burst(pos, Color.Lerp(c, Color.white, 0.4f), Mathf.RoundToInt(36 * scale), 5f * scale, 0.04f, 0.6f, gravity: 1.2f, stretch: true, radius: 0.05f);
            Burst(pos, Palette.Orange, Mathf.RoundToInt(22 * scale), 1.6f * scale, 0.22f * scale, 0.5f, radius: 0.1f * scale);
            Smoke(pos, 0.7f * scale, true, 0.5f);
            LightFlash(pos, Color.Lerp(c, Palette.Orange, 0.5f), 6f * scale, 4f * scale, 0.35f);
            Sfx.PlayAt("explode", pos, Mathf.Clamp01(0.6f + 0.3f * scale), Random.Range(0.85f, 1.1f) / Mathf.Max(0.7f, scale * 0.9f));
            if (ARRig.I != null)
            {
                float dist = Vector3.Distance(ARRig.I.Cam.transform.position, pos);
                ARRig.I.Shake(Mathf.Clamp01(1.5f - dist * 0.3f) * 0.02f * scale, 0.3f);
            }
        }

        /// <summary>Thick, slowly rising and spreading smoke. dark = burning machinery, light = dust.</summary>
        public static ParticleSystem Smoke(Vector3 pos, float scale = 1f, bool dark = true, float duration = 1.2f, Transform follow = null)
        {
            var go = new GameObject("Smoke");
            go.transform.position = pos;
            if (follow != null) go.transform.SetParent(follow, true);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f * Mathf.Sqrt(scale), 4f * Mathf.Sqrt(scale));
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f * scale, 0.7f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f * scale, 0.55f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            Color c0 = dark ? new Color(0.13f, 0.12f, 0.12f, 0.9f) : new Color(0.62f, 0.6f, 0.56f, 0.55f);
            Color c1 = dark ? new Color(0.32f, 0.31f, 0.3f, 0.75f) : new Color(0.72f, 0.7f, 0.66f, 0.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
            main.gravityModifier = -0.035f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;
            var em = ps.emission;
            em.rateOverTime = 26f * scale;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(14 * scale)) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.12f * scale;
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 1.6f;
            lim.dampen = 0.15f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f * scale;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.25f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1.15f, 1.15f, 1.15f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.SmokePuff;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = 2f;
            ps.Play();
            Object.Destroy(go, duration + 4.5f * Mathf.Sqrt(scale));
            return ps;
        }

        /// <summary>Glowing embers that drift upward (burning wreck).</summary>
        public static void Embers(Vector3 pos, float scale = 1f)
        {
            Burst(pos, Palette.Orange, Mathf.RoundToInt(24 * scale), 1.4f * scale, 0.025f, 1.4f, gravity: -0.12f, radius: 0.15f * scale, dir: Vector3.up, coneAngle: 50f);
        }

        /// <summary>Expanding ring on the floor (grenade blast).</summary>
        public static void Shockwave(Vector3 floorPos, float radius, Color c)
        {
            var disc = Prim.GlowQuad(null, floorPos + Vector3.up * 0.02f, 0.5f, c, false);
            disc.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var f = disc.AddComponent<ScaleFade>();
            f.duration = 0.45f;
            f.endScale = radius * 4.5f;
        }

        /// <summary>A short bright bullet streak flying from a to b.</summary>
        public static void Tracer(Vector3 a, Vector3 b, Color c)
        {
            var go = new GameObject("Tracer");
            var lr = Line(go.transform, a, a, c, 0.012f);
            lr.endWidth = 0.004f;
            var t = go.AddComponent<TracerMove>();
            t.a = a; t.b = b; t.lr = lr;
        }

        /// <summary>Bullet hitting a wall / floor: dust puff + a few sparks.</summary>
        public static void Impact(Vector3 pos, Vector3 normal)
        {
            Burst(pos, new Color(0.65f, 0.62f, 0.58f, 0.7f), 8, 0.8f, 0.08f, 0.6f, gravity: 0.2f, additive: false, radius: 0.01f, dir: normal, coneAngle: 35f);
            Burst(pos, new Color(1f, 0.8f, 0.5f), 6, 2.5f, 0.018f, 0.25f, gravity: 1.2f, stretch: true, radius: 0.005f, dir: normal, coneAngle: 50f);
        }

        // ---------------- bullet holes ----------------

        static Sprite holeSprite;
        static readonly Queue<BulletHoleMark> holes = new Queue<BulletHoleMark>();
        const int MaxHoles = 60;

        /// <summary>
        /// A bullet mark where a shot hit a wall or the floor: dark hole, a ring of chipped paint/plaster and a few
        /// cracks. Drawn as a sprite (the sprite shader works the same on every phone). Fades away after ~10 s.
        /// </summary>
        public static void BulletHole(Vector3 pos, Vector3 normal, Transform surface)
        {
            if (normal.sqrMagnitude < 0.01f) return;
            if (holeSprite == null) holeSprite = MakeHoleSprite();
            while (holes.Count >= MaxHoles)
            {
                var old = holes.Dequeue();
                if (old != null) Object.Destroy(old.gameObject);
            }
            var go = new GameObject("BulletHole");
            go.transform.position = pos + normal.normalized * 0.003f;
            go.transform.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float size = Random.Range(0.026f, 0.036f);
            go.transform.localScale = Vector3.one * size / (holeSprite.rect.width / holeSprite.pixelsPerUnit);
            if (surface != null && Mathf.Abs(surface.lossyScale.x - 1f) < 0.01f && Mathf.Abs(surface.lossyScale.y - 1f) < 0.01f) go.transform.SetParent(surface, true);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = holeSprite;
            r.color = Color.white;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            holes.Enqueue(go.AddComponent<BulletHoleMark>());
        }

        public static void ClearHoles()
        {
            while (holes.Count > 0) { var h = holes.Dequeue(); if (h != null) Object.Destroy(h.gameObject); }
        }

        static Sprite MakeHoleSprite()
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "BulletHole", filterMode = FilterMode.Bilinear };
            var px = new Color[N * N];
            var rnd = new System.Random(11);
            // A few radial cracks, each with its own angle and length.
            var cracks = new (float ang, float len, float w)[7];
            for (int i = 0; i < cracks.Length; i++) cracks[i] = ((float)(rnd.NextDouble() * Mathf.PI * 2), 0.45f + (float)rnd.NextDouble() * 0.45f, 0.018f + (float)rnd.NextDouble() * 0.012f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float ang = Mathf.Atan2(dy, dx);
                    float rr = Mathf.Sqrt(dx * dx + dy * dy);
                    float wob = 1f + 0.1f * Mathf.Sin(ang * 5f + 0.7f) + 0.07f * Mathf.Sin(ang * 11f + 2f) + 0.05f * Mathf.Sin(ang * 23f);
                    float d = rr * wob;
                    float noise = (float)rnd.NextDouble();
                    // 1. the hole itself: black, slightly soft edge
                    float hole = 1f - Mathf.SmoothStep(0.17f, 0.22f, d);
                    // 2. dark burnt/shadowed rim just around it
                    float rim = (1f - Mathf.SmoothStep(0.22f, 0.36f, d)) * (1f - hole);
                    // 3. chipped paint: a lighter, broken ring further out
                    float chip = Mathf.SmoothStep(0.3f, 0.36f, d) * (1f - Mathf.SmoothStep(0.5f, 0.62f, d * (0.9f + noise * 0.2f)));
                    chip *= Mathf.Clamp01(0.55f + 0.45f * Mathf.Sin(ang * 7f + 1.3f) + (noise - 0.5f) * 0.6f);
                    // 4. hairline cracks
                    float crack = 0f;
                    foreach (var c in cracks)
                    {
                        float da = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, c.ang * Mathf.Rad2Deg)) * Mathf.Deg2Rad * rr;
                        if (rr > 0.2f && rr < c.len) crack = Mathf.Max(crack, (1f - Mathf.SmoothStep(0f, c.w, da)) * (1f - rr / c.len));
                    }
                    Color col = new Color(0f, 0f, 0f, 0f);
                    col = Color.Lerp(col, new Color(0.78f, 0.76f, 0.72f, 0.85f), chip);      // exposed plaster
                    col = Color.Lerp(col, new Color(0.12f, 0.11f, 0.1f, 0.85f), crack * 0.8f);
                    col = Color.Lerp(col, new Color(0.16f, 0.14f, 0.12f, 0.9f), rim);
                    col = Color.Lerp(col, new Color(0.02f, 0.02f, 0.02f, 1f), hole);
                    if (d > 0.9f) col.a = 0f;
                    px[y * N + x] = col;
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }

        public static void Goo(Vector3 pos, int count = 12)
        {
            Burst(pos, new Color(0.45f, 0.85f, 0.2f, 0.95f), count, 2.2f, 0.06f, 0.6f, gravity: 1.6f, additive: false, radius: 0.04f);
        }

        /// <summary>Glowing portal on the floor that zombies climb out of.</summary>
        public static void Portal(Vector3 floorPos, Color c, float size)
        {
            var disc = Prim.GlowQuad(null, floorPos + Vector3.up * 0.01f, size * 0.6f, c, false);
            disc.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var f = disc.AddComponent<ScaleFade>();
            f.duration = 1.8f;
            f.endScale = 1.6f;
            var spin = disc.AddComponent<Spin>();
            spin.speed = new Vector3(0f, 0f, 90f);
            Burst(floorPos, c, 40, 1.4f, 0.05f, 1.2f, gravity: -0.15f, radius: size * 0.3f, dir: Vector3.up, coneAngle: 8f);
            Burst(floorPos, new Color(0.3f, 0.25f, 0.2f, 0.9f), 16, 1.2f, 0.05f, 0.7f, gravity: 1.5f, additive: false, radius: size * 0.25f, dir: Vector3.up, coneAngle: 40f);
            LightFlash(floorPos + Vector3.up * 0.3f, c, 3f, 2.5f, 1.2f);
        }

        public static void FloorPulse(Vector3 floorPos)
        {
            var disc = Prim.GlowQuad(null, floorPos + Vector3.up * 0.01f, 0.6f, Palette.Cyan, false);
            disc.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var f = disc.AddComponent<ScaleFade>();
            f.duration = 1.2f;
            f.endScale = 8f;
            Burst(floorPos, Palette.Cyan, 50, 1.5f, 0.04f, 1f, radius: 0.6f, dir: Vector3.up, coneAngle: 5f);
        }

        public static GameObject BlobShadow(Transform target, float size, bool shrinkWithHeight)
        {
            var q = Prim.Make(PrimitiveType.Quad, null, target.position, Vector3.one * size, Mats.Shadow);
            q.name = "Shadow";
            q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var b = q.AddComponent<Aronex.BlobShadow>();
            b.target = target;
            b.size = size;
            b.shrinkWithHeight = shrinkWithHeight;
            return q;
        }

        public static void Beam(Vector3 a, Vector3 b, Color c, float width)
        {
            var go = new GameObject("Beam");
            var outer = Line(go.transform, a, b, c, width * 2.4f);
            var core = Line(go.transform, a, b, Color.Lerp(c, Color.white, 0.75f), width * 0.7f);
            var f = go.AddComponent<BeamFade>();
            f.lines = new[] { outer, core };
            f.duration = 0.1f;
        }

        static LineRenderer Line(Transform parent, Vector3 a, Vector3 b, Color c, float w)
        {
            var g = new GameObject("Line");
            g.transform.SetParent(parent, false);
            var lr = g.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.startWidth = w;
            lr.endWidth = w * 0.6f;
            lr.sharedMaterial = Mats.BeamMat;
            lr.startColor = c;
            lr.endColor = c;
            lr.numCapVertices = 4;
            lr.textureMode = LineTextureMode.Stretch;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        public static void DamageNumber(Vector3 pos, float amount, bool crit)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("DamageNumber");
            go.transform.position = pos + Random.insideUnitSphere * 0.05f;
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            tm.text = crit ? Mathf.RoundToInt(amount) + "!" : Mathf.RoundToInt(amount).ToString();
            tm.fontSize = 64;
            tm.characterSize = crit ? 0.0045f : 0.0032f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = crit ? Palette.Gold : Color.white;
            go.AddComponent<FloatingText>();
        }
    }

    public class TracerMove : MonoBehaviour
    {
        public Vector3 a, b;
        public LineRenderer lr;
        float d;
        const float Speed = 140f, Len = 2.2f;
        void Update()
        {
            float total = Vector3.Distance(a, b);
            d += Speed * Time.deltaTime;
            if (d - Len >= total || total < 0.01f) { Destroy(gameObject); return; }
            Vector3 dir = (b - a) / total;
            lr.SetPosition(0, a + dir * Mathf.Clamp(d - Len, 0f, total));
            lr.SetPosition(1, a + dir * Mathf.Min(d, total));
        }
    }

    /// <summary>Lasts ~10 s, then fades out over 2 s.</summary>
    public class BulletHoleMark : MonoBehaviour
    {
        float t;
        SpriteRenderer r;

        void Awake() { r = GetComponent<SpriteRenderer>(); }

        void Update()
        {
            t += Time.deltaTime;
            if (t < 10f) return;
            float a = 1f - (t - 10f) / 2f;
            if (a <= 0f) { Destroy(gameObject); return; }
            if (r != null) r.color = new Color(1f, 1f, 1f, a);
        }
    }
}
