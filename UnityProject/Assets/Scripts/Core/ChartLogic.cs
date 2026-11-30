using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Electoral.Core
{
    // Pure geometry and data mapping of the chart kit (F3 section 3). Unity draws the result: a chart is one mesh made
    // from the quads and polylines below, in unit plot coordinates (x right, y up, both 0..1). Never computes a
    // distribution: histogram, KDE and theoretical density all come from the API.

    public readonly struct Rgba
    {
        public readonly byte R, G, B, A;
        public Rgba(byte r, byte g, byte b, byte a = 255) { R = r; G = g; B = b; A = a; }
        public Rgba WithAlpha(byte a) => new Rgba(R, G, B, a);
    }

    /// <summary>Okabe-Ito colorblind-safe palette; series are told apart by color and by direct labels.</summary>
    public static class Palette
    {
        public static readonly Rgba Blue = new Rgba(0, 114, 178), Orange = new Rgba(230, 159, 0), Green = new Rgba(0, 158, 115),
            Vermillion = new Rgba(213, 94, 0), Purple = new Rgba(204, 121, 167), Sky = new Rgba(86, 180, 233), Yellow = new Rgba(240, 228, 66),
            Grey = new Rgba(140, 146, 154), Grid = new Rgba(255, 255, 255, 28), Text = new Rgba(235, 238, 242);
        public static readonly Rgba[] Series = { Blue, Orange, Green, Vermillion, Purple, Sky, Yellow, Grey };
    }

    public sealed class Quad { public float X0, Y0, X1, Y1; public Rgba Color; }

    public sealed class Poly
    {
        public readonly List<(float x, float y)> Points = new List<(float, float)>();
        public float WidthPx = 2f;
        public Rgba Color;
        public bool Dashed;
    }

    public sealed class ChartMesh
    {
        public readonly List<Quad> Quads = new List<Quad>();
        public readonly List<Poly> Polys = new List<Poly>();
        public void Rect(float x0, float y0, float x1, float y1, Rgba c) => Quads.Add(new Quad { X0 = Math.Min(x0, x1), Y0 = Math.Min(y0, y1), X1 = Math.Max(x0, x1), Y1 = Math.Max(y0, y1), Color = c });
        public Poly Line(IEnumerable<(float x, float y)> pts, Rgba c, float widthPx = 2f, bool dashed = false)
        {
            var p = new Poly { Color = c, WidthPx = widthPx, Dashed = dashed };
            p.Points.AddRange(pts);
            Polys.Add(p);
            return p;
        }
        public int VertexBudget => Quads.Count * 4 + Polys.Sum(p => Math.Max(0, p.Points.Count - 1) * 4 * (p.Dashed ? 2 : 1));
    }

    public enum AxisKind { Linear, Log }

    /// <summary>A value axis: maps data to 0..1 and picks nice ticks (1, 2, 5 times a power of ten).</summary>
    public sealed class Axis
    {
        public double Min, Max;
        public AxisKind Kind;
        public readonly List<double> Ticks = new List<double>();

        public double ToUnit(double v)
        {
            if (Kind == AxisKind.Log)
            {
                double lo = Math.Log10(Math.Max(Min, 1e-12)), hi = Math.Log10(Math.Max(Max, Min * 1.0001));
                return hi - lo < 1e-12 ? 0 : (Math.Log10(Math.Max(v, Min)) - lo) / (hi - lo);
            }
            return Max - Min < 1e-12 ? 0 : (v - Min) / (Max - Min);
        }

        public bool Contains(double v) => v >= Min - 1e-9 && v <= Max + 1e-9;

        public static double NiceStep(double range, int target)
        {
            if (range <= 0) return 1;
            double raw = range / Math.Max(1, target), mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), f = raw / mag;
            double nice = f < 1.5 ? 1 : f < 3 ? 2 : f < 7 ? 5 : 10;
            return nice * mag;
        }

        /// <summary>Linear axis from 0 (or the data minimum) up to a rounded maximum with about <paramref name="target"/> ticks.</summary>
        public static Axis Linear(double dataMin, double dataMax, int target = 5, bool zeroBased = true)
        {
            if (double.IsNaN(dataMin) || double.IsNaN(dataMax) || double.IsInfinity(dataMax)) { dataMin = 0; dataMax = 1; }
            if (zeroBased && dataMin > 0) dataMin = 0;
            if (dataMax <= dataMin) dataMax = dataMin + 1;
            double step = NiceStep(dataMax - dataMin, target);
            var a = new Axis { Kind = AxisKind.Linear, Min = Math.Floor(dataMin / step) * step, Max = Math.Ceiling(dataMax / step) * step };
            for (double t = a.Min; t <= a.Max + step * 1e-6; t += step) a.Ticks.Add(Math.Round(t / step) * step);
            return a;
        }

        /// <summary>Log axis over [min, max] (both positive) with a tick at every power of ten.</summary>
        public static Axis Log(double dataMin, double dataMax)
        {
            dataMin = Math.Max(dataMin, 1e-6); if (dataMax <= dataMin) dataMax = dataMin * 10;
            double lo = Math.Floor(Math.Log10(dataMin)), hi = Math.Ceiling(Math.Log10(dataMax));
            if (hi <= lo) hi = lo + 1;
            var a = new Axis { Kind = AxisKind.Log, Min = Math.Pow(10, lo), Max = Math.Pow(10, hi) };
            for (double e = lo; e <= hi; e++) a.Ticks.Add(Math.Pow(10, e));
            return a;
        }

        public static string Format(double v)
        {
            double a = Math.Abs(v);
            string s = a >= 100 || Math.Abs(v - Math.Round(v)) < 1e-9 ? v.ToString("0", CultureInfo.InvariantCulture)
                : a >= 10 ? v.ToString("0.#", CultureInfo.InvariantCulture) : a >= 1 ? v.ToString("0.##", CultureInfo.InvariantCulture) : v.ToString("0.###", CultureInfo.InvariantCulture);
            return s;
        }
    }

    /// <summary>Ticks of a day axis in seconds since opening: every 30 min, 1 h or 2 h, labelled as clock time.</summary>
    public static class TimeAxis
    {
        public static Axis For(double maxSeconds)
        {
            double step = maxSeconds <= 3 * 3600 ? 1800 : maxSeconds <= 8 * 3600 ? 3600 : 7200;
            var a = new Axis { Kind = AxisKind.Linear, Min = 0, Max = Math.Max(step, Math.Ceiling(maxSeconds / step) * step) };
            for (double t = 0; t <= a.Max + 1; t += step) a.Ticks.Add(t);
            return a;
        }
        public static string Label(double seconds) => Narrator.ClockText((int)seconds);
    }

    /// <summary>One small-multiple panel of the Distribuciones tab: everything the view needs, no Unity types.</summary>
    public sealed class DistPlot
    {
        public string Key, Title, Subtitle, Badge, Empty, TheoryNote;
        public int N;
        public Axis X, Y;
        public string XLabel = "min", YLabel;
        public ChartMesh Mesh = new ChartMesh();
        public double? EmpiricalMean, TheoreticalMean;   // minutes
        public bool HasKde, HasTheory;
        public string Tag;                                // [Datos] / [Provisional] from the justification notes
        public bool IsEmpty => Empty != null;
    }

    public sealed class DistNote { public string key, component, distribution, justification, status, validation, tag; public string[] panels; }

    public static class DistributionPlots
    {
        public const int MinSamples = 5, GoodnessSamples = 30;

        public static readonly (string key, string title)[] Panels =
        {
            ("arrival_gap", "Intervalo entre llegadas"), ("wait", "Espera en fila"), ("time_in_station", "Tiempo en la casilla"),
            ("service_verif", "Verificación (servicio)"), ("service_booth", "Mampara (servicio)"), ("service_urn", "Urna (servicio)"),
            ("patience", "Paciencia"),
        };

        /// <summary>
        /// Builds a panel from an API distribution. Seconds become minutes; densities become "per minute"; the histogram is
        /// in density units (or counts, with the curves scaled to expected counts per bin). Log x clamps zeros.
        /// </summary>
        public static DistPlot Build(string key, string title, DistributionDto d, DistNote note, bool logX = false, bool counts = false)
        {
            var p = new DistPlot { Key = key, Title = title, N = d?.n ?? 0, Tag = note?.tag };
            p.YLabel = counts ? "frecuencia" : "densidad (1/min)";
            if (d == null || d.n < MinSamples || d.counts == null || d.counts.Count == 0 || d.bins == null || d.bins.Count != d.counts.Count + 1)
            {
                p.Empty = $"Aún no hay datos suficientes (n = {d?.n ?? 0}, hacen falta {MinSamples})";
                p.Badge = "pocos datos";
                return p;
            }
            var bins = d.bins.Select(b => b / 60.0).ToList();
            double width = bins[1] - bins[0];
            var heights = d.counts.Select(c => counts ? c : c / (d.n * width)).ToList();
            double curveScale = counts ? d.n * width : 1.0;            // API densities are per second: *60 = per minute

            var kdeX = d.kde?.x?.Select(v => v / 60.0).ToList() ?? new List<double>();
            var kdeY = d.kde?.y?.Select(v => v * 60.0 * curveScale).ToList() ?? new List<double>();
            bool hasTheory = d.theoretical != null && d.theoretical.x != null && d.theoretical.x.Count > 1 && d.theoretical.y != null && d.theoretical.y.Any(v => v > 1e-12);
            var thX = hasTheory ? d.theoretical.x.Select(v => v / 60.0).ToList() : new List<double>();
            var thY = hasTheory ? d.theoretical.y.Select(v => v * 60.0 * curveScale).ToList() : new List<double>();

            double xMax = Math.Max(bins[bins.Count - 1], hasTheory ? thX[thX.Count - 1] : 0);
            double xMin = Math.Max(0, Math.Min(bins[0], hasTheory ? thX[0] : bins[0]));
            double yMax = Math.Max(heights.Max(), Math.Max(kdeY.Count > 0 ? kdeY.Max() : 0, hasTheory ? thY.Max() : 0));
            if (logX)
            {
                double minPos = bins.Where(b => b > 0).DefaultIfEmpty(0.01).Min();
                p.X = Axis.Log(Math.Min(minPos, hasTheory ? thX.Where(v => v > 0).DefaultIfEmpty(minPos).Min() : minPos), xMax);
            }
            else p.X = Axis.Linear(xMin, xMax, 5, zeroBased: true);
            p.Y = Axis.Linear(0, yMax * 1.05, 4);

            var c = Palette.Blue.WithAlpha(150);
            for (int i = 0; i < heights.Count; i++)
            {
                double x0 = bins[i], x1 = bins[i + 1];
                if (logX) { if (x1 <= p.X.Min) continue; x0 = Math.Max(x0, p.X.Min); }
                p.Mesh.Rect((float)p.X.ToUnit(x0) + 0.002f, 0f, (float)p.X.ToUnit(x1) - 0.002f, (float)Math.Min(1.0, p.Y.ToUnit(heights[i])), c);
            }
            IEnumerable<(float, float)> Curve(List<double> xs, List<double> ys) =>
                xs.Zip(ys, (x, y) => (x, y)).Where(t => t.x >= p.X.Min - 1e-9 && t.x <= p.X.Max + 1e-9 && (!logX || t.x > 0))
                  .Select(t => ((float)p.X.ToUnit(t.x), (float)Math.Min(1.0, p.Y.ToUnit(t.y))));
            if (kdeX.Count > 1 && kdeX.Count == kdeY.Count) { p.Mesh.Line(Curve(kdeX, kdeY), Palette.Orange, 2.5f); p.HasKde = true; }
            if (hasTheory) { p.Mesh.Line(Curve(thX, thY), Palette.Vermillion, 2.5f, dashed: true); p.HasTheory = true; }

            p.EmpiricalMean = bins.Zip(d.counts, (b, c2) => (b + width / 2) * c2).Sum() / d.n;   // from the histogram: an approximation
            p.TheoreticalMean = TheoreticalMeanMinutes(d.theoretical);
            p.Subtitle = d.theoretical == null ? "sin densidad teórica en el modelo" : TheoryText(d.theoretical);
            if (d.theoretical != null && !hasTheory) p.TheoryNote = "la API no entregó la curva (densidad nula): se indican nombre y parámetros";
            p.Badge = d.n < GoodnessSamples ? "pocos datos" : "sin prueba KS (la API no la entrega)";
            return p;
        }

        public static string TheoryText(TheoreticalDto t)
        {
            if (t == null) return "";
            string ps = t.@params == null ? "" : string.Join(", ", t.@params.Properties().Select(pr => $"{PrettyParam(pr.Name)} = {Axis.Format((double)pr.Value)}"));
            return string.IsNullOrEmpty(ps) ? t.name : $"{t.name} ({ps})";
        }

        static string PrettyParam(string name) => name == "mean_s" ? "media (s)" : name == "shape" ? "k" : name;

        /// <summary>Theoretical mean in minutes when the parameters make it unambiguous; null otherwise (nothing is guessed).</summary>
        public static double? TheoreticalMeanMinutes(TheoreticalDto t)
        {
            if (t?.@params == null) return null;
            var ps = t.@params;
            if (ps["mean_s"] != null) return (double)ps["mean_s"] / 60.0;
            if (t.name != null && t.name.StartsWith("uniform") && ps["min"] != null && ps["max"] != null) return ((double)ps["min"] + (double)ps["max"]) / 2.0; // min/max are in minutes in the API
            return null;
        }
    }

    /// <summary>Line chart of the time series (F3 section 2.3) with shaded incident windows and a "now" marker.</summary>
    public sealed class SeriesPlot
    {
        public ChartMesh Mesh = new ChartMesh();
        public Axis X, Y;
        public readonly List<(string label, Rgba color, float lastY)> Legend = new List<(string, Rgba, float)>();
        public string Empty;

        public static SeriesPlot Build(IList<(string label, SeriesDto s)> series, IList<IncidentWindow> windows, double nowSeconds, double? openedAt = null, double horizon = 0)
        {
            var p = new SeriesPlot();
            var valid = series.Where(s => s.s != null && s.s.t != null && s.s.t.Count > 1 && s.s.values.Count == s.s.t.Count).ToList();
            if (valid.Count == 0) { p.Empty = "Aún no hay serie (la API entrega un punto por minuto simulado)"; p.X = TimeAxis.For(3600); p.Y = Axis.Linear(0, 1); return p; }
            double tMax = Math.Max(horizon, Math.Max(nowSeconds, valid.Max(s => s.s.t.Last())));
            p.X = TimeAxis.For(tMax);
            p.Y = Axis.Linear(0, Math.Max(1e-9, valid.Max(s => s.s.values.Max())) * 1.1, 4);
            foreach (var w in windows)
            {
                double end = w.EndT ?? nowSeconds;
                var c = w.Kind == "earthquake" ? Palette.Vermillion.WithAlpha(55) : Palette.Orange.WithAlpha(40);
                p.Mesh.Rect((float)p.X.ToUnit(w.StartT), 0, (float)p.X.ToUnit(Math.Min(end, p.X.Max)), 1, c);
            }
            if (openedAt.HasValue && openedAt.Value > 0) p.Mesh.Line(new[] { ((float)p.X.ToUnit(openedAt.Value), 0f), ((float)p.X.ToUnit(openedAt.Value), 1f) }, Palette.Green, 1.5f, dashed: true);
            int i = 0;
            foreach (var (label, s) in valid)
            {
                var col = Palette.Series[i++ % Palette.Series.Length];
                p.Mesh.Line(s.t.Zip(s.values, (t, v) => ((float)p.X.ToUnit(t), (float)Math.Min(1.0, p.Y.ToUnit(v)))), col, 2f);
                p.Legend.Add((label, col, (float)Math.Min(1.0, p.Y.ToUnit(s.values.Last()))));
            }
            if (nowSeconds > 0) p.Mesh.Line(new[] { ((float)p.X.ToUnit(nowSeconds), 0f), ((float)p.X.ToUnit(nowSeconds), 1f) }, Palette.Text.WithAlpha(160), 1.5f);
            return p;
        }

        /// <summary>Value of every series at the time nearest to <paramref name="seconds"/> (hover tooltip).</summary>
        public static string Hover(IList<(string label, SeriesDto s)> series, double seconds)
        {
            var parts = new List<string>();
            foreach (var (label, s) in series)
            {
                if (s?.t == null || s.t.Count == 0) continue;
                int best = 0;
                for (int i = 1; i < s.t.Count; i++) if (Math.Abs(s.t[i] - seconds) < Math.Abs(s.t[best] - seconds)) best = i;
                parts.Add($"{label} {Axis.Format(Math.Round(s.values[best], 2))}");
            }
            return $"{Narrator.ClockText((int)seconds)}  " + string.Join(" · ", parts);
        }
    }

    /// <summary>Horizontal bars with direct value labels (messages by kind, utilization, official busy fraction).</summary>
    public sealed class BarPlot
    {
        public ChartMesh Mesh = new ChartMesh();
        public Axis Axis;
        public readonly List<(string label, double value, float y0, float y1)> Rows = new List<(string, double, float, float)>();

        public static BarPlot Build(IList<(string label, double value)> data, double? fixedMax = null)
        {
            var p = new BarPlot();
            double max = fixedMax ?? (data.Count == 0 ? 1 : data.Max(d => d.value));
            p.Axis = Axis.Linear(0, Math.Max(max, 1e-9) * (fixedMax.HasValue ? 1 : 1.05), 4);
            int n = Math.Max(1, data.Count);
            float h = 1f / n;
            for (int i = 0; i < data.Count; i++)
            {
                float y1 = 1f - i * h, y0 = y1 - h * 0.78f;
                p.Mesh.Rect(0, y0, (float)Math.Min(1.0, p.Axis.ToUnit(data[i].value)), y1 - h * 0.1f, Palette.Series[0]);
                p.Rows.Add((data[i].label, data[i].value, y0, y1));
            }
            return p;
        }
    }

    /// <summary>Estimate with its interval (F3 section 2.1, forest-plot style); the reference line is the null value.</summary>
    public sealed class ForestPlot
    {
        public ChartMesh Mesh = new ChartMesh();
        public Axis Axis;
        public string Text;

        public static ForestPlot Build(double? point, double? lo, double? hi, double reference = 0.5)
        {
            var p = new ForestPlot { Axis = Axis.Linear(0, 1, 5) };
            p.Mesh.Line(new[] { ((float)p.Axis.ToUnit(reference), 0f), ((float)p.Axis.ToUnit(reference), 1f) }, Palette.Grey, 1.5f, dashed: true);
            if (!point.HasValue || !lo.HasValue || !hi.HasValue) { p.Text = "—"; return p; }
            float y = 0.5f;
            p.Mesh.Line(new[] { ((float)p.Axis.ToUnit(lo.Value), y), ((float)p.Axis.ToUnit(hi.Value), y) }, Palette.Blue, 3f);
            p.Mesh.Line(new[] { ((float)p.Axis.ToUnit(lo.Value), y - 0.18f), ((float)p.Axis.ToUnit(lo.Value), y + 0.18f) }, Palette.Blue, 2f);
            p.Mesh.Line(new[] { ((float)p.Axis.ToUnit(hi.Value), y - 0.18f), ((float)p.Axis.ToUnit(hi.Value), y + 0.18f) }, Palette.Blue, 2f);
            float px = (float)p.Axis.ToUnit(point.Value);
            p.Mesh.Rect(px - 0.012f, y - 0.2f, px + 0.012f, y + 0.2f, Palette.Orange);
            p.Text = $"{point.Value.ToString("0.000", CultureInfo.InvariantCulture)}  [{lo.Value.ToString("0.000", CultureInfo.InvariantCulture)}, {hi.Value.ToString("0.000", CultureInfo.InvariantCulture)}]";
            return p;
        }
    }

    /// <summary>Vertical columns (arrivals per 30 minutes): x is the bucket index, y the value.</summary>
    public sealed class ColumnPlot
    {
        public ChartMesh Mesh = new ChartMesh();
        public Axis X, Y;

        /// <summary>Sums a per-minute series into buckets of <paramref name="bucketSeconds"/> (the API gives one point per minute).</summary>
        public static List<double> Buckets(SeriesDto s, int bucketSeconds)
        {
            var sums = new List<double>();
            if (s?.t == null || s.t.Count == 0 || s.values.Count != s.t.Count) return sums;
            int n = s.t.Last() / bucketSeconds + 1;
            for (int i = 0; i < n; i++) sums.Add(0);
            for (int i = 0; i < s.t.Count; i++) sums[Math.Min(n - 1, s.t[i] / bucketSeconds)] += s.values[i];
            return sums;
        }

        public static ColumnPlot Build(IList<double> values, int bucketSeconds)
        {
            var p = new ColumnPlot();
            p.X = TimeAxis.For(Math.Max(1, values.Count) * (double)bucketSeconds);
            p.Y = Axis.Linear(0, values.Count == 0 ? 1 : values.Max() * 1.1, 4);
            for (int i = 0; i < values.Count; i++)
            {
                float x0 = (float)p.X.ToUnit(i * (double)bucketSeconds) + 0.004f, x1 = (float)p.X.ToUnit((i + 1) * (double)bucketSeconds) - 0.004f;
                p.Mesh.Rect(x0, 0, x1, (float)Math.Min(1.0, p.Y.ToUnit(values[i])), Palette.Sky.WithAlpha(200));
            }
            return p;
        }
    }

    public sealed class IncidentWindow { public string Kind; public int StartT; public int? EndT; }
}
