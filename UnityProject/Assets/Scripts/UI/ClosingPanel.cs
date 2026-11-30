using System;
using System.Text;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>End-of-day panel: tally, p-hat with its 95% interval, time in station, overrun, outcomes.</summary>
    public sealed class ClosingPanel
    {
        readonly SimController sim;
        readonly RectTransform box;
        readonly TextMeshProUGUI body;
        bool dismissed;
        /// <summary>Count/PREP runs show their results board instead (it carries the same tally and p-hat); the summary is on request.</summary>
        public bool Suppressed { get; set; }
        public void Reopen() { dismissed = false; Suppressed = false; }
        MetricsDto shown;

        public ClosingPanel(RectTransform root, SimController sim, Action onNewRun)
        {
            this.sim = sim;
            box = UiKit.Box(root, "ClosingPanel", new Color(0.07f, 0.08f, 0.10f, 0.96f));
            UiKit.Anchor(box, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 0));
            UiKit.Vertical(box, 10, 24, fitHeight: true);
            UiKit.Label(box, "<b>END OF DAY</b>", 34f, TextAlignmentOptions.Center);
            body = UiKit.Label(box, "", 24f, TextAlignmentOptions.TopLeft, null, "Body");
            var row = UiKit.Rect(box, "Buttons");
            UiKit.Horizontal(row, 16, 0).childAlignment = TextAnchor.MiddleCenter;
            UiKit.FixedSize(row, -1, 52);
            UiKit.Button(row, "New run (new seed)", () => { dismissed = true; onNewRun(); }, 290);
            UiKit.Button(row, "Close", () => dismissed = true, 150);
            box.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            var m = sim.FinalMetrics;
            if (Suppressed || m == null || !sim.DisplayFinished) { dismissed = false; shown = null; box.gameObject.SetActive(false); return; }
            if (!ReferenceEquals(m, shown)) { shown = m; dismissed = false; body.text = Format(m); }
            box.gameObject.SetActive(!dismissed);
        }

        static string Mmss(double s) { int t = (int)Math.Round(s); return t >= 3600 ? $"{t / 3600}h {t / 60 % 60:00}m" : $"{t / 60}m {t % 60:00}s"; }
        static double Get(System.Collections.Generic.Dictionary<string, double?> d, string k) => d != null && d.TryGetValue(k, out var v) ? v ?? 0 : 0;
        static double V(double? v) => v ?? 0;

        static string Format(MetricsDto m)
        {
            var sb = new StringBuilder();
            var r = m.result;
            if (r != null && r.revealed)
            {
                sb.AppendLine("<b>Tally</b>");
                foreach (var p in r.parties) sb.AppendLine($"  {p}<pos=160>{(r.votes.TryGetValue(p, out var v) ? v : 0)}");
                if (r.PHat.HasValue && r.Ci95 != null)
                {
                    sb.AppendLine($"  p-hat (party A) = {r.PHat:0.000}   95% CI [{V(r.Ci95[0]):0.000}, {V(r.Ci95[1]):0.000}]   n = {r.n}");
                    sb.AppendLine($"  z = {V(r.z):0.00}, p-value = {V(r.p_value):0.000}   =>  <b>{(r.tie ? "tie" : r.winner)}</b>");
                }
                else sb.AppendLine("  nobody voted");
            }
            else sb.AppendLine("<b>Tally</b> not revealed");
            sb.AppendLine();
            sb.AppendLine("<b>Time in station</b>");
            if (m.time_in_station_s.TryGetValue("voted", out var tv) && tv.mean.HasValue)
                sb.AppendLine($"  voters who voted: mean {Mmss(V(tv.mean))}, median {Mmss(V(tv.median))}, p90 {Mmss(V(tv.p90))}");
            if (m.time_in_station_s.TryGetValue("all", out var ta) && ta.mean.HasValue) sb.AppendLine($"  everyone: mean {Mmss(V(ta.mean))}");
            sb.AppendLine($"  overrun past closing: {Mmss(V(m.overrun_s))}");
            sb.AppendLine();
            sb.AppendLine("<b>Outcomes</b>");
            int Count(string k) => m.counts.TryGetValue(k, out var c) ? c : 0;
            sb.AppendLine($"  arrived {Count("arrived")} · voted {Count("voted")} ({Get(m.outcome_rates, "voted") * 100:0.0}%) · abandoned {Count("abandoned")} ({Get(m.outcome_rates, "abandoned") * 100:0.0}%)");
            sb.AppendLine($"  invalid document {Count("invalid")} ({Get(m.outcome_rates, "invalid_document") * 100:0.0}%) · left after earthquake {Count("abandoned_earthquake")}");
            sb.AppendLine();
            sb.AppendLine("<b>Queues and utilization</b>");
            foreach (var s in Stage.Names)
            {
                m.queues.TryGetValue(s, out var q);
                sb.AppendLine($"  {s}<pos=130>max queue {V(q?.max):0}<pos=330>mean {V(q?.mean):0.0}<pos=470>utilization {Get(m.utilization, s) * 100:0}%");
            }
            if (m.throughput != null) sb.AppendLine($"  throughput {V(m.throughput.voted_per_hour):0.0} voters/hour");
            return sb.ToString();
        }
    }
}
