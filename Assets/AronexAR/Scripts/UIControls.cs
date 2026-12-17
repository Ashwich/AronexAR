using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>On-screen combat buttons (FIRE, left FIRE, AIM, RELOAD, GRENADE, SWAP) and the layout editor.</summary>
    public partial class UIManager
    {
        [System.Serializable]
        class LayoutItem { public string id; public float x, y, size; }

        [System.Serializable]
        class LayoutData
        {
            public List<LayoutItem> items = new List<LayoutItem>();
            public float opacity = 0.8f;
            public bool leftFire = true;
            public bool holdAim;
        }

        static readonly LayoutItem[] Defaults =
        {
            new LayoutItem { id = "fire",   x = 0.875f, y = 0.28f, size = 230f },
            new LayoutItem { id = "fire2",  x = 0.085f, y = 0.47f, size = 165f },
            new LayoutItem { id = "aim",    x = 0.945f, y = 0.56f, size = 145f },
            new LayoutItem { id = "reload", x = 0.735f, y = 0.12f, size = 125f },
            new LayoutItem { id = "nade",   x = 0.745f, y = 0.40f, size = 125f },
            new LayoutItem { id = "swap",   x = 0.625f, y = 0.10f, size = 112f },
        };

        const string LayoutKey = "aronex_layout_v1";
        LayoutData layout;
        readonly Dictionary<string, TouchButton> controls = new Dictionary<string, TouchButton>();
        CanvasGroup controlsGroup;
        RectTransform controlsRect;
        TouchButton selected;
        Slider sizeSlider, opacitySlider;
        Button leftFireBtn, aimModeBtn;
        Text nadeCount, editorHint;
        Image aimRing, reloadRing;

        // ---------------- build ----------------

        void BuildControls()
        {
            controlsRect = NewRect("Controls", root);
            Stretch(controlsRect);
            controlsRoot = controlsRect.gameObject;
            controlsGroup = controlsRoot.AddComponent<CanvasGroup>();

            var fire = MakeControl("fire", "FIRE", Palette.Red, true);
            var fire2 = MakeControl("fire2", "FIRE", Palette.Red, true);
            var aim = MakeControl("aim", "AIM", Palette.Cyan, false);
            var reload = MakeControl("reload", "RELOAD", Palette.Gold, false);
            var nade = MakeControl("nade", "GRENADE", Palette.Orange, false);
            var swap = MakeControl("swap", "SWAP", new Color(0.75f, 0.8f, 0.9f), false);
            aimRing = aim.ring;
            reloadRing = reload.ring;
            nadeCount = Txt(nade.transform, "3", 30, Color.white);
            Place(nadeCount.rectTransform, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(56f, 56f));
            var badge = Img(nade.transform, "Badge", Palette.Orange);
            badge.sprite = circle;
            Place(badge.rectTransform, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(50f, 50f));
            badge.transform.SetSiblingIndex(nadeCount.transform.GetSiblingIndex());

            fire.onDown = () => PlayerWeapon.I.PressFire();
            fire.onUp = () => { if (!controls["fire2"].Held) PlayerWeapon.I.ReleaseFire(); };
            fire2.onDown = () => PlayerWeapon.I.PressFire();
            fire2.onUp = () => { if (!controls["fire"].Held) PlayerWeapon.I.ReleaseFire(); };
            aim.onDown = () => { if (layout.holdAim) PlayerWeapon.I.SetAim(true); else PlayerWeapon.I.ToggleAim(); };
            aim.onUp = () => { if (layout.holdAim) PlayerWeapon.I.SetAim(false); };
            reload.onDown = () => PlayerWeapon.I.StartReload();
            nade.onDown = () => PlayerWeapon.I.BeginGrenade();
            nade.onUp = () => PlayerWeapon.I.ReleaseGrenade();
            nade.onCancel = () => PlayerWeapon.I.CancelGrenade();
            swap.onDown = () => PlayerWeapon.I.Swap();

            LoadLayout();
            ApplyLayout();
        }

        TouchButton MakeControl(string id, string label, Color accent, bool big)
        {
            var rt = NewRect("Ctrl_" + id, controlsRect);
            var face = rt.gameObject.AddComponent<Image>();
            face.sprite = circle;
            face.color = new Color(0.03f, 0.05f, 0.09f, 0.55f);
            face.raycastTarget = true;
            var r = Img(rt, "Ring", accent);
            r.sprite = ring;
            Stretch(r.rectTransform);
            if (big)
            {
                // Crosshair icon in the fire buttons.
                var ic = Img(rt, "Icon", new Color(1f, 1f, 1f, 0.9f));
                ic.sprite = ring;
                Place(ic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(70f, 70f));
                ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 0.58f);
                var dot = Img(ic.transform, "Dot", Palette.Red);
                dot.sprite = circle;
                Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20f, 20f));
            }
            var t = Txt(rt, label, big ? 30 : 24, Color.white);
            t.rectTransform.anchorMin = new Vector2(0f, big ? 0.12f : 0f);
            t.rectTransform.anchorMax = new Vector2(1f, big ? 0.4f : 1f);
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            var tb = rt.gameObject.AddComponent<TouchButton>();
            tb.id = id;
            tb.ring = r;
            tb.accent = accent;
            tb.onSelect = SelectControl;
            tb.onDrag = DragControl;
            controls[id] = tb;
            return tb;
        }

        // ---------------- layout ----------------

        void LoadLayout()
        {
            layout = null;
            string json = PlayerPrefs.GetString(LayoutKey, "");
            if (json.Length > 0)
            {
                try { layout = JsonUtility.FromJson<LayoutData>(json); } catch (System.Exception) { layout = null; }
            }
            if (layout == null) layout = new LayoutData();
            foreach (var d in Defaults)
                if (layout.items.Find(i => i.id == d.id) == null)
                    layout.items.Add(new LayoutItem { id = d.id, x = d.x, y = d.y, size = d.size });
        }

        void SaveLayout()
        {
            PlayerPrefs.SetString(LayoutKey, JsonUtility.ToJson(layout));
            PlayerPrefs.Save();
        }

        void ResetLayout()
        {
            layout = new LayoutData();
            foreach (var d in Defaults) layout.items.Add(new LayoutItem { id = d.id, x = d.x, y = d.y, size = d.size });
            ApplyLayout();
            RefreshEditor();
        }

        void ApplyLayout()
        {
            if (layout == null) return;
            foreach (var it in layout.items)
            {
                if (!controls.TryGetValue(it.id, out var c)) continue;
                var rt = (RectTransform)c.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(it.x, it.y);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(it.size, it.size);
            }
            controls["fire2"].gameObject.SetActive(layout.leftFire || (editor != null && editor.activeSelf));
            controls["fire2"].dimmed = !layout.leftFire;
            controlsGroup.alpha = layout.opacity;
        }

        void SetControlsEditMode(bool on)
        {
            foreach (var c in controls.Values)
            {
                c.editMode = on;
                c.SetSelected(on && c == selected);
            }
            if (on) controlsRoot.transform.SetAsLastSibling();
            else controlsRoot.transform.SetSiblingIndex(hud.transform.GetSiblingIndex() + 1);
            ApplyLayout();
        }

        void UpdateControls()
        {
            var pw = PlayerWeapon.I;
            if (pw == null || editor.activeSelf) return;
            controls["swap"].gameObject.SetActive(pw.HasSecondary);
            nadeCount.text = pw.Grenades.ToString();
            controls["nade"].dimmed = pw.Grenades <= 0;
            aimRing.color = pw.Aiming ? Color.white : Palette.Cyan;
            reloadRing.color = pw.Reloading ? Color.Lerp(Palette.Gold, Color.white, Mathf.PingPong(Time.time * 4f, 1f)) : Palette.Gold;
            bool alive = PlayerHealth.I.Alive && GameManager.I.State == GameState.Playing;
            controlsGroup.interactable = alive;
            controlsGroup.blocksRaycasts = alive;
            controlsGroup.alpha = alive ? layout.opacity : layout.opacity * 0.35f;
        }

        // ---------------- editor ----------------

        void BuildEditor()
        {
            editor = MakeScreen("ControlsEditor");
            var dim = Img(editor.transform, "Dim", new Color(0.02f, 0.03f, 0.07f, 0.45f));
            Stretch(dim.rectTransform);
            // Fake crosshair so you can judge spacing.
            var ch = Img(editor.transform, "Cross", new Color(1f, 1f, 1f, 0.6f));
            ch.sprite = ring;
            Place(ch.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50f, 50f));

            var panel = Img(editor.transform, "Panel", Palette.Panel, true);
            Place(panel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(1000f, 400f), new Vector2(0.5f, 1f));
            var title = Txt(panel.transform, "CONTROLS LAYOUT", 44, Palette.Cyan);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(960f, 60f));
            editorHint = Txt(panel.transform, "Drag any button to move it. Tap a button to select it, then set its size.", 24, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(editorHint.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(960f, 40f));

            sizeSlider = MakeSlider(panel.transform, "SIZE", new Vector2(0.5f, 1f), new Vector2(110f, -150f), 560f, 80f, 320f, v =>
            {
                if (selected == null) return;
                var it = layout.items.Find(i => i.id == selected.id);
                if (it != null) { it.size = v; ApplyLayout(); }
            });
            opacitySlider = MakeSlider(panel.transform, "OPACITY", new Vector2(0.5f, 1f), new Vector2(110f, -215f), 560f, 0.25f, 1f, v =>
            {
                layout.opacity = v;
                controlsGroup.alpha = v;
            });

            var bs = new Vector2(220f, 76f);
            leftFireBtn = SmallBtn(panel.transform, "LEFT FIRE: ON", Palette.Red, new Vector2(0.5f, 0f), new Vector2(-360f, 60f), bs, () =>
            {
                layout.leftFire = !layout.leftFire;
                ApplyLayout();
                RefreshEditor();
            });
            aimModeBtn = SmallBtn(panel.transform, "AIM: TAP", Palette.Cyan, new Vector2(0.5f, 0f), new Vector2(-120f, 60f), bs, () =>
            {
                layout.holdAim = !layout.holdAim;
                RefreshEditor();
            });
            SmallBtn(panel.transform, "RESET", new Color(0.7f, 0.7f, 0.75f), new Vector2(0.5f, 0f), new Vector2(120f, 60f), bs, ResetLayout);
            SmallBtn(panel.transform, "SAVE", Palette.Lime, new Vector2(0.5f, 0f), new Vector2(360f, 60f), bs, () =>
            {
                SaveLayout();
                Sfx.Play("levelup", 0.4f);
                ShowMenu();
            });
        }

        Slider MakeSlider(Transform parent, string label, Vector2 anchor, Vector2 pos, float width, float min, float max, System.Action<float> onChange)
        {
            var rt = NewRect("Slider_" + label, parent);
            Place(rt, anchor, pos, new Vector2(width, 48f));
            var lbl = Txt(rt, label, 26, Color.white, TextAnchor.MiddleRight);
            Place(lbl.rectTransform, new Vector2(0f, 0.5f), new Vector2(-24f, 0f), new Vector2(220f, 44f), new Vector2(1f, 0.5f));
            var bg = Img(rt, "Bg", new Color(1f, 1f, 1f, 0.15f), true);
            Stretch(bg.rectTransform);
            bg.rectTransform.offsetMin = new Vector2(0f, 17f);
            bg.rectTransform.offsetMax = new Vector2(0f, -17f);
            var fillArea = NewRect("Fill Area", rt);
            Stretch(fillArea);
            fillArea.offsetMin = new Vector2(0f, 17f);
            fillArea.offsetMax = new Vector2(0f, -17f);
            var fill = Img(fillArea, "Fill", Palette.Cyan);
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = NewRect("Handle Area", rt);
            Stretch(handleArea);
            handleArea.offsetMin = new Vector2(20f, 0f);
            handleArea.offsetMax = new Vector2(-20f, 0f);
            var handle = Img(handleArea, "Handle", Color.white, true);
            handle.sprite = circle;
            handle.rectTransform.sizeDelta = new Vector2(44f, 0f);
            var s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.onValueChanged.AddListener(v => onChange(v));
            return s;
        }

        public void ShowEditor()
        {
            LoadLayout();
            selected = controls["fire"];
            ShowOnly(editor);
            RefreshEditor();
        }

        void RefreshEditor()
        {
            SetLabel(leftFireBtn, "LEFT FIRE: " + (layout.leftFire ? "ON" : "OFF"));
            SetLabel(aimModeBtn, "AIM: " + (layout.holdAim ? "HOLD" : "TAP"));
            opacitySlider.SetValueWithoutNotify(layout.opacity);
            if (selected != null)
            {
                var it = layout.items.Find(i => i.id == selected.id);
                if (it != null) sizeSlider.SetValueWithoutNotify(it.size);
                editorHint.text = "Selected: " + selected.id.ToUpper().Replace("FIRE2", "LEFT FIRE").Replace("NADE", "GRENADE") + "   -   drag to move, slider to resize";
            }
            foreach (var c in controls.Values) c.SetSelected(c == selected);
            controls["fire2"].gameObject.SetActive(true);
            controls["swap"].gameObject.SetActive(true);
            controlsGroup.alpha = layout.opacity;
            controlsGroup.interactable = controlsGroup.blocksRaycasts = true;
        }

        void UpdateEditor() { }

        void SelectControl(TouchButton b)
        {
            selected = b;
            RefreshEditor();
        }

        void DragControl(TouchButton b, Vector2 screenPos)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(controlsRect, screenPos, null, out var local)) return;
            var r = controlsRect.rect;
            float x = Mathf.Clamp((local.x - r.xMin) / r.width, 0.03f, 0.97f);
            float y = Mathf.Clamp((local.y - r.yMin) / r.height, 0.05f, 0.95f);
            var it = layout.items.Find(i => i.id == b.id);
            if (it == null) return;
            it.x = x;
            it.y = y;
            if (selected != b) { selected = b; RefreshEditor(); }
            ApplyLayout();
        }
    }

    /// <summary>A round on-screen button that tracks its own finger (multi-touch safe), or can be dragged in edit mode.</summary>
    public class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string id;
        public System.Action onDown, onUp, onCancel;
        public System.Action<TouchButton> onSelect;
        public System.Action<TouchButton, Vector2> onDrag;
        public bool editMode, dimmed;
        public Image ring;
        public Color accent;
        public bool Held { get; private set; }
        int pointer = int.MinValue;
        bool selectedInEditor;

        public void OnPointerDown(PointerEventData e)
        {
            if (editMode) { onSelect?.Invoke(this); return; }
            if (Held) return;
            Held = true;
            pointer = e.pointerId;
            onDown?.Invoke();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (editMode || !Held || e.pointerId != pointer) return;
            Held = false;
            // Released away from the button: cancel instead (used by GRENADE).
            bool inside = RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, e.position, e.pressEventCamera);
            if (!inside && onCancel != null) onCancel();
            else onUp?.Invoke();
        }

        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e) { if (editMode) onDrag?.Invoke(this, e.position); }
        public void OnEndDrag(PointerEventData e) { }

        public void SetSelected(bool on) => selectedInEditor = on;

        void OnDisable()
        {
            if (!Held) return;
            Held = false;
            onUp?.Invoke();
        }

        void Update()
        {
            float target = Held ? 0.9f : 1f;
            float s = Mathf.Lerp(transform.localScale.x, target, Time.unscaledDeltaTime * 20f);
            transform.localScale = new Vector3(s, s, 1f);
            if (ring != null && editMode)
                ring.color = selectedInEditor ? Color.Lerp(Color.white, accent, Mathf.PingPong(Time.unscaledTime * 3f, 1f)) : accent;
            var g = GetComponent<Image>();
            if (g != null) g.color = new Color(0.03f, 0.05f, 0.09f, dimmed ? 0.25f : Held ? 0.8f : 0.55f);
        }
    }
}
