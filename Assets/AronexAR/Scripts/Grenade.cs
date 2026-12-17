using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>
    /// Frag grenade. Hold the grenade button to see a dotted throw arc and the landing ring (blast radius),
    /// release to throw. It bounces on the real floor and explodes after a short fuse.
    /// </summary>
    public class Grenade : MonoBehaviour
    {
        public const float Radius = 2.6f, MaxDamage = 260f, Fuse = 2.3f, Speed = 8f;
        const float SelfDamage = 55f;

        public int owner = -1;
        public bool live = true; // false = visual copy of another player's grenade
        float t;
        Light blink;
        bool done;

        // ----- arc preview -----
        static LineRenderer arc, arcShadow, ring, ringShadow;
        static GameObject marker;
        static Material dotMat;
        static readonly List<Vector3> pts = new List<Vector3>();

        public static Vector3 ThrowOrigin(Transform cam) => cam.position + cam.forward * 0.3f - cam.right * 0.14f - cam.up * 0.1f;

        public static Vector3 ThrowVelocity(Transform cam)
        {
            Vector3 d = cam.forward;
            d = (d + Vector3.up * 0.32f).normalized;
            return d * Speed;
        }

        public static void ShowArc(Vector3 p0, Vector3 v0, float floorY)
        {
            if (arc == null) BuildArc();
            arc.gameObject.SetActive(true);
            arcShadow.gameObject.SetActive(true);
            marker.SetActive(true);
            pts.Clear();
            Vector3 p = p0, v = v0;
            const float dt = 0.025f;
            Vector3 land = p;
            bool hit = false;
            for (int i = 0; i < 160; i++)
            {
                pts.Add(p);
                Vector3 np = p + v * dt;
                v += Physics.gravity * dt;
                if (Physics.Linecast(p, np, out RaycastHit h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    land = h.point;
                    hit = true;
                    break;
                }
                if (np.y <= floorY)
                {
                    float k = (p.y - floorY) / Mathf.Max(0.0001f, p.y - np.y);
                    land = Vector3.Lerp(p, np, k);
                    hit = true;
                    break;
                }
                p = np;
            }
            pts.Add(hit ? land : p);
            var arr = pts.ToArray();
            arc.positionCount = arcShadow.positionCount = arr.Length;
            arc.SetPositions(arr);
            arcShadow.SetPositions(arr);
            float fy = hit ? land.y : floorY;
            marker.transform.position = new Vector3(land.x, Mathf.Max(fy, floorY) + 0.02f, land.z);
            float pulse = 1f + Mathf.Sin(Time.time * 8f) * 0.04f;
            marker.transform.localScale = Vector3.one * pulse;
        }

        public static void HideArc()
        {
            if (arc != null) { arc.gameObject.SetActive(false); arcShadow.gameObject.SetActive(false); }
            if (marker != null) marker.SetActive(false);
        }

        static void BuildArc()
        {
            // Alpha-blended (not additive) so the preview stays readable on bright rooms and on the camera feed:
            // a dark soft outline with bright dotted core on top.
            dotMat = new Material(Mats.ParticlesAlpha);
            dotMat.mainTexture = DotStrip();
            dotMat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            dotMat.mainTextureScale = new Vector2(9f, 1f);   // Tile mode: 9 dots per metre
            arcShadow = MakeLine("GrenadeArcShadow", BeamAlpha(), 0.085f,
                new Color(0f, 0f, 0f, 0.15f), new Color(0f, 0f, 0f, 0.55f), LineTextureMode.Stretch);
            arc = MakeLine("GrenadeArc", dotMat, 0.06f, new Color(1f, 1f, 1f, 0.55f), new Color(1f, 0.62f, 0.12f, 1f), LineTextureMode.Tile);
            arc.sortingOrder = 2;          // core always over its outline

            marker = new GameObject("GrenadeMarker");
            var dot = Prim.GlowQuad(marker.transform, Vector3.zero, 0.4f, new Color(1f, 0.45f, 0.1f), false);
            dot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringShadow = MakeRing(marker.transform, "BlastRingShadow", 0.09f, new Color(0f, 0f, 0f, 0.45f));
            ring = MakeRing(marker.transform, "BlastRing", 0.05f, new Color(1f, 0.4f, 0.1f, 0.95f));
            ring.sortingOrder = 2;
            HideArc();
        }

        /// <summary>One soft round dot in a cell that repeats (the shared SoftDot texture clamps, which kills tiling).</summary>
        static Texture2D DotStrip()
        {
            const int w = 64, h = 32;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float d = Vector2.Distance(new Vector2((x + 0.5f) / w * 2f, (y + 0.5f) / h), new Vector2(1f, 0.5f)) / 0.5f;
                    float a = Mathf.Clamp01((1f - d) * 3f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply(true);
            return t;
        }

        static Material beamAlpha;
        static Material BeamAlpha()
        {
            if (beamAlpha == null)
            {
                beamAlpha = new Material(Mats.ParticlesAlpha);
                beamAlpha.mainTexture = Mats.BeamMat.mainTexture;
                beamAlpha.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            }
            return beamAlpha;
        }

        static LineRenderer MakeLine(string name, Material m, float width, Color a, Color b, LineTextureMode mode)
        {
            var lr = new GameObject(name).AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = m;
            lr.textureMode = mode;
            lr.widthMultiplier = width;
            lr.startColor = a;
            lr.endColor = b;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 3;
            return lr;
        }

        static LineRenderer MakeRing(Transform parent, string name, float width, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 72;
            for (int i = 0; i < 72; i++)
            {
                float a = i / 72f * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * Radius, 0.005f, Mathf.Sin(a) * Radius));
            }
            lr.widthMultiplier = width;
            lr.sharedMaterial = BeamAlpha();
            lr.startColor = lr.endColor = c;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        // ----- the grenade itself -----

        public static Grenade Throw(Vector3 pos, Vector3 vel, int owner, bool live)
        {
            var go = new GameObject("Grenade");
            go.transform.position = pos;
            go.layer = 2; // ignore raycasts so bullets pass through it
            var model = PlayerWeapon.MakeProp("Grenade", go.transform);
            model.transform.localScale = Vector3.one * 1.3f;
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.045f;
            var pm = new PhysicsMaterial("nade") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.7f,
                bounceCombine = PhysicsMaterialCombine.Maximum };
            col.sharedMaterial = pm;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.8f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = vel;
            rb.angularVelocity = Random.insideUnitSphere * 10f;
            var g = go.AddComponent<Grenade>();
            g.owner = owner;
            g.live = live;
            Sfx.PlayAt("throw", pos, 0.7f);
            if (live && NetGame.Active) NetGame.I.SendGrenade(pos, vel);
            return g;
        }

        void Start()
        {
            var lg = new GameObject("Blink");
            lg.transform.SetParent(transform, false);
            blink = lg.AddComponent<Light>();
            blink.type = LightType.Point;
            blink.color = Palette.Red;
            blink.range = 0.6f;
        }

        void Update()
        {
            t += Time.deltaTime;
            float rate = Mathf.Lerp(3f, 14f, t / Fuse);
            blink.intensity = Mathf.Repeat(t * rate, 1f) < 0.3f ? 2.5f : 0f;
            if (transform.position.y < (GameManager.I != null ? GameManager.I.FloorY : 0f) - 2f) Destroy(gameObject);
            if (t >= Fuse) Explode();
        }

        void OnCollisionEnter(Collision c)
        {
            float imp = c.relativeVelocity.magnitude;
            if (imp > 0.8f) Sfx.PlayAt("bounce", transform.position, Mathf.Clamp01(imp / 6f) * 0.6f, Random.Range(0.9f, 1.15f));
        }

        void Explode()
        {
            if (done) return;
            done = true;
            Vector3 pos = transform.position;
            float floor = GameManager.I != null ? GameManager.I.FloorY : pos.y;
            VFX.Explosion(pos, Palette.Orange, 1.6f);
            VFX.Smoke(new Vector3(pos.x, Mathf.Max(pos.y, floor + 0.1f), pos.z), 1.7f, true, 1.2f);
            VFX.Smoke(pos + Vector3.up * 0.1f, 1.1f, false, 0.6f);
            VFX.Shockwave(new Vector3(pos.x, floor, pos.z), Radius, new Color(1f, 0.55f, 0.2f));
            VFX.Burst(pos, new Color(0.3f, 0.28f, 0.25f, 1f), 30, 6f, 0.03f, 0.8f, gravity: 2f, additive: false, radius: 0.05f);

            if (live && GameManager.I != null)
            {
                foreach (var e in GameManager.I.Enemies.ToArray())
                {
                    if (e == null || e.Dead) continue;
                    float d = Vector3.Distance(e.Center, pos);
                    if (d < Radius) e.TakeDamage(MaxDamage * Mathf.Pow(1f - d / Radius, 0.7f), e.Center, false);
                }
                foreach (var c in FindObjectsByType<Projectile>())
                    if (Vector3.Distance(c.transform.position, pos) < Radius) c.TakeDamage(1f, c.transform.position, false);
            }
            // Anyone close to the blast (including you) gets hurt. In multiplayer each phone checks itself.
            var cam = ARRig.I.Cam.transform.position;
            Vector3 body = new Vector3(cam.x, Mathf.Max(floor + 0.5f, cam.y - 0.5f), cam.z);
            float pd = Vector3.Distance(body, pos);
            if (pd < Radius && GameManager.I != null && GameManager.I.State == GameState.Playing)
            {
                float dmg = (NetGame.Active ? 140f : SelfDamage) * Mathf.Pow(1f - pd / Radius, 0.8f);
                if (NetGame.Active) NetGame.I.TakeGrenadeDamage(owner, dmg);
                else PlayerHealth.I.TakeDamage(dmg);
            }
            Destroy(gameObject);
        }
    }
}
