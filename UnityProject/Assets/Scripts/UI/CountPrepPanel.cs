using System;
using System.Collections.Generic;
using System.Text;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// The acta sheet, the PREP pipeline and the results board (F2 sections 3 and 4), from <see cref="PostVoteState"/>
    /// only: aggregates, each column empty until the API revealed it. Shown from the closing declaration on.
    /// </summary>
    public sealed class CountPrepPanel
    {
        readonly SimController sim;
        readonly RectTransform box;
        readonly TextMeshProUGUI body;
        readonly StringBuilder sb = new StringBuilder(1024);
        bool collapsed;
        string shown;

        public bool Visible { get; private set; }

        public CountPrepPanel(RectTransform root, SimController sim, Action showSummary)
        {
            this.sim = sim;
            box = UiKit.Box(root, "CountPrepPanel", UiKit.Panel);
            UiKit.Anchor(box, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -76), new Vector2(620, 0));
            UiKit.Vertical(box, 6, 12, fitHeight: true);
            var head = UiKit.Rect(box, "Head");
            UiKit.Horizontal(head, 8, 0);
            UiKit.FixedSize(head, -1, 38);
            var title = UiKit.Label(head, "<b>ESCRUTINIO · ACTA · PREP</b>", 21f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim, "Title");
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            UiKit.Button(head, "Resumen del día", () => showSummary(), 170, 34, 16);
            UiKit.Button(head, "Ocultar", () => collapsed = true, 100, 34, 16);
            body = UiKit.Label(box, "", 19f, TextAlignmentOptions.TopLeft, null, "Body");
            body.textWrappingMode = TextWrappingModes.Normal;
            UiKit.FixedSize(body, -1, 470);
            sim.RunStarted += () => collapsed = false;
            box.gameObject.SetActive(false);
        }

        public void Expand() => collapsed = false;

        public void Refresh(bool allowed)
        {
            var m = sim.Display;
            Visible = allowed && sim.HasRun && m.PostVote.HasPostVote && !collapsed;
            box.gameObject.SetActive(Visible);
            if (!Visible) return;
            var text = TmpSafe.Fit(Build(m));
            if (text != shown) { shown = text; body.text = text; }
        }

        string Build(StationModel m)
        {
            var pv = m.PostVote;
            int now = (int)sim.DisplayTime;
            sb.Clear();
            sb.AppendLine("<b>Escrutinio</b>  " + PostVoteLogic.CountStatus(pv, now));
            if (!pv.CountDone) sb.AppendLine("  <color=#9AA7B2>El conteo parcial por partido no se publica: se muestra al terminar.</color>");
            sb.AppendLine();
            sb.AppendLine("<b>Acta</b>  " + PostVoteLogic.ActaStatus(pv));
            sb.AppendLine("<color=#9AA7B2>Partido<pos=190>Escrutinio<pos=330>Acta<pos=440>PREP</color>");
            foreach (var r in PostVoteLogic.Rows(pv, m.Parties))
            {
                string name = r.Party == "null" ? "Nulos" : r.Party;
                sb.AppendLine($"{name}<pos=190>{Cell(r.Counted, false)}<pos=330>{Cell(r.Acta, r.ActaDiffers)}<pos=440>{Cell(r.Published, r.PublishedDiffers)}");
            }
            if (pv.Counted != null)
            {
                int total = 0; foreach (var v in pv.Counted.Values) total += v;
                sb.AppendLine($"<color=#9AA7B2>Total<pos=190>{total}<pos=330>{(pv.Acta != null ? Sum(pv.Acta) : "—")}<pos=440>{(pv.Published != null ? Sum(pv.Published) : "—")}</color>");
            }
            if (pv.ActaHasError) sb.AppendLine("  <color=#FF8A00>El acta difiere del escrutinio (error de transcripción).</color>");
            sb.AppendLine();
            sb.AppendLine("<b>PREP</b>  " + PostVoteLogic.PrepStatus(pv, now));
            int cur = PostVoteLogic.CurrentStation(pv);
            var secs = PostVoteLogic.StationSeconds(pv, now);
            var pipe = new StringBuilder("  ");
            for (int i = 0; i < 4; i++)
            {
                bool visited = pv.Stages.Exists(s => s.Station == i);
                string col = i == cur && !pv.IsPublished ? "#3D8CF2" : visited ? "#5BE37D" : "#5C6B73";
                pipe.Append($"<color={col}>[{PostVoteLogic.StationNames[i]} {(visited ? PostVoteLogic.Mmss(secs[i]) : "")}]</color>");
                if (i < 3) pipe.Append(" > ");
            }
            if (pv.CatdFallback || pv.PrepRoute == "catd") pipe.Append($"  <color=#FFC857>[CATD {PostVoteLogic.Mmss(secs[4])}]</color>");
            sb.AppendLine(pipe.ToString());
            if (pv.IsPublished)
            {
                sb.AppendLine();
                sb.AppendLine("<b>Resultado</b>");
                sb.AppendLine($"  Escrutinio (verdadero): {PostVoteLogic.TallyText(pv.Counted) ?? "—"}");
                sb.AppendLine($"  Publicado en el PREP:   {PostVoteLogic.TallyText(pv.Published)}" + (SameTally(pv.Counted, pv.Published) ? "" : "  <color=#FF5C5C>(difiere)</color>"));
                sb.AppendLine($"  Tiempo desde el cierre: publicación {PostVoteLogic.Mmss(pv.PublicationS ?? 0)}, recepción {PostVoteLogic.Mmss(pv.ReceptionS ?? 0)}");
                var r = sim.FinalMetrics?.result;
                if (r != null && r.revealed && r.PHat.HasValue && r.Ci95 != null)
                    sb.AppendLine($"  p-hat (partido A) = {r.PHat:0.000}  IC 95% [{r.Ci95[0] ?? 0:0.000}, {r.Ci95[1] ?? 0:0.000}]  n = {r.n}" + (r.tie ? "  empate" : $"  gana {r.winner}"));
            }
            sb.AppendLine();
            sb.AppendLine("<size=15><color=#9AA7B2>Los tiempos del conteo y del PREP son parámetros provisionales del modelo, no datos reales.</color></size>");
            return sb.ToString();
        }

        static string Cell(int? v, bool differs) => v.HasValue ? (differs ? $"<color=#FF8A00>{v}</color>" : v.ToString()) : "—";
        static int Sum(Dictionary<string, int> d) { int s = 0; foreach (var v in d.Values) s += v; return s; }

        static bool SameTally(Dictionary<string, int> a, Dictionary<string, int> b)
        {
            if (a == null || b == null) return true;
            foreach (var kv in a) if (!b.TryGetValue(kv.Key, out var v) || v != kv.Value) return false;
            return true;
        }
    }
}
