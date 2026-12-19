using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum SkinPattern { Solid, Camo, Digital, Tiger, Carbon }

    public class GunSkin
    {
        public readonly string id, name;
        public readonly int unlockLevel;
        public readonly Color body, accent, beam;
        public readonly float beamWidth, pitch;
        public SkinPattern pattern = SkinPattern.Solid;
        public Color c2, c3;          // extra pattern colours
        public int price;             // coins to unlock early (0 = only by level)
        public string model, gun;     // a different model for one gun (e.g. the tuned AK-74); null = paint for every gun

        public GunSkin(string id, string name, int unlockLevel, Color body, Color accent, Color beam, float beamWidth, float pitch)
        {
            this.id = id; this.name = name; this.unlockLevel = unlockLevel;
            this.body = body; this.accent = accent; this.beam = beam;
            this.beamWidth = beamWidth; this.pitch = pitch;
            c2 = body * 0.7f; c3 = body * 0.4f;
        }
    }

    /// <summary>XP, levels, gun skins and best scores, saved on the device.</summary>
    public static class Progression
    {
        public const int MaxLevel = 50;

        static Color C(float r, float g, float b) => new Color(r, g, b);

        /// <summary>Skins unlock by reaching their level, or earlier by paying coins. Each gun wears its own skin.</summary>
        public static readonly GunSkin[] Skins =
        {
            new GunSkin("standard", "Standard Issue", 1,  C(0.12f, 0.122f, 0.13f), C(0.3f, 0.8f, 1f), C(0.85f, 0.95f, 1f), 0.018f, 1f),
            new GunSkin("desert",   "Desert Tan",     2,  C(0.6f, 0.5f, 0.36f),   C(0.9f, 0.8f, 0.6f), C(1f, 0.9f, 0.7f), 0.018f, 1f) { price = 20 },
            new GunSkin("woodland", "Woodland Camo",  4,  C(0.3f, 0.34f, 0.2f),   C(0.6f, 0.8f, 0.3f), C(0.8f, 1f, 0.6f), 0.018f, 1f)
                { pattern = SkinPattern.Camo, c2 = C(0.18f, 0.22f, 0.13f), c3 = C(0.36f, 0.28f, 0.18f), price = 30 },
            new GunSkin("neon",     "Neon Pulse",     5,  C(0.2f, 0.2f, 0.28f),   C(1f, 0.2f, 0.8f), C(0.2f, 1f, 1f), 0.02f, 1.1f) { price = 40 },
            new GunSkin("arctic",   "Arctic Camo",    7,  C(0.85f, 0.87f, 0.9f),  C(0.6f, 0.8f, 1f), C(0.85f, 0.95f, 1f), 0.018f, 1f)
                { pattern = SkinPattern.Camo, c2 = C(0.55f, 0.58f, 0.62f), c3 = C(0.3f, 0.32f, 0.36f), price = 45 },
            new GunSkin("digital",  "Urban Digital",  9,  C(0.42f, 0.44f, 0.48f), C(0.3f, 0.6f, 1f), C(0.6f, 0.8f, 1f), 0.018f, 1f)
                { pattern = SkinPattern.Digital, c2 = C(0.25f, 0.27f, 0.3f), c3 = C(0.62f, 0.64f, 0.68f), price = 55 },
            new GunSkin("plasma",   "Plasma Core",    10, C(0.75f, 0.82f, 1f),    C(0.2f, 0.45f, 1f), C(0.35f, 0.55f, 1f), 0.035f, 0.85f) { price = 60 },
            new GunSkin("tiger",    "Tiger Stripe",   12, C(0.85f, 0.45f, 0.1f),  C(1f, 0.6f, 0.2f), C(1f, 0.7f, 0.3f), 0.02f, 1f)
                { pattern = SkinPattern.Tiger, c2 = C(0.06f, 0.05f, 0.05f), c3 = C(0.95f, 0.6f, 0.2f), price = 75 },
            new GunSkin("toxic",    "Toxic",          15, C(0.32f, 0.38f, 0.26f), C(0.5f, 1f, 0.1f), C(0.45f, 1f, 0.15f), 0.026f, 0.95f) { price = 80 },
            new GunSkin("carbon",   "Carbon Fiber",   18, C(0.1f, 0.1f, 0.11f),   C(0.6f, 0.6f, 0.65f), C(0.8f, 0.85f, 1f), 0.02f, 1f)
                { pattern = SkinPattern.Carbon, c2 = C(0.2f, 0.2f, 0.22f), c3 = C(0.05f, 0.05f, 0.06f), price = 100 },
            new GunSkin("gold",     "Gold Elite",     25, C(1f, 0.8f, 0.3f),      C(1f, 0.95f, 0.7f), C(1f, 0.82f, 0.25f), 0.026f, 1.15f) { price = 180 },
            new GunSkin("dragon",   "Cyber Dragon",   40, C(0.62f, 0.12f, 0.08f), C(1f, 0.5f, 0.1f), C(1f, 0.35f, 0.08f), 0.04f, 0.75f) { price = 300 },
            // Model skins: a different build of one gun.
            new GunSkin("ak74_tuned", "AK-74 Tuned", 8, C(0.12f, 0.122f, 0.13f), C(0.3f, 0.8f, 1f), C(0.85f, 0.95f, 1f), 0.018f, 1f) { price = 90, model = "ak74t", gun = "ak74" },
        };

        const string KLevel = "aronex_level", KXP = "aronex_xp", KSkin = "aronex_skin";

        public static int Level => Mathf.Clamp(PlayerPrefs.GetInt(KLevel, 1), 1, MaxLevel);
        public static int XP => PlayerPrefs.GetInt(KXP, 0);
        public static int XPToNext(int level) => Mathf.RoundToInt(100f * Mathf.Pow(1.2f, level - 1));

        /// <summary>Adds XP, levels up as needed, returns any skins unlocked by the new levels.</summary>
        public static List<GunSkin> AddXP(int amount)
        {
            var unlocked = new List<GunSkin>();
            int lvl = Level, xp = XP + Mathf.Max(0, amount);
            while (lvl < MaxLevel && xp >= XPToNext(lvl))
            {
                xp -= XPToNext(lvl);
                lvl++;
                foreach (var s in Skins) if (s.unlockLevel == lvl) unlocked.Add(s);
            }
            if (lvl >= MaxLevel) xp = Mathf.Min(xp, XPToNext(lvl));
            PlayerPrefs.SetInt(KLevel, lvl);
            PlayerPrefs.SetInt(KXP, xp);
            PlayerPrefs.Save();
            return unlocked;
        }

        static HashSet<string> BoughtSkins() => new HashSet<string>(PlayerPrefs.GetString("aronex_skins_bought", "").Split(','));

        public static bool IsUnlocked(GunSkin s) => s.id == "standard" || Level >= s.unlockLevel || BoughtSkins().Contains(s.id);

        /// <summary>Unlocks a skin early for its coin price.</summary>
        public static bool BuySkin(GunSkin s)
        {
            if (IsUnlocked(s) || s.price <= 0 || Economy.Coins < s.price) return false;
            if (!Economy.Spend(s.price)) return false;
            var b = BoughtSkins();
            b.Add(s.id);
            b.Remove("");
            PlayerPrefs.SetString("aronex_skins_bought", string.Join(",", b));
            PlayerPrefs.Save();
            return true;
        }

        public static GunSkin Get(string id)
        {
            foreach (var s in Skins) if (s.id == id) return s;
            return Skins[0];
        }

        /// <summary>The skin a particular gun wears.</summary>
        public static GunSkin EquippedFor(string gunId)
        {
            var s = Get(PlayerPrefs.GetString("aronex_skin_" + gunId, PlayerPrefs.GetString(KSkin, "standard")));
            return IsUnlocked(s) && Fits(s, gunId) ? s : Skins[0];
        }

        /// <summary>Paint skins fit every gun; a model skin only the gun it was made for.</summary>
        public static bool Fits(GunSkin s, string gunId) => s.gun == null || s.gun == gunId;

        /// <summary>The model a gun is built from with this skin.</summary>
        public static string ModelFor(string gunId, GunSkin s) => s != null && s.model != null && Fits(s, gunId) ? s.model : gunId;

        public static void EquipFor(string gunId, GunSkin s)
        {
            if (!IsUnlocked(s) || !Fits(s, gunId)) return;
            PlayerPrefs.SetString("aronex_skin_" + gunId, s.id);
            PlayerPrefs.Save();
        }

        /// <summary>Skin of the currently equipped gun.</summary>
        public static GunSkin Equipped => EquippedFor(Economy.Equipped.id);

        public static void Equip(GunSkin s) => EquipFor(Economy.Equipped.id, s);

        public static int BestWave(GameMode m) => PlayerPrefs.GetInt("aronex_best_" + m, 0);

        public static bool SubmitBestWave(GameMode m, int wave)
        {
            if (wave <= BestWave(m)) return false;
            PlayerPrefs.SetInt("aronex_best_" + m, wave);
            PlayerPrefs.Save();
            return true;
        }
    }
}
