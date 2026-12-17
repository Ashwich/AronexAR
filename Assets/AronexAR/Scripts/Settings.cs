using UnityEngine;

namespace Aronex
{
    /// <summary>Player options, saved on the phone.</summary>
    public static class Settings
    {
        const string KSound = "aronex_sound", KSway = "aronex_sway";

        /// <summary>Master sound on/off.</summary>
        public static bool Sound
        {
            get => PlayerPrefs.GetInt(KSound, 1) == 1;
            set { PlayerPrefs.SetInt(KSound, value ? 1 : 0); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>How strongly the gun and hands follow your hand motion: 0 = locked, 1 = normal, 2 = heavy.</summary>
        public static float Sway
        {
            get => PlayerPrefs.GetFloat(KSway, 1f);
            set { PlayerPrefs.SetFloat(KSway, Mathf.Clamp(value, 0f, 2f)); PlayerPrefs.Save(); }
        }

        public static readonly string[] SwayNames = { "OFF", "LIGHT", "NORMAL", "STRONG", "HEAVY" };
        public static readonly float[] SwayValues = { 0f, 0.5f, 1f, 1.5f, 2f };

        public static int SwayIndex
        {
            get
            {
                float v = Sway; int best = 2;
                for (int i = 0; i < SwayValues.Length; i++)
                    if (Mathf.Abs(SwayValues[i] - v) < Mathf.Abs(SwayValues[best] - v)) best = i;
                return best;
            }
        }

        public static void Apply() => AudioListener.volume = Sound ? 1f : 0f;
    }
}
