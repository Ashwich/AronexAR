using System.IO;
using Aronex;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace AronexEditor
{
    /// <summary>
    /// One-click project setup: materials, Android/iOS player settings, ARCore/ARKit loaders,
    /// and the Main scene. Runs automatically the first time the project is opened.
    /// Menu: Aronex > Setup Project.
    /// </summary>
    [InitializeOnLoad]
    public static class AronexSetup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string ResDir = "Assets/AronexAR/Resources";
        const string MatDir = ResDir + "/AronexMaterials";
        const string TexDir = ResDir + "/AronexTextures";

        static AronexSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (File.Exists(ScenePath) || SessionState.GetBool("aronex_setup_ran", false)) return;
                SessionState.SetBool("aronex_setup_ran", true);
                RunAll();
            };
        }

        [MenuItem("Aronex/Setup Project")]
        public static void RunAll()
        {
            CreateMaterials();
            ConfigurePlayer();
            ConfigureXR();
            CreateScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Aronex] Setup complete. Press Play to test in desktop mode, or File > Build Settings > Android to build for a phone.");
            EnsureInputHandling();
        }

        [MenuItem("Aronex/Build Android APK")]
        public static void BuildAndroid()
        {
            ConfigurePlayer();
            // 8 GB laptop: Unity's default Gradle heap (4096 MB) starves the system.
            EditorPrefs.SetInt("AndroidJVMMaxHeapSize", 1536);
            if (!File.Exists(ScenePath)) RunAll();
            Directory.CreateDirectory("Builds");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/AronexAR.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log("[Aronex] Android build " + s.result + ": " + Path.GetFullPath(options.locationPathName) +
                      " (" + (s.totalSize / (1024 * 1024)) + " MB, " + s.totalTime + ", " + s.totalErrors + " errors)");
            if (Application.isBatchMode && s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Exports the Xcode project to Builds/iOS (needs the iOS Build Support module).
        /// The Xcode project is then built and uploaded to TestFlight on a Mac or by the
        /// .github/workflows/ios-testflight.yml workflow (see IOS_TESTFLIGHT.md).
        /// </summary>
        [MenuItem("Aronex/Build iOS (Xcode project)")]
        public static void BuildiOS()
        {
            ConfigurePlayer();
            if (!File.Exists(ScenePath)) RunAll();
            string team = System.Environment.GetEnvironmentVariable("APPLE_TEAM_ID");
            if (!string.IsNullOrEmpty(team))
            {
                PlayerSettings.iOS.appleDeveloperTeamID = team;
                PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            }
            string build = System.Environment.GetEnvironmentVariable("BUILD_NUMBER");
            if (!string.IsNullOrEmpty(build)) PlayerSettings.iOS.buildNumber = build;
            Directory.CreateDirectory("Builds/iOS");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/iOS",
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log("[Aronex] iOS Xcode export " + s.result + ": " + Path.GetFullPath("Builds/iOS") + " (" + s.totalErrors + " errors)");
            if (Application.isBatchMode && s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        [MenuItem("Aronex/Rebuild Main Scene")]
        public static void RebuildScene() => CreateScene();

        [MenuItem("Aronex/Reset Player Progress")]
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteAll();
            Debug.Log("[Aronex] Level, XP, skins and best scores reset.");
        }

        // ---------- materials ----------

        static void CreateMaterials()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(TexDir);

            var dot = MakeTexture(TexDir + "/SoftDot.png", 64, 64, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                float a = Mathf.Clamp01(1f - d);
                return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            });
            var beam = MakeTexture(TexDir + "/Beam.png", 4, 64, (x, y) =>
            {
                float d = Mathf.Abs(y - 31.5f) / 32f;
                float a = Mathf.Clamp01(1f - d);
                return new Color(1f, 1f, 1f, Mathf.Pow(a, 1.6f));
            });

            Mat("Lit", "Standard", m =>
            {
                m.color = Color.white;
                m.SetFloat("_Glossiness", 0.35f);
            });
            Mat("LitEmissive", "Standard", m =>
            {
                m.color = Color.white;
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            });
            Mat("Additive", "Legacy Shaders/Particles/Additive", m =>
            {
                m.mainTexture = dot;
                m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            });
            Mat("Smoke", "Legacy Shaders/Particles/Alpha Blended", m =>
            {
                m.mainTexture = dot;
                m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            });
            // Billowy smoke puff: soft disc broken up by layered value noise.
            var puff = MakeTexture(TexDir + "/SmokePuff.png", 128, 128, (x, y) =>
            {
                float u = x / 127f, v = y / 127f;
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float n = 0f, amp = 0.5f, f = 3f;
                for (int o = 0; o < 4; o++) { n += Mathf.PerlinNoise(u * f + 11.3f * o, v * f + 7.1f * o) * amp; f *= 2.1f; amp *= 0.5f; }
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                a *= Mathf.Clamp01(0.35f + n * 1.1f);
                float shade = 0.78f + n * 0.3f;
                return new Color(shade, shade, shade, Mathf.Clamp01(a * 1.15f));
            });
            Mat("SmokePuff", "Legacy Shaders/Particles/Alpha Blended", m =>
            {
                m.mainTexture = puff;
                m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            });
            // Used only as a reflection source so metal guns pick up a soft sky / floor gradient.
            Mat("Sky", "Skybox/Procedural", m =>
            {
                m.SetFloat("_SunSize", 0.03f);
                m.SetFloat("_AtmosphereThickness", 0.8f);
                m.SetColor("_SkyTint", new Color(0.55f, 0.6f, 0.68f));
                m.SetColor("_GroundColor", new Color(0.3f, 0.29f, 0.28f));
                m.SetFloat("_Exposure", 1.1f);
            });
            Mat("Beam", "Legacy Shaders/Particles/Additive", m =>
            {
                m.mainTexture = beam;
                m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            });
            AssetDatabase.SaveAssets();
        }

        static Texture2D MakeTexture(string path, int w, int h, System.Func<int, int, Color> pixel)
        {
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        tex.SetPixel(x, y, pixel(x, y));
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Mat(string name, string shaderName, System.Action<Material> setup)
        {
            string p = MatDir + "/" + name + ".mat";
            var sh = Shader.Find(shaderName);
            if (sh == null)
            {
                Debug.LogError("[Aronex] Shader not found: " + shaderName);
                return;
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null)
            {
                m = new Material(sh);
                setup(m);
                AssetDatabase.CreateAsset(m, p);
            }
            else
            {
                m.shader = sh;
                setup(m);
                EditorUtility.SetDirty(m);
            }
        }

        // ---------- player settings ----------

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Aronex";
            PlayerSettings.productName = "Aronex AR";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.aronex.ar");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.aronex.ar");
            // Landscape only, either way up.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // Local multiplayer uses UDP on the Wi-Fi network.
            PlayerSettings.Android.forceInternetPermission = true;

            // Android: Unity 6.7 needs API 26+, 64-bit, OpenGL ES 3.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            // iOS: ARKit needs a camera permission message.
            PlayerSettings.iOS.cameraUsageDescription = "Aronex AR uses the camera to place enemies in your real surroundings.";
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.requiresPersistentWiFi = true;
            PlayerSettings.bundleVersion = "1.1.0";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, 1);   // arm64
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;

            // No Unity splash: the game plays its own animated intro.
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            ConfigureIcons();
        }

        /// <summary>App icon (Icons/icon.png, the Aronex "A" mark) for iOS and Android, including Android adaptive layers.</summary>
        static void ConfigureIcons()
        {
            const string dir = "Assets/AronexAR/Icons/";
            foreach (var f in new[] { "icon.png", "icon_fg.png", "icon_bg.png" })
            {
                var ti = AssetImporter.GetAtPath(dir + f) as TextureImporter;
                if (ti == null) continue;
                bool changed = ti.textureCompression != TextureImporterCompression.Uncompressed || ti.npotScale != TextureImporterNPOTScale.None || ti.mipmapEnabled;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = f == "icon_fg.png";
                if (changed) ti.SaveAndReimport();
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "icon.png");
            var fg = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "icon_fg.png");
            var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "icon_bg.png");
            if (icon == null) { Debug.LogWarning("[Aronex] App icon not found in " + dir); return; }
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
#if UNITY_ANDROID
            // AndroidPlatformIconKind lives in the Android module, which the iOS build machine does not have.
            try
            {
                if (fg != null && bg != null)
                {
                    var adaptive = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive);
                    foreach (var pi in adaptive) pi.SetTextures(bg, fg);
                    PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive, adaptive);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Aronex] Android icons: " + e.Message); }
