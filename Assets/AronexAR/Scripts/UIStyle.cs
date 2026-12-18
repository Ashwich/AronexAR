using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Shared look for the menu and armory: gradient panels, diagonal sheen, rarity colours, pills, and gun
    /// thumbnails rendered from the real 3D models (so locked guns and skins can be seen before buying).
    /// </summary>
    public partial class UIManager
    {
        public struct RarityInfo { public string name; public Color color; public int tier; }

        static readonly RarityInfo[] Rarities =
        {
            new RarityInfo { name = "COMMON",    color = new Color(0.55f, 0.64f, 0.76f), tier = 0 },
            new RarityInfo { name = "UNCOMMON",  color = new Color(0.30f, 0.86f, 0.42f), tier = 1 },
            new RarityInfo { name = "RARE",      color = new Color(0.22f, 0.58f, 1.00f), tier = 2 },
            new RarityInfo { name = "EPIC",      color = new Color(0.70f, 0.35f, 1.00f), tier = 3 },
            new RarityInfo { name = "LEGENDARY", color = new Color(1.00f, 0.68f, 0.15f), tier = 4 },
        };

        public static RarityInfo Rarity(WeaponDef w) =>
            Rarities[w.price <= 0 ? 0 : w.price <= 60 ? 1 : w.price <= 120 ? 2 : w.price <= 200 ? 3 : 4];

        public static RarityInfo Rarity(GunSkin s)
        {
            int v = Mathf.Max(s.price, s.unlockLevel * 6);
            return Rarities[v <= 0 ? 0 : v <= 40 ? 1 : v <= 75 ? 2 : v <= 150 ? 3 : 4];
        }

        static readonly Color Ink = new Color(0.035f, 0.05f, 0.09f, 0.96f);
        static readonly Color InkLight = new Color(0.08f, 0.11f, 0.18f, 0.96f);
        static readonly Color Dim60 = new Color(1f, 1f, 1f, 0.6f);
        static readonly Color Dim40 = new Color(1f, 1f, 1f, 0.4f);

        // ---------------- textures ----------------

        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();

        /// <summary>Diagonal gradient from a (bottom-left) to b (top-right).</summary>
        static Texture2D Grad(Color a, Color b)
        {
            string key = "g" + a + b;
            if (texCache.TryGetValue(key, out var t) && t != null) return t;
            const int n = 64;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float k = Mathf.SmoothStep(0f, 1f, (x * 0.65f + y * 0.35f) / (n - 1));
                    t.SetPixel(x, y, Color.Lerp(a, b, k));
                }
            t.Apply();
            texCache[key] = t;
            return t;
        }

        /// <summary>Thin diagonal stripes, used at low alpha as a "tech" sheen on cards.</summary>
        static Texture2D Stripes()
        {
            if (texCache.TryGetValue("stripes", out var t) && t != null) return t;
            const int n = 64;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, ((x + y) % 16) < 2 ? 1f : 0f));
            t.Apply();
            texCache["stripes"] = t;
            return t;
        }

        /// <summary>Vertical fade from transparent (bottom) to the colour (top), or the reverse.</summary>
        static Texture2D Fade(Color c, bool up)
        {
            string key = "f" + c + up;
            if (texCache.TryGetValue(key, out var t) && t != null) return t;
            t = new Texture2D(2, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float k = y / 63f;
                var col = new Color(c.r, c.g, c.b, c.a * (up ? k : 1f - k));
                t.SetPixel(0, y, col); t.SetPixel(1, y, col);
            }
            t.Apply();
            texCache[key] = t;
            return t;
        }

        RawImage Raw(Transform parent, string name, Texture tex, Color tint, bool raycast = false)
        {
            var r = NewRect(name, parent).gameObject.AddComponent<RawImage>();
            r.texture = tex;
            r.color = tint;
            r.raycastTarget = raycast;
            return r;
        }

        /// <summary>A card: gradient body, stripe sheen, bright top edge in the accent colour.</summary>
        RawImage Card(Transform parent, string name, Color accent, float strength = 1f, bool raycast = false)
        {
            Color a = Color.Lerp(Ink, accent * 0.35f, 0.35f * strength); a.a = 0.95f;
            Color b = Color.Lerp(InkLight, accent * 0.8f, 0.55f * strength); b.a = 0.95f;
            var body = Raw(parent, name, Grad(a, b), Color.white, raycast);
            var sheen = Raw(body.transform, "Sheen", Stripes(), new Color(1f, 1f, 1f, 0.045f));
            Stretch(sheen.rectTransform);
            sheen.uvRect = new Rect(0f, 0f, 8f, 4f);
            var edge = Img(body.transform, "Edge", accent);
            edge.rectTransform.anchorMin = new Vector2(0f, 1f);
            edge.rectTransform.anchorMax = new Vector2(1f, 1f);
            edge.rectTransform.pivot = new Vector2(0.5f, 1f);
            edge.rectTransform.sizeDelta = new Vector2(0f, 5f);
            edge.rectTransform.anchoredPosition = Vector2.zero;
            return body;
        }

        /// <summary>Small rounded-looking label with a coloured background.</summary>
        Text Pill(Transform parent, string s, Color bg, Color fg, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize = 20)
        {
            var p = Img(parent, "Pill", bg);
            Place(p.rectTransform, anchor, pos, size);
            var t = Txt(p.transform, s, fontSize, fg);
            Stretch(t.rectTransform);
            return t;
        }

        /// <summary>A flat button with a label; the highlight colour is used for the selected state.</summary>
        Button FlatBtn(Transform parent, string label, Color bg, Color fg, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, System.Action onClick)
        {
            var img = Img(parent, "Btn_" + label, bg, true);
            Place(img.rectTransform, anchor, pos, size);
            var t = Txt(img.transform, label, fontSize, fg);
            Stretch(t.rectTransform);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.pressedColor = new Color(0.75f, 0.9f, 1f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
            b.colors = cb;
            b.onClick.AddListener(() => { Sfx.Play("beep", 0.45f, 1.5f); onClick(); });
            img.gameObject.AddComponent<UIPressScale>();
            return b;
        }

        /// <summary>Coin icon + amount pill.</summary>
        Text CoinPill(Transform parent, Vector2 anchor, Vector2 pos)
        {
            var bg = Img(parent, "CoinPill", new Color(0f, 0f, 0f, 0.45f), true);
            bg.gameObject.AddComponent<Button>().onClick.AddListener(ShowShop);
            bg.gameObject.AddComponent<UIPressScale>();
            Place(bg.rectTransform, anchor, pos, new Vector2(220f, 64f), new Vector2(1f, 0.5f));
            Glow(bg, Palette.Gold, 1.5f);
            var ic = Img(bg.transform, "Coin", Palette.Gold);
            ic.sprite = circle;
            Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(38f, 38f));
            var inner = Img(ic.transform, "Inner", new Color(0.85f, 0.6f, 0.1f));
            inner.sprite = circle;
            Place(inner.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20f, 20f));
            var t = Txt(bg.transform, "0", 34, Palette.Gold, TextAnchor.MiddleRight);
            Place(t.rectTransform, new Vector2(1f, 0.5f), new Vector2(-66f, 0f), new Vector2(98f, 56f), new Vector2(1f, 0.5f));
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = 34; t.resizeTextMinSize = 14;
            var plus = Img(bg.transform, "Plus", Palette.Lime);
            Place(plus.rectTransform, new Vector2(1f, 0.5f), new Vector2(-32f, 0f), new Vector2(46f, 46f));
            var pt = Txt(plus.transform, "+", 38, Color.black);
            Stretch(pt.rectTransform);
            return t;
        }

        /// <summary>Label + value + thin bar, for gun stats.</summary>
        void StatLine(Transform parent, string label, string value, float v, float y, float width, Color fill)
        {
            var l = Txt(parent, label, 20, Dim60, TextAnchor.MiddleLeft);
            Place(l.rectTransform, new Vector2(0f, 1f), new Vector2(0f, y), new Vector2(width * 0.6f, 28f), new Vector2(0f, 1f));
            var val = Txt(parent, value, 22, Color.white, TextAnchor.MiddleRight);
            Place(val.rectTransform, new Vector2(0f, 1f), new Vector2(width, y), new Vector2(width * 0.5f, 28f), new Vector2(1f, 1f));
            var bg = Img(parent, "Bar", new Color(1f, 1f, 1f, 0.1f));
            Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, y - 32f), new Vector2(width, 8f), new Vector2(0f, 1f));
            var f = Img(bg.transform, "Fill", fill);
            SetFill(f.rectTransform, Mathf.Clamp(v, 0.04f, 1f));
        }

        // ---------------- gun thumbnails ----------------

        static readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();
        Camera thumbCam;

        /// <summary>Side view of a gun with a skin, rendered once from its 3D model and cached.</summary>
        static string ThumbKey(WeaponDef w, GunSkin skin, Attachments.Loadout att) => w.id + ":" + skin.id + ":" + att.Key;

        Texture GunThumb(WeaponDef w, GunSkin skin, Attachments.Loadout att = null)
        {
            att = att ?? Attachments.Of(w);
            string key = ThumbKey(w, skin, att);
            if (thumbs.TryGetValue(key, out var cached) && cached != null) return cached;
            bool hadPreview = previewCam != null && previewCam.enabled;
            SetPreview(true);   // makes sure the preview lights exist
            bool pivotOn = previewPivot.gameObject.activeSelf;
            previewPivot.gameObject.SetActive(false);

            if (thumbCam == null)
            {
                thumbCam = new GameObject("ThumbCam").AddComponent<Camera>();
                thumbCam.enabled = false;
                thumbCam.clearFlags = CameraClearFlags.SolidColor;
                thumbCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                thumbCam.cullingMask = 1 << PreviewLayer;
                thumbCam.fieldOfView = 22f;
                thumbCam.nearClipPlane = 0.05f;
                thumbCam.farClipPlane = 10f;
            }
            var holder = new GameObject("Thumb").transform;
            holder.position = PreviewPos;
            var m = PlayerWeapon.MakeGun(w.id, holder, skin, att);
            if (m == null) { DestroyImmediate(holder.gameObject); previewPivot.gameObject.SetActive(pivotOn); if (!hadPreview) SetPreview(false); return null; }
            PlayerWeapon.SetLayer(m, PreviewLayer);
            holder.rotation = Quaternion.Euler(0f, 90f, 0f);   // side view, muzzle pointing right
            var rs = m.GetComponentsInChildren<Renderer>();
            Texture2D tex = null;
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                m.transform.position -= b.center - PreviewPos;
                float len = Mathf.Max(b.size.x, b.size.z);
                thumbCam.transform.position = PreviewPos + new Vector3(0f, len * 0.08f, -len * 1.55f);
                thumbCam.transform.LookAt(PreviewPos);
                var rt = RenderTexture.GetTemporary(384, 192, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
                thumbCam.targetTexture = rt;
                thumbCam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(384, 192, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, 384, 192), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                thumbCam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
            }
            DestroyImmediate(holder.gameObject);
            previewPivot.gameObject.SetActive(pivotOn);
            if (!hadPreview) SetPreview(false);
            if (tex != null) thumbs[key] = tex;
            return tex;
        }
    }
}
