using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// Active incident chips under the phase bar (cause, glyph, countdown in display time), the big earthquake banner
    /// with the resume policy and the time to reopening, and the red frame (vignette) while the station is closed.
    /// All from <see cref="StationModel.ActiveIncidents"/>; the texts are <see cref="IncidentText"/>.
    /// </summary>
    public sealed class IncidentBanner
    {
        readonly SimController sim;
        readonly RectTransform chipsRow, quakeBox;
        readonly TextMeshProUGUI quakeText;
        readonly List<TextMeshProUGUI> chips = new List<TextMeshProUGUI>();
        readonly Image[] frame = new Image[4];

        public IncidentBanner(RectTransform root, SimController sim)
        {
            this.sim = sim;
            chipsRow = UiKit.Rect(root, "IncidentChips");
            UiKit.Anchor(chipsRow, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -158), new Vector2(980, 34));
            var h = UiKit.Horizontal(chipsRow, 8, 0); h.childAlignment = TextAnchor.MiddleCenter;
            quakeBox = UiKit.Box(root, "QuakeBanner", new Color(0.75f, 0.16f, 0.16f, 0.92f));
            UiKit.Anchor(quakeBox, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -196), new Vector2(980, 52));
            quakeText = UiKit.Label(quakeBox, "", 26f, TextAlignmentOptions.Center, Color.white, "Text");
            var r = quakeText.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            quakeBox.gameObject.SetActive(false);
            // red frame: four thin bars at the screen edges, not blocking clicks
            string[] names = { "Top", "Bottom", "Left", "Right" };
            for (int i = 0; i < 4; i++)
            {
                var b = UiKit.Box(root, "Vignette " + names[i], new Color(0.85f, 0.1f, 0.1f, 0f));
                frame[i] = b.GetComponent<Image>(); frame[i].raycastTarget = false;
                bool horiz = i < 2;
                b.anchorMin = new Vector2(i == 3 ? 1 : 0, i == 1 ? 0 : i == 0 ? 1 : 0);
                b.anchorMax = new Vector2(i == 2 ? 0 : 1, i == 0 ? 1 : i == 1 ? 0 : 1);
                b.pivot = new Vector2(i == 3 ? 1 : 0, i == 0 ? 1 : 0);
                b.sizeDelta = horiz ? new Vector2(0, 26) : new Vector2(26, 0);
                b.anchoredPosition = Vector2.zero;
                b.gameObject.SetActive(false);
            }
        }

        public void Refresh()
        {
            var m = sim.Display;
            bool v2 = sim.HasRun && m.HasOfficials;
            chipsRow.gameObject.SetActive(v2);
            int now = (int)sim.DisplayTime;
            IncidentRecord quake = null;
            int n = 0;
            if (v2)
                foreach (var inc in m.ActiveIncidents)
                {
                    if (inc.Kind == "earthquake") { quake = inc; continue; }
                    if (n >= chips.Count)
                    {
                        var chipBox = UiKit.Box(chipsRow, "Chip", new Color(0.55f, 0.30f, 0.05f, 0.9f));
                        chipBox.GetComponent<Image>().raycastTarget = false;
                        UiKit.FixedSize(chipBox, 420, 32);
                        var t = UiKit.Label(chipBox, "", 20f, TextAlignmentOptions.Center, Color.white, "Text");
                        var tr = t.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
                        chips.Add(t);
                    }
                    var c = chips[n++];
                    c.transform.parent.gameObject.SetActive(true);
                    c.text = TmpSafe.Fit($"{IncidentText.Glyph(inc.Kind)} {IncidentText.Title(inc)}  {IncidentText.Countdown(IncidentText.Remaining(inc, now))}");
                }
            for (int i = n; i < chips.Count; i++) chips[i].transform.parent.gameObject.SetActive(false);

            bool closed = v2 && (quake != null || !m.StationOpen);
            quakeBox.gameObject.SetActive(closed);
            if (closed)
            {
                string countdown = quake != null ? IncidentText.Countdown(IncidentText.Remaining(quake, now)) : "";
                string title = quake != null ? IncidentText.Title(quake, IncidentText.ResumePolicy(sim.ResumePolicy)) : "SISMO: casilla evacuada";
                quakeText.text = TmpSafe.Fit(title + (countdown.Length > 0 ? $" · reabre en {countdown}" : ""));
            }
            float a = closed ? 0.35f + 0.15f * Mathf.Sin(Time.unscaledTime * 4f) : 0f;
            foreach (var f in frame)
            {
                f.gameObject.SetActive(closed);
                if (closed) f.color = new Color(0.85f, 0.1f, 0.1f, a);
            }
        }
    }
}
