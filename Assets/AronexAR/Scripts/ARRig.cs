using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace Aronex
{
    /// <summary>
    /// Owns the camera. On a phone it uses AR Foundation (ARCore / ARKit) and finds the real floor.
    /// On a PC (Unity editor, no AR) it switches to "desktop test mode": a virtual floor,
    /// WASD to move, right-drag to look, so the game can be tested on the laptop.
    /// </summary>
    public class ARRig : MonoBehaviour
    {
        public static ARRig I { get; private set; }

        public Camera Cam { get; private set; }
        public bool Desktop { get; private set; }
        public bool Ready { get; private set; }
        public bool HasFloor { get; private set; }
        public float ScanTime { get; private set; }
        /// <summary>The player said no to the camera (iOS never asks twice: they must allow it in Settings).</summary>
        public bool CameraDenied { get; private set; }
        /// <summary>This phone cannot run AR (no ARCore / ARKit).</summary>
        public bool ARUnsupported { get; private set; }
        static bool Mobile => Application.isMobilePlatform && !Application.isEditor;

        ARPlaneManager planes;
        ARCameraBackground background;
        ARCameraManager camManager;
        Light sun;
        Color baseAmbient;
        float baseSun = 1.1f;
        Behaviour poseDriver;
        Transform shakeTarget;
        Vector3 shakeBase;
        float shakeAmount, shakeTime;
        float floorY;
        Coroutine scanRoutine;
        System.Action<float> onFloor;
        GameObject floorCollider;
        float yaw, pitch;

        void Awake()
        {
            I = this;
            Cam = Camera.main;
            if (Cam == null) Cam = FindAnyObjectByType<Camera>();
            if (Cam == null)
            {
                Cam = new GameObject("Main Camera").AddComponent<Camera>();
                Cam.tag = "MainCamera";
            }
            Cam.nearClipPlane = 0.05f;
            planes = FindAnyObjectByType<ARPlaneManager>();
            background = Cam.GetComponent<ARCameraBackground>();
            camManager = Cam.GetComponent<ARCameraManager>();
            poseDriver = Cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            if (Cam.transform.parent == null)
            {
                var offset = new GameObject("Camera Offset").transform;
                Cam.transform.SetParent(offset, true);
            }
            shakeTarget = Cam.transform.parent;
        }

        IEnumerator Start()
        {
            // Ask for the camera ourselves, so a "no" can be detected and explained (with a Settings button).
            if (Mobile) yield return RequestCamera();

            if (ARSession.state == ARSessionState.None || ARSession.state == ARSessionState.CheckingAvailability)
                yield return ARSession.CheckAvailability();

            bool unsupported = ARSession.state == ARSessionState.Unsupported || FindAnyObjectByType<ARSession>() == null;
            // On a phone, never fall back silently to the PC test mode: say what is wrong instead.
            ARUnsupported = Mobile && unsupported;
            Desktop = unsupported;
            SetupLighting();
            if (Desktop) SetupDesktop();
            else if (camManager != null)
            {
                EnableOcclusion();
                // Match virtual lighting (guns, zombies) to the real room brightness.
                camManager.requestedLightEstimation = LightEstimation.AmbientIntensity | LightEstimation.AmbientColor;
                camManager.frameReceived += OnCameraFrame;
            }
            Ready = true;
            if (UIManager.I != null) UIManager.I.RefreshMenu();
        }

        /// <summary>Sky reflections so metal guns look like metal, plus a remembered base light level.</summary>
        void SetupLighting()
        {
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; baseSun = l.intensity; break; }
            baseAmbient = RenderSettings.ambientLight;
            var sky = Resources.Load<Material>("AronexMaterials/Sky");
            if (sky == null) return;
            RenderSettings.skybox = sky;
            var go = new GameObject("Env Reflections");
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox;
            probe.cullingMask = 0;
            probe.resolution = 64;
            probe.size = new Vector3(1000f, 1000f, 1000f);
            probe.intensity = 1f;
            probe.RenderProbe();
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int AronexCameraStatus();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void AronexRequestCamera();
#endif

        /// <summary>Why AR is not running, for the help screen.</summary>
        public string ARStatus => "AR: " + ARSession.state + (ARSession.notTrackingReason != NotTrackingReason.None ? " / " + ARSession.notTrackingReason : "");

        IEnumerator RequestCamera()
        {
#if UNITY_ANDROID
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                bool done = false;
                var cb = new PermissionCallbacks();
                cb.PermissionGranted += _ => done = true;
                cb.PermissionDenied += _ => done = true;
                cb.PermissionDeniedAndDontAskAgain += _ => done = true;
                Permission.RequestUserPermission(Permission.Camera, cb);
                float t = 0f;
                while (!done && t < 60f) { t += Time.unscaledDeltaTime; yield return null; }
            }
            CameraDenied = !Permission.HasUserAuthorizedPermission(Permission.Camera);
#elif UNITY_IOS && !UNITY_EDITOR
            if (AronexCameraStatus() == 0)
            {
                AronexRequestCamera();   // shows the iOS "Allow camera?" prompt
                float t = 0f;
                while (AronexCameraStatus() == 0 && t < 120f) { t += Time.unscaledDeltaTime; yield return null; }
            }
            int st = AronexCameraStatus();
            CameraDenied = st == 1 || st == 2;
#endif
            if (CameraDenied) Debug.LogWarning("[Aronex] Camera permission denied.");
            yield break;
        }

        /// <summary>Back from the Settings app: if the camera is now allowed, start AR again.</summary>
        void OnApplicationFocus(bool focus)
        {
            if (!focus || !Mobile || !CameraDenied) return;
#if UNITY_ANDROID
            bool ok = Permission.HasUserAuthorizedPermission(Permission.Camera);
#elif UNITY_IOS && !UNITY_EDITOR
            bool ok = AronexCameraStatus() == 3;
#else
            bool ok = true;
#endif
            if (!ok) return;
            CameraDenied = false;
            var session = FindAnyObjectByType<ARSession>();
            if (session != null) { session.enabled = false; session.enabled = true; session.Reset(); }
            if (UIManager.I != null) UIManager.I.RefreshMenu();
        }

        /// <summary>Opens this app's page in the phone's Settings (camera, local network permissions).</summary>
        public static void OpenAppSettings()
        {
#if UNITY_IOS && !UNITY_EDITOR
            Application.OpenURL("app-settings:");
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", Application.identifier, null);
                using var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri);
                intent.Call<AndroidJavaObject>("addFlags", 0x10000000);
                activity.Call("startActivity", intent);
            }
            catch (System.Exception e) { Debug.LogWarning("[Aronex] Could not open settings: " + e.Message); }
