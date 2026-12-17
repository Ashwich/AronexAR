using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Real surface detail for the guns, generated once at start: brushed / machined steel with scratches,
    /// stippled polymer grips, and a fine-grain painted finish on receivers, each with an albedo, a normal map
    /// and a metal/gloss map (scratches catch the light, grime dulls it). The models' box UVs wrap them.
    /// Uses Resources/AronexMaterials/LitDetail (Standard shader with normal + gloss maps enabled), so the
    /// shader variant is kept in phone builds.
    /// </summary>
    public static class GunSurface
    {
        public enum Kind { Steel, Polymer, Finish }

        const int N = 256;
        static readonly Dictionary<Kind, float[]> heights = new Dictionary<Kind, float[]>();
        static readonly Dictionary<Kind, float[]> wear = new Dictionary<Kind, float[]>();
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static Material baseMat;

        /// <summary>A detailed material: colour, metalness and smoothness on top of the surface kind.</summary>
        public static Material Get(Kind kind, Color color, float metallic, float smoothness, Texture2D pattern = null, string patternKey = null)
        {
            string key = kind + "|" + color + "|" + metallic + "|" + smoothness + "|" + patternKey;
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            if (baseMat == null) baseMat = Resources.Load<Material>("AronexMaterials/LitDetail");
            if (baseMat == null) return Mats.Lit(color, metallic, smoothness);   // project not set up: plain material
            m = new Material(baseMat) { name = "Gun_" + kind };
            m.color = color;
            m.mainTexture = pattern != null ? Combined(kind, pattern, patternKey) : Albedo(kind);
            m.SetTexture("_BumpMap", Normal(kind));
            m.SetFloat("_BumpScale", kind == Kind.Steel ? 0.55f : kind == Kind.Polymer ? 1f : 0.45f);
            m.SetTexture("_MetallicGlossMap", Gloss(kind, metallic, smoothness));
            m.SetFloat("_GlossMapScale", 1f);
            m.mainTextureScale = Vector2.one;
            mats[key] = m;
            return m;
        }

        // ---------------- height + wear fields ----------------

        static float[] Height(Kind k)
        {
            if (heights.TryGetValue(k, out var h)) return h;
            h = new float[N * N];
            var w = new float[N * N];
            var rnd = new System.Random(1234 + (int)k * 77);
            switch (k)
            {
                case Kind.Steel:
                {
                    // Brushed grain: random value per row, smeared along x.
                    var rowv = new float[N];
                    for (int y = 0; y < N; y++) rowv[y] = (float)rnd.NextDouble();
                    for (int y = 0; y < N; y++)
                        for (int x = 0; x < N; x++)
                        {
                            float grain = rowv[y] * 0.5f + rowv[(y + 1) % N] * 0.25f + rowv[(y + N - 1) % N] * 0.25f;
                            float slow = Mathf.PerlinNoise(x * 0.02f, y * 0.35f);
                            h[y * N + x] = grain * 0.35f + slow * 0.15f;
                        }
                    Scratches(h, w, rnd, 70, 8, 40, -0.35f);
                    break;
                }
                case Kind.Polymer:
                {
                    // Stippled grip texture: dense little bumps.
                    for (int i = 0; i < 2600; i++)
                    {
                        int cx = rnd.Next(N), cy = rnd.Next(N);
                        float r = 1.2f + (float)rnd.NextDouble() * 1.6f;
                        Bump(h, cx, cy, r, 0.6f);
                    }
                    Scratches(h, w, rnd, 18, 6, 22, -0.25f);
                    break;
                }
                default:
                {
                    // Painted finish: fine grain plus a soft orange-peel.
                    for (int y = 0; y < N; y++)
                        for (int x = 0; x < N; x++)
                            h[y * N + x] = (float)rnd.NextDouble() * 0.12f + Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.25f;
                    Scratches(h, w, rnd, 35, 6, 30, -0.3f);
                    break;
                }
            }
            // Grime / handling wear: low-frequency blotches (tileable via wrap sampling).
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N;
                    float g = TileNoise(u, v, 4, 11f + (int)k) * 0.6f + TileNoise(u, v, 9, 3f + (int)k) * 0.4f;
                    w[y * N + x] = Mathf.Min(w[y * N + x], 0f) + Mathf.Clamp01((g - 0.55f) * 3f);   // >0 grime, <0 scratch
                }
            heights[k] = h;
            wear[k] = w;
            return h;
        }

        static void Bump(float[] h, int cx, int cy, float r, float amp)
        {
            int ri = Mathf.CeilToInt(r);
            for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                {
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    if (d >= 1f) continue;
                    int x = (cx + dx + N) % N, y = (cy + dy + N) % N;
                    h[y * N + x] = Mathf.Max(h[y * N + x], amp * (1f - d * d));
                }
        }

        /// <summary>Thin straight scratches; marks them in the wear field as negative (bright, shiny).</summary>
        static void Scratches(float[] h, float[] w, System.Random rnd, int count, int minLen, int maxLen, float depth)
        {
            for (int i = 0; i < count; i++)
            {
                float x = rnd.Next(N), y = rnd.Next(N);
                float a = (float)(rnd.NextDouble() * Mathf.PI);
                // Mostly along the gun (horizontal in box UVs), some random.
                if (rnd.NextDouble() < 0.6) a = (float)(rnd.NextDouble() - 0.5) * 0.5f;
                int len = rnd.Next(minLen, maxLen);
                float sx = Mathf.Cos(a), sy = Mathf.Sin(a);
                for (int s = 0; s < len; s++)
                {
                    int px = ((int)(x + sx * s) % N + N) % N, py = ((int)(y + sy * s) % N + N) % N;
                    float fade = Mathf.Sin(s / (float)len * Mathf.PI);
                    h[py * N + px] += depth * fade;
                    w[py * N + px] = Mathf.Min(w[py * N + px], -fade);
                }
            }
        }

        // ---------------- textures ----------------

        static Texture2D Albedo(Kind k)
        {
            string key = "a" + k;
            if (cache.TryGetValue(key, out var t) && t != null) return t;
            var h = Height(k);
            var w = wear[k];
            var px = new Color32[N * N];
            for (int i = 0; i < px.Length; i++)
            {
                float v = 0.86f + h[i] * 0.18f;
                if (w[i] > 0f) v -= w[i] * 0.16f;          // grime darkens
                if (w[i] < 0f) v += -w[i] * (k == Kind.Finish ? 0.5f : 0.3f);   // scratches show bare metal
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[i] = new Color32(b, b, b, 255);
            }
            return Store(key, px, false);
        }

        /// <summary>A skin pattern multiplied by the surface detail of this kind.</summary>
        static Texture2D Combined(Kind k, Texture2D pattern, string patternKey)
        {
            string key = "c" + k + patternKey;
            if (cache.TryGetValue(key, out var t) && t != null) return t;
            var h = Height(k);
            var w = wear[k];
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = y * N + x;
                    Color p = pattern.GetPixelBilinear((float)x / N, (float)y / N);
                    float v = 0.88f + h[i] * 0.15f - Mathf.Max(0f, w[i]) * 0.14f;
                    Color c = p * v;
                    if (w[i] < 0f) c = Color.Lerp(c, new Color(0.62f, 0.62f, 0.64f), -w[i] * 0.6f);   // chipped paint
                    c.a = 1f;
                    px[i] = c;
                }
            return Store(key, px, false);
        }

        public static Texture2D Normal(Kind k)
        {
            string key = "n" + k;
            if (cache.TryGetValue(key, out var t) && t != null) return t;
            var h = Height(k);
            float strength = k == Kind.Polymer ? 3.5f : 2.5f;
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
                    float dy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    byte nx = (byte)((n.x * 0.5f + 0.5f) * 255f), ny = (byte)((n.y * 0.5f + 0.5f) * 255f), nz = (byte)((n.z * 0.5f + 0.5f) * 255f);
                    // Alpha must be 1: on desktop Unity reads the x axis as red * alpha.
                    px[y * N + x] = new Color32(nx, ny, nz, 255);
                }
            return Store(key, px, true);
        }

        static Texture2D Gloss(Kind k, float metallic, float smoothness)
        {
            string key = "g" + k + metallic.ToString("0.00") + smoothness.ToString("0.00");
            if (cache.TryGetValue(key, out var t) && t != null) return t;
            Height(k);
            var w = wear[k];
            var px = new Color32[N * N];
            for (int i = 0; i < px.Length; i++)
            {
                float s = smoothness;
                if (w[i] > 0f) s -= w[i] * 0.25f;                         // grime is dull
                if (w[i] < 0f) s += -w[i] * 0.3f;                         // scratches are polished
                float m = metallic;
                if (w[i] < 0f && k != Kind.Polymer) m = Mathf.Lerp(m, 1f, -w[i] * 0.7f);   // bare metal under paint
                px[i] = new Color32((byte)(Mathf.Clamp01(m) * 255f), 0, 0, (byte)(Mathf.Clamp01(s) * 255f));
            }
            return Store(key, px, true);
        }

        static Texture2D Store(string key, Color32[] px, bool linear)
        {
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true, linear)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                name = "GunSurface_" + key
            };
            t.SetPixels32(px);
            t.Apply(true, true);   // upload and free the CPU copy
            cache[key] = t;
            return t;
        }

        static float TileNoise(float u, float v, int freq, float seed)
        {
            float a = u * Mathf.PI * 2f, b = v * Mathf.PI * 2f, r = freq / (Mathf.PI * 2f);
            return Mathf.PerlinNoise(seed + Mathf.Cos(a) * r + Mathf.Cos(b) * r * 0.7f, seed * 0.5f + Mathf.Sin(a) * r + Mathf.Sin(b) * r * 0.7f);
        }
    }
}
