using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Aronex
{
    /// <summary>
    /// Sign in with Google (Android, Credential Manager) and Sign in with Apple (iPhone).
    /// The account gives the player a name (used in multiplayer) and an id that a future cloud save can use;
    /// nothing is sent anywhere by the game. Only the store's own id, name and e-mail are kept, on this phone.
    /// </summary>
    public static class Account
    {
        public static string Provider => PlayerPrefs.GetString("aronex_acc_provider", "");
        public static string Name => PlayerPrefs.GetString("aronex_acc_name", "");
        public static string Email => PlayerPrefs.GetString("aronex_acc_email", "");
        public static bool SignedIn => Provider != "";

        /// <summary>"Google" on Android, "Apple" on iPhone.</summary>
        public static string ProviderHere => Application.platform == RuntimePlatform.IPhonePlayer ? "Apple" : "Google";

        /// <summary>Fired on the main thread when sign-in finishes: null = success, else a message for the player.</summary>
        public static event Action<string> Changed;

        static readonly Queue<Action> mainThread = new Queue<Action>();
        static void Post(Action a) { lock (mainThread) mainThread.Enqueue(a); }

        /// <summary>Runs callbacks from the native sign-in on Unity's main thread (called every frame by UIManager).</summary>
        public static void Pump()
        {
            while (true)
            {
                Action a;
                lock (mainThread) { if (mainThread.Count == 0) return; a = mainThread.Dequeue(); }
                a();
            }
        }

        public static void SignIn()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (string.IsNullOrEmpty(ServiceIds.GoogleWebClientId)) { Changed?.Invoke("GOOGLE SIGN-IN IS NOT SET UP YET"); return; }
            try
            {
                var activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
                new AndroidJavaClass("com.aronex.ar.GoogleSignIn").CallStatic("signIn", activity, ServiceIds.GoogleWebClientId, new GoogleCallback());
            }
            catch (Exception e) { Changed?.Invoke("SIGN-IN FAILED"); Debug.Log("[Account] " + e); }
#elif UNITY_IOS && !UNITY_EDITOR
            AronexAppleSignIn_Start(OnApple);
#else
            Save("Google", "editor-user", "Editor Player", "");
            Changed?.Invoke(null);
#endif
        }

        public static void SignOut()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
                new AndroidJavaClass("com.aronex.ar.GoogleSignIn").CallStatic("signOut", activity);
            }
            catch (Exception e) { Debug.Log("[Account] " + e.Message); }
#endif
            foreach (var k in new[] { "aronex_acc_provider", "aronex_acc_id", "aronex_acc_name", "aronex_acc_email" }) PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
            Changed?.Invoke(null);
        }

        /// <summary>"ok|id|name|email" or "err|reason" from the native side.</summary>
        static void Result(string provider, string r)
        {
            var parts = (r ?? "err|").Split('|');
            if (parts[0] == "ok" && parts.Length >= 4)
            {
                // Apple sends the name and e-mail only the first time: keep the ones we have.
                string name = parts[2] != "" ? parts[2] : (PlayerPrefs.GetString("aronex_acc_id", "") == parts[1] ? Name : "");
                string email = parts[3] != "" ? parts[3] : (PlayerPrefs.GetString("aronex_acc_id", "") == parts[1] ? Email : "");
                Save(provider, parts[1], name, email);
                Changed?.Invoke(null);
            }
            else if (parts.Length > 1 && parts[1] == "cancel") Changed?.Invoke("");
            else
            {
                Debug.Log("[Account] " + provider + " sign-in: " + r);
                Changed?.Invoke("SIGN-IN FAILED");
            }
        }

        static void Save(string provider, string id, string name, string email)
        {
            PlayerPrefs.SetString("aronex_acc_provider", provider);
            PlayerPrefs.SetString("aronex_acc_id", id);
            PlayerPrefs.SetString("aronex_acc_name", name);
            PlayerPrefs.SetString("aronex_acc_email", email);
            // A player who never picked a multiplayer name gets their first name.
            string first = name.Split(' ')[0];
            if (first.Length > 0 && PlayerPrefs.GetString("aronex_name", "Player").StartsWith("Player"))
            {
                if (NetGame.I != null) NetGame.I.SaveName(first);
                else PlayerPrefs.SetString("aronex_name", first.Length > 14 ? first.Substring(0, 14) : first);
            }
            PlayerPrefs.Save();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        class GoogleCallback : AndroidJavaProxy
        {
            public GoogleCallback() : base("com.aronex.ar.GoogleSignIn$Callback") { }
            public void onResult(string r) => Post(() => Result("Google", r));
        }
#endif

#if UNITY_IOS && !UNITY_EDITOR
        delegate void AppleCb(string result);
        [DllImport("__Internal")] static extern void AronexAppleSignIn_Start(AppleCb cb);

        [AOT.MonoPInvokeCallback(typeof(AppleCb))]
        static void OnApple(string r) => Post(() => Result("Apple", r));
#endif
    }
}
