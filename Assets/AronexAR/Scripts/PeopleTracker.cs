using System;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace Aronex
{
    /// <summary>
    /// Finds a real person in the camera picture with Google's BlazePose (Apache 2.0, from Unity's
    /// inference-engine-blaze-pose page) running on the phone through Unity Inference Engine: a detector finds the
    /// person, then a landmark model gives 33 body points (head, shoulders, elbows, hands, hips, knees, feet).
    /// The camera picture is captured exactly as it is shown on screen, so every point is a screen position.
    /// Used in multiplayer: a shot counts when the middle of the screen is on the real body.
    /// </summary>
    public class PeopleTracker : MonoBehaviour
    {
        public static PeopleTracker I;

        public enum Zone { None, Head, Body, Legs }

        /// <summary>One person seen on screen. Points are viewport positions (0..1, origin bottom-left).</summary>
        public class Body
        {
            public readonly Vector2[] pt = new Vector2[33];
            public readonly float[] vis = new float[33];
            public float score, time;
            public Quaternion camRot = Quaternion.identity;   // camera turn when the picture was taken
        }

        // BlazePose point numbers
        public const int Nose = 0, LEar = 7, REar = 8, LShoulder = 11, RShoulder = 12, LElbow = 13, RElbow = 14,
            LWrist = 15, RWrist = 16, LHip = 23, RHip = 24, LKnee = 25, RKnee = 26, LAnkle = 27, RAnkle = 28;

        /// <summary>Limb lines, for drawing the hit flash along the body.</summary>
        public static readonly int[,] Bones =
        {
            { LShoulder, RShoulder }, { LShoulder, LElbow }, { LElbow, LWrist }, { RShoulder, RElbow }, { RElbow, RWrist },
            { LShoulder, LHip }, { RShoulder, RHip }, { LHip, RHip }, { LHip, LKnee }, { LKnee, LAnkle }, { RHip, RKnee }, { RKnee, RAnkle },
        };

        /// <summary>Multiplayer turns this on during a match.</summary>
        public bool Active;
        /// <summary>Play-test only: look at this picture instead of the camera.</summary>
        public Texture TestImage;

        /// <summary>The models loaded and run on this phone.</summary>
        public bool Working => workers && failures < 6;
        public float LastMs { get; private set; }
        /// <summary>Completed body readings per second (for the status line).</summary>
        public float RunsPerSecond { get; private set; }
        int doneCount; float doneSince;
        // play-test diagnostics
        public float DbgScore, DbgFlag; public int DbgRuns, DbgDetections; public string DbgStage = "";
        public RenderTexture DbgFrame => frame;
        public RenderTexture DbgDet => detRT;
        public RenderTexture DbgLm => lmRT;
        public string Info { get; private set; } = "";

        Body body;            // latest result (null when nobody is seen)
        Body shown;           // smoothed copy

        /// <summary>The person seen in the last 0.45 s, or null.</summary>
        public Body Seen => shown != null && Time.time - shown.time < 0.45f ? shown : null;

        /// <summary>For a shot: the latest body seen in the last second, moved to where it is on screen now
        /// (the camera may have turned since that picture). Lets a shot count when tracking blinks for a moment.</summary>
        public Body SeenForShot(Camera cam)
        {
            var b = body != null && (shown == null || body.time >= shown.time) ? body : shown;
            if (b == null || Time.time - b.time > 1.0f || cam == null) return null;
            var r = new Body { score = b.score, time = b.time, camRot = cam.transform.rotation };
            Quaternion turn = cam.transform.rotation * Quaternion.Inverse(b.camRot);
            for (int i = 0; i < 33; i++)
            {
                r.vis[i] = b.vis[i];
                // direction of the point as seen then, turned back into today's view
                Vector3 local = Quaternion.Inverse(cam.transform.rotation) * cam.ViewportPointToRay(new Vector3(b.pt[i].x, b.pt[i].y, 0f)).direction;
                Vector3 world = b.camRot * local;
                Vector3 v = cam.WorldToViewportPoint(cam.transform.position + world * 3f);
                r.pt[i] = v.z > 0.05f ? new Vector2(v.x, v.y) : b.pt[i];
            }
            return r;
        }

        // Lighting: the picture is measured several times a second and stretched (auto levels + gamma) so the
        // models always get a well-exposed image, in a dim room as in bright light. When they still miss a person,
        // the next tries go brighter, then darker, around that setting.
        static readonly float[] Gammas = { 1f, 0.6f, 1.5f };
        int gammaIx;
        Quaternion capRot = Quaternion.identity;
        void NextGamma() { gammaIx = (gammaIx + 1) % Gammas.Length; }

        /// <summary>Mean brightness of the camera picture, 0..1 (before the adjustment).</summary>
        public float Brightness { get; private set; } = 0.5f;
        float levelLo, levelHi = 1f, autoGamma = 1f, nextMeter;
        RenderTexture meterRT;
        Texture2D meterTex;
        readonly float[] lum = new float[32 * 24];

        /// <summary>Dim picture: accept less certain detections (the models score dark people lower).</summary>
        bool Dim => Brightness < 0.28f;

        void Meter()
        {
            if (Time.time < nextMeter || frame == null) return;
            nextMeter = Time.time + 0.25f;
            const int mw = 32, mh = 24;
            if (meterRT == null) { meterRT = new RenderTexture(mw, mh, 0, RenderTextureFormat.ARGB32); meterTex = new Texture2D(mw, mh, TextureFormat.RGBA32, false); }
            Graphics.Blit(frame, meterRT);
            var prev = RenderTexture.active;
            RenderTexture.active = meterRT;
            meterTex.ReadPixels(new Rect(0, 0, mw, mh), 0, 0, false);
            RenderTexture.active = prev;
            var px = meterTex.GetPixels32();
            float sum = 0f;
            for (int i = 0; i < px.Length; i++) { lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f; sum += lum[i]; }
            float mean = sum / px.Length;
            System.Array.Sort(lum);
            float lo = lum[(int)(lum.Length * 0.02f)], hi = lum[(int)(lum.Length * 0.98f)];
            if (hi - lo < 0.08f) { lo = Mathf.Max(0f, mean - 0.04f); hi = Mathf.Min(1f, mean + 0.04f); }   // flat picture: stretch gently
            // Mean after the stretch -> gamma that brings it to a mid grey.
            float stretched = Mathf.Clamp((mean - lo) / Mathf.Max(0.02f, hi - lo), 0.03f, 0.97f);
            float g = Mathf.Clamp(Mathf.Log(0.45f) / Mathf.Log(stretched), 0.35f, 2.2f);
            float k = 0.35f;   // smooth over about a second
            Brightness = Mathf.Lerp(Brightness, mean, k);
            levelLo = Mathf.Lerp(levelLo, lo * 0.85f, k);   // keep a little of the deepest shadow detail
            levelHi = Mathf.Lerp(levelHi, Mathf.Min(1f, hi * 1.05f), k);
            autoGamma = Mathf.Lerp(autoGamma, g, k);
        }

        const int DetSize = 224, LmSize = 256, Anchors = 2254;
        Worker det, lm;
        Tensor<float> detIn, lmIn;
        RenderTexture frame, detRT, lmRT;
        Material affine;
        float[,] anchors;
        bool workers;
        int failures, frameNo, lmOut = -1, flagOut = -1;
        float nextRun;
        bool haveTrack; Vector2 trackC, trackTop;   // region to look at next time (frame pixels, y down)

        public static void Create()
        {
            if (I != null) return;
            I = new GameObject("PeopleTracker").AddComponent<PeopleTracker>();
        }

        void Awake() { I = this; }

        void Start()
        {
            try
            {
                var detA = Resources.Load<ModelAsset>("AI/pose_detection");
                var lmA = Resources.Load<ModelAsset>("AI/pose_landmarks_lite");
                var csv = Resources.Load<TextAsset>("AI/pose_anchors");
                var sh = Resources.Load<Shader>("AI/AffineSample");
                if (detA == null || lmA == null || csv == null || sh == null) { Info = "models missing"; return; }
                anchors = new float[Anchors, 2];
                var lines = csv.text.Split('\n');
                for (int i = 0; i < Anchors; i++)
                {
                    var v = lines[i].Split(',');
                    anchors[i, 0] = float.Parse(v[0], System.Globalization.CultureInfo.InvariantCulture);
                    anchors[i, 1] = float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture);
                }
                // Phones: the graphics chip. Editor / cloud play-test (no real GPU there): the processor.
                var backend = SystemInfo.supportsComputeShaders && !Application.isEditor ? BackendType.GPUCompute : BackendType.CPU;
                det = new Worker(ModelLoader.Load(detA), backend);
                var lmModel = ModelLoader.Load(lmA);
                lm = new Worker(lmModel, backend);
                detIn = new Tensor<float>(new TensorShape(1, DetSize, DetSize, 3));
                lmIn = new Tensor<float>(new TensorShape(1, LmSize, LmSize, 3));
                detRT = new RenderTexture(DetSize, DetSize, 0, RenderTextureFormat.ARGB32);
                lmRT = new RenderTexture(LmSize, LmSize, 0, RenderTextureFormat.ARGB32);
                affine = new Material(sh);
                workers = true;
                Info = "ready (" + backend + ")";
            }
            catch (Exception e)
            {
                Info = "load failed: " + e.Message;
                Debug.LogWarning("PeopleTracker " + Info);
            }
        }

        void OnDestroy()
        {
            workers = false;
            det?.Dispose(); lm?.Dispose(); detIn?.Dispose(); lmIn?.Dispose();
            if (frame != null) frame.Release();
            if (detRT != null) detRT.Release();
            if (lmRT != null) lmRT.Release();
            if (meterRT != null) meterRT.Release();
        }

        // One step per frame: start a model, read its result next frame (the GPU has finished by then).
        // No async reads: those did not always come back.
        int step;            // 0 idle, 1 detector running, 2 body model running
        float t0;
        float detK, detOx, detOy;
        Vector3 lmAx, lmAy;

        void Update()
        {
            if (!Working) return;
            if (!Active && TestImage == null) { body = null; shown = null; haveTrack = false; step = 0; return; }
            try
            {
                if (step == 1)
                {
                    step = 0;
                    DbgStage = "detector read";
                    if (!ReadDetector()) { haveTrack = false; body = null; NextGamma(); return; }
                    StartBody();
                    return;
                }
                if (step == 2)
                {
                    step = 0;
                    DbgStage = "body read";
                    ReadBody();
                    LastMs = (Time.realtimeSinceStartup - t0) * 1000f;
                    doneCount++;
                    if (Time.time - doneSince > 1f) { RunsPerSecond = doneCount / (Time.time - doneSince); doneCount = 0; doneSince = Time.time; }
                    return;
                }
                if (Time.time < nextRun) return;
                nextRun = Time.time + 0.06f;
                if (!Capture()) return;
                Meter();
                frameNo++;
                DbgRuns++;
                t0 = Time.realtimeSinceStartup;
                // Look for a person again every few runs (or when lost); otherwise follow the last one.
                if (!haveTrack || frameNo % 5 == 0) StartDetector(); else StartBody();
            }
            catch (Exception e)
            {
                step = 0;
                failures++;
                Info = "error: " + e.Message;
                Debug.LogWarning("PeopleTracker " + Info);
            }
        }

        /// <summary>The camera picture as it is on screen (or the test picture) into <see cref="frame"/>.</summary>
        bool Capture()
        {
            int w, h;
            if (TestImage != null) { w = TestImage.width; h = TestImage.height; }
            else { w = Screen.width; h = Screen.height; }
            float s = 384f / Mathf.Max(w, h);
            int fw = Mathf.Max(16, Mathf.RoundToInt(w * s)), fh = Mathf.Max(16, Mathf.RoundToInt(h * s));
            if (frame == null || frame.width != fw || frame.height != fh)
            {
                if (frame != null) frame.Release();
                frame = new RenderTexture(fw, fh, 0, RenderTextureFormat.ARGB32);
                haveTrack = false;
            }
            if (TestImage != null) { Graphics.Blit(TestImage, frame); if (ARRig.I != null && ARRig.I.Cam != null) capRot = ARRig.I.Cam.transform.rotation; return true; }
            var bg = ARRig.I != null && ARRig.I.Cam != null ? ARRig.I.Cam.GetComponent<ARCameraBackground>() : null;
            if (bg == null || bg.material == null || !bg.enabled) return false;
            Graphics.Blit(null, frame, bg.material);
            capRot = ARRig.I.Cam.transform.rotation;
            return true;
        }

        /// <summary>Samples the frame into <paramref name="rt"/>: output pixel (x, y down) -> frame pixel through A.</summary>
        void Sample(RenderTexture rt, Tensor<float> tensor, Vector3 ax, Vector3 ay)
        {
            affine.SetVector("_Ax", ax);
            affine.SetVector("_Ay", ay);
            affine.SetVector("_Size", new Vector4(frame.width, frame.height, rt.width, 0f));
            affine.SetFloat("_Gamma", Mathf.Clamp(autoGamma * Gammas[gammaIx], 0.25f, 2.5f));
            affine.SetFloat("_Lo", levelLo);
            affine.SetFloat("_Hi", levelHi);
            Graphics.Blit(frame, rt, affine);
            TextureConverter.ToTensor(rt, tensor, new TextureTransform().SetTensorLayout(TensorLayout.NHWC));
        }

        void StartDetector()
        {
            float W = frame.width, H = frame.height, S = Mathf.Max(W, H);
            detK = S / DetSize; detOx = (W - S) * 0.5f; detOy = (H - S) * 0.5f;
            Sample(detRT, detIn, new Vector3(detK, 0f, detOx), new Vector3(0f, detK, detOy));
            DbgStage = "detector";
            det.Schedule(detIn);
            step = 1;
        }

        bool ReadDetector()
        {
            float W = frame.width, H = frame.height, k = detK, ox = detOx, oy = detOy;
            var a = det.PeekOutput(0) as Tensor<float>;
            var b = det.PeekOutput(1) as Tensor<float>;
            if (a.shape[a.shape.rank - 1] != 12) { var t = a; a = b; b = t; }
            float[] boxes, scores;
            using (var boxesT = a.ReadbackAndClone()) boxes = boxesT.DownloadToArray();
            using (var scoresT = b.ReadbackAndClone()) scores = scoresT.DownloadToArray();

            // Best person, preferring one whose box covers the middle of the screen (the one being aimed at).
            int best = -1, bestMid = -1; float bs = 0f, bms = 0f;
            for (int i = 0; i < Anchors; i++)
            {
                float sc = 1f / (1f + Mathf.Exp(-Mathf.Clamp(scores[i], -80f, 80f)));
                if (sc < (Dim ? 0.35f : 0.45f)) continue;
                if (sc > bs) { bs = sc; best = i; }
                // body circle: centred on the hips, reaching to above the head
                float hx = anchors[i, 0] * DetSize + boxes[i * 12 + 4], hy = anchors[i, 1] * DetSize + boxes[i * 12 + 5];
                float tx = anchors[i, 0] * DetSize + boxes[i * 12 + 6], ty = anchors[i, 1] * DetSize + boxes[i * 12 + 7];
                float mx = (W * 0.5f - ox) / k, my = (H * 0.5f - oy) / k;
                float rad = Mathf.Sqrt((tx - hx) * (tx - hx) + (ty - hy) * (ty - hy)) * 1.1f;
                if ((mx - hx) * (mx - hx) + (my - hy) * (my - hy) < rad * rad && sc > bms) { bms = sc; bestMid = i; }
            }
            if (bestMid >= 0) best = bestMid;
            float top = 0f;
            for (int i = 0; i < Anchors; i++) top = Mathf.Max(top, scores[i]);
            DbgScore = 1f / (1f + Mathf.Exp(-Mathf.Clamp(top, -80f, 80f)));
            if (best < 0) return false;
            DbgDetections++;
            float ax0 = anchors[best, 0] * DetSize, ay0 = anchors[best, 1] * DetSize;
            Vector2 F(float x, float y) => new Vector2(x * k + ox, y * k + oy);
            trackC = F(ax0 + boxes[best * 12 + 4], ay0 + boxes[best * 12 + 5]);     // middle of the hips
            trackTop = F(ax0 + boxes[best * 12 + 6], ay0 + boxes[best * 12 + 7]);   // above the head
            haveTrack = true;
            return true;
        }

        void StartBody()
        {
            Vector2 c = trackC, u = trackTop - trackC;
            float r = 1.25f * u.magnitude;
            if (r < 4f) { haveTrack = false; body = null; return; }
            u /= u.magnitude;
            Vector2 yd = -u, xd = new Vector2(yd.y, -yd.x);
            float s = r / (LmSize * 0.5f), h = LmSize * 0.5f;
            lmAx = new Vector3(xd.x * s, yd.x * s, c.x - h * s * (xd.x + yd.x));
            lmAy = new Vector3(xd.y * s, yd.y * s, c.y - h * s * (xd.y + yd.y));
            Sample(lmRT, lmIn, lmAx, lmAy);
            DbgStage = "body model";
            lm.Schedule(lmIn);
            step = 2;
        }

        void ReadBody()
        {
            var ax = lmAx; var ay = lmAy;
            if (lmOut < 0)
            {
                for (int i = 0; ; i++)
                {
                    Tensor o;
                    try { o = lm.PeekOutput(i); } catch { break; }
                    if (o == null) break;
                    if (o.shape.length == 195) lmOut = i;
                    else if (o.shape.length == 1) flagOut = i;
                    Info += " out" + i + "=" + o.shape;
                }
                if (lmOut < 0) throw new Exception("no landmark output");
            }
            float[] v;
            using (var lmT = (lm.PeekOutput(lmOut) as Tensor<float>).ReadbackAndClone()) v = lmT.DownloadToArray();
            float flag = 1f;
            if (flagOut >= 0)
            {
                using var fT = (lm.PeekOutput(flagOut) as Tensor<float>).ReadbackAndClone();
                flag = fT.DownloadToArray()[0];
                if (flag < 0f || flag > 1f) flag = 1f / (1f + Mathf.Exp(-flag));
            }
            DbgFlag = flag;
            // Kept at a lower certainty than before so someone half behind a wall stays tracked; hits only
            // count on the parts the camera really sees (HitTest), so a weak reading cannot hit through walls.
            if (flag < (Dim ? 0.25f : 0.32f)) { haveTrack = false; body = null; NextGamma(); return; }

            float W = frame.width, H = frame.height;
            var nb = new Body { score = flag, time = Time.time, camRot = capRot };
            Vector2 P(int i) => new Vector2(ax.x * v[i * 5] + ax.y * v[i * 5 + 1] + ax.z, ay.x * v[i * 5] + ay.y * v[i * 5 + 1] + ay.z);
            for (int i = 0; i < 33; i++)
            {
                var p = P(i);
                nb.pt[i] = new Vector2(p.x / W, 1f - p.y / H);
                nb.vis[i] = 1f / (1f + Mathf.Exp(-v[i * 5 + 3]));
            }
            // Points 33/34 (hips middle, above head) say where to look in the next picture.
            trackC = P(33); trackTop = P(34);
            body = nb;

            // Smooth a little so the name tag does not shake; jump if the person moved a lot.
            if (shown == null || Time.time - shown.time > 0.4f || (shown.pt[LHip] - nb.pt[LHip]).magnitude > 0.15f) shown = nb;
            else
            {
                var sm = new Body { score = nb.score, time = nb.time };
                for (int i = 0; i < 33; i++) { sm.pt[i] = Vector2.Lerp(shown.pt[i], nb.pt[i], 0.65f); sm.vis[i] = nb.vis[i]; }
                shown = sm;
            }
        }

        // ---------- questions about the person on screen ----------

        static Vector2 Px(Vector2 vp) => new Vector2(vp.x * Screen.width, vp.y * Screen.height);

        /// <summary>Shoulders-to-hips length in screen pixels (how big the person looks).</summary>
        public static float TorsoPx(Body b)
        {
            Vector2 sh = (Px(b.pt[LShoulder]) + Px(b.pt[RShoulder])) * 0.5f, hp = (Px(b.pt[LHip]) + Px(b.pt[RHip])) * 0.5f;
            return Mathf.Max(8f, (sh - hp).magnitude);
        }

        public static Vector2 HeadCentre(Body b) => (b.pt[Nose] * 2f + b.pt[LEar] + b.pt[REar]) * 0.25f;

        /// <summary>A point counts as seen by the camera from this visibility up. The body model also guesses
        /// where hidden parts are (behind a wall or a door frame); those guesses score low and must not take hits.</summary>
        public const float SeenVis = 0.5f;

        /// <summary>Where on the body a screen position (viewport) lands, with a little forgiveness in pixels.
        /// Only parts the camera really sees count: someone peeking round a wall can be hit on the shoulder or
        /// head that shows, but not on the rest of them behind the wall.</summary>
        public static Zone HitTest(Body b, Vector2 vp, float slackPx = 0f)
        {
            if (b == null) return Zone.None;
            Vector2 q = Px(vp);
            float L = TorsoPx(b);
            Vector2 P(int i) => Px(b.pt[i]);
            Vector2 head = Px(HeadCentre(b));
            float headR = Mathf.Max(0.3f * L, 0.75f * (P(LEar) - P(REar)).magnitude);
            float headVis = Mathf.Max(b.vis[Nose], Mathf.Max(b.vis[LEar], b.vis[REar]));
            headVis = Mathf.Max(headVis, Mathf.Max(b.vis[2], b.vis[5]));   // eyes
            if (headVis >= SeenVis && (q - head).magnitude < headR + slackPx) return Zone.Head;

            Vector2 sh = (P(LShoulder) + P(RShoulder)) * 0.5f, hp = (P(LHip) + P(RHip)) * 0.5f;
            float half = Mathf.Max((P(LShoulder) - P(RShoulder)).magnitude, (P(LHip) - P(RHip)).magnitude) * 0.5f + 0.1f * L;
            if (SegDist(q, sh, hp) < half + slackPx && TorsoVis(b, q) >= SeenVis) return Zone.Body;
            if (SegDist(q, sh, head) < 0.16f * L + slackPx && headVis >= SeenVis &&
                Mathf.Max(b.vis[LShoulder], b.vis[RShoulder]) >= SeenVis) return Zone.Body;   // neck
            float arm = 0.12f * L + slackPx;
            if (Limb(b, q, LShoulder, LElbow, arm) || Limb(b, q, LElbow, LWrist, arm) ||
                Limb(b, q, RShoulder, RElbow, arm) || Limb(b, q, RElbow, RWrist, arm)) return Zone.Body;
            float leg = 0.15f * L + slackPx;
            if (Limb(b, q, LHip, LKnee, leg) || Limb(b, q, LKnee, LAnkle, leg) ||
                Limb(b, q, RHip, RKnee, leg) || Limb(b, q, RKnee, RAnkle, leg)) return Zone.Legs;
            return Zone.None;
        }

        /// <summary>How visible the torso is at a screen point: the four corners (shoulders, hips) weighted by
        /// how close the point is to each, so a body half behind a door frame counts only on the open half.</summary>
        static float TorsoVis(Body b, Vector2 q)
        {
            int[] c = { LShoulder, RShoulder, LHip, RHip };
            float wSum = 0f, vSum = 0f;
            foreach (int i in c)
            {
                float d = (Px(b.pt[i]) - q).magnitude;
                float w = 1f / (d * d + 25f);
                wSum += w; vSum += w * b.vis[i];
            }
            return vSum / wSum;
        }

        static bool Limb(Body b, Vector2 q, int i, int j, float r)
        {
            Vector2 a = Px(b.pt[i]), c = Px(b.pt[j]);
            if (SegDist(q, a, c) >= r) return false;
            Vector2 ac = c - a;
            float t = ac.sqrMagnitude < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ac) / ac.sqrMagnitude);
            return Mathf.Lerp(b.vis[i], b.vis[j], t) >= SeenVis;   // that part of the limb is in sight
        }

        /// <summary>Some part of the body is really in sight (not only guessed).</summary>
        public static bool AnyVisible(Body b)
        {
            if (b == null) return false;
            for (int i = 0; i < 29; i++) if (b.vis[i] >= SeenVis) return true;
            return false;
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        /// <summary>Rough distance to the person from how big their body looks (shoulders to hips is about 0.5 m).</summary>
        public static float Distance(Body b, Camera cam)
        {
            float tanHalf = 1f / Mathf.Max(0.01f, cam.projectionMatrix[1, 1]);   // includes scope zoom
            float frac = TorsoPx(b) / Screen.height;
            return Mathf.Clamp(0.5f / Mathf.Max(0.001f, frac * 2f * tanHalf), 0.6f, 30f);
        }

        /// <summary>A world point on the person at a screen position.</summary>
        public static Vector3 WorldAt(Body b, Camera cam, Vector2 vp)
        {
            return cam.ViewportPointToRay(new Vector3(vp.x, vp.y, 0f)).GetPoint(Distance(b, cam));
        }
    }
}
