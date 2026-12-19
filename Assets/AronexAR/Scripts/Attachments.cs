using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum AttSlot { Optic, Grip, Muzzle, Laser }

    public class AttDef
    {
        public string id, name, info;
        public AttSlot slot;
        public int price;
        public float zoom = 1f;      // optics: magnification when aiming
        public bool overlay;         // magnified optics: aiming shows the full-screen scope view
    }

    /// <summary>
    /// Optics, grips, suppressor and laser. Each is bought once and can then be fitted to any gun that takes it
    /// (pistols: iron sights or a red dot; SCAR up to 6x; sniper up to 8x; shotgun iron sights only...).
    /// Models: Resources/Rigs/att_&lt;id&gt;.bytes (Tools/blender/vm/attach.py). Guns mark where they go.
    /// </summary>
    public static class Attachments
    {
        public static readonly AttDef[] All =
        {
            new AttDef { id = "iron", name = "Iron sights", slot = AttSlot.Optic, zoom = 1.1f, info = "The gun's own sights" },
            new AttDef { id = "rd",   name = "Red dot",     slot = AttSlot.Optic, zoom = 1.25f, price = 60,  info = "1x, a bright dot, quick to aim" },
            new AttDef { id = "holo", name = "Holo sight",  slot = AttSlot.Optic, zoom = 1.35f, price = 80,  info = "1x, wide window, easy on the move" },
            new AttDef { id = "sc2",  name = "2x scope",    slot = AttSlot.Optic, zoom = 2f, overlay = true, price = 110, info = "2x zoom, steadier aim" },
            new AttDef { id = "sc4",  name = "4x scope",    slot = AttSlot.Optic, zoom = 4f, overlay = true, price = 160, info = "4x zoom, steadier aim" },
            new AttDef { id = "sc6",  name = "6x scope",    slot = AttSlot.Optic, zoom = 6f, overlay = true, price = 240, info = "6x zoom, long range" },
            new AttDef { id = "sc8",  name = "8x scope",    slot = AttSlot.Optic, zoom = 8f, overlay = true, price = 320, info = "8x zoom, sniper range" },
            new AttDef { id = "vg",   name = "Vertical grip", slot = AttSlot.Grip, price = 70, info = "-25% recoil, tighter aimed fire" },
            new AttDef { id = "ag",   name = "Angled grip",   slot = AttSlot.Grip, price = 70, info = "-20% hip-fire spread, faster aiming" },
            new AttDef { id = "sup",  name = "Suppressor",    slot = AttSlot.Muzzle, price = 90, info = "Quiet shots, no muzzle flash" },
            new AttDef { id = "las",  name = "Laser",         slot = AttSlot.Laser, price = 50, info = "-30% hip-fire spread, red aim dot" },
        };

        public static readonly AttSlot[] Slots = { AttSlot.Optic, AttSlot.Grip, AttSlot.Muzzle, AttSlot.Laser };

        public static string SlotName(AttSlot s) => s == AttSlot.Optic ? "Optic" : s == AttSlot.Grip ? "Grip" : s == AttSlot.Muzzle ? "Muzzle" : "Laser";

        public static AttDef Get(string id)
        {
            foreach (var a in All) if (a.id == id) return a;
            return null;
        }

        static readonly string[] Handguns = { "n9", "de", "kr", "ch", "tent", "leo", "sea", "apo" };
        public static bool Handgun(WeaponDef w) => System.Array.IndexOf(Handguns, w.id) >= 0;

        /// <summary>What a gun can take in a slot, best last. Optic lists start with the gun's free sight.</summary>
        public static string[] Options(WeaponDef w, AttSlot s)
        {
            switch (s)
            {
                case AttSlot.Optic:
                    switch (w.id)
                    {
                        case "vx9": case "sty": case "asmg": return new[] { "iron", "rd", "holo", "sc2" };
                        case "ak74": case "blast": case "aby": case "rep": return new[] { "iron", "rd", "holo", "sc2", "sc4" };
                        case "sfr": return new[] { "iron", "rd", "holo", "sc4", "sc6", "sc8" };
                        case "m12": return new[] { "iron", "rd", "holo" };
                        case "hpmg": case "flame": case "rpg": return new[] { "iron" };
                        case "ar7": case "m4": return new[] { "iron", "rd", "holo", "sc2", "sc4" };
                        case "scar": case "m248": return new[] { "iron", "rd", "holo", "sc2", "sc4", "sc6" };
                        case "ls": return new[] { "sc4", "sc6", "sc8" };
                        case "b12": return new[] { "iron" };
                        default: return new[] { "iron", "rd" };   // pistols and revolvers
                    }
                case AttSlot.Grip:
                    return w.id == "m4" || w.id == "scar" || w.id == "ar7" || w.id == "m248" || w.id == "ak74" || w.id == "sfr" || w.id == "blast" || w.id == "aby" ? new[] { "vg", "ag" } : new string[0];
                case AttSlot.Muzzle:
                    return w.id == "n9" || w.id == "de" || w.id == "ar7" || w.id == "m4" || w.id == "scar" || w.id == "ls" || w.id == "ak74" || w.id == "blast" ? new[] { "sup" } : new string[0];
                default:
                    return w.id == "ls" || w.id == "flame" || w.id == "rpg" ? new string[0] : new[] { "las" };
            }
        }

        public static bool Fits(WeaponDef w, AttDef a) => a != null && System.Array.IndexOf(Options(w, a.slot), a.id) >= 0;

        /// <summary>The optic a gun comes with (free).</summary>
        public static AttDef DefaultOptic(WeaponDef w) => Get(Options(w, AttSlot.Optic)[0]);

        // ---------------- owning and fitting (saved on the device) ----------------

        static HashSet<string> OwnedSet() => new HashSet<string>(PlayerPrefs.GetString("aronex_att_owned", "").Split(','));

        public static bool Owns(AttDef a) => a.price <= 0 || OwnedSet().Contains(a.id);

        public static bool Owns(WeaponDef w, AttDef a) => Owns(a) || (a.slot == AttSlot.Optic && a == DefaultOptic(w));

        public static bool Buy(AttDef a)
        {
            if (Owns(a) || !Economy.Spend(a.price)) return false;
            var s = OwnedSet(); s.Add(a.id); s.Remove("");
            PlayerPrefs.SetString("aronex_att_owned", string.Join(",", s));
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>What is fitted in a slot of a gun (null = nothing; optics fall back to the gun's own sight).</summary>
        public static AttDef Fitted(WeaponDef w, AttSlot s)
        {
            var a = Get(PlayerPrefs.GetString("aronex_att_" + w.id + "_" + s, ""));
            if (a == null || !Fits(w, a) || !Owns(w, a)) a = null;
            return a == null && s == AttSlot.Optic ? DefaultOptic(w) : a;
        }

        public static void Fit(WeaponDef w, AttDef a)
        {
            if (a == null || !Fits(w, a) || !Owns(w, a)) return;
            PlayerPrefs.SetString("aronex_att_" + w.id + "_" + a.slot, a.id);
            PlayerPrefs.Save();
        }

        public static void Remove(WeaponDef w, AttSlot s)
        {
            PlayerPrefs.DeleteKey("aronex_att_" + w.id + "_" + s);
            PlayerPrefs.Save();
        }

        /// <summary>Everything fitted to a gun, optionally with one attachment swapped in (armory preview).</summary>
        public class Loadout
        {
            public AttDef optic, grip, muzzle, laser;
            public string Key => (optic?.id ?? "-") + (grip?.id ?? "-") + (muzzle?.id ?? "-") + (laser?.id ?? "-");
            public AttDef this[AttSlot s] => s == AttSlot.Optic ? optic : s == AttSlot.Grip ? grip : s == AttSlot.Muzzle ? muzzle : laser;
        }

        public static Loadout Of(WeaponDef w, AttDef tryOn = null, AttSlot? clear = null)
        {
            var l = new Loadout { optic = Fitted(w, AttSlot.Optic), grip = Fitted(w, AttSlot.Grip), muzzle = Fitted(w, AttSlot.Muzzle), laser = Fitted(w, AttSlot.Laser) };
            if (clear.HasValue)
            {
                if (clear == AttSlot.Optic) l.optic = DefaultOptic(w);
                if (clear == AttSlot.Grip) l.grip = null;
                if (clear == AttSlot.Muzzle) l.muzzle = null;
                if (clear == AttSlot.Laser) l.laser = null;
            }
            if (tryOn != null && Fits(w, tryOn))
            {
                if (tryOn.slot == AttSlot.Optic) l.optic = tryOn;
                if (tryOn.slot == AttSlot.Grip) l.grip = tryOn;
                if (tryOn.slot == AttSlot.Muzzle) l.muzzle = tryOn;
                if (tryOn.slot == AttSlot.Laser) l.laser = tryOn;
            }
            return l;
        }

        /// <summary>Stat changes from what is fitted (applied after upgrades).</summary>
        public static void Apply(WeaponDef u, Loadout l)
        {
            if (l.grip?.id == "vg") { u.kick *= 0.75f; u.spreadAds *= 0.85f; }
            if (l.grip?.id == "ag") { u.spreadHip *= 0.8f; u.kick *= 0.9f; }
            if (l.laser != null) u.spreadHip *= 0.7f;
            if (l.optic != null && l.optic.overlay) u.spreadAds *= 0.7f;
        }

        // ---------------- models ----------------

        /// <summary>What fitting attachments to a gun model gives back to the weapon code.</summary>
        public class Fitting
        {
            public AttDef optic;
            public Vector3 eye;               // aiming eye point, gun space
            public float muzzleShift;         // the suppressor moves the muzzle forward
            public Transform laserBeam;       // where the laser comes out
            public readonly List<Renderer> renderers = new List<Renderer>();
        }

        /// <summary>
        /// Puts a loadout's models on a gun. Optics ride on the part the rail belongs to (a pistol's slide, the M248's
        /// cover) so they move with it; the gun's own fold-up iron sights hide under an optic.
        /// </summary>
        public static Fitting FitModels(RigModel gun, WeaponDef w, Loadout l)
        {
            var f = new Fitting { optic = l.optic, eye = gun.File.Marker("ads") };
            var file = gun.File;
            if (l.optic != null && l.optic.id != "iron")
            {
                string partName = null; Vector3 rail = Vector3.zero;
                foreach (var kv in file.markers)
                    if (kv.Key.StartsWith("rail@")) { partName = kv.Key.Substring(5); rail = kv.Value; }
                if (partName != null)
                {
                    string model = l.optic.id == "rd" && Handgun(w) ? "rdp" : l.optic.id;
                    var m = Add(gun, partName, "att_" + model, rail, Quaternion.identity, Vector3.one, f);
                    if (m != null)
                    {
                        Vector3 axis = m.File.Marker("axis"), back = m.File.Marker("back");
                        float relief = l.optic.overlay ? 0.1f : 0.12f;
                        f.eye = new Vector3(rail.x + axis.x, rail.y + axis.y, Mathf.Min(f.eye.z, rail.z + back.z - relief));
                        var irons = gun.Part("Irons");
                        if (irons != null) irons.gameObject.SetActive(false);
                    }
                }
            }
            Vector3 sup = file.Marker("sup"), under = file.Marker("under");
            if (l.grip != null && file.markers.ContainsKey("under"))
            {
                // Vertical grip just ahead of the support hand; the angled grip under it (as it comes on the SCAR).
                float z = sup.z + (l.grip.id == "vg" ? 0.055f : -0.038f);
                Add(gun, "Body", "att_" + l.grip.id, new Vector3(under.x, under.y, z), Quaternion.identity, Vector3.one, f);
            }
            if (l.muzzle != null)
            {
                bool small = Handgun(w);
                var s = small ? new Vector3(0.75f, 0.75f, 0.85f) : Vector3.one;
                var m = Add(gun, "Body", "att_" + l.muzzle.id, file.Marker("muzzle"), Quaternion.identity, s, f);
                if (m != null) f.muzzleShift = m.File.Marker("len").z * s.z;
            }
            if (l.laser != null && file.markers.ContainsKey("laser"))
            {
                var rot = Quaternion.FromToRotation(Vector3.down, file.Marker("laserdir"));
                var m = Add(gun, "Body", "att_las", file.Marker("laser"), rot, Vector3.one, f);
                if (m != null)
                {
                    f.laserBeam = new GameObject("LaserBeam").transform;
                    f.laserBeam.SetParent(m.transform, false);
                    f.laserBeam.localPosition = m.File.Marker("beam");
                }
            }
            return f;
        }

        static RigModel Add(RigModel gun, string partName, string id, Vector3 at, Quaternion rot, Vector3 scale, Fitting f)
        {
            var part = gun.Part(partName);
            if (part == null) part = gun.Part("Body");
            if (part == null) return null;
            var m = RigModel.Create(id, part, id);
            if (m == null) return null;
            gun.Base.TryGetValue(part.name, out var pivot);
            m.transform.localPosition = at - pivot;    // marker is in gun space, the part sits at its pivot
            m.transform.localRotation = rot;
            m.transform.localScale = scale;
            f.renderers.AddRange(m.Renderers);
            return m;
        }
    }
}
