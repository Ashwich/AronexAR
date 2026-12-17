using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>
    /// First-person weapon: realistic gun + gloved hands (Blender models), drawn by a separate viewmodel camera.
    /// The gun sways and bobs with real phone movement (turning, walking, leaning, crouching), recoils,
    /// ejects casings, and plays per-gun reload / pump / bolt animations. Input comes from the on-screen buttons
    /// (UIManager) or, in PC test mode, from mouse and keyboard.
    /// </summary>
    public class PlayerWeapon : MonoBehaviour
    {
        public static PlayerWeapon I { get; private set; }

        public const int VMLayer = 30;
        public const float VMFov = 50f;   // must match VM_FOV in Tools/blender/make_guns.py
        public static readonly Color FlashColor = new Color(1f, 0.72f, 0.35f);

        enum Act { None, Reload, Shells, Pump, Bolt, Swap, Throw }

        // ---- public state for the HUD ----
        public WeaponDef Def => slots[slot];
        public int Ammo => ammo[slot];
        /// <summary>Spare rounds for the gun in hands (ammo is limited: find crates).</summary>
        public int Reserve => reserve[slot];
        public int ReserveMaxNow => ReserveMax(Def);
        /// <summary>Every round you carry, in all guns.</summary>
        public int TotalAmmo { get { int n = 0; for (int i = 0; i < ammo.Count; i++) n += ammo[i] + reserve[i]; return n; } }
        public bool OutOfAmmo => Ammo <= 0 && Reserve <= 0;
        public static int StartReserve(WeaponDef w) => w.mag * 3;
        public static int ReserveMax(WeaponDef w) => w.mag * 6;
        public int MagSize => Def.mag;
        public bool Reloading => act == Act.Reload || act == Act.Shells;
        public float ReloadProgress => act == Act.Reload ? actT : act == Act.Shells ? (float)Ammo / Def.mag : 0f;
        public bool Aiming => adsTarget;
        public float AimBlend => ads;
        public bool HasSecondary => slots.Count > 1;
        public int Grenades { get; set; }
        public bool AimingGrenade => grenadeAim;
        public GunSkin Skin { get; private set; }
        public bool Visible { get; set; } = true;

        // ---- input (set by UI buttons) ----
        public bool FireHeld { get; set; }
        bool firePressed;
        public void PressFire() { FireHeld = true; firePressed = true; }
        public void ReleaseFire() => FireHeld = false;
        public void SetAim(bool on) => adsTarget = on;
        public void ToggleAim() => adsTarget = !adsTarget;
        /// <summary>Snaps the gun back to the centre of the view (pause menu).</summary>
        public void Recenter() => firstFrame = true;

        readonly List<WeaponDef> slots = new List<WeaponDef>();
        readonly List<int> ammo = new List<int>();
        readonly List<int> reserve = new List<int>();
        float lastNoAmmoMsg = -99f;
        int slot, pendingSlot;

        Camera cam, vmCam;
        Transform pivot, model, muzzle, eject, viewHip, viewADS, mag, slide, bolt, pump, trigger, handL, handR, palmL, loadPort;
        Vector3 magBase, slideBase, boltBase, pumpBase, handLBase, palmOff, magBottom;
        Quaternion boltBaseRot, trigBaseRot;
        readonly List<Renderer> magRenderers = new List<Renderer>();
        GameObject flash1, flash2, heldGrenade, heldShell;
        Light flashLight;

        Act act;
        float actT, actDur, nextFire, ads, recoil, kickPitch, kickYaw, bobPhase, swapDir, slideBack, flashT, throwT;
        bool adsTarget, chambered = true, emptyReload, magDropped, magInserted, racked, grenadeAim, grenadeThrown;
        Quaternion lagRot;
        Vector3 prevCamPos, velS;
        bool firstFrame = true;
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        static GameObject propsPrefab;

        void Awake() => I = this;

        void Start()
        {
            cam = ARRig.I.Cam;
            cam.cullingMask &= ~(1 << VMLayer);
            vmCam = new GameObject("ViewmodelCam").AddComponent<Camera>();
            vmCam.transform.SetParent(cam.transform, false);
            vmCam.clearFlags = CameraClearFlags.Depth;
            vmCam.cullingMask = 1 << VMLayer;
            vmCam.depth = cam.depth + 1;
            vmCam.fieldOfView = VMFov;
            vmCam.nearClipPlane = 0.02f;
            vmCam.farClipPlane = 4f;
            vmCam.allowHDR = false;
            pivot = new GameObject("VMPivot").transform;
            pivot.SetParent(vmCam.transform, false);

            var lightGo = new GameObject("MuzzleLight");
            flashLight = lightGo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.range = 2.5f;
            flashLight.color = FlashColor;
            flashLight.intensity = 0f;

            Skin = Progression.Equipped;
            SetLoadout(Economy.Equipped);
        }

        // ================= loadout / model =================

        /// <summary>Primary gun + the P9 pistol as a sidearm.</summary>
        public void SetLoadout(WeaponDef primary)
        {
            slots.Clear();
            ammo.Clear();
            reserve.Clear();
            var main = Economy.Upgraded(primary);   // stats with the player's upgrades applied
            slots.Add(main);
            ammo.Add(main.mag);
            reserve.Add(StartReserve(main));
            if (primary.id != "p9")
            {
                var side = Economy.Upgraded(Weapons.Get("p9"));
                slots.Add(side);
                ammo.Add(side.mag);
                reserve.Add(StartReserve(side));
            }
            slot = 0;
            act = Act.None;
            LoadModel(Def);
        }

        public void ApplySkin(GunSkin s)
        {
            Skin = s;
            if (model != null) ApplyMaterials(model.gameObject, s);
        }

        public static GameObject Props
        {
            get
            {
                if (propsPrefab == null) propsPrefab = Resources.Load<GameObject>("Guns/props");
                return propsPrefab;
            }
        }

        /// <summary>Instantiates one prop (Grenade, Coin, Shell, Casing) from the props model.</summary>
        public static GameObject MakeProp(string name, Transform parent, GunSkin skin = null)
        {
            var src = Props != null ? Props.transform.Find(name) : null;
            if (src == null)
            {
                var g = Prim.Make(PrimitiveType.Sphere, parent, Vector3.zero, Vector3.one * 0.05f, Mats.Lit(Palette.Gold));
                g.name = name;
                return g;
            }
            var go = Instantiate(src.gameObject, parent, false);
            go.name = name;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            ApplyMaterials(go, skin ?? Progression.Equipped);
            return go;
        }

        /// <summary>Swaps the FBX's imported materials for tuned game materials by name.</summary>
        public static void ApplyMaterials(GameObject root, GunSkin skin)
        {
            string gid = root.name.Replace("(Clone)", "").Replace("Gun_", "").Trim();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name.Replace(" (Instance)", "") : "";
                    int dot = n.IndexOf('.');
                    if (dot > 0) n = n.Substring(0, dot);
                    mats[i] = GameMat(n, skin, gid);
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        static Material GameMat(string n, GunSkin s, string gid)
        {
            if (n == "Metal" || n == "Polymer" || n == "Accent" || n == "Brass")
            {
                var painted = PaintMat(gid, n, s);
                if (painted != null) return painted;
            }
            switch (n)
            {
                // Textured: machined steel, stippled polymer, worn paint (see GunSurface).
                case "Metal": return GunSurface.Get(GunSurface.Kind.Steel, new Color(0.24f, 0.245f, 0.255f), 0.85f, 0.6f);
                case "Polymer":
                    if (s.pattern != SkinPattern.Solid) return PatternMat(s, true);
                    return GunSurface.Get(GunSurface.Kind.Polymer, new Color(0.1f, 0.102f, 0.11f), 0.02f, 0.3f);
                case "Accent":
                    if (s.id == "standard") return GunSurface.Get(GunSurface.Kind.Finish, new Color(0.14f, 0.142f, 0.15f), 0.35f, 0.5f);
                    return s.pattern != SkinPattern.Solid ? PatternMat(s, false) : GunSurface.Get(GunSurface.Kind.Finish, s.body, 0.3f, 0.48f);
                // Tactical gloves: textured fabric, darker hard knuckle guard and wrist strap.
                case "Glove": return GunSurface.Get(GunSurface.Kind.Polymer, new Color(0.2f, 0.19f, 0.17f), 0f, 0.15f);
                case "GlovePad": return GunSurface.Get(GunSurface.Kind.Finish, new Color(0.07f, 0.07f, 0.075f), 0.05f, 0.35f);
                // Imported models (GLB): their own painted texture from Resources/GunTex.
                case "Tex": return TexMat(gid);
                case "Sleeve": return GunSurface.Get(GunSurface.Kind.Polymer, new Color(0.27f, 0.29f, 0.22f), 0f, 0.1f);
                case "Glass": return Mats.Alpha(new Color(0.35f, 0.75f, 0.9f, 0.28f));
                case "Emit": return Mats.Glow(new Color(1f, 0.1f, 0.08f), 4f);
                case "Brass": return Mats.Lit(new Color(0.85f, 0.65f, 0.3f), 0.9f, 0.65f);
                case "Bore": return Mats.Lit(Color.black, 0f, 0f);
                case "ShellRed": return Mats.Lit(new Color(0.65f, 0.07f, 0.05f), 0f, 0.5f);
                case "Gold": return Mats.Glow(new Color(1f, 0.78f, 0.22f), 0.35f);
                case "Olive": return Mats.Lit(new Color(0.3f, 0.34f, 0.2f), 0.1f, 0.35f);
                case "Skin": return Mats.Lit(new Color(0.8f, 0.58f, 0.46f), 0f, 0.38f);
                case "Nail": return Mats.Lit(new Color(0.9f, 0.72f, 0.66f), 0f, 0.6f);
                case "Watch": return Mats.Lit(new Color(0.06f, 0.06f, 0.065f), 0.2f, 0.45f);
                default: return Mats.Lit(new Color(0.15f, 0.15f, 0.16f), 0.3f, 0.4f);
            }
        }

        static readonly Dictionary<string, Texture2D> patternTex = new Dictionary<string, Texture2D>();

        /// <summary>
        /// A gun painted by Tools/blender/paint.py (null if this model has no painting). Metal parts always keep the
        /// painting; skins cover the body and grip, with the painting's contact shadows and worn edges showing through.
        /// </summary>
        static Material PaintMat(string gid, string slot, GunSkin s)
        {
            bool skinned = s.id != "standard" && (slot == "Polymer" || slot == "Accent");
            string key = "paint_" + gid + "_" + slot + (skinned ? "_" + s.id : "");
            if (patternMats.TryGetValue(key, out var m) && m != null) return m;
            var mask = Resources.Load<Texture2D>("GunTex/" + gid + "_m");
            var shader = Resources.Load<Material>("AronexMaterials/PaintedGun");
            if (mask == null || shader == null) return null;
            m = new Material(shader) { name = key };
            m.SetTexture("_MainTex", Resources.Load<Texture2D>("GunTex/" + gid));
            m.SetTexture("_MaskTex", mask);
            var kind = slot == "Polymer" ? GunSurface.Kind.Polymer : slot == "Accent" ? GunSurface.Kind.Finish : GunSurface.Kind.Steel;
            m.SetTexture("_BumpMap", GunSurface.Normal(kind));
            if (skinned)
            {
                bool solid = s.pattern == SkinPattern.Solid, carbon = s.pattern == SkinPattern.Carbon, metal = s.id == "gold";
                m.SetFloat("_Skin", 1f);
                if (!solid)
                {
                    if (!patternTex.TryGetValue(s.id, out var pt) || pt == null) patternTex[s.id] = pt = PatternTex(s);
                    m.SetTexture("_SkinTex", pt);
                    m.SetColor("_Color", slot == "Polymer" ? new Color(0.72f, 0.72f, 0.72f) : Color.white);
                }
                else m.SetColor("_Color", slot == "Polymer" ? new Color(0.1f, 0.102f, 0.11f) : s.body);
                m.SetFloat("_SkinMetal", slot == "Polymer" ? 0.05f : metal ? 0.9f : 0.3f);
                m.SetFloat("_SkinSmooth", metal && slot == "Accent" ? 0.75f : carbon ? 0.62f : slot == "Polymer" ? 0.32f : 0.5f);
            }
            patternMats[key] = m;
            return m;
        }

        static Material TexMat(string gid)
        {
            string key = "tex_" + gid;
            if (patternMats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Mats.Lit(Color.white, 0.45f, 0.5f));
            m.mainTexture = Resources.Load<Texture2D>("GunTex/" + gid);
            m.color = Color.white;
            patternMats[key] = m;
            return m;
        }

        static readonly Dictionary<string, Material> patternMats = new Dictionary<string, Material>();

        /// <summary>Camo / digital / tiger / carbon material, wrapped by the model's box UVs.</summary>
        static Material PatternMat(GunSkin s, bool darker)
        {
            string key = s.id + (darker ? "_d" : "");
            if (patternMats.TryGetValue(key, out var m) && m != null) return m;
            bool carbon = s.pattern == SkinPattern.Carbon;
            m = GunSurface.Get(carbon ? GunSurface.Kind.Finish : darker ? GunSurface.Kind.Polymer : GunSurface.Kind.Finish,
                darker ? new Color(0.72f, 0.72f, 0.72f) : Color.white, carbon ? 0.35f : 0.1f, carbon ? 0.62f : 0.38f, PatternTex(s), key);
            patternMats[key] = m;
            return m;
        }

        public static Texture2D PatternTex(GunSkin s)
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Skin_" + s.id };
            var px = new Color[N * N];
            float seed = s.id.GetHashCode() % 97;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N;
                    Color c = s.body;
                    switch (s.pattern)
                    {
                        case SkinPattern.Camo:
                        {
                            // Tileable blobs: noise on a torus.
                            float n1 = TileNoise(u, v, 3, seed), n2 = TileNoise(u, v, 5, seed + 31f);
                            if (n1 > 0.58f) c = s.c2;
                            if (n2 > 0.63f) c = s.c3;
                            break;
                        }
                        case SkinPattern.Digital:
                        {
                            float qu = Mathf.Floor(u * 32f) / 32f, qv = Mathf.Floor(v * 32f) / 32f;
                            float n1 = TileNoise(qu, qv, 4, seed), n2 = TileNoise(qu, qv, 7, seed + 17f);
                            if (n1 > 0.56f) c = s.c2;
                            if (n2 > 0.62f) c = s.c3;
                            break;
                        }
                        case SkinPattern.Tiger:
                        {
                            float w = Mathf.Sin((u * 3f + TileNoise(u, v, 3, seed) * 0.9f) * Mathf.PI * 2f * 2f);
                            if (w > 0.55f) c = s.c2;
                            else c = Color.Lerp(s.body, s.c3, TileNoise(u, v, 6, seed + 9f));
                            break;
                        }
                        case SkinPattern.Carbon:
                        {
                            // 2x2 twill weave.
                            int cx = x / 8, cy = y / 8;
                            bool warp = ((cx + cy) / 2) % 2 == 0;
                            float f = warp ? Mathf.Sin((x % 8) / 8f * Mathf.PI) : Mathf.Sin((y % 8) / 8f * Mathf.PI);
                            c = Color.Lerp(s.c3, s.c2, f * 0.8f);
                            break;
                        }
                    }
                    px[y * N + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        static float TileNoise(float u, float v, int freq, float seed)
        {
            // Perlin sampled on a circle in each axis so the texture tiles seamlessly.
            float a = u * Mathf.PI * 2f, b = v * Mathf.PI * 2f, r = freq / (Mathf.PI * 2f);
            float n = Mathf.PerlinNoise(seed + Mathf.Cos(a) * r + Mathf.Cos(b) * r * 0.7f, seed * 0.5f + Mathf.Sin(a) * r + Mathf.Sin(b) * r * 0.7f);
            return n;
        }

        void LoadModel(WeaponDef w)
        {
            Skin = Progression.EquippedFor(w.id);
            if (model != null) Destroy(model.gameObject);
            var prefab = Resources.Load<GameObject>("Guns/" + w.id);
            if (prefab == null) { Debug.LogError("[Aronex] Missing gun model Resources/Guns/" + w.id); return; }
            model = Instantiate(prefab, pivot, false).transform;
            model.name = "Gun_" + w.id;
            SetLayer(model.gameObject, VMLayer);
            ApplyMaterials(model.gameObject, Skin);

            muzzle = Find("Muzzle"); eject = Find("Eject"); viewHip = Find("ViewHip"); viewADS = Find("ViewADS");
            mag = Find("Mag"); slide = Find("Slide"); bolt = Find("Bolt"); pump = Find("Pump"); trigger = Find("Trigger");
            handL = Find("HandL"); handR = Find("HandR"); palmL = Find("PalmL"); loadPort = Find("LoadPort");

            // Stocks sit behind the camera in first person.
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                if (r.name == "Stock" || r.name == "BufferTube" || r.name == "ButtPad") r.enabled = false;

            magRenderers.Clear();
            if (mag != null)
            {
                magBase = mag.localPosition;
                magRenderers.AddRange(mag.GetComponentsInChildren<Renderer>());
                var b = new Bounds(model.InverseTransformPoint(magRenderers[0].bounds.center), Vector3.zero);
                foreach (var r in magRenderers)
                {
                    b.Encapsulate(model.InverseTransformPoint(r.bounds.min));
                    b.Encapsulate(model.InverseTransformPoint(r.bounds.max));
                }
                magBottom = new Vector3(b.center.x, b.min.y, b.center.z);
            }
            if (slide != null) slideBase = slide.localPosition;
            if (bolt != null) { boltBase = bolt.localPosition; boltBaseRot = bolt.localRotation; }
            if (pump != null) pumpBase = pump.localPosition;
            if (trigger != null) trigBaseRot = trigger.localRotation;
            if (handL != null)
            {
                handLBase = handL.localPosition;
                palmOff = palmL != null ? palmL.localPosition - handLBase : new Vector3(0f, 0.03f, 0.05f);
            }

            // Muzzle flash: two crossed glowing quads.
            flash1 = Prim.GlowQuad(muzzle, new Vector3(0f, 0f, 0.03f), 0.11f, FlashColor, false);
            flash2 = Prim.GlowQuad(muzzle, new Vector3(0f, 0f, 0.06f), 0.16f, FlashColor, false);
            flash2.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            flash2.transform.localScale = new Vector3(0.05f, 0.16f, 1f);
            SetLayer(flash1, VMLayer); SetLayer(flash2, VMLayer);
            flash1.SetActive(false); flash2.SetActive(false);

            chambered = true;
            slideBack = 0f;
            firstFrame = true;
        }

        Transform Find(string n)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            return null;
        }

        public static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        // ================= match hooks =================

        public void Refill()
        {
            bool mp = GameManager.I != null && GameManager.I.Mode == GameMode.Multiplayer;
            for (int i = 0; i < ammo.Count; i++)
            {
                ammo[i] = slots[i].mag;
                reserve[i] = mp ? ReserveMax(slots[i]) : StartReserve(slots[i]);
            }
            act = Act.None;
            chambered = true;
            if (mag != null) { mag.localPosition = magBase; SetMagVisible(true); }
            CancelGrenade();
        }

        public void StartReload()
        {
            var gm = GameManager.I;
            if (gm.State != GameState.Playing || !Alive || act != Act.None || Ammo >= Def.mag || grenadeAim) return;
            if (Reserve <= 0) { NoAmmo(); return; }
            emptyReload = Ammo == 0;
            if (Def.shellReload)
            {
                act = Act.Shells;
                actT = 0f;
                actDur = Def.reload;
                return;
            }
            act = Act.Reload;
            actT = 0f;
            actDur = Def.reload * (emptyReload ? 1f : 0.85f);
            magDropped = magInserted = racked = false;
        }

        public void Swap()
        {
            if (!HasSecondary || act == Act.Swap || grenadeAim || GameManager.I.State != GameState.Playing) return;
            CancelAction();
            pendingSlot = (slot + 1) % slots.Count;
            act = Act.Swap;
            actT = 0f;
            actDur = 0.55f;
            swapDir = 0f;
            Sfx.Play("rack", 0.35f, 1.3f);
        }

        void CancelAction()
        {
            if (act == Act.Reload && mag != null) { mag.localPosition = magBase; SetMagVisible(true); }
            if (heldShell != null) Destroy(heldShell);
            act = Act.None;
        }

        static bool Alive => PlayerHealth.I == null || PlayerHealth.I.Alive;

        // ================= grenades =================

        public void BeginGrenade()
        {
            if (Grenades <= 0 || grenadeAim || act == Act.Throw || GameManager.I.State != GameState.Playing || !Alive) return;
            if (act == Act.Reload || act == Act.Shells) CancelAction();
            grenadeAim = true;
            grenadeThrown = false;
            adsTarget = false;
            Sfx.Play("pin", 0.5f);
            if (heldGrenade == null)
            {
                heldGrenade = MakeProp("Grenade", vmCam.transform);
                SetLayer(heldGrenade, VMLayer);
            }
            heldGrenade.SetActive(true);
            heldGrenade.transform.localPosition = new Vector3(-0.16f, -0.2f, 0.32f);
        }

        public void ReleaseGrenade()
        {
            if (!grenadeAim) return;
            grenadeAim = false;
            Grenade.HideArc();
            Grenades--;
            act = Act.Throw;
            actT = 0f;
            actDur = 0.55f;
            throwT = 0f;
            grenadeThrown = false;
        }

        public void CancelGrenade()
        {
            if (!grenadeAim) return;
            grenadeAim = false;
            Grenade.HideArc();
            if (heldGrenade != null) heldGrenade.SetActive(false);
        }

        // ================= update =================

        void Update()
        {
            if (model == null) return;
            var gm = GameManager.I;
            bool playing = gm.State == GameState.Playing;
            bool show = Visible && Alive && (playing || gm.State == GameState.Scanning);
            if (pivot.gameObject.activeSelf != show) pivot.gameObject.SetActive(show);
            float dt = Time.deltaTime;

            DesktopInput(playing);
            if (!playing || !Alive) { FireHeld = false; firePressed = false; adsTarget = false; CancelGrenade(); }

            // Actions
            if (act != Act.None) UpdateAction(dt);

            if (playing && Alive && act == Act.None && !grenadeAim)
            {
                bool wants = Def.mode == FireMode.Auto ? FireHeld : firePressed;
                if (wants && Time.time >= nextFire)
                {
                    if (Ammo <= 0)
                    {
                        Sfx.Play("click", 0.6f);
                        nextFire = Time.time + 0.25f;
                        if (Reserve > 0) StartReload();
                        else NoAmmo();
                    }
                    else Fire();
                }
            }
            firePressed = false;

            if (grenadeAim) Grenade.ShowArc(Grenade.ThrowOrigin(cam.transform), Grenade.ThrowVelocity(cam.transform), gm.FloorY);

            Animate(dt);
            flashLight.intensity = Mathf.MoveTowards(flashLight.intensity, 0f, dt * 70f);
            flashT -= dt;
            if (flashT <= 0f && flash1 != null && flash1.activeSelf) { flash1.SetActive(false); flash2.SetActive(false); }
        }

        void DesktopInput(bool playing)
        {
            if (ARRig.I == null || !ARRig.I.Desktop) return;
            var kb = Keyboard.current;
            var m = Mouse.current;
            if (m != null)
            {
                bool over = OverUI(m.position.ReadValue());
                if (m.leftButton.wasPressedThisFrame && !over) PressFire();
                if (m.leftButton.wasReleasedThisFrame) ReleaseFire();
                if (m.middleButton.wasPressedThisFrame) ToggleAim();
            }
            if (kb == null) return;
            if (kb.spaceKey.wasPressedThisFrame) PressFire();
            if (kb.spaceKey.wasReleasedThisFrame) ReleaseFire();
            if (kb.rKey.wasPressedThisFrame) StartReload();
            if (kb.eKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame) ToggleAim();
            if (kb.qKey.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.digit1Key.wasPressedThisFrame) Swap();
            if (kb.gKey.wasPressedThisFrame) BeginGrenade();
            if (kb.gKey.wasReleasedThisFrame) ReleaseGrenade();
        }

        bool OverUI(Vector2 p)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            uiHits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = p }, uiHits);
            return uiHits.Count > 0;
        }

        // ================= firing =================

        void Fire()
        {
            var w = Def;
            ammo[slot]--;
            nextFire = Time.time + w.interval;
            chambered = Ammo > 0;
            var ct = cam.transform;
            float spread = Mathf.Lerp(w.spreadHip, w.spreadAds, ads) + Mathf.Clamp01(velS.magnitude - 0.3f) * w.spreadHip * 0.5f;
            Vector3 start = MuzzleWorld();
            bool anyHit = false, anyStrong = false;
            for (int p = 0; p < w.pellets; p++)
            {
                Vector2 r = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
                Vector3 dir = (ct.forward + ct.right * r.x + ct.up * r.y).normalized;
                ShootRay(new Ray(ct.position, dir), w, start, ref anyHit, ref anyStrong, p == 0 || p % 2 == 0);
            }
            if (anyHit)
            {
                Sfx.Play(anyStrong ? "crit" : "hit", 0.4f, Random.Range(0.95f, 1.05f));
                UIManager.I.HitMarker(anyStrong);
            }
            if (NetGame.Active) NetGame.I.SendShotFx(start, ct.position + ct.forward * 30f);

            // Feedback
            Sfx.Play(w.sound, w.mode == FireMode.Auto ? 0.6f : 0.8f, Random.Range(0.96f, 1.04f));
            recoil = 1f;
            float k = w.kick * Mathf.Lerp(1f, 0.55f, ads);
            kickPitch += k * Random.Range(0.85f, 1.15f);
            kickYaw += Random.Range(-0.35f, 0.35f) * k;
            flashT = 0.045f;
            flash1.SetActive(true); flash2.SetActive(true);
            flash1.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            flash1.transform.localScale = Vector3.one * Random.Range(0.09f, 0.14f) * (w.pellets > 1 ? 1.6f : 1f);
            flashLight.transform.position = ct.position + ct.forward * 0.4f + ct.right * 0.08f;
            flashLight.intensity = 2.5f;
            UIManager.I.CrosshairKick(w.kick);
            if (slide != null) slideBack = 1f;
            if (w.mode == FireMode.Semi || w.mode == FireMode.Auto) EjectCasing("Casing", 1f);
            if (w.mode == FireMode.Pump && Ammo > 0) { act = Act.Pump; actT = 0f; actDur = 0.62f; racked = false; }
            if (w.mode == FireMode.Bolt && Ammo > 0) { act = Act.Bolt; actT = 0f; actDur = 1.0f; racked = false; }
            if (Ammo == 0 && Def.shellReload == false && Reserve > 0) Invoke(nameof(AutoReload), 0.35f);
            if (Ammo == 0 && Reserve == 0) Invoke(nameof(NoAmmo), 0.3f);
        }

        /// <summary>Out of rounds for this gun: switch to the other gun if it has any, and say where to get more.</summary>
        void NoAmmo()
        {
            if (Ammo > 0 || Reserve > 0) return;
            int other = (slot + 1) % slots.Count;
            if (other != slot && ammo[other] + reserve[other] > 0 && act == Act.None) { Swap(); return; }
            if (Time.time - lastNoAmmoMsg > 3f)
            {
                lastNoAmmoMsg = Time.time;
                UIManager.I?.Toast("OUT OF AMMO  -  find an ammo crate (yellow light / radar)");
                GameManager.I?.RequestAmmoCrate();
            }
        }

        /// <summary>Adds magazines' worth of spare rounds (gun in hands / other gun). Returns rounds added.</summary>
        public int AddAmmo(float magsHeld, float magsOther)
        {
            int added = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                float m = i == slot ? magsHeld : magsOther;
                int want = Mathf.CeilToInt(slots[i].mag * m);
                int room = ReserveMax(slots[i]) - reserve[i];
                int n = Mathf.Clamp(want, 0, room);
                reserve[i] += n;
                added += n;
            }
            if (added > 0 && Ammo == 0 && act == Act.None) Invoke(nameof(AutoReload), 0.2f);
            return added;
        }

        void AutoReload() => StartReload();

        void ShootRay(Ray ray, WeaponDef w, Vector3 start, ref bool anyHit, ref bool anyStrong, bool tracer)
        {
            Vector3 end = ray.origin + ray.direction * w.range;
            Vector3 normal = -ray.direction;
            Collider col = null;
            const int mask = Physics.DefaultRaycastLayers;
            if (Physics.Raycast(ray, out RaycastHit hit, w.range, mask, QueryTriggerInteraction.Collide) ||
                Physics.SphereCast(ray, 0.06f, out hit, w.range, mask, QueryTriggerInteraction.Collide))
            {
                end = hit.point; normal = hit.normal; col = hit.collider;
            }
            bool enemyHit = false;
            if (col != null)
            {
                float falloff = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(w.range * 0.3f, w.range, Vector3.Distance(ray.origin, end)));
                float dmg = w.damage * falloff * Random.Range(0.92f, 1.08f);
                var hb = col.GetComponent<Hitbox>();
                var ph = col.GetComponent<PlayerHitbox>();
                if (hb != null && hb.owner != null && !hb.owner.Dead)
                {
                    hb.owner.TakeDamage(dmg * hb.multiplier, end, hb.isHead);
                    enemyHit = true;
                    anyStrong |= hb.isHead || hb.owner.Dead;
                }
                else if (ph != null && ph.owner != null)
                {
                    enemyHit = ph.owner.OnShot(dmg * (ph.head ? 1.6f : 1f), ph.head, end);
                    anyStrong |= ph.head;
                }
                else
                {
                    var d = col.GetComponentInParent<IDamageable>();
                    if (d != null) { d.TakeDamage(dmg, end, false); enemyHit = true; anyStrong = true; }
                }
                anyHit |= enemyHit;
                if (enemyHit) VFX.Sparks(end, normal, Skin.beam);
                else VFX.Impact(end, normal);
            }
            if (tracer) VFX.Tracer(start, end, Color.Lerp(Skin.beam, FlashColor, 0.5f));
        }

        /// <summary>World point in front of the main camera that lines up with the viewmodel muzzle on screen.</summary>
        public Vector3 MuzzleWorld()
        {
            if (muzzle == null) return cam.transform.position;
            Vector3 sp = vmCam.WorldToScreenPoint(muzzle.position);
            sp.z = 0.45f;
            return cam.ScreenToWorldPoint(sp);
        }

        void EjectCasing(string prop, float speed)
        {
            if (eject == null) return;
            var c = MakeProp(prop, vmCam.transform);
            SetLayer(c, VMLayer);
            c.transform.position = eject.position;
            c.transform.rotation = model.rotation * Quaternion.Euler(0f, 90f, 0f);
            var e = c.AddComponent<Ejected>();
            e.vel = new Vector3(Random.Range(0.7f, 1f), Random.Range(0.6f, 0.9f), Random.Range(-0.25f, 0.05f)) * speed;
            e.spin = new Vector3(Random.Range(-900f, 900f), Random.Range(-1400f, 1400f), Random.Range(-300f, 300f));
            if (Random.value < 0.35f) Sfx.Play("casing", 0.12f, Random.Range(0.9f, 1.2f));
        }

        void SetMagVisible(bool v)
        {
            foreach (var r in magRenderers) if (r != null) r.enabled = v;
        }

        // ================= actions =================

        void UpdateAction(float dt)
        {
            actT += dt / Mathf.Max(0.01f, actDur);
            switch (act)
            {
                case Act.Reload: UpdateReload(); break;
                case Act.Shells: UpdateShells(); break;
                case Act.Pump: UpdatePump(); break;
                case Act.Bolt: UpdateBolt(); break;
                case Act.Swap:
                    if (actT >= 0.45f && pendingSlot != slot)
                    {
                        slot = pendingSlot;
                        LoadModel(Def);
                        Sfx.Play("rack", 0.4f, 1.1f);
                    }
                    if (actT >= 1f) act = Act.None;
                    break;
                case Act.Throw:
                    if (!grenadeThrown && actT >= 0.35f)
                    {
                        grenadeThrown = true;
                        if (heldGrenade != null) heldGrenade.SetActive(false);
                        var ct = cam.transform;
                        Grenade.Throw(Grenade.ThrowOrigin(ct), Grenade.ThrowVelocity(ct), NetGame.Active ? NetGame.I.MyId : -1, true);
                    }
                    if (actT >= 1f) act = Act.None;
                    break;
            }
        }

        void UpdateReload()
        {
            float p = actT;
            if (!magDropped && p >= 0.1f) Sfx.Play("magout", 0.6f);
            if (!magDropped && p >= 0.3f)
            {
                magDropped = true;
                if (mag != null)
                {
                    var drop = Instantiate(mag.gameObject, vmCam.transform, true);
                    drop.name = "DroppedMag";
                    var e = drop.AddComponent<Ejected>();
                    e.vel = vmCam.transform.InverseTransformDirection(-model.up) * 0.6f + new Vector3(0f, 0f, -0.1f);
                    e.spin = new Vector3(Random.Range(-200f, 200f), 0f, Random.Range(-150f, 150f));
                    e.life = 0.7f;
                    SetMagVisible(false);
                }
            }
            if (!magInserted && p >= 0.48f) SetMagVisible(true);
            if (!magInserted && p >= 0.66f)
            {
                magInserted = true;
                int take = Mathf.Min(Def.mag - ammo[slot], reserve[slot]);
                ammo[slot] += take;
                reserve[slot] -= take;
                Sfx.Play("magin", 0.7f);
            }
            if (!racked && p >= 0.8f && emptyReload)
            {
                racked = true;
                Sfx.Play("rack", 0.6f);
                slideBack = 0f;
            }
            if (p >= 1f)
            {
                act = Act.None;
                chambered = true;
                if (mag != null) mag.localPosition = magBase;
                SetMagVisible(true);
                Sfx.Play("beep", 0.15f, 1.8f);
            }
        }

        void UpdateShells()
        {
            // Each cycle: hand takes a shell to the loading port and pushes it in.
            if (heldShell == null && actT < 0.5f && reserve[slot] <= 0) { act = Act.None; return; }
            if (heldShell == null && actT < 0.5f)
            {
                heldShell = MakeProp("Shell", handL);
                SetLayer(heldShell, VMLayer);
                heldShell.transform.localPosition = palmOff + new Vector3(0f, 0.018f, 0f);
                heldShell.transform.localRotation = Quaternion.identity;
            }
            if (actT >= 0.7f && heldShell != null)
            {
                Destroy(heldShell);
                heldShell = null;
                if (reserve[slot] > 0 && Ammo < Def.mag) { ammo[slot]++; reserve[slot]--; }
                Sfx.Play("shellin", 0.6f, Random.Range(0.95f, 1.05f));
            }
            if (actT >= 1f)
            {
                if (Ammo < Def.mag && reserve[slot] > 0 && !FireHeld) { actT = 0f; return; }
                if (emptyReload) { act = Act.Pump; actT = 0f; actDur = 0.62f; racked = false; return; }
                act = Act.None;
            }
            if (FireHeld && Ammo > 0 && actT < 0.3f)
            {
                if (heldShell != null) Destroy(heldShell);
                act = Act.None;
            }
        }

        void UpdatePump()
        {
            if (!racked && actT >= 0.45f)
            {
                racked = true;
                Sfx.Play("pump", 0.7f);
                EjectCasing("Shell", 1.1f);
            }
            if (actT >= 1f) act = Act.None;
        }

        void UpdateBolt()
        {
            if (!racked && actT >= 0.5f)
            {
                racked = true;
                Sfx.Play("rack", 0.7f, 0.85f);
                EjectCasing("Casing", 1f);
            }
            if (actT >= 1f) act = Act.None;
        }

        // ================= animation =================

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float Window(float p, float a, float b) => Ease((p - a) / (b - a));

        void Animate(float dt)
        {
            var ct = cam.transform;
            var w = Def;

            // --- motion from the phone (sway, bob, lean, crouch) ---
            if (firstFrame) { lagRot = ct.rotation; prevCamPos = ct.position; velS = Vector3.zero; firstFrame = false; }
            // Sway setting (0 off .. 2 heavy): how far the gun trails and swings behind your real hand motion.
            float sw = Settings.Sway;
            lagRot = Quaternion.Slerp(lagRot, ct.rotation, 1f - Mathf.Exp(-(12f - sw * 3f) * dt));
            Vector3 lagE = (Quaternion.Inverse(ct.rotation) * lagRot).eulerAngles;
            lagE = new Vector3(Mathf.DeltaAngle(0, lagE.x), Mathf.DeltaAngle(0, lagE.y), Mathf.DeltaAngle(0, lagE.z));
            lagE = Vector3.ClampMagnitude(lagE, 6f + 12f * sw) * Mathf.Min(1f, sw * 1.5f);
            Vector3 v = dt > 0f ? (ct.position - prevCamPos) / dt : Vector3.zero;
            prevCamPos = ct.position;
            if (v.sqrMagnitude > 25f) v = Vector3.zero; // tracking jump
            velS = Vector3.Lerp(velS, v, 1f - Mathf.Exp(-7f * dt));
            Vector3 lv = Quaternion.Inverse(ct.rotation) * velS;
            float aim = ads;
            float steady = Mathf.Lerp(1f, 0.3f, aim);
            float gain = 0.55f + 0.45f * sw;   // 1.0 at NORMAL

            float spd = new Vector2(velS.x, velS.z).magnitude;
            float walk = Mathf.Clamp01((spd - 0.12f) / 0.9f);
            bobPhase += dt * (5.5f + spd * 3f) * (0.25f + walk);
            Vector3 bob = new Vector3(Mathf.Sin(bobPhase) * 0.0065f, -Mathf.Abs(Mathf.Cos(bobPhase)) * 0.006f, 0f) * walk * steady;
            float breathe = Mathf.Sin(Time.time * 1.6f) * 0.0014f * steady;

            // ADS blend
            ads = Mathf.MoveTowards(ads, adsTarget && act != Act.Swap && act != Act.Throw ? 1f : 0f, dt * 5.5f);
            float a = Ease(ads);
            if (UIManager.I != null) UIManager.I.SetScope(w.scope && a > 0.95f);
            if (model != null)
            {
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                    if (w.scope) r.enabled = a < 0.95f && r.name != "Stock" && r.name != "BufferTube" && r.name != "ButtPad";
            }

            // --- recoil spring ---
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 7f);
            kickPitch = Mathf.Lerp(kickPitch, 0f, 1f - Mathf.Exp(-9f * dt));
            kickYaw = Mathf.Lerp(kickYaw, 0f, 1f - Mathf.Exp(-9f * dt));
            float rk = recoil * recoil;

            // --- base pose (hip <-> ADS) from the model's ViewHip / ViewADS markers ---
            Quaternion hipRot = Quaternion.Euler(0f, w.hipYaw, 0f);
            Vector3 hipPos = -(hipRot * viewHip.localPosition) + w.hipOffset;
            Vector3 adsPos = -viewADS.localPosition;
            model.localRotation = Quaternion.Slerp(hipRot, Quaternion.identity, a);
            model.localPosition = Vector3.Lerp(hipPos, adsPos, a);

            // --- action poses (tilt the whole gun) ---
            Vector3 extraPos = Vector3.zero;
            Vector3 extraRot = Vector3.zero;
            float p = actT;
            switch (act)
            {
                case Act.Reload:
                {
                    float tilt = Window(p, 0f, 0.16f) * (1f - Window(p, 0.84f, 1f));
                    extraRot += new Vector3(-10f, -8f, 24f) * tilt;
                    extraPos += new Vector3(-0.02f, 0.02f, -0.02f) * tilt;
                    float rack = Window(p, 0.78f, 0.84f) * (1f - Window(p, 0.84f, 0.9f));
                    extraRot += new Vector3(-6f, 0f, -6f) * rack;
                    break;
                }
                case Act.Shells:
                    extraRot += new Vector3(-6f, 0f, -28f) * Window(Mathf.Min(p, 0.2f) * 5f, 0f, 1f);
                    break;
                case Act.Pump:
                    extraRot += new Vector3(-4f, 0f, 3f) * Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
                    break;
                case Act.Bolt:
                    extraRot += new Vector3(-6f, 0f, 10f) * Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
                    break;
                case Act.Swap:
                {
                    float down = p < 0.45f ? Window(p, 0f, 0.45f) : 1f - Window(p, 0.45f, 1f);
                    extraPos += new Vector3(0.02f, -0.22f, -0.05f) * down;
                    extraRot += new Vector3(35f, 10f, 10f) * down;
                    break;
                }
                case Act.Throw:
                {
                    float d = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
                    extraPos += new Vector3(0.05f, -0.08f, 0f) * d;
                    extraRot += new Vector3(15f, 0f, -12f) * d;
                    if (heldGrenade != null && heldGrenade.activeSelf)
                    {
                        float k = Window(p, 0f, 0.35f);
                        heldGrenade.transform.localPosition = Vector3.Lerp(new Vector3(-0.16f, -0.2f, 0.32f), new Vector3(-0.02f, 0.05f, 0.7f), k);
                    }
                    break;
                }
            }
            if (grenadeAim)
            {
                extraPos += new Vector3(0.03f, -0.05f, 0f);
                extraRot += new Vector3(8f, 0f, -6f);
                if (heldGrenade != null)
                    heldGrenade.transform.localPosition = new Vector3(-0.15f, -0.16f, 0.32f) + new Vector3(0f, Mathf.Sin(Time.time * 3f) * 0.004f, 0f);
            }

            // --- compose onto the pivot, rotating around the gun's centre ---
            Vector3 centre = model.localPosition + model.localRotation * new Vector3(0f, -0.03f, 0.12f);
            Quaternion rot =
                Quaternion.Euler(lagE.x * gain * steady - kickPitch * 0.9f - lv.y * 3f * steady * gain,
                                 lagE.y * gain * steady + kickYaw,
                                 lagE.z * 0.6f * gain * steady + lagE.y * (0.25f + 0.3f * sw) * steady) *
                Quaternion.Euler(extraRot);
            Vector3 pos = new Vector3(-lagE.y * 0.0016f, lagE.x * 0.0016f, 0f) * steady * gain
                          - Vector3.ClampMagnitude(lv * (0.012f + 0.012f * sw), 0.025f + 0.02f * sw) * steady
                          + bob + new Vector3(0f, breathe, 0f)
                          + new Vector3(0f, rk * 0.004f, -rk * 0.035f * Mathf.Lerp(1f, 0.6f, a) * Mathf.Clamp(w.kick / 3f, 0.6f, 2.2f))
                          + extraPos;
            pivot.localRotation = rot;
            pivot.localPosition = centre - rot * centre + pos;

            // --- moving parts ---
            slideBack = Mathf.MoveTowards(slideBack, chambered || Ammo > 0 ? 0f : 1f, dt * 14f);
            if (slide != null) slide.localPosition = slideBase + Vector3.back * 0.026f * Mathf.Max(slideBack, act == Act.Reload ? Window(p, 0.78f, 0.82f) * (1f - Window(p, 0.84f, 0.88f)) : 0f);
            if (trigger != null) trigger.localRotation = trigBaseRot * Quaternion.Euler(FireHeld ? 14f : 0f, 0f, 0f);
            if (bolt != null)
            {
                float lift = 0f, back = 0f;
                if (act == Act.Bolt) { lift = Window(p, 0f, 0.2f) * (1f - Window(p, 0.8f, 1f)); back = Window(p, 0.22f, 0.45f) * (1f - Window(p, 0.55f, 0.78f)); }
                if (act == Act.Reload && w.id != "p9") back = Window(p, 0.76f, 0.81f) * (1f - Window(p, 0.83f, 0.88f));
                bolt.localPosition = boltBase + Vector3.back * (w.id == "ls" ? 0.075f : 0.055f) * back;
                bolt.localRotation = boltBaseRot * Quaternion.Euler(0f, 0f, w.id == "ls" ? -70f * lift : 0f);
            }
            float pumpBack = 0f;
            if (act == Act.Pump) pumpBack = Window(p, 0.1f, 0.42f) * (1f - Window(p, 0.55f, 0.88f));
            if (pump != null) pump.localPosition = pumpBase + Vector3.back * 0.075f * pumpBack;

            // --- left hand ---
            if (handL != null)
            {
                Vector3 target = handLBase;
                if (pump != null) target += Vector3.back * 0.075f * pumpBack;
                if (act == Act.Reload && mag != null)
                {
                    float outK = Window(p, 0.1f, 0.3f);
                    Vector3 magPos = magBase;
                    Vector3 down = Vector3.down * 0.16f + Vector3.back * 0.02f;
                    if (p < 0.3f) magPos = magBase + down * outK;
                    else if (p < 0.66f) magPos = magBase + down * (1f - Window(p, 0.42f, 0.66f));
                    mag.localPosition = magPos;
                    Vector3 grab = magBottom + (magPos - magBase) - palmOff + new Vector3(0f, -0.012f, 0f);
                    Vector3 away = handLBase + new Vector3(-0.05f, -0.28f, -0.12f);
                    if (p < 0.1f) target = Vector3.Lerp(handLBase, grab, Window(p, 0f, 0.1f));
                    else if (p < 0.3f) target = grab;
                    else if (p < 0.42f) target = Vector3.Lerp(grab, away, Window(p, 0.3f, 0.36f) * (1f - Window(p, 0.36f, 0.42f)) + 0.0f);
                    else if (p < 0.7f) target = grab;
                    else if (p < 0.88f && emptyReload)
                    {
                        Vector3 rackPt = (slide != null ? slideBase + new Vector3(0f, 0.01f, 0.01f) : bolt != null ? boltBase + new Vector3(-0.01f, 0.01f, 0f) : handLBase) - palmOff;
                        target = Vector3.Lerp(grab, rackPt, Window(p, 0.7f, 0.78f)) + Vector3.back * 0.05f * Window(p, 0.79f, 0.83f);
                    }
                    else target = Vector3.Lerp(grab, handLBase, Window(p, 0.7f, 1f));
                }
                if (act == Act.Reload && mag == null)
                {
                    // Revolver: support hand drops away to load the cylinder, then comes back.
                    target = Vector3.Lerp(handLBase, handLBase + new Vector3(-0.05f, -0.07f, -0.04f), Window(p, 0.05f, 0.25f) * (1f - Window(p, 0.75f, 0.95f)));
                }
                if (act == Act.Shells && loadPort != null)
                {
                    Vector3 port = loadPort.localPosition - palmOff + new Vector3(0f, -0.03f, -0.01f);
                    Vector3 below = port + new Vector3(-0.02f, -0.12f, -0.06f);
                    if (p < 0.45f) target = Vector3.Lerp(handLBase, below, Window(p, 0f, 0.2f)) + (port - below) * Window(p, 0.2f, 0.45f);
                    else if (p < 0.72f) target = port + Vector3.forward * 0.03f * Window(p, 0.45f, 0.7f);
                    else target = Vector3.Lerp(port, handLBase, Window(p, 0.72f, 1f));
                }
                if (grenadeAim || (act == Act.Throw && !grenadeThrown))
                {
                    if (heldGrenade != null)
                        target = model.InverseTransformPoint(heldGrenade.transform.position) - palmOff + new Vector3(0f, -0.02f, 0f);
                }
                handL.localPosition = Vector3.Lerp(handL.localPosition, target, 1f - Mathf.Exp(-30f * dt));
            }
        }

        void OnDisable()
        {
            if (UIManager.I != null) UIManager.I.SetScope(false);
        }
    }

    /// <summary>Simple ballistic motion in camera space for casings and dropped mags (no physics engine needed).</summary>
    public class Ejected : MonoBehaviour
    {
        public Vector3 vel, spin;
        public float life = 0.6f;
        float t;
        void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            vel += Vector3.down * 4.5f * dt;
            transform.localPosition += vel * dt;
            transform.Rotate(spin * dt, Space.Self);
            if (t > life) Destroy(gameObject);
        }
    }
}
