using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    /// <summary>All game sounds are synthesized at startup, so the prototype needs no audio files.
    /// Swap any clip for a recorded one later by name.</summary>
    public static class Sfx
    {
        const int SR = 22050;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource[] pool;
        static int next;
        static readonly System.Random rng = new System.Random(7);
        const float TwoPi = Mathf.PI * 2f;

        public static void Init(GameObject host)
        {
            pool = new AudioSource[16];
            for (int i = 0; i < pool.Length; i++)
            {
                var s = host.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                pool[i] = s;
            }
            if (clips.Count == 0) Build();
        }

        public static void Play(string name, float volume = 1f, float pitch = 1f)
        {
            if (pool == null || !clips.TryGetValue(name, out var c)) return;
            var s = pool[next];
            next = (next + 1) % pool.Length;
            s.pitch = pitch;
            s.PlayOneShot(c, volume);
        }

        public static void PlayAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f)
        {
            if (!clips.TryGetValue(name, out var c)) return;
            var go = new GameObject("sfx_" + name);
            go.transform.position = pos;
            var s = go.AddComponent<AudioSource>();
            s.clip = c;
            s.spatialBlend = 0.85f;
            s.minDistance = 1f;
            s.maxDistance = 20f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.volume = volume;
            s.pitch = pitch;
            s.Play();
            Object.Destroy(go, c.length / Mathf.Max(0.1f, pitch) + 0.1f);
        }

        static float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);
        static float[] Buf(float seconds) => new float[(int)(SR * seconds)];

        static void Save(string name, float[] d)
        {
            for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
            var c = AudioClip.Create(name, d.Length, 1, SR, false);
            c.SetData(d, 0);
            clips[name] = c;
        }

        /// <summary>Gunshot: sharp noise crack, low body thump, filtered room tail.</summary>
        static void Gun(string name, float dur, float crack, float thumpHz, float thump, float decay, float tone)
        {
            var d = Buf(dur); float lp = 0, lp2 = 0; double ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR, k = i / (float)d.Length;
                float n = Noise();
                lp += (n - lp) * Mathf.Lerp(tone, 0.03f, Mathf.Sqrt(k));
                lp2 += (lp - lp2) * 0.2f;
                float cr = t < 0.004f ? n * crack : n * crack * Mathf.Exp(-t * 160f);
                ph += Mathf.Lerp(thumpHz, thumpHz * 0.45f, Mathf.Min(1f, t * 8f)) / SR;
                float body = Mathf.Sin((float)(ph * TwoPi)) * thump * Mathf.Exp(-t * 22f);
                float tail = (lp * 1.4f + lp2 * 1.2f) * Mathf.Exp(-t * decay);
                d[i] = (cr + body + tail) * 0.8f;
            }
            Save(name, d);
        }

        /// <summary>Short metallic mechanical sound (clicks, mags, slides).</summary>
        static void Mech(string name, float dur, float[] hits, float freq, float ring, float noiseAmt)
        {
            var d = Buf(dur);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR, v = 0f;
                foreach (var h in hits)
                {
                    float lt = t - h;
                    if (lt < 0f) continue;
                    v += (Noise() * noiseAmt * Mathf.Exp(-lt * 260f)) +
                         Mathf.Sin(TwoPi * freq * lt) * Mathf.Exp(-lt * ring) * 0.35f +
                         Mathf.Sin(TwoPi * freq * 1.73f * lt) * Mathf.Exp(-lt * ring * 1.6f) * 0.2f;
                }
                d[i] = v * 0.7f;
            }
            Save(name, d);
        }

        static void Build()
        {
            Gun("gun_pistol", 0.45f, 0.9f, 140f, 0.55f, 9f, 0.55f);
            Gun("gun_smg", 0.32f, 0.75f, 170f, 0.4f, 13f, 0.6f);
            Gun("gun_rifle", 0.55f, 1f, 110f, 0.7f, 8f, 0.5f);
            Gun("gun_shotgun", 0.85f, 1f, 70f, 1f, 5f, 0.4f);
            Gun("gun_sniper", 1.2f, 1f, 60f, 1f, 3.2f, 0.45f);
            Gun("gun_n9", 0.38f, 0.95f, 165f, 0.45f, 11f, 0.65f);
            Gun("gun_m4", 0.5f, 1f, 125f, 0.6f, 9f, 0.6f);
            Gun("gun_heavy", 0.7f, 1f, 85f, 0.95f, 6f, 0.45f);
            Gun("gun_lmg", 0.5f, 0.9f, 95f, 0.85f, 8.5f, 0.42f);
            Gun("gun_magnum", 0.75f, 1f, 80f, 1f, 5.5f, 0.5f);
            Mech("click", 0.08f, new[] { 0f }, 3200f, 90f, 0.6f);
            Mech("magout", 0.25f, new[] { 0f, 0.05f }, 1400f, 40f, 0.5f);
            Mech("magin", 0.22f, new[] { 0f, 0.035f }, 1800f, 45f, 0.8f);
            Mech("rack", 0.32f, new[] { 0f, 0.16f }, 2200f, 35f, 0.7f);
            Mech("pump", 0.4f, new[] { 0f, 0.2f }, 900f, 25f, 0.9f);
            Mech("shellin", 0.15f, new[] { 0f, 0.03f }, 1200f, 50f, 0.6f);
            Mech("pin", 0.3f, new[] { 0f }, 4200f, 12f, 0.3f);
            Mech("bounce", 0.2f, new[] { 0f }, 700f, 30f, 0.5f);
            Mech("casing", 0.35f, new[] { 0f, 0.09f, 0.16f }, 5200f, 30f, 0.15f);
            // Coin pickup: bright two-note chime.
            {
                float dur = 0.4f; var d = Buf(dur);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float f = t < 0.07f ? 1568f : 2093f;
                    float lt = t < 0.07f ? t : t - 0.07f;
                    d[i] = (Mathf.Sin(TwoPi * f * t) + 0.4f * Mathf.Sin(TwoPi * f * 2f * t)) * Mathf.Exp(-lt * 9f) * 0.3f;
                }
                Save("coin", d);
            }
            // Throw whoosh.
            {
                float dur = 0.3f; var d = Buf(dur); float lp = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    lp += (Noise() - lp) * Mathf.Lerp(0.05f, 0.3f, Mathf.Sin(Mathf.PI * k));
                    d[i] = lp * 1.2f * Mathf.Sin(Mathf.PI * k);
                }
                Save("throw", d);
            }
            // Laser: bright downward sweep, sine + square for bite.
            {
                float dur = 0.22f; var d = Buf(dur); double ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    float f = Mathf.Lerp(1700f, 240f, Mathf.Pow(k, 0.55f));
                    ph += f / SR;
                    float s = Mathf.Sin((float)(ph * TwoPi));
                    float sq = s > 0 ? 1f : -1f;
                    d[i] = (0.55f * s + 0.22f * sq) * Mathf.Exp(-k * 4.5f) * 0.7f;
                }
                Save("laser", d);
            }
            // Hit tick.
            {
                float dur = 0.08f; var d = Buf(dur);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR, k = i / (float)d.Length;
                    d[i] = (Mathf.Sin(TwoPi * 2300f * t) * 0.5f + Noise() * 0.35f) * Mathf.Exp(-k * 6f) * 0.6f;
                }
                Save("hit", d);
            }
            // Critical: two-tone ding.
            {
                float dur = 0.3f; var d = Buf(dur);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR, k = i / (float)d.Length;
                    d[i] = (Mathf.Sin(TwoPi * 1320f * t) + 0.6f * Mathf.Sin(TwoPi * 1980f * t)) * Mathf.Exp(-k * 5f) * 0.35f;
                }
                Save("crit", d);
            }
            // Explosion: filtered noise + falling boom.
            {
                float dur = 1.2f; var d = Buf(dur); float lp = 0; double ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    float a = Mathf.Lerp(0.35f, 0.025f, k);
                    lp += (Noise() - lp) * a;
                    ph += Mathf.Lerp(95f, 32f, k) / SR;
                    float boom = Mathf.Sin((float)(ph * TwoPi)) * Mathf.Exp(-k * 5f);
                    d[i] = (lp * 1.7f + boom * 0.9f) * Mathf.Exp(-k * 3f) * 0.85f;
                }
                Save("explode", d);
            }
            // Flame: a short rushing roar.
            {
                float dur = 0.14f; var d = Buf(dur); float lp = 0, lp2 = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    lp += (Noise() - lp) * 0.18f; lp2 += (lp - lp2) * 0.3f;
                    d[i] = lp2 * 2.4f * Mathf.Sin(Mathf.PI * k);
                }
                Save("flame", d);
            }
            // Squish: wet short noise.
            {
                float dur = 0.35f; var d = Buf(dur); float lp = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    lp += (Noise() - lp) * 0.12f;
                    float wob = 1f + 0.5f * Mathf.Sin(k * 60f);
                    d[i] = lp * 2.2f * wob * Mathf.Exp(-k * 5f);
                }
                Save("squish", d);
            }
            // Player hurt: low buzz.
            {
                float dur = 0.3f; var d = Buf(dur); double ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    ph += Mathf.Lerp(150f, 80f, k) / SR;
                    float saw = (float)(ph % 1.0) * 2f - 1f;
                    d[i] = (saw * 0.5f + Noise() * 0.25f) * Mathf.Exp(-k * 4f) * 0.7f;
                }
                Save("hurt", d);
            }
            // Zombie groan: wobbling low sawtooth through a lowpass.
            {
                float dur = 1.1f; var d = Buf(dur); double ph = 0; float lp = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR, k = i / (float)d.Length;
                    float f = 78f + 12f * Mathf.Sin(TwoPi * 5.5f * t) + 20f * Mathf.Sin(Mathf.PI * k);
                    ph += f / SR;
                    float saw = (float)(ph % 1.0) * 2f - 1f;
                    lp += (saw + Noise() * 0.3f - lp) * 0.08f;
                    d[i] = lp * 2.4f * Mathf.Sin(Mathf.PI * k);
                }
                Save("groan", d);
            }
            // UI / drone beep.
            {
                float dur = 0.12f; var d = Buf(dur);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR, k = i / (float)d.Length;
                    d[i] = Mathf.Sin(TwoPi * 880f * t) * Mathf.Sin(Mathf.PI * k) * 0.4f;
                }
                Save("beep", d);
            }
            // Drone charge-up.
            {
                float dur = 0.65f; var d = Buf(dur); double ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    ph += Mathf.Lerp(300f, 1500f, k * k) / SR;
                    d[i] = Mathf.Sin((float)(ph * TwoPi)) * (0.15f + 0.3f * k) * (1f - Mathf.Pow(k, 8f));
                }
                Save("charge", d);
            }
            // Level up / wave clear arpeggio.
            {
                float dur = 0.7f; var d = Buf(dur);
                float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    int n = Mathf.Min(notes.Length - 1, (int)(t / 0.12f));
                    float lt = t - n * 0.12f;
                    d[i] = (Mathf.Sin(TwoPi * notes[n] * t) + 0.3f * Mathf.Sin(TwoPi * notes[n] * 2f * t)) * Mathf.Exp(-lt * 6f) * 0.35f;
                }
                Save("levelup", d);
            }
            // Reload: click, whir, click.
            {
                float dur = 0.5f; var d = Buf(dur); double ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR, k = i / (float)d.Length;
                    float click = (t < 0.02f || (t > 0.42f && t < 0.45f)) ? Noise() * 0.8f : 0f;
                    ph += Mathf.Lerp(200f, 900f, k) / SR;
                    float whir = Mathf.Sin((float)(ph * TwoPi)) * 0.12f * Mathf.Sin(Mathf.PI * k);
                    d[i] = click + whir;
                }
                Save("reload", d);
            }
            // Wave horn.
            {
                float dur = 0.9f; var d = Buf(dur); double p1 = 0, p2 = 0; float lp = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    p1 += 220f / SR; p2 += 329.6f / SR;
                    float s = ((float)(p1 % 1.0) * 2f - 1f) + ((float)(p2 % 1.0) * 2f - 1f);
                    lp += (s - lp) * 0.06f;
                    float env = Mathf.Min(1f, k * 8f) * Mathf.Exp(-k * 2.2f);
                    d[i] = lp * 0.6f * env;
                }
                Save("wave", d);
            }
            // Portal whoosh.
            {
                float dur = 1f; var d = Buf(dur); float lp = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float k = i / (float)d.Length;
                    lp += (Noise() - lp) * Mathf.Lerp(0.02f, 0.25f, k);
                    d[i] = lp * 1.5f * Mathf.Sin(Mathf.PI * k);
                }
                Save("portal", d);
            }
        }
    }
}
