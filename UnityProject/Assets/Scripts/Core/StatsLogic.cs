using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Electoral.Core
{
    /// <summary>A number tile of the live indicators (F3 section 2.1). Missing values are shown as "—", never as zero.</summary>
    public sealed class Tile
    {
        public string Label, Value, Hint;
        public Tile(string label, string value, string hint = null) { Label = label; Value = value; Hint = hint; }
    }

    public static class StatsLogic
    {
        public const string Dash = "—";

        public static string Minutes(double? seconds) => seconds.HasValue ? $"{seconds.Value / 60.0:0.#} min" : Dash;
        public static string Percent(double? v) => v.HasValue ? $"{v.Value * 100:0}%" : Dash;
        static string Num(double? v, string f = "0.#") => v.HasValue ? v.Value.ToString(f, CultureInfo.InvariantCulture) : Dash;

        /// <summary>The live tiles; works with an old S0 run (no officials, no events): only the tiles it can fill appear.</summary>
        public static List<Tile> Tiles(MetricsDto m, StationModel d)
        {
            var t = new List<Tile>();
            t.Add(new Tile("En la casilla", d.InsideCount.ToString()));
            t.Add(new Tile("En fila (verif. · mampara · urna)", $"{d.Queues[0].Count} · {d.Queues[1].Count} · {d.Queues[2].Count}"));
            t.Add(new Tile("Votaron", d.Voted.ToString(), d.Arrived > 0 ? $"de {d.Arrived} llegadas" : null));
            var causes = ExitStyle.Reasons.Where(r => r != "voted" && d.Exits.TryGetValue(r, out var n) && n > 0).Select(r => $"{ExitStyle.Label(r)} {d.Exits[r]}").ToList();
            t.Add(new Tile("Abandono por causa", d.Abandoned + d.AbandonedEarthquake == 0 ? "0" : (d.Abandoned + d.AbandonedEarthquake).ToString(), causes.Count > 0 ? string.Join(" · ", causes) : null));
            if (m != null)
            {
                m.wait_s.TryGetValue("verification", out var w);
                t.Add(new Tile("Espera en verificación (media · p90)", $"{Minutes(w?.mean)} · {Minutes(w?.p90)}", w != null && w.n.HasValue ? $"n = {w.n:0}" : null));
                m.time_in_station_s.TryGetValue("voted", out var ts);
                t.Add(new Tile("Tiempo en la casilla (media · p90)", $"{Minutes(ts?.mean)} · {Minutes(ts?.p90)}", "quienes votaron"));
                t.Add(new Tile("Rendimiento", m.throughput?.voted_per_hour.HasValue == true ? $"{m.throughput.voted_per_hour:0.#} votos/h" : Dash));
            }
            if (d.HasOfficials)
            {
                int open = d.Desks.Count(x => x.State != DeskState.Closed);
                t.Add(new Tile("Mesas abiertas", $"{open} de {d.Desks.Count}"));
                t.Add(new Tile("Incidentes activos", d.ActiveIncidents.Count.ToString()));
                t.Add(new Tile("Mensajes enviados", d.MessageCounts.Values.Sum().ToString()));
            }
            return t;
        }

        public static List<(string label, double value)> UtilizationBars(MetricsDto m) =>
            Stage.Names.Select(s => (Cap(s), m != null && m.utilization.TryGetValue(s, out var u) && u.HasValue ? u.Value : 0.0)).ToList();

        /// <summary>Little's law check per stage: green when |L - lambda W| is within 5% of L (or both tiny).</summary>
        public static List<(string stage, bool ok, string text)> Little(MetricsDto m)
        {
            var r = new List<(string, bool, string)>();
            if (m?.little == null) return r;
            foreach (var s in Stage.Names)
            {
                var j = m.little[s] as JObject;
                if (j == null || j["L"] == null) continue;
                double L = (double)j["L"], err = j["abs_error"] != null ? (double)j["abs_error"] : 0;
                bool ok = err <= Math.Max(0.05 * Math.Abs(L), 0.01);
                r.Add((s, ok, $"{Cap(s)}: L = {L:0.##}, λW = {(j["lambda_W"] != null ? (double)j["lambda_W"] : 0):0.##}"));
            }
            return r;
        }

        /// <summary>The estimate with its interval, or null while the API keeps the tally secret (reveal_tally: at_close).</summary>
        public static (double? p, double? lo, double? hi) PHat(MetricsDto m)
        {
            var r = m?.result;
            if (r == null || !r.revealed || !r.PHat.HasValue || r.Ci95 == null) return (null, null, null);
            return (r.PHat, r.Ci95[0], r.Ci95[1]);
        }

        public static string PHatNote(MetricsDto m) => PHat(m).p.HasValue ? "estimación con los votos emitidos" : "disponible al cierre";

        /// <summary>Counts of the random events of the run (metrics.events), as table rows with durations.</summary>
        public static List<(string label, string value)> EventRows(MetricsDto m)
        {
            var rows = new List<(string, string)>();
            var e = m?.events;
            if (e == null) return rows;
            string Get(string k) => e[k] != null ? (string)e[k] : null;
            void Add(string label, string count, string seconds = null)
            {
                if (count == null) return;
                rows.Add((label, seconds != null && Get(seconds) != null ? $"{count} ({Minutes(double.Parse(Get(seconds), CultureInfo.InvariantCulture))})" : count));
            }
            Add("Fallas de la lista nominal", Get("list_stalls"), "list_stall_s");
            Add("Incidentes de mampara", Get("booth_incidents"), "booth_down_s");
            Add("Grupos masivos", Get("surges"));
            if (Get("surge_voters") != null) rows.Add(("  electores en los grupos", Get("surge_voters")));
            Add("Sismos", Get("earthquakes"));
            if (Get("evacuated") != null) rows.Add(("  evacuados · regresaron", $"{Get("evacuated")} · {Get("returned") ?? Dash}"));
            Add("Faltas de funcionarios", Get("absences"));
            Add("Eventos inyectados a mano", Get("injections"));
            return rows;
        }

        /// <summary>Behavior counts (metrics.agents): balks, reneges, yields, jockeys, retries, recruitments, desks, breaks.</summary>
        public static List<(string label, int value)> BehaviorRows(MetricsDto m)
        {
            var a = m?.agents;
            var rows = new List<(string, int)>();
            if (a == null) return rows;
            (string key, string label)[] map =
            {
                ("balks", "No se forman"), ("reneges", "Se retiran de la fila"), ("yields", "Cesiones de lugar"), ("jockeys", "Cambios de fila"),
                ("retries", "Salen y reintentan"), ("recruitments", "Reclutados"), ("desk_opens", "Mesas que abren"), ("desk_closes", "Mesas que cierran"), ("breaks", "Pausas"),
            };
            foreach (var (k, l) in map) if (a[k] != null && a[k].Type == JTokenType.Integer) rows.Add((l, (int)a[k]));
            return rows;
        }

        public static List<(string label, double value)> MessagesByKind(MetricsDto m, StationModel d)
        {
            var src = m?.agents?["messages_by_kind"] as JObject;
            var list = src != null ? src.Properties().Select(p => (Narrator.KindLabel(p.Name), (double)(int)p.Value)).ToList()
                : d.MessageCounts.Select(kv => (Narrator.KindLabel(kv.Key), (double)kv.Value)).ToList();
            return list.OrderByDescending(x => x.Item2).ToList();
        }

        public sealed class OfficialRow { public int Id; public string Role; public double Busy, Fatigue; public int Breaks, Messages; }

        public static List<OfficialRow> OfficialRows(MetricsDto m)
        {
            var rows = new List<OfficialRow>();
            if (!(m?.agents?["officials"] is JArray arr)) return rows;
            foreach (JObject o in arr)
                rows.Add(new OfficialRow
                {
                    Id = (int)o["id"], Role = (string)o["role"], Busy = o["busy_fraction"] != null ? (double)o["busy_fraction"] : 0, Fatigue = o["fatigue"] != null ? (double)o["fatigue"] : 0,
                    Breaks = o["breaks"] != null ? (int)o["breaks"] : 0, Messages = o["messages_sent"] != null ? (int)o["messages_sent"] : 0,
                });
            return rows;
        }

        static string Cap(string s) => char.ToUpper(s[0]) + s.Substring(1);

        public static string ValidationRowText(ValidationRow r)
        {
            string ci = r.ci95 != null && r.ci95.Count == 2 && r.ci95[0].HasValue && r.ci95[1].HasValue ? $" [{r.ci95[0]:0.###}, {r.ci95[1]:0.###}]" : "";
            string verdict = r.by_construction ? "por construcción" : r.within_ci == true ? "dentro del IC" : r.within_ci == false ? "FUERA del IC" : Dash;
            return $"{r.quantity}: real {Num(r.real, "0.###")} · simulado {Num(r.simulated, "0.###")}{ci}  {verdict}";
        }
    }

    /// <summary>Samples of the officials' busy fraction and fatigue at every poll, for the "over time" charts (F3 section 2.4).</summary>
    public sealed class OfficialLog
    {
        public readonly Dictionary<int, List<(int t, double fatigue, double busy)>> Samples = new Dictionary<int, List<(int, double, double)>>();
        public readonly Dictionary<int, string> Roles = new Dictionary<int, string>();
        int lastT = -1;

        public void Clear() { Samples.Clear(); Roles.Clear(); lastT = -1; }

        /// <summary>One sample per official per simulated minute at most.</summary>
        public void Add(int t, MetricsDto m)
        {
            if (t < lastT + 60 && lastT >= 0) return;
            var rows = StatsLogic.OfficialRows(m);
            if (rows.Count == 0) return;
            lastT = t;
            foreach (var r in rows)
            {
                if (!Samples.TryGetValue(r.Id, out var list)) { list = new List<(int, double, double)>(); Samples[r.Id] = list; }
                list.Add((t, r.Fatigue, r.Busy));
                Roles[r.Id] = r.Role;
            }
        }

        public List<(string label, SeriesDto s)> FatigueSeries() =>
            Samples.OrderBy(kv => kv.Key).Where(kv => kv.Value.Count > 1).Select(kv => ($"{OfficialLook.Abbrev(Roles[kv.Key])} {kv.Key}",
                new SeriesDto { stat = "fatigue", t = kv.Value.Select(x => x.t).ToList(), values = kv.Value.Select(x => x.fatigue).ToList() })).ToList();
    }

    /// <summary>The justification text of each distribution (F3 section 2.2), shipped as StreamingAssets/distributions.json.</summary>
    public static class DistNotes
    {
        public static List<DistNote> Parse(string json)
        {
            try { return JsonConvert.DeserializeObject<List<DistNote>>(json) ?? new List<DistNote>(); }
            catch (Exception) { return new List<DistNote>(); }
        }

        public static DistNote ForPanel(IEnumerable<DistNote> notes, string panelKey) => notes?.FirstOrDefault(n => n.panels != null && n.panels.Contains(panelKey));

        /// <summary>[Datos] / [Provisional] tag from the register status (P = placeholder, D = data).</summary>
        public static string TagOf(string status)
        {
            if (string.IsNullOrEmpty(status)) return "[Provisional]";
            bool d = status.Contains("D"), p = status.Contains("P");
            return d && p ? "[Datos + Provisional]" : d ? "[Datos]" : "[Provisional]";
        }
    }
}
