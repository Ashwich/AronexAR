using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;
#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
#endif

namespace AronexEditor
{
    /// <summary>
    /// Adds the network permissions local multiplayer needs: Wi-Fi state + multicast lock on Android
    /// (so broadcast room discovery packets are not filtered), and the Local Network prompt text on iOS.
    /// </summary>
    public class AronexAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 999;

        static readonly string[] Permissions =
        {
            "android.permission.INTERNET",
            "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest))
            {
                Debug.LogWarning("[Aronex] AndroidManifest.xml not found at " + manifest);
                return;
            }
            string xml = File.ReadAllText(manifest);
            string add = "";
            foreach (var perm in Permissions)
                if (!xml.Contains("\"" + perm + "\"")) add += "\n  <uses-permission android:name=\"" + perm + "\" />";
            if (add.Length == 0) return;
            var m = Regex.Match(xml, "<manifest[^>]*>");
            if (!m.Success) return;
            xml = xml.Insert(m.Index + m.Length, add);
            File.WriteAllText(manifest, xml);
            Debug.Log("[Aronex] Added network permissions to " + manifest);
        }
    }

#if UNITY_IOS
    public static class AronexIOSPlist
    {
        [PostProcessBuild(999)]
        public static void OnPostProcess(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var rootDict = plist.root;
            rootDict.SetString("NSLocalNetworkUsageDescription", "Aronex AR finds and connects to friends' games on your Wi-Fi.");
            var services = rootDict.CreateArray("NSBonjourServices");
            services.AddString("_aronex._udp");
            rootDict.SetBoolean("ITSAppUsesNonExemptEncryption", false);   // no custom encryption: skips the TestFlight export question
            plist.WriteToFile(plistPath);

            // Sign in with Apple (Plugins/iOS/AronexAppleSignIn.mm) and in-app purchases. The App Store
            // provisioning profile must include the Sign in with Apple capability.
            string projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject();
            proj.ReadFromFile(projPath);
            proj.AddFrameworkToProject(proj.GetUnityFrameworkTargetGuid(), "AuthenticationServices.framework", false);
            proj.WriteToFile(projPath);
            var caps = new ProjectCapabilityManager(projPath, "Unity-iPhone/Aronex.entitlements", null, proj.GetUnityMainTargetGuid());
            caps.AddSignInWithApple();
            caps.AddInAppPurchase();
            caps.WriteToFile();
        }
    }
#endif
}
