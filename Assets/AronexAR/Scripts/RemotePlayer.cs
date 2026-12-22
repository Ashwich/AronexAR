using UnityEngine;

namespace Aronex
{
    /// <summary>Marks a collider that belongs to another player in multiplayer.</summary>
    public class PlayerHitbox : MonoBehaviour
    {
        public RemotePlayer owner;
        public bool head;
    }

    /// <summary>
    /// Another player in the shared AR space. Their real body is what you see through the camera; this adds an
    /// invisible hitbox around them (floor to just above the phone), a faint team-coloured hologram outline,
    /// a name tag with a health bar, and death / respawn effects.
    /// </summary>
    public class RemotePlayer : MonoBehaviour
    {
        public NetGame.Player data;

        Vector3 targetPos;
        float targetYaw, shownHp = NetGame.MaxHp;
        bool hasPose;
        Transform bodyT, headT, holo, tag, hpFill, ring;
        CapsuleCollider body;
        SphereCollider headCol;
        TextMesh nameText;
        Color color;
        Material holoMat;

        public static RemotePlayer Create(NetGame.Player p)
        {
            var go = new GameObject("Player_" + p.name);
            var rp = go.AddComponent<RemotePlayer>();
            rp.data = p;
            rp.Build();
            return rp;
        }

        void Build()
        {
            color = NetGame.I.Teams ? NetGame.TeamColor(data.team) : Palette.Orange;

            bodyT = new GameObject("Body").transform;
            bodyT.SetParent(transform, false);
            body = bodyT.gameObject.AddComponent<CapsuleCollider>();
            body.isTrigger = true;
            body.radius = 0.26f;
            bodyT.gameObject.AddComponent<PlayerHitbox>().owner = this;

            headT = new GameObject("Head").transform;
            headT.SetParent(transform, false);
            headCol = headT.gameObject.AddComponent<SphereCollider>();
            headCol.isTrigger = true;
            headCol.radius = 0.14f;
            var hh = headT.gameObject.AddComponent<PlayerHitbox>();
            hh.owner = this;
            hh.head = true;

            // Faint hologram so you can see where the game thinks they are.
            holoMat = Mats.NewAlpha();
            holoMat.SetColor("_TintColor", new Color(color.r * 0.5f, color.g * 0.5f, color.b * 0.5f, 0.09f));
            var cap = Prim.Make(PrimitiveType.Capsule, transform, Vector3.zero, Vector3.one, holoMat);
            holo = cap.transform;

            var r = Prim.GlowQuad(transform, Vector3.zero, 0.9f, color, false);
            r.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring = r.transform;

            tag = new GameObject("Tag").transform;
            tag.SetParent(transform, false);
            tag.gameObject.AddComponent<Billboard>();
            var t = new GameObject("Name");
            t.transform.SetParent(tag, false);
            t.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            nameText = t.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            nameText.font = font;
            nameText.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            nameText.text = data.name;
            nameText.fontSize = 64;
            nameText.characterSize = 0.0035f;
            nameText.anchor = TextAnchor.LowerCenter;
            nameText.alignment = TextAlignment.Center;
            nameText.fontStyle = FontStyle.Bold;
            nameText.color = color;
            var bg = Prim.Make(PrimitiveType.Quad, tag, Vector3.zero, new Vector3(0.32f, 0.035f, 1f), Mats.Alpha(new Color(0f, 0f, 0f, 0.6f)));
            bg.transform.localPosition = new Vector3(0f, 0.04f, 0.001f);
            var fill = Prim.Make(PrimitiveType.Quad, tag, Vector3.zero, new Vector3(0.3f, 0.022f, 1f), Mats.Glow(Palette.Lime, 1.2f));
            hpFill = fill.transform;
            hpFill.localPosition = new Vector3(0f, 0.04f, 0f);
            // Other players' health is not shown (only the damage each bullet does).
            bg.SetActive(false);
            fill.SetActive(false);
        }

        public void SetPose(Vector3 phonePos, float yaw, float pitch)
        {
            targetPos = phonePos;
            targetYaw = yaw;
            if (!hasPose) { transform.position = phonePos; hasPose = true; }
        }

        void Update()
        {
            if (!hasPose) return;
            float k = 1f - Mathf.Exp(-20f * Time.deltaTime);   // updates come 30 times a second: follow them closely
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);

            float floor = GameManager.I.FloorY;
            float headY = transform.position.y;
            float height = Mathf.Max(0.5f, headY - floor + 0.15f);
            // Phone is held ~25 cm in front of the face: centre the body slightly behind it.
            Vector3 back = -transform.forward * 0.18f;
            bodyT.position = new Vector3(transform.position.x, floor + height * 0.5f, transform.position.z) + back;
            body.height = height;
            headT.position = transform.position + back + Vector3.up * 0.03f;
            holo.position = bodyT.position;
            holo.localScale = new Vector3(0.5f, height * 0.5f, 0.5f);
            ring.position = new Vector3(bodyT.position.x, floor + 0.01f, bodyT.position.z);
            tag.position = transform.position + back + Vector3.up * 0.32f;

            shownHp = Mathf.Lerp(shownHp, data.ShownHp, 1f - Mathf.Exp(-14f * Time.deltaTime));
            float f = Mathf.Clamp01(shownHp / NetGame.MaxHp);
            hpFill.localScale = new Vector3(0.3f * f, 0.022f, 1f);
            hpFill.localPosition = new Vector3(-0.15f * (1f - f), 0.04f, 0f);
            bool alive = data.alive;
            // With body tracking the real person is the target: the guessed hitbox, hologram and floating tag go,
            // and the tag is drawn over the real person instead (UIPeople).
            // The hit areas around where they stand always stay on (they count when the body is not seen).
            // While their real body is on screen, the tag is drawn over the person and the guess outline hides.
            bool tagged = UIManager.I.TrackedId == data.id;
            body.enabled = alive;
            headCol.enabled = alive;
            // No body shape or floor ring over the player: the real person is the target.
            holo.gameObject.SetActive(false);
            ring.gameObject.SetActive(false);
            tag.gameObject.SetActive(!tagged);
            color = NetGame.I.Teams ? NetGame.TeamColor(data.team) : Palette.Orange;
            nameText.color = alive ? color : new Color(0.6f, 0.6f, 0.6f, 0.7f);
        }

        /// <summary>Our bullet hit them. Returns true if it counted.</summary>
        public bool OnShot(float dmg, bool head, Vector3 point)
        {
            if (!data.alive || NetGame.I.SameTeam(data)) return false;
            NetGame.I.ReportHit(data.id, dmg, head);
            VFX.DamageNumber(point, dmg, head);
            VFX.Burst(point, color, 14, 2f, 0.035f, 0.35f, stretch: true, radius: 0.02f);
            return true;
        }

        public void Die()
        {
            VFX.Burst(bodyT.position, color, 60, 2.5f, 0.05f, 1f, gravity: 0.3f, radius: 0.3f);
            VFX.Flash(headT.position, color, 0.6f, 0.4f);
            Sfx.PlayAt("explode", headT.position, 0.5f, 1.4f);
        }

        public void Respawn()
        {
            VFX.FloorPulse(new Vector3(transform.position.x, GameManager.I.FloorY, transform.position.z));
        }

        void OnDestroy()
        {
            if (holoMat != null) Destroy(holoMat);
        }
    }
}
