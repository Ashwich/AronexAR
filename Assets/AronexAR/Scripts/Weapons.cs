using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    public enum FireMode { Semi, Auto, Pump, Bolt }

    /// <summary>Guns that do not fire bullets: a short cone of fire, or a rocket that bursts.</summary>
    public enum Special { None, Flame, Rocket }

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
        public Special special;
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
            new WeaponDef { id = "n9",  name = "N9 Tactical",   kind = "PISTOL",   sound = "gun_n9",      ammo = AmmoType.Pistol, price = 0,   damage = 28f, interval = 0.15f, mode = FireMode.Semi, mag = 15, reload = 1.25f,
                            spreadHip = 1.3f, spreadAds = 0.3f, kick = 2.8f, hipYaw = -5f, startMags = 4f, maxMags = 8f },
            new WeaponDef { id = "vx9", name = "VX-9 Vector",   kind = "SMG",      sound = "gun_smg",     ammo = AmmoType.Pistol, price = 40,  damage = 16f, interval = 0.075f, mode = FireMode.Auto, mag = 32, reload = 1.7f,
                            spreadHip = 2.8f, spreadAds = 1.1f, kick = 1.5f },
            new WeaponDef { id = "ar7", name = "AR-7 Ranger",   kind = "RIFLE",    sound = "gun_rifle",   ammo = AmmoType.Rifle,  price = 90,  damage = 26f, interval = 0.11f, mode = FireMode.Auto, mag = 25, reload = 2.2f,
                            spreadHip = 2.2f, spreadAds = 0.45f, kick = 2.1f },
            new WeaponDef { id = "m4",  name = "M4 Carbine",    kind = "RIFLE",    sound = "gun_m4",      ammo = AmmoType.Rifle,  price = 200, damage = 28f, interval = 0.085f, mode = FireMode.Auto, mag = 30, reload = 2.2f,
                            spreadHip = 2.1f, spreadAds = 0.4f, kick = 1.9f },
            new WeaponDef { id = "scar", name = "SCAR Heavy",   kind = "BATTLE RIFLE", sound = "gun_heavy", ammo = AmmoType.Heavy, price = 320, damage = 46f, interval = 0.135f, mode = FireMode.Auto, mag = 20, reload = 2.4f,
                            spreadHip = 2.5f, spreadAds = 0.3f, kick = 3.4f, range = 80f, sway = 1.2f },
            new WeaponDef { id = "m248", name = "M248 Storm",   kind = "MACHINE GUN", sound = "gun_lmg",  ammo = AmmoType.Belt,   price = 450, damage = 30f, interval = 0.075f, mode = FireMode.Auto, mag = 100, reload = 5.2f,
                            spreadHip = 3.6f, spreadAds = 0.8f, kick = 2.3f, range = 80f, sway = 1.8f, startMags = 1f, maxMags = 3f },
            new WeaponDef { id = "b12", name = "Breaker-12",    kind = "SHOTGUN",  sound = "gun_shotgun", ammo = AmmoType.Shell,  price = 150, damage = 16f, pellets = 8, interval = 0.85f, mode = FireMode.Pump, mag = 6,
                            reload = 0.55f, shellReload = true, spreadHip = 6.5f, spreadAds = 4.5f, kick = 8f, range = 25f },
            new WeaponDef { id = "ls",  name = "Longshot .308", kind = "SNIPER",   sound = "gun_sniper",  ammo = AmmoType.Heavy,  price = 250, damage = 150f, interval = 1.25f, mode = FireMode.Bolt, mag = 5, reload = 2.3f,
                            spreadHip = 5f, spreadAds = 0.02f, kick = 9f, range = 120f, sway = 1.2f },
            new WeaponDef { id = "de",  name = "Eagle .50",     kind = "HAND CANNON", sound = "gun_magnum", ammo = AmmoType.Pistol, price = 220, damage = 78f, interval = 0.3f, mode = FireMode.Semi, mag = 7, reload = 1.75f,
                            spreadHip = 1.8f, spreadAds = 0.28f, kick = 8f, hipYaw = -5f, sway = 1.1f },
            // Revolvers: big damage, six rounds.
            new WeaponDef { id = "kr",  name = "Kraken .44",    kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 120, damage = 60f, interval = 0.42f, mode = FireMode.Semi, mag = 6, reload = 2.5f,
                            spreadHip = 1.6f, spreadAds = 0.3f, kick = 6f, hipYaw = -5f },
            new WeaponDef { id = "ch",  name = "Chrono .45",    kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 180, damage = 72f, interval = 0.38f, mode = FireMode.Semi, mag = 6, reload = 2.1f,
                            spreadHip = 1.5f, spreadAds = 0.25f, kick = 6.5f, hipYaw = -5f },
            // Dec 2026 pack.
            new WeaponDef { id = "tent", name = "Hive Pistol",   kind = "PISTOL",   sound = "gun_n9",      ammo = AmmoType.Pistol, price = 60,  damage = 24f, interval = 0.14f, mode = FireMode.Semi, mag = 12, reload = 1.5f,
                            spreadHip = 1.4f, spreadAds = 0.3f, kick = 3f, hipYaw = -5f, startMags = 4f, maxMags = 8f },
            new WeaponDef { id = "sty", name = "Striker SMG",    kind = "SMG",      sound = "gun_smg",     ammo = AmmoType.Pistol, price = 110, damage = 18f, interval = 0.065f, mode = FireMode.Auto, mag = 30, reload = 1.7f,
                            spreadHip = 2.6f, spreadAds = 1f, kick = 1.4f },
            new WeaponDef { id = "leo", name = "Leonel .357",    kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 140, damage = 58f, interval = 0.38f, mode = FireMode.Semi, mag = 6, reload = 2.5f,
                            spreadHip = 1.5f, spreadAds = 0.28f, kick = 6f, hipYaw = -5f },
            new WeaponDef { id = "asmg", name = "Xeno SMG",      kind = "SMG",      sound = "gun_smg",     ammo = AmmoType.Pistol, price = 160, damage = 17f, interval = 0.07f, mode = FireMode.Auto, mag = 36, reload = 1.7f,
                            spreadHip = 2.7f, spreadAds = 1f, kick = 1.5f },
            new WeaponDef { id = "ak74", name = "AK-74",         kind = "RIFLE",    sound = "gun_rifle",   ammo = AmmoType.Rifle,  price = 180, damage = 30f, interval = 0.1f, mode = FireMode.Auto, mag = 30, reload = 2.2f,
                            spreadHip = 2.3f, spreadAds = 0.45f, kick = 2.4f },
            new WeaponDef { id = "apo", name = "Wasteland .45",  kind = "REVOLVER", sound = "gun_magnum",  ammo = AmmoType.Pistol, price = 200, damage = 66f, interval = 0.36f, mode = FireMode.Semi, mag = 6, reload = 2.1f,
                            spreadHip = 1.5f, spreadAds = 0.25f, kick = 6.5f, hipYaw = -5f },
            new WeaponDef { id = "m12", name = "Trench-12",      kind = "SHOTGUN",  sound = "gun_shotgun", ammo = AmmoType.Shell,  price = 200, damage = 17f, pellets = 8, interval = 0.9f, mode = FireMode.Pump, mag = 6,
                            reload = 0.55f, shellReload = true, spreadHip = 6.2f, spreadAds = 4.2f, kick = 8.5f, range = 25f },
            new WeaponDef { id = "blast", name = "Pulse Carbine", kind = "RIFLE",   sound = "gun_m4",      ammo = AmmoType.Rifle,  price = 240, damage = 27f, interval = 0.09f, mode = FireMode.Auto, mag = 32, reload = 2.2f,
                            spreadHip = 2.1f, spreadAds = 0.4f, kick = 1.9f },
            new WeaponDef { id = "sea", name = "Tidecaller",     kind = "HAND CANNON", sound = "gun_magnum", ammo = AmmoType.Pistol, price = 260, damage = 70f, interval = 0.4f, mode = FireMode.Semi, mag = 5, reload = 2.5f,
                            spreadHip = 1.7f, spreadAds = 0.3f, kick = 7f, hipYaw = -5f },
            new WeaponDef { id = "aby", name = "Abyssal Carbine", kind = "RIFLE",   sound = "gun_heavy",   ammo = AmmoType.Rifle,  price = 300, damage = 32f, interval = 0.1f, mode = FireMode.Auto, mag = 28, reload = 2.2f,
                            spreadHip = 2.3f, spreadAds = 0.4f, kick = 2.6f },
            new WeaponDef { id = "rep", name = "Enforcer",       kind = "SHOTGUN",  sound = "gun_shotgun", ammo = AmmoType.Shell,  price = 380, damage = 14f, pellets = 7, interval = 0.45f, mode = FireMode.Semi, mag = 8, reload = 2.2f,
                            spreadHip = 5.5f, spreadAds = 3.6f, kick = 7f, range = 30f, sway = 1.3f },
            new WeaponDef { id = "flame", name = "Inferno M2",   kind = "FLAMETHROWER", sound = "flame",   ammo = AmmoType.Belt,   price = 400, damage = 9f, pellets = 4, interval = 0.06f, mode = FireMode.Auto, mag = 80, reload = 2.2f,
                            spreadHip = 6f, spreadAds = 5f, kick = 0.3f, range = 8f, sway = 1.4f, startMags = 2f, maxMags = 4f, special = Special.Flame },
            new WeaponDef { id = "sfr", name = "Helix Marksman", kind = "MARKSMAN", sound = "gun_sniper",  ammo = AmmoType.Heavy,  price = 420, damage = 85f, interval = 0.45f, mode = FireMode.Semi, mag = 10, reload = 2.2f,
                            spreadHip = 4f, spreadAds = 0.05f, kick = 6f, range = 110f, sway = 1.2f },
            new WeaponDef { id = "hpmg", name = "Pulse MG",      kind = "MACHINE GUN", sound = "gun_lmg",  ammo = AmmoType.Belt,   price = 520, damage = 26f, interval = 0.06f, mode = FireMode.Auto, mag = 120, reload = 2.2f,
                            spreadHip = 4f, spreadAds = 1.2f, kick = 2f, range = 70f, sway = 2f, startMags = 1f, maxMags = 3f },
            new WeaponDef { id = "rpg", name = "RPG-7",          kind = "LAUNCHER", sound = "gun_shotgun", ammo = AmmoType.Heavy,  price = 600, damage = 220f, interval = 1f, mode = FireMode.Semi, mag = 1, reload = 2.2f,
                            spreadHip = 2f, spreadAds = 0.3f, kick = 10f, range = 80f, sway = 1.6f, startMags = 4f, maxMags = 8f, special = Special.Rocket },
        };

        /// <summary>The free pistol everyone has, carried as the second gun.</summary>
        public const string Sidearm = "n9";

        // ---- Multiplayer damage: set by how many body hits a gun needs, not by its zombie damage.
        public const float HeadMult = 2f, LegMult = 0.7f;

        /// <summary>Per-bullet damage is set against this much health; players have NetGame.MaxHp (1000), so a kill
        /// takes twice the hits listed below.</summary>
        public const float DamageBase = 500f;

        /// <summary>Body hits (full shotgun blasts, rockets) to take down a player with DamageBase health.</summary>
        public static float ShotsToKill(WeaponDef w)
        {
            if (w.special == Special.Rocket) return 2f;
            if (w.special == Special.Flame) return 45f;
            if (w.mode == FireMode.Bolt) return 3f;
            if (w.kind == "SHOTGUN") return 6f;
            if (w.kind == "MARKSMAN") return 6f;
            if (w.kind == "REVOLVER" || w.kind == "HAND CANNON") return 10f;
            if (w.kind == "SMG") return 26f;
            if (w.kind == "MACHINE GUN") return 24f;
            if (w.kind == "BATTLE RIFLE") return 20f;
            return 22f;    // rifles and pistols
        }

        /// <summary>One bullet (or pellet) on the body, in multiplayer. Damage upgrades still count.</summary>
        public static float MpDamage(WeaponDef w)
        {
            var b = Get(w.id);
            float up = b != null && b.damage > 0f ? w.damage / b.damage : 1f;
            return DamageBase / ShotsToKill(w) / Mathf.Max(1, w.pellets) * up;
        }

        public static float MpDps(WeaponDef w) => MpDamage(w) * w.pellets / w.interval;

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
            var set = new HashSet<string>(PlayerPrefs.GetString(KOwned, Weapons.Sidearm).Split(','));
            set.Add(Weapons.Sidearm);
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
                var w = Weapons.Get(PlayerPrefs.GetString(KGun, Weapons.Sidearm));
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
            s == UpgradeStat.Damage ? "Damage" : s == UpgradeStat.Mag ? "Extended mag" : s == UpgradeStat.Reload ? "Fast reload" : "Stability";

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
