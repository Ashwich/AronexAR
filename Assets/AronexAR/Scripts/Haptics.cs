using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Aronex
{
    /// <summary>Short phone vibrations: a light tick when firing, a thump when hit, a heavy one for headshots.</summary>
    public static class Haptics
    {
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt("aronex_haptics", 1) == 1;
            set => PlayerPrefs.SetInt("aronex_haptics", value ? 1 : 0);
        }

        public static void Light() => Play(0, 12, 60);
        public static void Medium() => Play(1, 35, 160);
        public static void Heavy() => Play(2, 70, 255);

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void AronexHaptic(int style);
        static void Play(int style, int ms, int amp) { if (Enabled) AronexHaptic(style); }
#elif UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk = -1;
        static float lastLight;
        static void Play(int style, int ms, int amp)
        {
            if (!Enabled) return;
            if (style == 0 && Time.unscaledTime - lastLight < 0.05f) return;   // full-auto: don't buzz non-stop
            if (style == 0) lastLight = Time.unscaledTime;
            try
            {
                if (vibrator == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var act = player.GetStatic<AndroidJavaObject>("currentActivity");
                    vibrator = act.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    using var ver = new AndroidJavaClass("android.os.Build$VERSION");
                    sdk = ver.GetStatic<int>("SDK_INT");
                }
                if (vibrator == null) return;
                if (sdk >= 26)
                {
                    using var fx = new AndroidJavaClass("android.os.VibrationEffect");
                    using var e = fx.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, amp);
                    vibrator.Call("vibrate", e);
                }
                else vibrator.Call("vibrate", (long)ms);
            }
            catch { }
        }
        // keeps the VIBRATE permission in the Android manifest
        static void KeepPermission() => Handheld.Vibrate();
#else
        static void Play(int style, int ms, int amp) { }
#endif
    }
}
