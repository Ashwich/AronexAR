using UnityEngine;

namespace Aronex
{
    public class PlayerHealth : MonoBehaviour
    {
        public static PlayerHealth I { get; private set; }

        public static float Max => NetGame.Active ? NetGame.MaxHp : 100f;
        public float HP { get; private set; } = Max;
        public bool Alive { get; private set; } = true;
        float lastHit;

        void Awake() => I = this;

        public void ResetHealth()
        {
            HP = Max;
            Alive = true;
            UIManager.I.SetHealth(HP / Max);
        }

        public void Heal(float amount)
        {
            HP = Mathf.Min(Max, HP + amount);
            UIManager.I.SetHealth(HP / Max);
        }

#if UNITY_EDITOR
        public static bool God;   // automated smoke test only
#endif

        public void TakeDamage(float amount)
        {
#if UNITY_EDITOR
            if (God) return;
#endif
            if (GameManager.I.State != GameState.Playing || HP <= 0f || GameManager.I.Mode == GameMode.Multiplayer) return;
            HP -= amount;
            lastHit = Time.time;
            Feedback(amount);
            UIManager.I.SetHealth(Mathf.Max(0f, HP) / Max);
            if (HP <= 0f)
            {
                HP = 0f;
                Alive = false;
                GameManager.I.EndGame(false);
            }
        }

        /// <summary>Multiplayer: the host owns everyone's health.</summary>
        public void SetFromNetwork(float hp, bool alive)
        {
            if (hp < HP - 0.5f && Alive) Feedback(HP - hp);
            else if (hp > HP + 5f && Alive && alive && HP > 0f) UIManager.I.HealFlash();
            HP = hp;
            Alive = alive;
            UIManager.I.SetHealth(HP / Max);
        }

        void Feedback(float amount)
        {
            UIManager.I.DamageFlash(Mathf.Clamp01(amount / (Max * 0.2f)) + 0.35f);
            ARRig.I.Shake(0.025f, 0.25f);
            Sfx.Play("hurt", 0.8f, Random.Range(0.9f, 1.1f));
            if (NetGame.Active)
            {
                // Show where the shot came from, and a harder buzz for a headshot.
                var by = NetGame.I.HitByForMe(out bool head);
                UIManager.I.Blood(by != null && by.avatar != null ? by.avatar.transform.position : (Vector3?)null, amount, head);
                if (head) Haptics.Heavy(); else Haptics.Medium();
            }
            else Haptics.Medium();
        }

        void Update()
        {
            // Slow regeneration after 4 seconds without damage (solo modes only).
            var gm = GameManager.I;
            if (gm == null || gm.State != GameState.Playing || gm.Mode == GameMode.Multiplayer) return;
            if (HP < Max && HP > 0f && Time.time - lastHit > 4f)
            {
                HP = Mathf.Min(Max, HP + 6f * Time.deltaTime);
                UIManager.I.SetHealth(HP / Max);
            }
        }
    }
}
