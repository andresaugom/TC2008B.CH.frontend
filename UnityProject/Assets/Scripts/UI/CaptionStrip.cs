using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>Demo-mode captions (F2 section 5): at most two lines narrating the notable events, skippable.</summary>
    public sealed class CaptionStrip
    {
        readonly SimController sim;
        readonly CaptionQueue queue = new CaptionQueue();
        readonly RectTransform box;
        readonly TextMeshProUGUI text;

        public bool Enabled { get; set; }

        public CaptionStrip(RectTransform root, SimController sim)
        {
            this.sim = sim;
            box = UiKit.Box(root, "Captions", new Color(0.04f, 0.05f, 0.07f, 0.88f));
            UiKit.Anchor(box, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 176), new Vector2(1100, 84));
            text = UiKit.Label(box, "", 28f, TextAlignmentOptions.Center, Color.white, "Text");
            var r = text.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(14, 4); r.offsetMax = new Vector2(-110, -4);
            text.textWrappingMode = TextWrappingModes.Normal;
            var skip = UiKit.Button(box, "Saltar", queue.Skip, 92, 36, 18);
            var sr = (RectTransform)skip.transform; sr.anchorMin = sr.anchorMax = new Vector2(1, 0.5f); sr.pivot = new Vector2(1, 0.5f); sr.anchoredPosition = new Vector2(-8, 0);
            var le = skip.GetComponent<LayoutElement>(); if (le != null) Object.Destroy(le);
            sr.sizeDelta = new Vector2(92, 36);
            box.gameObject.SetActive(false);
            sim.DisplayEvent += OnEvent;
            sim.RunStarted += queue.Skip;
        }

        void OnEvent(SimEvent e)
        {
            if (!Enabled) return;
            queue.Add(Narrator.Caption(e), Time.unscaledTime);
        }

        public void Refresh()
        {
            var cur = Enabled ? queue.Current(Time.unscaledTime) : null;
            bool show = cur != null && cur.Count > 0;
            box.gameObject.SetActive(show);
            if (show) text.text = TmpSafe.Fit(string.Join("\n", cur));
        }
    }
}
