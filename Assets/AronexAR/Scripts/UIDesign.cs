using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>Scales a 1280 x 591 design frame to fit its parent (letterboxed, centred).</summary>
    public class DesignFit : MonoBehaviour
    {
        public const float W = 1280f, H = 591f;
        RectTransform rt, parent;
        Vector2 last;

        void OnEnable() { rt = (RectTransform)transform; parent = (RectTransform)transform.parent; Fit(); }
        void Update() { if (parent.rect.size != last) Fit(); }

        void Fit()
        {
            last = parent.rect.size;
            float s = Mathf.Min(last.x / W, last.y / H);
            if (s <= 0f) return;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(W, H);
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = new Vector3(s, s, 1f);
        }
    }

    /// <summary>
    /// The flat "Aronex AR" look: light grey stage, ink-blue blocks, gold and pink accents, Sofia Sans.
    /// Every screen is laid out in a 1280 x 591 frame using the design's own pixel numbers (x, y from top-left).
    /// </summary>
    public partial class UIManager
    {
        public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

        public static readonly Color DInk = Hex("13202A"), DStage = Hex("CFD8DA"), DCard = Hex("E8EDEE"), DGold = Hex("FFB81C"),
            DPink = Hex("CF1B70"), DPinkDark = Hex("A8145B"), DLime = Hex("8FD03C"), DCyan = Hex("35C3E6"), DGrey = Hex("41515C"),
            DTrack = Hex("3A4A55"), DFloor = Hex("B4C1C5"), DOff = Hex("BFCACD"), DPip = Hex("4A5B66"), DGreen = Hex("1F7A3D"), DEdge = Hex("EEF2F3");

        public enum DF { Cond, Sans, SansBold }
        Font fCond, fSans, fSansBold;

        Font DFont(DF f)
        {
            if (fCond == null)
            {
                fCond = Resources.Load<Font>("Fonts/SofiaSansExtraCondensed-900");
                fSans = Resources.Load<Font>("Fonts/SofiaSans-500");
                fSansBold = Resources.Load<Font>("Fonts/SofiaSans-800");
                if (fCond == null) fCond = font;
                if (fSans == null) fSans = font;
                if (fSansBold == null) fSansBold = font;
            }
            return f == DF.Cond ? fCond : f == DF.Sans ? fSans : fSansBold;
        }

        static Texture2D Art(string name) => Resources.Load<Texture2D>("UI/Design/" + name);

        /// <summary>Full-screen backdrop in the stage colour plus the 1280 x 591 frame to lay things out in.</summary>
        RectTransform DFrame(GameObject screen, Color bg)
        {
            var b = Img(screen.transform, "Stage", bg, true);
            Stretch(b.rectTransform);
            var f = NewRect("Frame", screen.transform);
            f.gameObject.AddComponent<DesignFit>();
            return f;
        }

        /// <summary>A rect at design pixels (x, y from the parent's top-left).</summary>
        RectTransform DRect(Transform p, string name, float x, float y, float w, float h)
        {
            var r = NewRect(name, p);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        Image DBox(Transform p, float x, float y, float w, float h, Color c, bool raycast = false, string name = "Box")
        {
            var i = DRect(p, name, x, y, w, h).gameObject.AddComponent<Image>();
            i.color = c;
            i.raycastTarget = raycast;
            return i;
        }

        RawImage DArt(Transform p, string art, float x, float y, float w, float h)
        {
            var r = DRect(p, "Art_" + art, x, y, w, h).gameObject.AddComponent<RawImage>();
            r.texture = Art(art);
            r.raycastTarget = false;
            r.enabled = r.texture != null;
            return r;
        }

        Text DText(Transform p, string s, float x, float y, float w, float h, int size, Color c, DF f = DF.Sans, TextAnchor a = TextAnchor.UpperLeft)
        {
            var t = DRect(p, "T", x, y, w, h).gameObject.AddComponent<Text>();
            t.font = DFont(f);
            t.text = s;
            t.fontSize = size;
            t.color = c;
            t.alignment = a;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.lineSpacing = f == DF.Cond ? 0.82f : 1f;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>Makes a graphic clickable (with the press squash and a beep).</summary>
        Button DClick(Graphic g, System.Action onClick)
        {
            g.raycastTarget = true;
            var b = g.gameObject.AddComponent<Button>();
            b.targetGraphic = g;
            var cb = b.colors;
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f);
            cb.disabledColor = new Color(1f, 1f, 1f, 0.55f);
            b.colors = cb;
            b.onClick.AddListener(() => { Sfx.Play("beep", 0.45f, 1.5f); onClick?.Invoke(); });
            g.gameObject.AddComponent<UIPressScale>();
            return b;
        }

        /// <summary>A flat button with a condensed label.</summary>
        Button DBtn(Transform p, string label, float x, float y, float w, float h, Color bg, Color fg, int size, System.Action onClick, Color? border = null)
        {
            var bx = DBox(p, x, y, w, h, bg, true, "Btn_" + label);
            if (border.HasValue)
            {
                var o = bx.gameObject.AddComponent<Outline>();
                o.effectColor = border.Value;
                o.effectDistance = new Vector2(3f, -3f);
                var o2 = bx.gameObject.AddComponent<Outline>();
                o2.effectColor = border.Value;
                o2.effectDistance = new Vector2(-3f, 3f);
            }
            var t = DText(bx.transform, label, 0, 0, w, h, size, fg, DF.Cond, TextAnchor.MiddleCenter);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = size; t.resizeTextMinSize = 12;
            return DClick(bx, onClick);
        }

        static void DSetBtn(Button b, string label, Color bg, Color fg)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) { t.text = label; t.color = fg; }
            var g = b.targetGraphic as Image;
            if (g != null) g.color = bg;
        }

        /// <summary>Sub-screen header: back button and title. Returns the title text.</summary>
        Text DHeader(Transform frame, string title, System.Action back)
        {
            var bb = DBox(frame, 48, 18, 60, 52, DInk, true, "Btn_Back");
            var ic = DArt(bb.transform, "back", 18, 14, 24, 24);
            DClick(bb, back);
            return DText(frame, title, 126, 16, 700, 56, 46, DInk, DF.Cond, TextAnchor.MiddleLeft);
        }

        /// <summary>Coin count block with the gold "+" (opens the coin shop), right edge at x = right.</summary>
        Text DCoins(Transform frame, float right, float y = 18f)
        {
            var plus = DBox(frame, right - 52, y, 52, 52, DGold, true, "Btn_Coins");
            DArt(plus.transform, "plus", 15, 15, 22, 22).color = DInk;
            DClick(plus, ShowShop);
            var blk = DBox(frame, right - 52 - 124, y, 124, 52, DInk, true, "Coins");
            DClick(blk, ShowShop);
            DArt(blk.transform, "coin", 16, 13, 26, 26);
            return DText(blk.transform, "0", 50, 0, 70, 52, 32, Color.white, DF.Cond, TextAnchor.MiddleLeft);
        }

        /// <summary>A tab row like the design's nav: each label padded 20 px each side; the current one is an ink block.</summary>
        Button[] DTabs(Transform frame, float x, float y, string[] labels, System.Action<int> onPick)
        {
            var bs = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int k = i;
                var probe = DText(frame, labels[i], 0, 0, 400, 52, 30, DInk, DF.Cond);
                float w = probe.preferredWidth + 40f;
                Destroy(probe.gameObject);
                bs[i] = DBtn(frame, labels[i], x, y, w, 52, new Color(0, 0, 0, 0), DInk, 30, () => onPick(k));
                x += w;
            }
            return bs;
        }

        static void DTabState(Button[] tabs, int on)
        {
            for (int i = 0; i < tabs.Length; i++)
                DSetBtn(tabs[i], tabs[i].GetComponentInChildren<Text>().text, i == on ? DInk : new Color(0, 0, 0, 0), i == on ? Color.white : DInk);
        }

        /// <summary>Label, value and gold bar on ink, as in the design's stat panels.</summary>
        void DStat(Transform p, string label, string value, float v, float x, float y, float w)
        {
            DText(p, label, x, y + 6, w * 0.65f, 24, 17, Color.white, DF.Sans, TextAnchor.LowerLeft);
            DText(p, value, x + w * 0.35f, y, w * 0.65f, 30, 27, Color.white, DF.Cond, TextAnchor.LowerRight);
            DBox(p, x, y + 36, w, 8, DTrack);
            DBox(p, x, y + 36, Mathf.Max(4f, w * Mathf.Clamp01(v)), 8, DGold);
        }

        /// <summary>The rarity names and colours used in the design.</summary>
        static Color DRarityColor(string name)
        {
            switch (name)
            {
                case "UNCOMMON": return Hex("1F7A3D");
                case "RARE": return Hex("1B5CB8");
                case "EPIC": return Hex("7430C0");
                case "LEGENDARY": return Hex("FFB81C");
                default: return Hex("566670");
            }
        }

        static string Title(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = s.ToLowerInvariant();
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>Small rarity tag ("Legendary") with its colour; returns its width.</summary>
        float DTag(Transform p, string name, float x, float y)
        {
            var c = DRarityColor(name);
            var t = DText(p, Title(name), 0, 0, 300, 27, 16, Color.white, DF.SansBold);
            float w = t.preferredWidth + 18f;
            Destroy(t.gameObject);
            var bx = DBox(p, x, y, w, 27, c, false, "Tag");
            DText(bx.transform, Title(name), 0, 0, w, 27, 16, name == "LEGENDARY" ? DInk : Color.white, DF.SansBold, TextAnchor.MiddleCenter);
            return w;
        }
    }
}
