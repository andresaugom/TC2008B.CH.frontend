using System.Collections.Generic;
using System.Text;
using Electoral.Core;
using Electoral.State;
using Electoral.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// Event log (F1 section 8): the last 100 events in plain Spanish with the model clock, filterable by chips
    /// (voters, officials, messages, incidents, PREP); clicking a line focuses its actors. Text from
    /// <see cref="EventLogLogic"/> and <see cref="Narrator"/>.
    /// </summary>
    public sealed class EventLogPanel
    {
        readonly SimController sim;
        readonly AgentPicker picker;
        readonly RectTransform box;
        readonly ScrollRect scroll;
        readonly TextMeshProUGUI text;
        readonly Button[] chips = new Button[5];
        static readonly LogFilter[] ChipFlags = { LogFilter.Voters, LogFilter.Officials, LogFilter.Messages, LogFilter.Incidents, LogFilter.Prep };
        static readonly string[] ChipNames = { "Electores", "Funcionarios", "Mensajes", "Incidentes", "PREP" };
        LogFilter filter = LogFilter.Officials | LogFilter.Messages | LogFilter.Incidents | LogFilter.Prep;
        int lastSeq = -1; LogFilter lastFilter; float next;
        readonly StringBuilder sb = new StringBuilder(8192);
        List<(SimEvent ev, string line)> lines = new List<(SimEvent, string)>();

        public RectTransform Box => box;
        /// <summary>The statistics window takes the right side.</summary>
        public bool HideForStats { get; set; }

        public EventLogPanel(RectTransform root, SimController sim, AgentPicker picker)
        {
            this.sim = sim; this.picker = picker;
            box = UiKit.Box(root, "EventLog", UiKit.Panel);
            UiKit.Anchor(box, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-12, 124), new Vector2(640, 250));
            var head = UiKit.Rect(box, "Chips");
            UiKit.Anchor(head, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(-8, 36));
            UiKit.Horizontal(head, 6, 0);
            for (int i = 0; i < chips.Length; i++)
            {
                int idx = i;
                chips[i] = UiKit.Button(head, ChipNames[i], () => { filter ^= ChipFlags[idx]; lastSeq = -1; }, 120, 34, 17);
            }
            var (sc, content) = UiKit.Scroll(box, "Scroll", new Color(0.04f, 0.05f, 0.07f, 0.9f));
            scroll = sc;
            var srt = (RectTransform)sc.transform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = new Vector2(4, 4); srt.offsetMax = new Vector2(-4, -44);
            text = UiKit.Label(content, "", 17f, TextAlignmentOptions.TopLeft, null, "Lines");
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = true; // needed to read link clicks
            var rt = text.rectTransform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(4, 0); rt.offsetMax = new Vector2(-4, 0);
            text.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sim.RunStarted += () => { lastSeq = -1; };
        }

        public void Refresh()
        {
            box.gameObject.SetActive(FxSettings.LogPanel && sim.HasRun && !HideForStats);
            if (!box.gameObject.activeSelf) return;
            for (int i = 0; i < chips.Length; i++) UiKit.Highlight(chips[i], (filter & ChipFlags[i]) != 0);
            if (Time.unscaledTime < next) { HandleClick(); return; }
            next = Time.unscaledTime + (sim.Speed >= 60 ? 0.6f : 0.25f);
            var m = sim.Display;
            if (m.LastSeq != lastSeq || filter != lastFilter)
            {
                bool atBottom = scroll.verticalNormalizedPosition <= 0.02f;
                lastSeq = m.LastSeq; lastFilter = filter;
                lines = EventLogLogic.Lines(m.Recent, filter, m, 100);
                sb.Clear();
                foreach (var (ev, line) in lines) sb.Append("<link=\"").Append(ev.seq).Append("\">").Append(TmpSafe.Fit(line).Replace("<", "‹")).Append("</link>\n");
                text.text = sb.ToString();
                if (atBottom) { Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 0f; }
            }
            HandleClick();
        }

        void HandleClick()
        {
            if (!Input.GetMouseButtonDown(0)) return;
            int link = TMP_TextUtilities.FindIntersectingLink(text, Input.mousePosition, null);
            if (link < 0) return;
            var info = text.textInfo.linkInfo[link];
            if (!int.TryParse(info.GetLinkID(), out int seq)) return;
            foreach (var (ev, _) in lines)
            {
                if (ev.seq != seq) continue;
                foreach (var (kind, id) in EventLogLogic.Actors(ev))
                {
                    picker.Select(kind, id);
                    var t = picker.Target;
                    var rig = Object.FindFirstObjectByType<CameraRig>();
                    if (t != null && rig != null) rig.Follow(t);
                    break; // first actor
                }
                return;
            }
        }
    }
}
