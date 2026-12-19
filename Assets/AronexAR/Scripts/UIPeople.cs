using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Multiplayer layer drawn over the real people in the camera picture: name tag and health bar that follow the
    /// person, a red flash along their body when hit, a glowing break-up when eliminated, a red arrow showing where
    /// a shot came from, a pointer to the other player when nobody is on screen, and the spawn shield.
    /// </summary>
    public partial class UIManager
    {
        /// <summary>The player whose real body is on screen now (255 = none).</summary>
        public byte TrackedId { get; private set; } = 255;

        RectTransform peopleRoot, pTag, pTagFill, dmgDir, edgeArrow;
        Image pTagFillImg, dmgDirImg, edgeArrowImg;
        Text pTagName, keepText, shieldText;
        Image[] boneImgs;
        float flashT, flashDur = 0.3f, dmgDirT, shieldUntil, lostSince, pShownHp = 100f;
        Color flashCol = Color.red;
        Vector2 pTagPos;

        void BuildPeopleHud()
        {
            peopleRoot = NewRect("People", hud.transform);
            Stretch(peopleRoot);
            peopleRoot.SetAsFirstSibling();   // under the crosshair and buttons

            boneImgs = new Image[PeopleTracker.Bones.GetLength(0) + 1];
            for (int i = 0; i < boneImgs.Length; i++)
            {
                var b = Img(peopleRoot, "Bone" + i, Color.clear);
                if (i == boneImgs.Length - 1) b.sprite = ring;   // head
                boneImgs[i] = b;
            }

            pTag = NewRect("PersonTag", peopleRoot);
            Place(pTag, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260f, 70f), new Vector2(0.5f, 0f));
            pTagName = Txt(pTag, "", 30, Color.white);
            Place(pTagName.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(400f, 40f));
            Shadow(pTagName);
            var bg = Img(pTag, "HpBg", new Color(0f, 0f, 0f, 0.55f));
            Place(bg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(200f, 14f));
            pTagFillImg = Img(bg.transform, "Fill", Palette.Lime);
            pTagFill = pTagFillImg.rectTransform;
            SetFill(pTagFill, 1f);
            pTag.gameObject.SetActive(false);

            dmgDir = NewRect("DamageFrom", hud.transform);
            Place(dmgDir, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            dmgDirImg = Img(dmgDir, "Arc", Color.clear);
            dmgDirImg.sprite = softRect;
            Place(dmgDirImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 330f), new Vector2(300f, 44f));
            var tip = Img(dmgDirImg.transform, "Tip", Color.white);
            tip.sprite = circle;
            Place(tip.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 6f), new Vector2(34f, 34f));

            edgeArrow = NewRect("EdgeArrow", hud.transform);
            Place(edgeArrow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
            edgeArrowImg = Img(edgeArrow, "Arrow", Palette.Orange);
            edgeArrowImg.sprite = ArrowSprite();
            Stretch(edgeArrowImg.rectTransform);
            edgeArrow.gameObject.SetActive(false);

            keepText = Txt(hud.transform, "KEEP THE PLAYER IN VIEW", 34, new Color(1f, 0.85f, 0.3f));
            Place(keepText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(900f, 50f));
            Shadow(keepText);
            keepText.gameObject.SetActive(false);

            shieldText = Txt(hud.transform, "", 30, Palette.Cyan);
            Place(shieldText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(700f, 50f));
            Shadow(shieldText);
        }

        static void Shadow(Text t)
        {
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.8f);
            s.effectDistance = new Vector2(2f, -2f);
        }

        static Sprite arrowSprite;
        static Sprite ArrowSprite()
        {
            if (arrowSprite != null) return arrowSprite;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // triangle pointing up
                    float fy = (y + 0.5f) / n, fx = Mathf.Abs((x + 0.5f) / n - 0.5f) * 2f;
                    float edge = (1f - fy) - fx;
                    byte a = (byte)(Mathf.Clamp01(edge * 18f) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, fy > 0.08f ? a : (byte)0);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return arrowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        Vector2 ToHud(Vector2 viewport)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)hud.transform,
                new Vector2(viewport.x * Screen.width, viewport.y * Screen.height), null, out var local);
            return local;
        }

        /// <summary>Our shot hit the real person: red flash along their body (white-red for a headshot).</summary>
        public void PersonHit(bool head, Vector2 vp)
        {
            flashT = flashDur = head ? 0.4f : 0.28f;
            flashCol = head ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.1f, 0.05f);
            if (head) Banner("", "HEADSHOT");
        }

        /// <summary>The tracked person was eliminated: their body breaks up into glowing pieces.</summary>
        public void PersonDissolve()
        {
            var b = PeopleTracker.I != null ? PeopleTracker.I.Seen : null;
            flashT = flashDur = 0.9f;
            flashCol = Palette.Cyan;
            if (b == null) return;
            var cam = ARRig.I.Cam;
            for (int i = 0; i < 33; i++)
            {
                if (b.vis[i] < 0.3f || i % 2 == 1 && i > 10) continue;
                var w = PeopleTracker.WorldAt(b, cam, b.pt[i]);
                VFX.Burst(w, i < 11 ? Palette.Cyan : new Color(1f, 0.55f, 0.2f), 9, 0.5f, 0.035f, 1.1f, gravity: -0.35f, radius: 0.07f);
            }
            Sfx.Play("crit", 0.7f, 0.7f);
        }

        /// <summary>We were shot: a red arc on the side the shot came from.</summary>
        public void DamageFrom(Vector3 attackerWorld)
        {
            var cam = ARRig.I.Cam.transform;
            Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up), to = Vector3.ProjectOnPlane(attackerWorld - cam.position, Vector3.up);
            if (to.sqrMagnitude < 0.01f || f.sqrMagnitude < 0.001f) return;
            float ang = Vector3.SignedAngle(f, to, Vector3.up);
            dmgDir.localRotation = Quaternion.Euler(0f, 0f, -ang);
            dmgDirT = 1.2f;
        }

        public void ShowShield(float seconds) => shieldUntil = Time.time + seconds;

        void UpdatePeopleHud(float dt)
        {
            bool mp = GameManager.I.Mode == GameMode.Multiplayer && NetGame.Active;
            var tracker = PeopleTracker.I;
            var body = mp && tracker != null && tracker.Working ? tracker.Seen : null;
            var cam = ARRig.I.Cam;

            // Who is that on screen?
            TrackedId = 255;
            NetGame.Player who = null;
            if (body != null)
            {
                Vector2 torso = (body.pt[PeopleTracker.LShoulder] + body.pt[PeopleTracker.RShoulder] + body.pt[PeopleTracker.LHip] + body.pt[PeopleTracker.RHip]) * 0.25f;
                who = NetGame.I.PlayerForBody(body, cam);
                if (who != null) TrackedId = who.id;
            }

            // Name tag + health over the real person
            bool showTag = body != null && who != null;
            if (pTag.gameObject.activeSelf != showTag) pTag.gameObject.SetActive(showTag);
            if (showTag)
            {
                Vector2 head = ToHud(PeopleTracker.HeadCentre(body));
                Vector2 hip = ToHud((body.pt[PeopleTracker.LHip] + body.pt[PeopleTracker.RHip]) * 0.5f);
                Vector2 sh = ToHud((body.pt[PeopleTracker.LShoulder] + body.pt[PeopleTracker.RShoulder]) * 0.5f);
                float L = Mathf.Max(20f, (sh - hip).magnitude);
                Vector2 want = head + new Vector2(0f, 0.45f * L + 16f);
                pTagPos = (pTagPos - want).magnitude > 200f ? want : Vector2.Lerp(pTagPos, want, 1f - Mathf.Exp(-14f * dt));
                pTag.anchoredPosition = pTagPos;
                Color c = NetGame.I.Teams ? NetGame.TeamColor(who.team) : Palette.Orange;
                pTagName.text = NetGame.I.SameTeam(who) ? who.name.ToUpper() + "  <size=22>TEAM</size>" : who.name.ToUpper();
                pTagName.color = who.alive ? c : new Color(0.7f, 0.7f, 0.7f);
                pShownHp = Mathf.Lerp(pShownHp, who.ShownHp, 1f - Mathf.Exp(-16f * dt));
                float f = Mathf.Clamp01(pShownHp / NetGame.MaxHp);
                SetFill(pTagFill, f);
                pTagFillImg.color = f > 0.5f ? Palette.Lime : f > 0.25f ? Palette.Gold : Palette.Red;
            }

            // Hit flash / break-up along the body
            flashT = Mathf.Max(0f, flashT - dt);
            float fa = body != null && flashT > 0f ? flashT / flashDur : 0f;
            int nb = PeopleTracker.Bones.GetLength(0);
            for (int i = 0; i < boneImgs.Length; i++)
            {
                var img = boneImgs[i];
                bool on = fa > 0f;
                if (img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
                if (!on) continue;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                if (i < nb)
                {
                    int a = PeopleTracker.Bones[i, 0], c = PeopleTracker.Bones[i, 1];
                    Vector2 pa = ToHud(body.pt[a]), pc = ToHud(body.pt[c]);
                    Vector2 d = pc - pa;
                    rt.anchoredPosition = (pa + pc) * 0.5f;
                    rt.sizeDelta = new Vector2(d.magnitude + 30f, 30f + 22f * fa);
                    rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                    img.sprite = softRect;
                }
                else
                {
                    Vector2 h = ToHud(PeopleTracker.HeadCentre(body));
                    float L = (ToHud(body.pt[PeopleTracker.LShoulder]) - ToHud(body.pt[PeopleTracker.LHip])).magnitude;
                    rt.anchoredPosition = h;
                    rt.sizeDelta = Vector2.one * Mathf.Max(40f, 0.7f * L);
                    rt.localRotation = Quaternion.identity;
                }
                img.color = new Color(flashCol.r, flashCol.g, flashCol.b, 0.55f * fa);
            }

            // Red arc toward whoever shot us
            dmgDirT = Mathf.Max(0f, dmgDirT - dt);
            dmgDirImg.color = new Color(1f, 0.1f, 0.08f, Mathf.Clamp01(dmgDirT) * 0.85f);
            dmgDirImg.transform.GetChild(0).GetComponent<Image>().color = new Color(1f, 0.2f, 0.15f, Mathf.Clamp01(dmgDirT));

            // Nobody on screen for a while: point at the nearest opponent
            bool lost = false;
            NetGame.Player near = null;
            if (mp && tracker != null && tracker.Working && NetGame.I.CurPhase == NetGame.Phase.Match && PlayerHealth.I.Alive)
            {
                if (body != null) lostSince = Time.time;
                else if (Time.time - lostSince > 1.5f)
                {
                    float bd = 1e9f;
                    foreach (var p in NetGame.I.Players.Values)
                    {
                        if (p.id == NetGame.I.MyId || !p.alive || NetGame.I.SameTeam(p) || p.avatar == null) continue;
                        float d = (p.avatar.transform.position - cam.transform.position).sqrMagnitude;
                        if (d < bd) { bd = d; near = p; }
                    }
                    lost = near != null;
                }
            }
            if (keepText.gameObject.activeSelf != lost) keepText.gameObject.SetActive(lost);
            bool arrow = false;
            if (lost)
            {
                Vector3 v = cam.WorldToViewportPoint(near.avatar.transform.position);
                Vector2 dir = new Vector2(v.x - 0.5f, v.y - 0.5f);
                if (v.z < 0f) dir = -dir;
                bool onScreen = v.z > 0f && v.x > 0.08f && v.x < 0.92f && v.y > 0.1f && v.y < 0.9f;
                if (!onScreen && dir.sqrMagnitude > 1e-4f)
                {
                    arrow = true;
                    dir.Normalize();
                    var size = ((RectTransform)hud.transform).rect.size * 0.5f - new Vector2(90f, 90f);
                    float k = Mathf.Min(size.x / Mathf.Max(0.001f, Mathf.Abs(dir.x)), size.y / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
                    edgeArrow.anchoredPosition = dir * k;
                    edgeArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                    edgeArrowImg.color = new Color(1f, 0.55f, 0.1f, 0.6f + 0.4f * Mathf.Sin(Time.time * 7f));
                }
            }
            if (edgeArrow.gameObject.activeSelf != arrow) edgeArrow.gameObject.SetActive(arrow);

            // Spawn shield
            float sh2 = shieldUntil - Time.time;
            shieldText.text = mp && sh2 > 0f ? "SPAWN SHIELD  " + sh2.ToString("0.0") + "s" : "";
        }
    }
}
