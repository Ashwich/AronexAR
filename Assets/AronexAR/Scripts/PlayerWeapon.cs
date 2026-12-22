using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>
    /// First-person weapon: gun + animated arms (RigModel files), drawn by a separate viewmodel camera.
    /// The gun sways and bobs with real phone movement (turning, walking, leaning, crouching), recoils,
    /// ejects casings, and plays per-gun reload / pump / bolt animations. Input comes from the on-screen buttons
    /// (UIManager) or, in PC test mode, from mouse and keyboard.
    /// </summary>
    public class PlayerWeapon : MonoBehaviour
    {
        public static PlayerWeapon I { get; private set; }

        public const int VMLayer = 30;
        public const float VMFov = 50f;   // the poses in Tools/blender/vm are composed for this view
        public static readonly Color FlashColor = new Color(1f, 0.72f, 0.35f);

        enum Act { None, Reload, ShellOpen, Shells, ShellClose, Pump, Bolt, Swap, Throw }

        // ---- public state for the HUD ----
        public WeaponDef Def => slots[slot];
        public int Ammo => ammo[slot];
        /// <summary>Spare rounds for the gun in hands (ammo is limited: find crates).</summary>
        public int Reserve => reserve[slot];
        public int ReserveMaxNow => ReserveMax(Def);
        /// <summary>Every round you carry, in all guns.</summary>
        public int TotalAmmo { get { int n = 0; for (int i = 0; i < ammo.Count; i++) n += ammo[i] + reserve[i]; return n; } }
        public bool OutOfAmmo => Ammo <= 0 && Reserve <= 0;
        public static int StartReserve(WeaponDef w) => Mathf.RoundToInt(w.mag * w.startMags);
        public static int ReserveMax(WeaponDef w) => Mathf.RoundToInt(w.mag * w.maxMags);
        /// <summary>Ammo the player is shortest of: the gun in hands if it is low, else the other gun's.</summary>
        public AmmoType NeededAmmo
        {
            get
            {
                int best = slot; float low = 2f;
                for (int i = 0; i < slots.Count; i++)
                {
                    float f = (ammo[i] + reserve[i]) / (float)(slots[i].mag + ReserveMax(slots[i])) - (i == slot ? 0.1f : 0f);
                    if (f < low) { low = f; best = i; }
                }
                return slots[best].ammo;
            }
        }
        /// <summary>Less than one magazine left for some gun you carry.</summary>
        public bool LowAmmo { get { for (int i = 0; i < slots.Count; i++) if (ammo[i] + reserve[i] < slots[i].mag) return true; return false; } }
        public int MagSize => Def.mag;
        public bool Reloading => act == Act.Reload || InShells;
        bool InShells => act == Act.ShellOpen || act == Act.Shells || act == Act.ShellClose;
        public float ReloadProgress => act == Act.Reload ? actT : InShells ? (float)Ammo / Def.mag : 0f;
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
        Transform pivot, model, muzzle, eject, slide, trigger, cylinder;
        RigModel rig, grenadeArm;
        Attachments.Fitting fit;
        GameObject laserDot;
        bool Scoped => fit != null && fit.optic != null && fit.optic.overlay;
        /// <summary>The optic on the gun in hands (iron sights if none).</summary>
        public AttDef Optic => fit?.optic;
        Renderer roundR;
        readonly List<Renderer> shown = new List<Renderer>();   // everything the scope hides
        bool shownOn;
        string slidePart;
        float slideTravel, cylAngle, cylTarget, armAway;
        int leftArm0, leftArm1;                                  // range of the left arm's bones
        GameObject flash1, flash2, heldGrenade;
        Light flashLight;

        Act act;
        float actT, actDur, nextFire, ads, recoil, kickPitch, kickYaw, bobPhase, swapDir, slideBack, flashT, throwT;
        bool adsTarget, chambered = true, emptyReload, magOutDone, magInserted, opened, slapped, racked, grenadeAim, grenadeThrown;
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
            vmCam.nearClipPlane = 0.01f;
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

            QualitySettings.skinWeights = SkinWeights.FourBones;
            Skin = Progression.Equipped;
            SetLoadout(Economy.Equipped);
        }

        // ================= loadout / model =================

        /// <summary>Primary gun + the N9 pistol as a sidearm.</summary>
        public void SetLoadout(WeaponDef primary)
        {
            slots.Clear();
            ammo.Clear();
            reserve.Clear();
            var main = Economy.Upgraded(primary);   // stats with the player's upgrades applied
            slots.Add(main);
            ammo.Add(main.mag);
            reserve.Add(StartReserve(main));
            if (primary.id != Weapons.Sidearm)
            {
                var side = Economy.Upgraded(Weapons.Get(Weapons.Sidearm));
                slots.Add(side);
                ammo.Add(side.mag);
                reserve.Add(StartReserve(side));
            }
            slot = 0;
            act = Act.None;
            LoadModel(Def);
        }

        string modelId;

        public void ApplySkin(GunSkin s)
        {
            if (Def != null && Progression.ModelFor(Def.id, s) != modelId && act == Act.None) { LoadModel(Def); if (Progression.ModelFor(Def.id, s) == modelId) return; }
            Skin = s;
            if (model != null) ApplyMaterials(model.gameObject, s);
        }

        /// <summary>A gun without hands, for the armory, menu and card pictures.</summary>
        public static GameObject MakeGun(string id, Transform parent, GunSkin skin, Attachments.Loadout fitted = null)
        {
            string mid = Progression.ModelFor(id, skin);
            var m = RigModel.Create(mid, parent, "Gun_" + mid);
            if (m == null) return null;
            var round = m.Part("Round");            // loose rounds only exist while reloading
            if (round != null) DestroyImmediate(round.gameObject);
            var w = Weapons.Get(id);
            Attachments.FitModels(m, w, fitted ?? Attachments.Of(w));
            ApplyMaterials(m.gameObject, skin);
            return m.gameObject;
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

        /// <summary>Gives every renderer its game materials, by slot name.</summary>
        public static void ApplyMaterials(GameObject root, GunSkin skin)
        {
            string gid = root.name.Replace("(Clone)", "").Replace("Gun_", "").Trim();
            bool rigged = root.GetComponent<RigModel>() != null;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                var slotNames = r.GetComponent<MatSlots>();
                if (slotNames == null && rigged) continue;   // muzzle flash and the like
                if (slotNames == null)   // first time: remember the model's own names
                {
                    slotNames = r.gameObject.AddComponent<MatSlots>();
                    slotNames.names = System.Array.ConvertAll(mats, x => x != null ? x.name.Replace(" (Instance)", "") : "");
                }
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = slotNames.names[i];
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
            if (n.StartsWith("P:")) return RigMats.Get(n.Substring(2), s);   // textured model
            if (n.StartsWith("Q:")) return RigMats.Get(n.Substring(2));      // textured attachment: no gun skin
            switch (n)   // attachments made from parts of painted guns: plain finishes
            {
                case "AMetal": return GunSurface.Get(GunSurface.Kind.Steel, new Color(0.2f, 0.205f, 0.215f), 0.8f, 0.55f);
                case "APolymer": return GunSurface.Get(GunSurface.Kind.Polymer, new Color(0.075f, 0.077f, 0.085f), 0.02f, 0.3f);
                case "AAccent": return GunSurface.Get(GunSurface.Kind.Finish, new Color(0.12f, 0.122f, 0.13f), 0.35f, 0.5f);
                case "ABrass": return Mats.Lit(new Color(0.85f, 0.65f, 0.3f), 0.9f, 0.65f);
            }
            switch (n)   // cartridges and loaders
            {
                case "RBrass": return Mats.Lit(new Color(0.85f, 0.65f, 0.3f), 0.9f, 0.65f);
                case "RMetal": return Mats.Lit(new Color(0.42f, 0.42f, 0.44f), 0.9f, 0.6f);
                case "RPolymer": return Mats.Lit(new Color(0.08f, 0.08f, 0.09f), 0.05f, 0.4f);
                case "RShellRed": return Mats.Lit(new Color(0.65f, 0.07f, 0.05f), 0f, 0.5f);
            }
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
                case "Glass": return Mats.Alpha(new Color(0.35f, 0.75f, 0.9f, 0.28f));
                case "Emit": return Mats.Glow(new Color(1f, 0.1f, 0.08f), 4f);
                case "Brass": return Mats.Lit(new Color(0.85f, 0.65f, 0.3f), 0.9f, 0.65f);
                case "Bore": return Mats.Lit(Color.black, 0f, 0f);
                case "ShellRed": return Mats.Lit(new Color(0.65f, 0.07f, 0.05f), 0f, 0.5f);
                case "Gold": return Mats.Glow(new Color(1f, 0.78f, 0.22f), 0.35f);
                case "Olive": return Mats.Lit(new Color(0.3f, 0.34f, 0.2f), 0.1f, 0.35f);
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

        /// <summary>Puts a gun skin on a textured model's material.</summary>
        public static void SkinOnto(Material m, GunSkin s)
        {
            bool solid = s.pattern == SkinPattern.Solid, carbon = s.pattern == SkinPattern.Carbon, metal = s.id == "gold";
            if (!solid)
            {
                if (!patternTex.TryGetValue(s.id, out var pt) || pt == null) patternTex[s.id] = pt = PatternTex(s);
                m.SetTexture("_SkinTex", pt);
            }
            m.SetColor("_SkinColor", solid ? s.body : Color.white);
            m.SetFloat("_Skin", 0.92f);
            m.SetFloat("_SkinMetal", metal ? 0.9f : 0.3f);
            m.SetFloat("_SkinSmooth", metal ? 0.75f : carbon ? 0.62f : 0.5f);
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
            modelId = Progression.ModelFor(w.id, Skin);
            rig = RigModel.Create(modelId, pivot, "Gun_" + modelId);
            if (rig == null) { model = null; return; }
            rig.AddArms();
            model = rig.transform;
            fit = Attachments.FitModels(rig, w, Attachments.Of(Weapons.Get(w.id)));
            ApplyMaterials(model.gameObject, Skin);
            leftArm0 = rig.BoneIndex("L_arm_02");
            leftArm1 = rig.BoneIndex("R_arm_025");

            muzzle = Marker("muzzle"); eject = Marker("eject");
            muzzle.localPosition += Vector3.forward * fit.muzzleShift;   // past the suppressor
            SetLayer(model.gameObject, VMLayer);
            trigger = rig.Part("Trigger"); cylinder = rig.Part("Cylinder");
            // What cycles on every shot: the slide, or a visible bolt that the empty reload starts with locked back.
            slidePart = rig.Part("Slide") != null ? "Slide" : w.mode == FireMode.Auto && rig.Travel("Bolt", "empty") > 0.01f ? "Bolt" : null;
            slide = slidePart != null ? rig.Part(slidePart) : null;
            slideTravel = slide != null ? Mathf.Clamp(rig.Travel(slidePart, "empty"), 0.02f, 0.06f) : 0f;
            cylAngle = cylTarget = 0f;

            shown.Clear();
            roundR = null;
            foreach (var r in rig.Renderers)
            {
                if (r.name == "Stock") r.enabled = false;          // sits behind the camera in first person
                else if (r.name == "Round") { roundR = r; r.enabled = false; }
                else shown.Add(r);
            }
            shown.AddRange(fit.renderers);
            shownOn = true;
            rig.Play("idle", 0f);
            rig.Sample(0f, 0f);

            // Muzzle flash: two crossed glowing quads.
            flash1 = Prim.GlowQuad(muzzle, new Vector3(0f, 0f, 0.03f), 0.11f, FlashColor, false);
            flash2 = Prim.GlowQuad(muzzle, new Vector3(0f, 0f, 0.06f), 0.16f, FlashColor, false);
            flash2.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            flash2.transform.localScale = new Vector3(0.05f, 0.16f, 1f);
            SetLayer(flash1, VMLayer); SetLayer(flash2, VMLayer);
            flash1.SetActive(false); flash2.SetActive(false);

            chambered = Ammo > 0;
            slideBack = chambered ? 0f : 1f;
            firstFrame = true;
        }

        /// <summary>A named point on the gun that moves with it.</summary>
        Transform Marker(string n)
        {
            var t = new GameObject(n).transform;
            t.SetParent(rig.Rig, false);
            t.localPosition = rig.File.Marker(n);
            return t;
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
            CancelGrenade();
        }

        public void StartReload()
        {
            var gm = GameManager.I;
            if (gm.State != GameState.Playing || !Alive || act != Act.None || Ammo >= Def.mag || grenadeAim) return;
            if (Reserve <= 0) { NoAmmo(); return; }
            emptyReload = Ammo == 0;
            magOutDone = magInserted = opened = slapped = racked = false;
            if (Def.shellReload) Begin(Act.ShellOpen, "open");
            else Begin(Act.Reload, emptyReload ? "empty" : "reload");
        }

        /// <summary>Starts an action that plays one of the gun's own animation clips.</summary>
        void Begin(Act a, string clip)
        {
            act = a;
            actT = 0f;
            var c = rig.File.Get(clip);
            // The clip sets the pace; the FAST RELOAD upgrade shortens it.
            float speed = Reloading ? Def.reload / Mathf.Max(0.01f, Weapons.Get(Def.id).reload) : 1f;
            actDur = (c != null ? c.dur : 0.5f) * speed;
            rig.Play(clip, 0.08f);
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
            act = Act.None;
        }

        static bool Alive => PlayerHealth.I == null || PlayerHealth.I.Alive;

        // ================= grenades =================

        public void BeginGrenade()
        {
            if (Grenades <= 0 || grenadeAim || act == Act.Throw || act == Act.Swap || GameManager.I.State != GameState.Playing || !Alive) return;
            if (act != Act.None) CancelAction();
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
            if (grenadeArm == null)
            {
                grenadeArm = RigModel.Create("arms", vmCam.transform, "GrenadeArm");
                ApplyMaterials(grenadeArm.gameObject, Skin);
                SetLayer(grenadeArm.gameObject, VMLayer);
                grenadeArm.Part("ArmR").gameObject.SetActive(false);
                grenadeArm.Play("gren", 0f);
                grenadeArm.Sample(0f, 0f);
            }
            grenadeArm.gameObject.SetActive(true);
            nadeUp = 0f;
            PlaceGrenade(GrenadeRest);
        }

        static readonly Vector3 GrenadeRest = new Vector3(-0.13f, -0.12f, 0.38f);
        float nadeUp;

        void PlaceGrenade(Vector3 p)
        {
            p += Vector3.down * 0.3f * (1f - Ease(nadeUp));
            if (heldGrenade != null) heldGrenade.transform.localPosition = p;
            if (grenadeArm != null) grenadeArm.transform.localPosition = p;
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
            if (grenadeArm != null) grenadeArm.gameObject.SetActive(false);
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
            if (Def.special == Special.Rocket && rig != null)
            {
                var head = rig.Part("Mag");     // the warhead sits in the tube only while loaded
                if (head != null) { bool on = Ammo > 0 || act == Act.Reload; if (head.gameObject.activeSelf != on) head.gameObject.SetActive(on); }
            }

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
            // Shots go through the middle of the screen (where the crosshair and sights are). On phones the AR
            // camera's centre line can sit off the screen centre, so camera.forward is not used.
            Vector3 aim = AimDir();
            // Tracers leave the muzzle at the hip; when aiming they start on the sight line so they fly straight out.
            Vector3 start = Vector3.Lerp(MuzzleWorld(), ct.position + aim * 0.45f - ct.up * 0.03f, Ease(ads) * 0.9f);
            bool anyHit = false, anyStrong = false;
            // Multiplayer: is the crosshair on the real person in the camera picture?
            personHit = -1f; personShotTarget = null; personBody = null;
            bool friendOnCrosshair = false;
            var tracker = PeopleTracker.I;
            if (NetGame.Active && tracker != null && tracker.Working)
            {
                // Body tracking (every phone): the shot lands where the body points say it does.
                personBody = tracker.SeenForShot(cam);
                if (personBody != null) personShotTarget = NetGame.I.PlayerForBody(personBody, cam);
                if (personShotTarget != null && NetGame.I.SameTeam(personShotTarget))
                {
                    // A teammate: never hurt, and the shot does not count on anyone else through them either.
                    var z = PeopleTracker.HitTest(personBody, new Vector2(0.5f, 0.5f), Screen.height * 0.03f);
                    if (z != PeopleTracker.Zone.None)
                    {
                        friendOnCrosshair = true;
                        UIManager.I.Toast("FRIENDLY  -  " + personShotTarget.name.ToUpper() + " is on your team");
                    }
                    personShotTarget = null; personBody = null;
                }
            }
            else if (NetGame.Active)
            {
                float seen = ARRig.I.PersonAtCentre(w.pellets > 1 ? 0.06f : 0.035f);   // iPhone people mask
                if (seen >= 0f) personHit = seen;
                personShotTarget = personHit > 0.15f ? NetGame.I.TargetInView(ct.position, aim) : null;
            }
            if (NetGame.Active && !friendOnCrosshair && personHit < 0f && personBody == null && personShotTarget == null)
            {
                // This phone can't find people in the picture (Android): a forgiving check on where they stand.
                var t = NetGame.I.TargetInView(ct.position, aim);
                if (t != null && t.avatar != null)
                {
                    Vector3 to = t.avatar.transform.position + Vector3.up * 1.1f - ct.position;
                    float tol = Mathf.Atan2(0.75f, Mathf.Max(0.5f, to.magnitude)) * Mathf.Rad2Deg + 7f;
                    if (Vector3.Angle(aim, to) < tol) personShotTarget = t;
                }
            }
            if (w.special == Special.Rocket && personShotTarget == null)
                Rocket.Launch(start + aim * 0.3f, aim, w.damage);   // a real person on screen takes the hit straight away
            else
                for (int p = 0; p < w.pellets; p++)
                {
                    Vector2 r = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
                    Vector3 dir = (aim + ct.right * r.x + ct.up * r.y).normalized;
                    ShootRay(new Ray(ct.position, dir), w, start, ref anyHit, ref anyStrong, w.special == Special.None && (p == 0 || p % 2 == 0));
                }
            if (w.special == Special.Flame)
            {
                VFX.Burst(start, new Color(1f, 0.5f, 0.12f), 7, 7.5f, 0.22f, 0.42f, -0.6f, true, false, 0.03f, aim, 9f);
                VFX.Burst(start, new Color(1f, 0.85f, 0.35f), 3, 5f, 0.12f, 0.25f, -0.3f, true, false, 0.02f, aim, 5f);
            }
            if (anyHit)
            {
                Sfx.Play(anyStrong ? "crit" : "hit", 0.4f, Random.Range(0.95f, 1.05f));
                UIManager.I.HitMarker(anyStrong);
            }
            if (NetGame.Active) NetGame.I.SendShotFx(start, ct.position + aim * 30f);

            // Feedback
            bool quiet = fit != null && fit.muzzleShift > 0f;
            Haptics.Light();
            Sfx.Play(w.sound, (w.mode == FireMode.Auto ? 0.6f : 0.8f) * (quiet ? 0.4f : 1f), Random.Range(0.96f, 1.04f) * (quiet ? 1.15f : 1f));
            recoil = 1f;
            float k = w.kick * Mathf.Lerp(1f, 0.55f, ads);
            kickPitch += k * Random.Range(0.85f, 1.15f);
            kickYaw += Random.Range(-0.35f, 0.35f) * k;
            flashT = 0.045f;
            flash1.SetActive(!quiet && w.special != Special.Flame); flash2.SetActive(!quiet && w.special != Special.Flame);
            flash1.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            flash1.transform.localScale = Vector3.one * Random.Range(0.09f, 0.14f) * (w.pellets > 1 ? 1.6f : 1f);
            flashLight.transform.position = ct.position + ct.forward * 0.4f + ct.right * 0.08f;
            flashLight.intensity = quiet ? 0.3f : 2.5f;
            UIManager.I.CrosshairKick(w.kick);
            if (slide != null) slideBack = 1f;
            cylTarget += 60f;   // revolvers turn to the next round
            if (cylinder == null && w.special == Special.None && (w.mode == FireMode.Semi || w.mode == FireMode.Auto)) EjectCasing("Casing", 1f);
            if (w.mode == FireMode.Pump && Ammo > 0) { racked = false; Begin(Act.Pump, "pump"); }
            if (w.mode == FireMode.Bolt && Ammo > 0) { racked = false; Begin(Act.Bolt, "bolt"); }
            if (Ammo == 0 && Reserve > 0) Invoke(nameof(AutoReload), 0.35f);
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
                UIManager.I?.Toast("OUT OF AMMO  -  find an ammo crate (light beam / radar)");
                GameManager.I?.RequestAmmoCrate();
            }
        }

        /// <summary>Adds magazines' worth of spare rounds to the guns that use this ammo. Returns rounds added.</summary>
        public int AddAmmo(AmmoType type, float mags)
        {
            int added = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].ammo != type) continue;
                int n = Mathf.Clamp(Mathf.CeilToInt(slots[i].mag * mags * slots[i].startMags / 3f), 0, ReserveMax(slots[i]) - reserve[i]);
                reserve[i] += n;
                added += n;
            }
            if (added > 0 && Ammo == 0 && act == Act.None) Invoke(nameof(AutoReload), 0.2f);
            return added;
        }

        /// <summary>Every gun's spare ammo is full (an ammo pickup would be wasted).</summary>
        public bool AmmoFull { get { for (int i = 0; i < slots.Count; i++) if (reserve[i] < ReserveMax(slots[i])) return false; return true; } }

        /// <summary>Play-test: empty every gun's spare ammo.</summary>
        public void EmptyReserveForTest() { for (int i = 0; i < reserve.Count; i++) reserve[i] = 0; }

        public bool Uses(AmmoType type) { foreach (var s in slots) if (s.ammo == type) return true; return false; }

        void AutoReload() => StartReload();

        float personHit = -1f;                    // share of the crosshair circle that is a real person (-1 unknown)
        NetGame.Player personShotTarget;          // who that person most likely is
        PeopleTracker.Body personBody;            // the body seen on screen when the shot was fired

        void ShootRay(Ray ray, WeaponDef w, Vector3 start, ref bool anyHit, ref bool anyStrong, bool tracer)
        {
            Vector3 end = ray.origin + ray.direction * Mathf.Min(w.range, 40f);   // a miss: the tracer fades out ahead
            Vector3 normal = -ray.direction;
            Collider col = null;
            const int mask = Physics.DefaultRaycastLayers;
            if (Physics.Raycast(ray, out RaycastHit hit, w.range, mask, QueryTriggerInteraction.Collide) ||
                Physics.SphereCast(ray, 0.06f, out hit, w.range, mask, QueryTriggerInteraction.Collide))
            {
                end = hit.point; normal = hit.normal; col = hit.collider;
            }
            bool enemyHit = false;
            // A real person under the crosshair (seen by the camera) counts as a hit on that player.
            if (personShotTarget != null && (col == null || col.GetComponent<PlayerHitbox>() == null))
            {
                var zone = PeopleTracker.Zone.Body;
                Vector2 vp = new Vector2(0.5f, 0.5f);
                float dist;
                if (personBody != null)
                {
                    var v3 = cam.WorldToViewportPoint(ray.origin + ray.direction);
                    vp = new Vector2(v3.x, v3.y);
                    zone = PeopleTracker.HitTest(personBody, vp, Screen.height * 0.045f);   // forgiving: the points lag the picture a little
                    dist = PeopleTracker.Distance(personBody, cam);
                }
                else dist = personShotTarget.avatar != null ? Mathf.Clamp(Vector3.Distance(ray.origin, personShotTarget.avatar.transform.position), 1f, 12f) : 3f;
                // Seen right now: the camera sees this part of their body (HitTest only counts parts really in
                // sight), so nothing stands in front of it, and a wall the room scan put near them (often the wall
                // behind them) must not catch the bullet. Not seen right now (tracking lost them a moment ago, or
                // the shot goes by where they stand): any wall in front of them stops it.
                bool seenNow = (personBody != null && Time.time - personBody.time < 0.35f) || personHit > 0.15f;
                bool blocked = false;
                if (!seenNow)
                {
                    float wallDist = personShotTarget.avatar != null ? Vector3.Distance(ray.origin, personShotTarget.avatar.transform.position) : dist;
                    float before = wallDist - 0.45f;   // they may stand right against it
                    blocked = (col != null && !col.isTrigger && col.GetComponent<PlayerHitbox>() == null && hit.distance < before) ||
                              World.RealWallBefore(cam, ray, before);
                }
                if (zone != PeopleTracker.Zone.None && !blocked)
                {
                    bool head = zone == PeopleTracker.Zone.Head;
                    float mult = head ? Weapons.HeadMult : zone == PeopleTracker.Zone.Legs ? Weapons.LegMult : 1f;
                    Vector3 at = ray.GetPoint(dist);
                    float dmg = Weapons.MpDamage(w) * mult * Random.Range(0.95f, 1.05f);
                    if (NetGame.I.ShootPerson(personShotTarget, dmg, head))
                    {
                        VFX.Sparks(at, -ray.direction, Skin.beam);
                        VFX.Burst(at, head ? Palette.Red : new Color(1f, 0.35f, 0.15f), head ? 22 : 12, 2.2f, 0.03f, 0.3f, stretch: true, radius: 0.03f);
                        UIManager.I.PersonHit(head, vp);
                        VFX.DamageNumber(at, dmg, head);   // how much this bullet did (no health bars on other players)
                        anyHit = true;
                        anyStrong |= head;
                        if (tracer) VFX.Tracer(start, at, Color.Lerp(Skin.beam, FlashColor, 0.5f));
                        return;
                    }
                }
            }
            if (col != null)
            {
                float falloff = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(w.range * 0.3f, w.range, Vector3.Distance(ray.origin, end)));
                float dmg = (NetGame.Active ? Weapons.MpDamage(w) : w.damage) * falloff * Random.Range(0.92f, 1.08f);
                var hb = col.GetComponent<Hitbox>();
                var ph = col.GetComponent<PlayerHitbox>();
                if (hb != null && hb.owner != null && !hb.owner.Dead)
                {
                    hb.owner.TakeDamage(dmg * hb.multiplier, end, hb.isHead);
                    enemyHit = true;
                    anyStrong |= hb.isHead || hb.owner.Dead;
                }
                else if (ph != null && ph.owner != null && personBody != null && personShotTarget != null && ph.owner.data == personShotTarget)
                {
                    // their real body is on screen and this shot missed it: the guessed area does not count
                }
                else if (ph != null && ph.owner != null && personBody == null && World.RealWallBefore(cam, ray, hit.distance - 0.45f))
                {
                    // the stand-in body is behind a real wall the room scan has not turned into a collider yet
                }
                else if (ph != null && ph.owner != null)
                {
                    enemyHit = ph.owner.OnShot(dmg * (ph.head ? Weapons.HeadMult : 1f), ph.head, end);
                    anyStrong |= ph.head;
                }
                else
                {
                    var d = col.GetComponentInParent<IDamageable>();
                    if (d != null) { d.TakeDamage(dmg, end, false); enemyHit = true; anyStrong = true; }
                }
                anyHit |= enemyHit;
                if (enemyHit) VFX.Sparks(end, normal, Skin.beam);
                else
                {
                    VFX.Impact(end, normal);
                    if (!col.isTrigger && col.attachedRigidbody == null && col.GetComponentInParent<Enemy>() == null) VFX.BulletHole(end, normal, col.transform);
                }
            }
            else if (personHit <= 0.15f && World.RealSurface(cam, ray, w.range, out var rp, out var rn))
            {
                end = rp;   // a real wall or table AR has not turned into a collider yet
                VFX.Impact(rp, rn);
                VFX.BulletHole(rp, rn, null);
            }
            if (tracer) VFX.Tracer(start, end, Color.Lerp(Skin.beam, FlashColor, 0.5f));
        }

        /// <summary>Direction through the exact middle of the screen.</summary>
        public Vector3 AimDir() => cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)).direction;

        /// <summary>World point in front of the main camera that lines up with the viewmodel muzzle on screen.</summary>
        public Vector3 MuzzleWorld()
        {
            if (muzzle == null) return cam.transform.position;
            Vector3 sp = vmCam.WorldToScreenPoint(muzzle.position);
            sp.z = 0.45f;
            return cam.ScreenToWorldPoint(sp);
        }

        void EjectCasing(string prop, float speed, Transform from = null)
        {
            if (from == null) from = eject;
            if (from == null) return;
            var c = MakeProp(prop, vmCam.transform);
            SetLayer(c, VMLayer);
            c.transform.position = from.position;
            c.transform.rotation = model.rotation * Quaternion.Euler(0f, 90f, 0f);
            var e = c.AddComponent<Ejected>();
            e.vel = new Vector3(Random.Range(0.7f, 1f), Random.Range(0.6f, 0.9f), Random.Range(-0.25f, 0.05f)) * speed;
            e.spin = new Vector3(Random.Range(-900f, 900f), Random.Range(-1400f, 1400f), Random.Range(-300f, 300f));
            if (Random.value < 0.35f) Sfx.Play("casing", 0.12f, Random.Range(0.9f, 1.2f));
        }

        // ================= actions =================

        void UpdateAction(float dt)
        {
            actT += dt / Mathf.Max(0.01f, actDur);
            switch (act)
            {
                case Act.Reload: UpdateReload(); break;
                case Act.ShellOpen: if (actT >= 1f) NextShell(); break;
                case Act.Shells: UpdateShells(); break;
                case Act.ShellClose: if (actT >= 1f) EndShells(); break;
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

        /// <summary>True once, when the running clip reaches one of its events.</summary>
        bool Passed(string ev, ref bool done)
        {
            float t = rig.Clip != null ? rig.Clip.Event(ev) : -1f;
            if (done || t < 0f || actT < t) return false;
            return done = true;
        }

        void UpdateReload()
        {
            bool belt = Def.ammo == AmmoType.Belt;
            if (Passed("open", ref opened)) Sfx.Play("rack", 0.5f, cylinder != null ? 1.4f : 0.7f);
            if (Passed("out", ref magOutDone))
            {
                Sfx.Play("magout", 0.6f, belt ? 0.75f : 1f);
                if (cylinder != null)
                    for (int i = Ammo; i < Def.mag; i++) EjectCasing("Casing", Random.Range(0.1f, 0.4f), cylinder);
            }
            if (Passed("put", ref magInserted))
            {
                int take = Mathf.Min(Def.mag - ammo[slot], reserve[slot]);
                ammo[slot] += take;
                reserve[slot] -= take;
                Sfx.Play("magin", 0.7f, belt ? 0.75f : 1f);
            }
            if (Passed("slap", ref slapped)) Sfx.Play("magin", 0.5f, 0.8f);
            if (Passed("rack", ref racked))
            {
                Sfx.Play("rack", 0.6f, belt || Def.ammo == AmmoType.Heavy ? 0.8f : 1f);
                chambered = true;
            }
            if (actT >= 1f)
            {
                act = Act.None;
                chambered = true;
                Sfx.Play("beep", 0.15f, 1.8f);
            }
        }

        void NextShell()
        {
            if (Ammo < Def.mag && reserve[slot] > 0 && !FireHeld) { magInserted = false; Begin(Act.Shells, "shell"); }
            else Begin(Act.ShellClose, "close");
        }

        void UpdateShells()
        {
            // Each cycle the hand brings one shell to the loading port and pushes it in.
            if (Passed("put", ref magInserted))
            {
                ammo[slot]++;
                reserve[slot]--;
                Sfx.Play("shellin", 0.6f, Random.Range(0.95f, 1.05f));
            }
            if (actT >= 1f) NextShell();
        }

        void EndShells()
        {
            act = Act.None;
            chambered = Ammo > 0;
            if (!emptyReload || Ammo <= 0) return;
            emptyReload = false;
            racked = true;          // nothing in the chamber to throw out
            Sfx.Play("pump", 0.7f);
            Begin(Act.Pump, "pump");
        }

        void UpdatePump()
        {
            if (Passed("rack", ref racked))
            {
                Sfx.Play("pump", 0.7f);
                EjectCasing("Shell", 1.1f);
            }
            if (actT >= 1f) act = Act.None;
        }

        void UpdateBolt()
        {
            if (Passed("rack", ref racked))
            {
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
            float sw = Mathf.Min(2.6f, Settings.Sway * w.sway);   // heavy guns trail more
            lagRot = Quaternion.Slerp(lagRot, ct.rotation, 1f - Mathf.Exp(-Mathf.Max(4f, 12f - sw * 3f) * dt));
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
            float adsSpeed = fit != null && fit.optic != null && fit.optic.zoom >= 4f ? 4.2f : 5.5f;
            if (Attachments.Fitted(Weapons.Get(w.id), AttSlot.Grip)?.id == "ag") adsSpeed *= 1.25f;
            ads = Mathf.MoveTowards(ads, adsTarget && act != Act.Swap && act != Act.Throw && !Reloading ? 1f : 0f, dt * adsSpeed);
            float a = Ease(ads);
            // Magnified scopes: the scope view fades in over the last part of raising the gun and the zoom follows,
            // so the big scope tube never fills the screen and nothing pops.
            float scopeIn = Scoped ? Mathf.InverseLerp(0.72f, 0.94f, a) : 0f;
            if (UIManager.I != null) UIManager.I.SetScope(scopeIn > 0f, Optic, scopeIn);
            if (UIManager.I != null) UIManager.I.SetSightDot(!Scoped && a > 0.85f ? Optic : null);
            float zoomTo = fit?.optic?.zoom ?? 1f;
            ARRig.Zoom = Scoped ? 1f + (zoomTo - 1f) * Mathf.InverseLerp(0.85f, 1f, a) : 1f + (zoomTo - 1f) * a;
            UpdateLaser(a);
            bool visible = scopeIn < 0.9f;
            if (visible != shownOn)
            {
                shownOn = visible;
                foreach (var r in shown) r.enabled = visible;
            }

            // --- recoil spring ---
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 7f);
            kickPitch = Mathf.Lerp(kickPitch, 0f, 1f - Mathf.Exp(-9f * dt));
            kickYaw = Mathf.Lerp(kickYaw, 0f, 1f - Mathf.Exp(-9f * dt));
            float rk = recoil * recoil;

            // --- base pose (hip <-> ADS) from the model's hip / ads eye points ---
            Quaternion hipRot = Quaternion.Euler(0f, w.hipYaw, 0f);
            Vector3 hipPos = -(hipRot * rig.File.Marker("hip")) + w.hipOffset;
            Vector3 adsPos = -fit.eye;
            model.localRotation = Quaternion.Slerp(hipRot, Quaternion.identity, a);
            model.localPosition = Vector3.Lerp(hipPos, adsPos, a);

            // --- action poses (tilt the whole gun) ---
            Vector3 extraPos = Vector3.zero;
            Vector3 extraRot = Vector3.zero;
            float p = actT;
            switch (act)
            {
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
                    nadeUp = 1f;
                    // The arm swings up and forward, lets go, and drops out of view.
                    PlaceGrenade(p < 0.35f ? Vector3.Lerp(GrenadeRest, new Vector3(-0.08f, 0.04f, 0.5f), Window(p, 0f, 0.35f))
                                           : Vector3.Lerp(new Vector3(-0.08f, 0.04f, 0.5f), new Vector3(-0.15f, -0.5f, 0.35f), Window(p, 0.38f, 0.8f)));
                    break;
                }
            }
            if (grenadeAim)
            {
                extraPos += new Vector3(0.03f, -0.05f, 0f);
                extraRot += new Vector3(8f, 0f, -6f);
                nadeUp = Mathf.MoveTowards(nadeUp, 1f, dt * 5f);
                PlaceGrenade(GrenadeRest + new Vector3(0f, Mathf.Sin(Time.time * 3f) * 0.004f, 0f));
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

            // --- the gun's own animation: hands, magazine, bolt, cover, cylinder... ---
            bool clipAct = Reloading || act == Act.Pump || act == Act.Bolt;
            if (!clipAct) rig.Play("idle", 0.12f);
            rig.Sample(clipAct ? actT : 0f, dt);
            if (roundR != null) roundR.enabled = clipAct && rig.Clip.parts.ContainsKey("Round") && roundR.transform.localPosition.y > -2f;

            // --- small moves on top: slide / bolt cycling, trigger, cylinder ---
            slideBack = Mathf.MoveTowards(slideBack, chambered || Ammo > 0 ? 0f : 1f, dt * 14f);
            if (slide != null && !(act == Act.Reload && rig.Clip.parts.ContainsKey(slidePart)))
                slide.localPosition += Vector3.back * slideTravel * slideBack;
            if (trigger != null) trigger.localRotation *= Quaternion.Euler(FireHeld ? 14f : 0f, 0f, 0f);
            cylAngle = Mathf.MoveTowards(cylAngle, cylTarget, dt * 600f);
            if (cylinder != null) cylinder.localRotation *= Quaternion.Euler(0f, 0f, cylAngle);

            // --- the left hand leaves the gun while it holds a grenade ---
            armAway = Mathf.MoveTowards(armAway, grenadeAim || (act == Act.Throw && p < 0.75f) ? 1f : 0f, dt * 6f);
            if (armAway > 0f && leftArm0 >= 0)
            {
                Vector3 off = new Vector3(-0.08f, -0.4f, -0.1f) * Ease(armAway);
                for (int i = leftArm0; i < leftArm1; i++) rig.Bones[i].localPosition += off;
            }
            if (grenadeArm != null && grenadeArm.gameObject.activeSelf && !grenadeAim && act != Act.Throw) grenadeArm.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            if (UIManager.I != null) { UIManager.I.SetScope(false); UIManager.I.SetSightDot(null); }
            ARRig.Zoom = 1f;
            if (laserDot != null) laserDot.SetActive(false);
        }

        /// <summary>The laser puts a red dot where the gun points (hip fire only: aiming uses the sight).</summary>
        void UpdateLaser(float a)
        {
            bool on = fit != null && fit.laserBeam != null && a < 0.6f && act != Act.Swap && GameManager.I != null && GameManager.I.State == GameState.Playing;
            if (!on) { if (laserDot != null && laserDot.activeSelf) laserDot.SetActive(false); return; }
            if (laserDot == null)
            {
                laserDot = Prim.GlowQuad(null, Vector3.zero, 0.02f, new Color(1f, 0.08f, 0.05f), true);
                laserDot.name = "LaserDot";
            }
            var ct = cam.transform;
            float d = 25f;
            var aimDir = AimDir();
            if (Physics.Raycast(ct.position, aimDir, out var hit, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) d = hit.distance;
            laserDot.SetActive(d < 25f);
            laserDot.transform.position = ct.position + aimDir * (d - 0.02f);
            laserDot.transform.localScale = Vector3.one * Mathf.Clamp(0.012f * d, 0.01f, 0.08f) * Random.Range(0.85f, 1.1f);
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
