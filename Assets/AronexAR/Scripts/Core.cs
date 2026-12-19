using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aronex
{
    public enum GameMode { ZombieSurvival, DroneAssault, Multiplayer }
    public enum GameState { Menu, Scanning, Playing, GameOver }

    public interface IDamageable
    {
        void TakeDamage(float amount, Vector3 point, bool crit);
    }

    /// <summary>Marks a collider as part of an enemy. Head hitboxes deal bonus damage.</summary>
    public class Hitbox : MonoBehaviour
    {
        public Enemy owner;
        public float multiplier = 1f;
        public bool isHead;
    }

    public static class Palette
    {
        public static readonly Color Cyan = new Color(0f, 0.9f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.2f, 0.75f);
        public static readonly Color Lime = new Color(0.55f, 1f, 0.2f);
        public static readonly Color Gold = new Color(1f, 0.8f, 0.2f);
        public static readonly Color Red = new Color(1f, 0.22f, 0.2f);
        public static readonly Color Orange = new Color(1f, 0.55f, 0.15f);
        public static readonly Color Panel = new Color(0.075f, 0.125f, 0.165f, 0.9f);   // design ink #13202A
    }

    /// <summary>Material factory. Base materials live in Resources/AronexMaterials (created by Aronex > Setup Project)
    /// so their shaders are always included in phone builds.</summary>
    public static class Mats
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        static Material Base(string name, string fallbackShader)
        {
            string key = "base:" + name;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = Resources.Load<Material>("AronexMaterials/" + name);
            if (m == null)
            {
                Debug.LogWarning("[Aronex] Material '" + name + "' not found. Run the menu Aronex > Setup Project.");
                var sh = Shader.Find(fallbackShader);
                m = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
            }
            cache[key] = m;
            return m;
        }

        static Material Cached(string key, System.Func<Material> make)
        {
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = make();
            cache[key] = m;
            return m;
        }

        static string K(Color c) => c.ToString("F3");

        public static Material Lit(Color c, float metallic = 0f, float smoothness = 0.35f) =>
            Cached("lit" + K(c) + metallic + "_" + smoothness, () =>
            {
                var m = new Material(Base("Lit", "Standard"));
                m.color = c;
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Glossiness", smoothness);
                return m;
            });

        public static Material Glow(Color c, float intensity = 2.5f) =>
            Cached("glow" + K(c) + intensity, () =>
            {
                var m = new Material(Base("LitEmissive", "Standard"));
                m.color = c;
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * intensity);
                return m;
            });

        /// <summary>Soft additive glow (uses the soft-dot texture). Good for quads, halos and portals.</summary>
        public static Material Additive(Color c) =>
            Cached("add" + K(c), () =>
            {
                var m = new Material(Base("Additive", "Legacy Shaders/Particles/Additive"));
                m.SetColor("_TintColor", new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, c.a * 0.5f));
                return m;
            });

        /// <summary>Soft alpha-blended material (smoke, goo, shadows, grids).</summary>
        public static Material Alpha(Color c) =>
            Cached("alpha" + K(c), () =>
            {
                var m = new Material(Base("Smoke", "Legacy Shaders/Particles/Alpha Blended"));
                m.SetColor("_TintColor", new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, c.a * 0.5f));
                return m;
            });

        public static Material ParticlesAdditive => Base("Additive", "Legacy Shaders/Particles/Additive");
        public static Material ParticlesAlpha => Base("Smoke", "Legacy Shaders/Particles/Alpha Blended");
        public static Material BeamMat => Base("Beam", "Legacy Shaders/Particles/Additive");
        public static Material SmokePuff => Base("SmokePuff", "Legacy Shaders/Particles/Alpha Blended");
        public static Material Shadow => Alpha(new Color(0f, 0f, 0f, 0.55f));
        public static Material NewAlpha() => new Material(Base("Smoke", "Legacy Shaders/Particles/Alpha Blended"));
    }

    /// <summary>Builds characters and props out of primitives.</summary>
    public static class Prim
    {
        public static Transform Pivot(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        public static GameObject Make(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (!keepCollider)
            {
                var c = go.GetComponent<Collider>();
                if (c != null) Object.Destroy(c);
            }
            return go;
        }

        /// <summary>A soft glowing quad (no collider).</summary>
        public static GameObject GlowQuad(Transform parent, Vector3 localPos, float size, Color c, bool billboard)
        {
            var go = Make(PrimitiveType.Quad, parent, localPos, Vector3.one * size, Mats.Additive(c));
            if (billboard) go.AddComponent<Billboard>();
            return go;
        }
    }

    public class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = ARRig.I != null ? ARRig.I.Cam : Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }

    public class Spin : MonoBehaviour
    {
        public Vector3 speed;
        void Update() => transform.Rotate(speed * Time.deltaTime, Space.Self);
    }

    public class FadeLight : MonoBehaviour
    {
        public float duration = 0.15f;
        Light l; float i0, t0;
        void Start() { l = GetComponent<Light>(); i0 = l.intensity; t0 = Time.time; }
        void Update()
        {
            float k = (Time.time - t0) / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            l.intensity = i0 * (1f - k);
        }
    }

    /// <summary>Grows a glow quad and fades it out, then destroys it.</summary>
    public class ScaleFade : MonoBehaviour
    {
        public float duration = 0.3f, endScale = 2f;
        Material m; Color c0; Vector3 s0; float t0;
        void Start()
        {
            var r = GetComponent<Renderer>();
            m = r.material;
            c0 = m.GetColor("_TintColor");
            s0 = transform.localScale;
            t0 = Time.time;
        }
        void Update()
        {
            float k = (Time.time - t0) / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            float e = 1f - (1f - k) * (1f - k);
            transform.localScale = s0 * Mathf.Lerp(1f, endScale, e);
            m.SetColor("_TintColor", c0 * (1f - k));
        }
        void OnDestroy() { if (m != null) Destroy(m); }
    }

    /// <summary>Waits, shrinks to nothing, destroys. Used for zombie debris.</summary>
    public class Shrinker : MonoBehaviour
    {
        public float delay = 1.6f, duration = 0.6f;
        float t; Vector3 s0;
        void Start() => s0 = transform.localScale;
        void Update()
        {
            t += Time.deltaTime;
            if (t < delay) return;
            float k = (t - delay) / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            transform.localScale = s0 * (1f - k);
        }
    }

    public class FloatingText : MonoBehaviour
    {
        public float life = 0.8f;
        TextMesh tm; Color c; float t; Vector3 drift;
        void Start()
        {
            tm = GetComponent<TextMesh>();
            c = tm.color;
            drift = new Vector3(Random.Range(-0.15f, 0.15f), 0.7f, 0f);
        }
        void LateUpdate()
        {
            t += Time.deltaTime;
            float k = t / life;
            if (k >= 1f) { Destroy(gameObject); return; }
            transform.position += drift * Time.deltaTime;
            var cam = ARRig.I != null ? ARRig.I.Cam : Camera.main;
            if (cam != null) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
            float pop = k < 0.15f ? Mathf.Lerp(0.6f, 1.3f, k / 0.15f) : Mathf.Lerp(1.3f, 1f, (k - 0.15f) / 0.85f);
            transform.localScale = Vector3.one * pop;
            tm.color = new Color(c.r, c.g, c.b, 1f - k * k);
        }
    }

    /// <summary>Soft dark disc that sits on the floor under a target.</summary>
    public class BlobShadow : MonoBehaviour
    {
        public Transform target;
        public float size = 0.6f;
        public bool shrinkWithHeight;
        void LateUpdate()
        {
            if (target == null) { Destroy(gameObject); return; }
            float floor = GameManager.I != null ? GameManager.I.FloorY : 0f;
            var p = target.position;
            transform.position = new Vector3(p.x, floor + 0.005f, p.z);
            float s = size;
            if (shrinkWithHeight) s *= Mathf.Clamp(1.3f - (p.y - floor) * 0.3f, 0.35f, 1.2f);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    public class BeamFade : MonoBehaviour
    {
        public LineRenderer[] lines;
        public float duration = 0.09f;
        float t; float[] w0, w1; Color[] c0;
        void Start()
        {
            w0 = new float[lines.Length]; w1 = new float[lines.Length]; c0 = new Color[lines.Length];
            for (int i = 0; i < lines.Length; i++) { w0[i] = lines[i].startWidth; w1[i] = lines[i].endWidth; c0[i] = lines[i].startColor; }
        }
        void Update()
        {
            t += Time.deltaTime;
            float k = t / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i].startWidth = w0[i] * (1f - k);
                lines[i].endWidth = w1[i] * (1f - k);
                var c = c0[i]; c.a *= 1f - k;
                lines[i].startColor = c; lines[i].endColor = c;
            }
        }
    }
}