#endif
        }

        // ---------- XR ----------

        static void ConfigureXR()
        {
            try
            {
                if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
                {
                    Directory.CreateDirectory("Assets/XR");
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                    EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
                }
                EnableLoader(perTarget, BuildTargetGroup.Android, "UnityEngine.XR.ARCore.ARCoreLoader");
                EnableLoader(perTarget, BuildTargetGroup.iOS, "UnityEngine.XR.ARKit.ARKitLoader");
                EditorUtility.SetDirty(perTarget);
                AssetDatabase.SaveAssets();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Aronex] Could not enable ARCore/ARKit automatically (" + e.Message +
                                 "). Open Edit > Project Settings > XR Plug-in Management and tick ARCore (Android tab) and ARKit (iOS tab).");
            }
        }

        static void EnableLoader(XRGeneralSettingsPerBuildTarget perTarget, BuildTargetGroup group, string loaderType)
        {
            var settings = perTarget.SettingsForBuildTarget(group);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettings>();
                settings.name = group + " Settings";
                AssetDatabase.AddObjectToAsset(settings, perTarget);
                perTarget.SetSettingsForBuildTarget(group, settings);
            }
            if (settings.Manager == null)
            {
                var manager = ScriptableObject.CreateInstance<XRManagerSettings>();
                manager.name = group + " Providers";
                AssetDatabase.AddObjectToAsset(manager, perTarget);
                settings.Manager = manager;
            }
            bool ok = XRPackageMetadataStore.AssignLoader(settings.Manager, loaderType, group);
            Debug.Log("[Aronex] " + loaderType + " on " + group + ": " + (ok ? "enabled" : "already enabled or unavailable (check XR Plug-in Management)"));
            EditorUtility.SetDirty(settings);
        }

        // ---------- scene ----------

        static void CreateScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.7f);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var session = new GameObject("AR Session");
            session.AddComponent<ARSession>();
            session.AddComponent<ARInputManager>();

            var originGo = new GameObject("XR Origin (Mobile AR)");
            var origin = originGo.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offset.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 100f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ARCameraManager>();
            camGo.AddComponent<ARCameraBackground>();

            var tpd = camGo.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var pos = new InputAction("Position", InputActionType.Value, expectedControlType: "Vector3");
            pos.AddBinding("<HandheldARInputDevice>/devicePosition");
            pos.AddBinding("<XRHMD>/centerEyePosition");
            var rot = new InputAction("Rotation", InputActionType.Value, expectedControlType: "Quaternion");
            rot.AddBinding("<HandheldARInputDevice>/deviceRotation");
            rot.AddBinding("<XRHMD>/centerEyeRotation");
            tpd.positionInput = new InputActionProperty(pos);
            tpd.rotationInput = new InputActionProperty(rot);
            tpd.trackingType = UnityEngine.InputSystem.XR.TrackedPoseDriver.TrackingType.RotationAndPosition;
            tpd.updateType = UnityEngine.InputSystem.XR.TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 0f;

            var planes = originGo.AddComponent<ARPlaneManager>();
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            originGo.AddComponent<ARRaycastManager>();

            new GameObject("Aronex Game").AddComponent<GameBootstrap>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("[Aronex] Created " + ScenePath);
        }

        // ---------- input ----------

        static void EnsureInputHandling()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var p = so.FindProperty("activeInputHandler");
            if (p == null || p.intValue != 0) return; // already Input System or Both
            p.intValue = 2; // Both
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode)
            {
                Debug.Log("[Aronex] Input handling set to Both. It takes effect next time Unity opens.");
                return;
            }
            if (EditorUtility.DisplayDialog("Aronex AR",
                    "Aronex uses the new Input System. Unity must restart to switch input handling.",
                    "Restart now", "Later"))
            {
                EditorApplication.OpenProject(Directory.GetCurrentDirectory());
            }
        }
    }
}
