using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum FireMode { Semi, Auto, Pump, Bolt }

    /// <summary>Guns only take their own kind of ammo; crates and drops carry one kind each.</summary>
    public enum AmmoType { Pistol, Rifle, Heavy, Belt, Shell }

    public static class AmmoInfo
    {
        public static string Name(AmmoType t) =>
            t == AmmoType.Pistol ? "PISTOL" : t == AmmoType.Rifle ? "RIFLE" : t == AmmoType.Heavy ? "HEAVY" : t == AmmoType.Belt ? "BELT" : "SHELL";

        public static Color Colour(AmmoType t) =>
            t == AmmoType.Pistol ? new Color(0.95f, 0.75f, 0.1f) : t == AmmoType.Rifle ? new Color(0.25f, 0.85f, 0.35f)
            : t == AmmoType.Heavy ? new Color(1f, 0.45f, 0.1f) : t == AmmoType.Belt ? new Color(0.3f, 0.65f, 1f) : new Color(0.95f, 0.15f, 0.12f);
    }

    /// <summary>Stats for one gun. Models live in Resources/Rigs/&lt;id&gt;.bytes (made by Tools/blender/vm).</summary>
    public class WeaponDef
    {
        public string id, name, kind, sound;
        public int price, mag, pellets = 1;
        public float damage, interval, reload, spreadHip, spreadAds, kick, range = 60f, hipYaw = -9f, adsZoom = 1f, startMags = 3f, maxMags = 6f, sway = 1f;
        public AmmoType ammo;
        public FireMode mode;
        public bool shellReload;
        public Vector3 hipOffset;   // extra camera-space nudge for the hip pose

        public float Dps => damage * pellets / interval;
        public WeaponDef Clone() => (WeaponDef)MemberwiseClone();
    }

    public enum UpgradeStat { Damage, Mag, Reload, Stability }

    public static class Weapons
    {
        public static readonly WeaponDef[] All =
        {
            // reload = length of the gun's own reload animation.
            new WeaponDef { id = "p9",  name = "P9 VIPER",      kind = "PISTOL",   sound = "gun_pistol",  ammo = AmmoType.Pistol, price = 0,   damage = 30f, interval = 0.2f,  mode = FireMode.Semi, mag = 12, reload = 1.5f,
                            spreadHip = 1.4f, spreadAds = 0.35f, kick = 3.5f, hipYaw = -5f, startMags = 4f, maxMags = 8f },
            new WeaponDef { id = "n9",  name = "N9 TACTICAL",   kind = "PISTOL",   sound = "gun_n9",      ammo = AmmoType.Pistol, price = 60,  damage = 28f, interval = 0.15f, mode = FireMode.Semi, mag = 15, reload = 1.25f,
                            spreadHip = 1.3f, spreadAds = 0.3f, kick = 2.8f, hipYaw = -5f },
            new WeaponDef { id = "vx9", name = "VX-9 VECTOR",   kind = "SMG",      sound = "gun_smg",     ammo = AmmoType.Pistol, price = 40,  damage = 16f, interval = 0.075f, mode = FireMode.Auto, mag = 32, reload = 1.7f,
                            spreadHip = 2.8f, spreadAds = 1.1f, kick = 1.5f },
            new WeaponDef { id = "ar7", name = "AR-7 RANGER",   kind = "RIFLE",    sound = "gun_rifle",   ammo = AmmoType.Rifle,  price = 90,  damage = 26f, interval = 0.11f, mode = FireMode.Auto, mag = 25, reload = 2.2f,
                            spreadHip = 2.2f, spreadAds = 0.45f, kick = 2.1f },
            new WeaponDef { id = "m4",  name = "M4 CARBINE",    kind = "RIFLE",    sound = "gun_m4",      ammo = AmmoType.Rifle,  price = 200, damage = 28f, interval = 0.085f, mode = FireMode.Auto, mag = 30, reload = 2.2f,
                            spreadHip = 2.1f, spreadAds = 0.4f, kick = 1.9f },
            new WeaponDef { id = "scar", name = "SCAR HEAVY",   kind = "BATTLE RIFLE", sound = "gun_heavy", ammo = AmmoType.Heavy, price = 320, damage = 46f, interval = 0.135f, mode = FireMode.Auto, mag = 20, reload = 2.4f,
                            spreadHip = 2.5f, spreadAds = 0.3f, kick = 3.4f, range = 80f, sway = 1.2f },
            new WeaponDef { id = "m248", name = "M248 STORM",   kind = "MACHINE GUN", sound = "gun_lmg",  ammo = AmmoType.Belt,   price = 450, damage = 30f, interval = 0.075f, mode = FireMode.Auto, mag = 100, reload = 5.2f,
                            spreadHip = 3.6f, spreadAds = 0.8f, kick = 2.3f, range = 80f, sway = 1.8f, startMags = 1f, maxMags = 3f },
            new WeaponDef { id = "b12", name = "BREAKER-12",    kind = "SHOTGUN",  sound = "gun_shotgun", ammo = AmmoType.Shell,  price = 150, damage = 16f, pellets = 8, interval = 0.85f, mode = FireMode.Pump, mag = 6,
                            reload = 0.55f, shellReload = true, spreadHip = 6.5f, spreadAds = 4.5f, kick = 8f, range = 25f },
            new WeaponDef { id = "ls",  name = "LONGSHOT .308", kind = "SNIPER",   sound = "gun_sniper",  ammo = AmmoType.Heavy,  price = 250, damage = 150f, interval = 1.25f, mode = FireMode.Bolt, mag = 5, reload = 2.3f,
                            spreadHip = 5f, spreadAds = 0.02f, kick = 9f, range = 120f, sway = 1.2f },
            new WeaponDef { id = "de",  name = "EAGLE .50",     kind = "HAND CANNON", sound = "gun_magnum", ammo = AmmoType.Pistol, price = 220, damage = 78f, interval = 0.3f, mode = FireMode.Semi, mag = 7, reload = 1.75f,
                            spreadHip = 1.8f, spreadAds = 0.28f, kick = 8f, hipYaw = -5f, sway = 1.1f },
            // Revolvers: big damage, six rounds.
            new WeaponDef { id = "kr",  name = "KRAKEN .44",    kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 120, damage = 60f, interval = 0.42f, mode = FireMode.Semi, mag = 6, reload = 2.5f,
                            spreadHip = 1.6f, spreadAds = 0.3f, kick = 6f, hipYaw = -5f },
            new WeaponDef { id = "ch",  name = "CHRONO .45",    kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 180, damage = 72f, interval = 0.38f, mode = FireMode.Semi, mag = 6, reload = 2.1f,
                            spreadHip = 1.5f, spreadAds = 0.25f, kick = 6.5f, hipYaw = -5f },
        };

        public static WeaponDef Get(string id)
        {
            foreach (var w in All) if (w.id == id) return w;
            return All[0];
        }

        public static int IndexOf(WeaponDef w) => System.Array.IndexOf(All, w);
    }

    /// <summary>Coins, owned guns and the equipped gun, saved on the device.</summary>
    public static class Economy
    {
        const string KCoins = "aronex_coins", KOwned = "aronex_owned", KGun = "aronex_gun", KGrand = "aronex_coins_total";

        public static int Coins => PlayerPrefs.GetInt(KCoins, 0);
        public static int LifetimeCoins => PlayerPrefs.GetInt(KGrand, 0);

        public static void AddCoins(int n)
        {
            if (n <= 0) return;
            PlayerPrefs.SetInt(KCoins, Coins + n);
            PlayerPrefs.SetInt(KGrand, LifetimeCoins + n);
            PlayerPrefs.Save();
        }

        /// <summary>Coins from the shop (not counted as earned).</summary>
        public static void GrantCoins(int n)
        {
            if (n <= 0) return;
            PlayerPrefs.SetInt(KCoins, Coins + n);
            PlayerPrefs.Save();
        }

        public static bool Spend(int n)
        {
            if (n <= 0 || Coins < n) return false;
            PlayerPrefs.SetInt(KCoins, Coins - n);
            PlayerPrefs.Save();
            return true;
        }

        static HashSet<string> OwnedSet()
        {
            var set = new HashSet<string>(PlayerPrefs.GetString(KOwned, "p9").Split(','));
            set.Add("p9");
            return set;
        }

        public static bool Owns(WeaponDef w) => w.price <= 0 || OwnedSet().Contains(w.id);

        public static bool Buy(WeaponDef w)
        {
            if (Owns(w) || Coins < w.price) return false;
            PlayerPrefs.SetInt(KCoins, Coins - w.price);
            var set = OwnedSet();
            set.Add(w.id);
            PlayerPrefs.SetString(KOwned, string.Join(",", set));
            PlayerPrefs.Save();
            return true;
        }

        public static WeaponDef Equipped
        {
            get
            {
                var w = Weapons.Get(PlayerPrefs.GetString(KGun, "p9"));
                return Owns(w) ? w : Weapons.All[0];
            }
        }

        public static void Equip(WeaponDef w)
        {
            if (!Owns(w)) return;
            PlayerPrefs.SetString(KGun, w.id);
            PlayerPrefs.Save();
        }

        // ---------------- upgrades ----------------
        public const int MaxUpgrade = 3;
        public static readonly UpgradeStat[] Stats = { UpgradeStat.Damage, UpgradeStat.Mag, UpgradeStat.Reload, UpgradeStat.Stability };

        public static string StatName(UpgradeStat s) =>
            s == UpgradeStat.Damage ? "DAMAGE" : s == UpgradeStat.Mag ? "EXTENDED MAG" : s == UpgradeStat.Reload ? "FAST RELOAD" : "STABILITY";

        public static string StatInfo(UpgradeStat s) =>
            s == UpgradeStat.Damage ? "+10% damage per level" : s == UpgradeStat.Mag ? "+15% magazine size per level"
            : s == UpgradeStat.Reload ? "-10% reload time per level" : "-12% recoil and spread per level";

        static int[] Levels(WeaponDef w)
        {
            var parts = PlayerPrefs.GetString("aronex_upg_" + w.id, "0,0,0,0").Split(',');
            var l = new int[4];
            for (int i = 0; i < 4 && i < parts.Length; i++) int.TryParse(parts[i], out l[i]);
            return l;
        }

        public static int UpgradeLevel(WeaponDef w, UpgradeStat s) => Mathf.Clamp(Levels(w)[(int)s], 0, MaxUpgrade);

        /// <summary>Coins for the next level of an upgrade (pricier guns cost more to upgrade).</summary>
        public static int UpgradeCost(WeaponDef w, UpgradeStat s)
        {
            int b = Mathf.Max(12, Mathf.RoundToInt(w.price * 0.3f));
            return b * (UpgradeLevel(w, s) + 1);
        }

        public static bool BuyUpgrade(WeaponDef w, UpgradeStat s)
        {
            if (!Owns(w) || UpgradeLevel(w, s) >= MaxUpgrade) return false;
            int cost = UpgradeCost(w, s);
            if (Coins < cost) return false;
            PlayerPrefs.SetInt(KCoins, Coins - cost);
            var l = Levels(w);
            l[(int)s]++;
            PlayerPrefs.SetString("aronex_upg_" + w.id, string.Join(",", l));
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>A copy of the gun with the player's upgrades applied.</summary>
        public static WeaponDef Upgraded(WeaponDef w)
        {
            var b = Weapons.Get(w.id);
            var u = b.Clone();
            var l = Levels(b);
            u.damage = b.damage * (1f + 0.10f * l[0]);
            u.mag = b.mag + Mathf.CeilToInt(b.mag * 0.15f * l[1]);
            u.reload = b.reload * (1f - 0.10f * l[2]);
            float st = 1f - 0.12f * l[3];
            u.spreadHip = b.spreadHip * st;
            u.spreadAds = b.spreadAds * st;
            u.kick = b.kick * st;
            Attachments.Apply(u, Attachments.Of(b));
            return u;
        }

        /// <summary>Chance-based drop so coins stay rare.</summary>
        public static int RollDrop(float chance, int max = 1)
        {
            if (Random.value > chance) return 0;
            return Random.Range(1, max + 1);
        }
    }
}
