using System.Collections.Generic;
using UnityEngine;

namespace Aronex
{
    /// <summary>Base for AR enemies: health, hit flash, damage numbers, kill reporting.</summary>
    public abstract class Enemy : MonoBehaviour, IDamageable
    {
        public float MaxHP = 100f;
        public float HP { get; protected set; }
        public int Points = 100;
        public int XP = 5;
        public bool Dead { get; protected set; }
        public float CoinChance = 0.12f;
        public int CoinMax = 1;
        public float AmmoChance = 0.15f;

        // ---- real-world distance awareness ----
        /// <summary>Where it appeared; everything is measured in real metres.</summary>
        public Vector3 Home;
        /// <summary>Beyond this distance the enemy can no longer track the player.</summary>
        public float TrackRange = 14f;
        /// <summary>True while it has lost the player's trail.</summary>
        public bool Lost { get; protected set; }
        protected float lostFor;
        protected Vector3 lastSeen;

        /// <summary>Flat (floor) distance to the player in metres.</summary>
        public float Distance
        {
            get
            {
                var d = Player.position - transform.position; d.y = 0f;
                return d.magnitude;
            }
        }

        /// <summary>Call every frame: loses the player beyond TrackRange, finds them again inside 85% of it.</summary>
        protected void UpdateAwareness(float dt)
        {
            float dist = Distance;
            // A real wall or table between us hides the player (checked a few times a second).
            losT -= dt;
            if (losT <= 0f)
            {
                losT = 0.2f;
                // Close by, a zombie always gets you (a table or sofa box between you must not save a crouching
                // player). Farther away, seeing either the phone or where the player's chest is counts.
                var pp = Player.position;
                var chest = new Vector3(pp.x, Mathf.Max(pp.y, GameManager.I.FloorY + 1.1f), pp.z);
                CanSee = dist < 1.8f * transform.localScale.y || !World.Blocked(Center, pp) || !World.Blocked(Center, chest);
            }
            hiddenFor = CanSee ? 0f : hiddenFor + dt;
            if (!Lost)
            {
                if (CanSee) lastSeen = Player.position;
                // Out of range, or out of sight for a moment (they keep heading to where they last saw you).
                if (dist > TrackRange || hiddenFor > 1.5f) { Lost = true; lostFor = 0f; OnLostPlayer(); }
            }
            else
            {
                lostFor += dt;
                if (CanSee && dist < TrackRange * 0.85f) { Lost = false; OnFoundPlayer(); }
            }
        }

        /// <summary>True when no wall is between this enemy and the player.</summary>
        public bool CanSee { get; private set; } = true;
        float losT, hiddenFor;

        protected virtual void OnLostPlayer() { }
        protected virtual void OnFoundPlayer() { }

        /// <summary>Leaves the fight without dying; GameManager sends it back later.</summary>
        protected void GiveUp()
        {
            if (Dead) return;
            Dead = true;
            GameManager.I.EnemyGaveUp(this);
            Destroy(gameObject);
        }

        /// <summary>Centre of mass, used for grenade damage.</summary>
        public virtual Vector3 Center => transform.position + Vector3.up * 0.9f * transform.localScale.y;

        protected readonly List<Renderer> flashTargets = new List<Renderer>();
        readonly List<Color> baseColors = new List<Color>();
        MaterialPropertyBlock mpb;
        float flash;

        protected Transform Player => ARRig.I.Cam.transform;

        protected virtual void Awake() => mpb = new MaterialPropertyBlock();

        protected void Register()
        {
            HP = MaxHP;
            baseColors.Clear();
            foreach (var r in flashTargets) baseColors.Add(r != null ? r.sharedMaterial.color : Color.white);
            GameManager.I.Enemies.Add(this);
            Home = transform.position;
            lastSeen = Player.position;
        }

        public void TakeDamage(float amount, Vector3 point, bool crit)
        {
            if (Dead) return;
            HP -= amount;
            flash = 1f;
            if (Lost) { Lost = false; OnFoundPlayer(); }   // getting shot gives your position away
            VFX.DamageNumber(point, amount, crit);
            OnHit(point, crit);
            if (HP <= 0f)
            {
                Dead = true;
                GameManager.I.Enemies.Remove(this);
                GameManager.I.RegisterKill(this);
                int coins = Economy.RollDrop(CoinChance, CoinMax);
                if (coins > 0) Coin.Drop(transform.position, coins);
                if (Random.value < AmmoChance) AmmoBox.DropSmall(Center);
                ClearFlash();
                Die(point);
            }
        }

        protected virtual void OnHit(Vector3 point, bool crit) { }
        protected abstract void Die(Vector3 point);

        protected virtual void Update()
        {
            if (flash <= 0f) return;
            flash = Mathf.Max(0f, flash - Time.deltaTime * 7f);
            if (flash <= 0f) { ClearFlash(); return; }
            for (int i = 0; i < flashTargets.Count; i++)
            {
                var r = flashTargets[i];
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_Color", Color.Lerp(baseColors[i], Color.white, flash));
                mpb.SetFloat("_Flash", flash);
                r.SetPropertyBlock(mpb);
            }
        }

        void ClearFlash()
        {
            foreach (var r in flashTargets) if (r != null) r.SetPropertyBlock(null);
        }

        protected virtual void OnDestroy()
        {
            if (GameManager.I != null) GameManager.I.Enemies.Remove(this);
        }
    }
}