#endif
        }

        /// <summary>
        /// Real objects hide virtual ones (a zombie walking behind your sofa disappears behind it) on phones with
        /// depth: LiDAR iPhones/iPads and ARCore Depth phones. Elsewhere this does nothing.
        /// </summary>
        void EnableOcclusion()
        {
            var occ = Cam.GetComponent<AROcclusionManager>();
            if (occ == null) occ = Cam.gameObject.AddComponent<AROcclusionManager>();
            occ.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            occ.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            occ.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
            occ.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;
        }

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            var le = args.lightEstimation;
            float b = le.averageBrightness ?? (le.averageIntensityInLumens.HasValue ? le.averageIntensityInLumens.Value / 1000f : 0.5f);
            float k = Mathf.Lerp(0.55f, 1.35f, Mathf.Clamp01(b * 1.6f));
            Color tint = le.colorCorrection.HasValue ? le.colorCorrection.Value : Color.white;
            tint = Color.Lerp(Color.white, new Color(tint.r, tint.g, tint.b, 1f), 0.5f);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, baseAmbient * k * tint, 0.1f);
            if (sun != null) sun.intensity = Mathf.Lerp(sun.intensity, baseSun * k, 0.1f);
        }

        void OnDestroy()
        {
            if (camManager != null) camManager.frameReceived -= OnCameraFrame;
        }

        void SetupDesktop()
        {
            Debug.Log("[Aronex] AR not available here: running desktop test mode (WASD move, right-drag look, click/space fire, R reload).");
            if (background != null) background.enabled = false;
            if (poseDriver != null) poseDriver.enabled = false;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.62f, 0.74f, 0.88f);
            Cam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Cam.transform.localRotation = Quaternion.identity;

            // Virtual floor with a neon grid so distances read well.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Desktop Floor";
            Destroy(ground.GetComponent<Collider>());
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(6f, 1f, 6f);
            var mat = Mats.NewAlpha();
            mat.mainTexture = GridTexture();
            mat.mainTextureScale = new Vector2(60f, 60f);
            mat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            ground.GetComponent<Renderer>().sharedMaterial = mat;
        }

        static Texture2D GridTexture()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
            var line = new Color(0.1f, 0.55f, 0.75f, 0.9f);
            var fill = new Color(0.82f, 0.88f, 0.94f, 1f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, (x < 2 || y < 2) ? line : fill);
            t.Apply();
            t.wrapMode = TextureWrapMode.Repeat;
            t.anisoLevel = 4;
            return t;
        }

        void Update()
        {
            if (Desktop) DesktopControls();
            UpdateShake();
        }

        void DesktopControls()
        {
            if (Mobile && SystemInfo.supportsGyroscope)
            {
                // Phone without AR: at least look around with the gyroscope.
                if (!Input.gyro.enabled) Input.gyro.enabled = true;
                var q = Input.gyro.attitude;
                Cam.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
                return;
            }
            var m = Mouse.current;
            var k = Keyboard.current;
            if (m != null && m.rightButton.isPressed)
            {
                var d = m.delta.ReadValue();
                yaw += d.x * 0.15f;
                pitch = Mathf.Clamp(pitch - d.y * 0.15f, -80f, 80f);
            }
            Cam.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            if (k == null) return;
            Vector3 mv = Vector3.zero;
            if (k.wKey.isPressed) mv.z += 1f;
            if (k.sKey.isPressed) mv.z -= 1f;
            if (k.dKey.isPressed) mv.x += 1f;
            if (k.aKey.isPressed) mv.x -= 1f;
            Cam.transform.localPosition += Quaternion.Euler(0f, yaw, 0f) * mv * (2.5f * Time.deltaTime);
        }

        // ---------- Floor scanning ----------

        public void BeginFloorScan(System.Action<float> callback)
        {
            CancelScan();
            onFloor = callback;
            scanRoutine = StartCoroutine(ScanRoutine());
        }

        public void CancelScan()
        {
            if (scanRoutine != null) StopCoroutine(scanRoutine);
            scanRoutine = null;
        }

        IEnumerator ScanRoutine()
        {
            while (!Ready) yield return null;
            ScanTime = 0f;

            if (Desktop)
            {
                yield return new WaitForSeconds(0.6f);
                FloorFound(0f, FlatForwardPoint(2f, 0f));
                yield break;
            }
            if (HasFloor)
            {
                // Already scanned this session: reuse it.
                yield return new WaitForSeconds(0.4f);
                FloorFound(floorY, FlatForwardPoint(1.5f, floorY));
                yield break;
            }

            if (planes != null) planes.enabled = true;
            while (true)
            {
                ScanTime += Time.deltaTime;
                ARPlane best = null;
                float bestArea = 0.25f;
                if (planes != null)
                {
                    float camY = Cam.transform.position.y;
                    foreach (var p in planes.trackables)
                    {
                        if (p.alignment != PlaneAlignment.HorizontalUp) continue;
                        if (p.center.y > camY - 0.9f) continue; // skip tables and beds
                        float area = p.size.x * p.size.y;
                        if (area > bestArea) { bestArea = area; best = p; }
                    }
                }
                if (best != null)
                {
                    FloorFound(best.center.y, best.center);
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>Skip button: assume the floor is 1.4 m below the phone.</summary>
        public void UseEstimatedFloor()
        {
            CancelScan();
            float y = Cam.transform.position.y - 1.4f;
            FloorFound(y, FlatForwardPoint(1.5f, y));
        }

        Vector3 FlatForwardPoint(float dist, float y)
        {
            var f = Cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            var p = Cam.transform.position + f.normalized * dist;
            p.y = y;
            return p;
        }

        void FloorFound(float y, Vector3 markerPos)
        {
            scanRoutine = null;
            floorY = y;
            HasFloor = true;
            EnsureFloorCollider(y);
            VFX.FloorPulse(new Vector3(markerPos.x, y, markerPos.z));
            Sfx.Play("beep", 0.6f, 1.5f);
            onFloor?.Invoke(y);
        }

        /// <summary>Invisible collider at floor height so debris and wrecks land on the real floor.</summary>
        void EnsureFloorCollider(float y)
        {
            if (floorCollider == null)
            {
                floorCollider = new GameObject("AR Floor Collider");
                var bc = floorCollider.AddComponent<BoxCollider>();
                bc.size = new Vector3(200f, 0.1f, 200f);
            }
            floorCollider.transform.position = new Vector3(0f, y - 0.05f, 0f);
        }

        // ---------- Camera shake ----------

        public void Shake(float amount, float duration)
        {
            if (shakeTarget == null || amount <= 0f) return;
            if (shakeTime <= 0f) shakeBase = shakeTarget.localPosition;
            shakeAmount = Mathf.Max(shakeAmount, amount);
            shakeTime = Mathf.Max(shakeTime, duration);
        }

        void UpdateShake()
        {
            if (shakeTarget == null || shakeTime <= 0f) return;
            shakeTime -= Time.deltaTime;
            if (shakeTime <= 0f)
            {
                shakeTarget.localPosition = shakeBase;
                shakeAmount = 0f;
                return;
            }
            shakeTarget.localPosition = shakeBase + Random.insideUnitSphere * (shakeAmount * Mathf.Clamp01(shakeTime * 4f));
        }
    }
}
