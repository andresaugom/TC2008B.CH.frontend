using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>Tiny helpers to build uGUI + TextMeshPro hierarchies from code (no sprites needed).</summary>
    public static class UiKit
    {
        public static readonly Color Panel = new Color(0.08f, 0.09f, 0.11f, 0.82f);
        public static readonly Color PanelLight = new Color(0.16f, 0.18f, 0.22f, 0.95f);
        public static readonly Color Accent = new Color(0.24f, 0.55f, 0.95f, 1f);
        public static readonly Color Text = new Color(0.93f, 0.95f, 0.97f, 1f);
        public static readonly Color TextDim = new Color(0.65f, 0.70f, 0.76f, 1f);

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Box(Transform parent, string name, Color color)
        {
            var rt = Rect(parent, name);
            rt.gameObject.AddComponent<Image>().color = color;
            return rt;
        }

        public static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        public static VerticalLayoutGroup Vertical(RectTransform rt, float spacing = 6f, int pad = 12, bool fitHeight = false)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            if (fitHeight) rt.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return v;
        }

        public static HorizontalLayoutGroup Horizontal(RectTransform rt, float spacing = 8f, int pad = 8)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing; h.padding = new RectOffset(pad, pad, pad, pad);
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childAlignment = TextAnchor.MiddleLeft;
            return h;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size = 22f,
            TextAlignmentOptions align = TextAlignmentOptions.Left, Color? color = null, string name = "Label")
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = size; t.alignment = align;
            t.color = color ?? Text; t.richText = true; t.raycastTarget = false;
            t.enableWordWrapping = false;
            return t;
        }

        public static void FixedSize(Component c, float w, float h)
        {
            var le = c.gameObject.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (w >= 0) { le.minWidth = w; le.preferredWidth = w; }
            if (h >= 0) { le.minHeight = h; le.preferredHeight = h; }
        }

        public static Button Button(Transform parent, string text, UnityAction onClick, float w = 110f, float h = 44f, float fontSize = 22f)
        {
            var rt = Box(parent, "Button " + text, PanelLight);
            var b = rt.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white; colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f); colors.selectedColor = Color.white;
            b.colors = colors;
            b.targetGraphic = rt.GetComponent<Image>();
            b.onClick.AddListener(onClick);
            var label = Label(rt, text, fontSize, TextAlignmentOptions.Center, null, "Text");
            var lrt = label.rectTransform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one; lrt.offsetMin = lrt.offsetMax = Vector2.zero;
            FixedSize(rt, w, h);
            return b;
        }

        /// <summary>A vertical scroll view: returns the content rect (give it a TMP label with a ContentSizeFitter).</summary>
        public static (ScrollRect scroll, RectTransform content) Scroll(Transform parent, string name, Color background)
        {
            var root = Box(parent, name, background);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            var viewport = Rect(root, "Viewport");
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(6, 6); viewport.offsetMax = new Vector2(-6, -6);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect(viewport, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport; scroll.content = content;
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            return (scroll, content);
        }

        /// <summary>Calls back with true/false while the pointer is over the button (tooltips).</summary>
        public static void Hover(Button b, System.Action<bool> onHover)
        {
            var trigger = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => onHover(true));
            var exit = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => onHover(false));
            trigger.triggers.Add(enter); trigger.triggers.Add(exit);
        }

        public static void SetButtonLabel(Button b, string text) => b.GetComponentInChildren<TextMeshProUGUI>().text = text;

        public static void Highlight(Button b, bool on)
            => b.GetComponent<Image>().color = on ? Accent : PanelLight;

        public static TMP_InputField IntInput(Transform parent, string placeholder, float w = 150f, float h = 44f)
        {
            var rt = Box(parent, "Input", new Color(0.04f, 0.05f, 0.06f, 1f));
            var input = rt.gameObject.AddComponent<TMP_InputField>();
            var viewport = Rect(rt, "Viewport");
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(10, 4); viewport.offsetMax = new Vector2(-10, -4);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Label(viewport, "", 22f, TextAlignmentOptions.MidlineLeft, null, "Text");
            var ph = Label(viewport, placeholder, 22f, TextAlignmentOptions.MidlineLeft, TextDim, "Placeholder");
            foreach (var t in new[] { text, ph })
            {
                t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one;
                t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            }
            ph.fontStyle = FontStyles.Italic;
            input.textViewport = viewport; input.textComponent = text; input.placeholder = ph;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.targetGraphic = rt.GetComponent<Image>();
            FixedSize(rt, w, h);
            return input;
        }
    }
}
