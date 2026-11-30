using System.Collections.Generic;
using System.IO;
using System.Linq;
using Electoral.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    /// <summary>Chart geometry and the statistics window's data mapping (F3), from fixtures recorded from the real API.</summary>
    public class StatsTests
    {
        sealed class StatsFixture
        {
            public Dictionary<string, DistributionDto> distributions;
            public MetricsDto metrics;
            public Dictionary<string, SeriesDto> series;
        }

        static string Fx(string name) => Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", name);
        static StatsFixture Load(string n) => JsonConvert.DeserializeObject<StatsFixture>(File.ReadAllText(Fx("stats_" + n + ".json")));
        static List<DistNote> Notes() => DistNotes.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "StreamingAssets/distributions.json")));

        [Test]
        public void NiceTicks_AreRoundNumbers()
        {
            var a = Axis.Linear(0, 87, 5);
            Assert.AreEqual(0, a.Min); Assert.GreaterOrEqual(a.Max, 87);
            Assert.IsTrue(a.Ticks.All(t => (t / 20.0) % 1 == 0 || (t / 25.0) % 1 == 0 || (t / 10.0) % 1 == 0), string.Join(",", a.Ticks));
            Assert.LessOrEqual(a.Ticks.Count, 8);
            var small = Axis.Linear(0, 0.37, 4);
            Assert.AreEqual(0.4, small.Max, 1e-9);
            Assert.DoesNotThrow(() => Axis.Linear(double.NaN, double.PositiveInfinity));
            Assert.DoesNotThrow(() => Axis.Linear(5, 5));
            var log = Axis.Log(0.3, 420);
            CollectionAssert.AreEqual(new[] { 0.1, 1, 10, 100, 1000 }, log.Ticks.Select(t => System.Math.Round(t, 6)).ToArray());
            Assert.AreEqual(0.5, Axis.Log(1, 100).ToUnit(10), 1e-9);
            Assert.AreEqual("0.25", Axis.Format(0.25)); Assert.AreEqual("12", Axis.Format(12.0001));
        }

        [Test]
        public void TimeAxis_TicksEveryHalfHourOrHour_LabelledAsClockTime()
        {
            var a = TimeAxis.For(2 * 3600);
            Assert.AreEqual(1800, a.Ticks[1]);
            Assert.AreEqual("08:30", TimeAxis.Label(1800));
            Assert.AreEqual(3600, TimeAxis.For(5 * 3600).Ticks[1]);
        }

        [Test]
        public void EveryDistributionPanel_RendersHistogramKdeAndTheory_FromTheRecordedApi()
        {
            var f = Load("S7_demo_seed3_t20000");
            var notes = Notes();
            Assert.AreEqual(7, DistributionPlots.Panels.Length);
            foreach (var (key, title) in DistributionPlots.Panels)
            {
                Assert.IsTrue(f.distributions.ContainsKey(key), key);
                var p = DistributionPlots.Build(key, title, f.distributions[key], DistNotes.ForPanel(notes, key));
                Assert.IsFalse(p.IsEmpty, key + " has data");
                Assert.AreEqual(f.distributions[key].counts.Count, p.Mesh.Quads.Count, key + ": one bar per bin");
                Assert.IsTrue(p.HasKde, key + " kde");
                Assert.IsNotNull(p.Tag, key + " tag from the notes");
                Assert.IsNotNull(p.EmpiricalMean);
                // every vertex stays inside the plot
                foreach (var q in p.Mesh.Quads) { Assert.GreaterOrEqual(q.X0, -0.01f); Assert.LessOrEqual(q.X1, 1.01f); Assert.LessOrEqual(q.Y1, 1.01f); }
                foreach (var pl in p.Mesh.Polys) foreach (var pt in pl.Points) { Assert.IsFalse(float.IsNaN(pt.x) || float.IsNaN(pt.y), key); Assert.LessOrEqual(pt.y, 1.001f); }
                Assert.AreEqual(f.distributions[key].theoretical != null && f.distributions[key].theoretical.y.Any(v => v > 0), p.HasTheory, key);
            }
        }

        [Test]
        public void TheoreticalCurve_IsDashedWhenPresent_AndANoteExplainsAnAllZeroDensity()
        {
            var f = Load("S7_demo_seed3_t20000");
            var patience = DistributionPlots.Build("patience", "Paciencia", f.distributions["patience"], null);
            Assert.IsTrue(patience.HasTheory); Assert.IsTrue(patience.Mesh.Polys.Any(p => p.Dashed));
            StringAssert.Contains("gamma", patience.Subtitle);
            Assert.AreEqual(25.0, patience.TheoreticalMean.Value, 1e-9, "mean_s 1500 s = 25 min");
            var verif = DistributionPlots.Build("service_verif", "Verificación", f.distributions["service_verif"], null);
            Assert.IsFalse(verif.HasTheory, "the API sends an all-zero density for the discrete uniform");
            StringAssert.Contains("la API no entregó", verif.TheoryNote);
            Assert.AreEqual(4.5, verif.TheoreticalMean.Value, 1e-9, "uniform {2..7} min");
        }

        [Test]
        public void FewSamples_ShowAnEmptyState_NotNanOrExceptions()
        {
            var f = Load("S7_demo_seed3_t30");
            foreach (var (key, title) in DistributionPlots.Panels)
            {
                DistPlot p = null;
                Assert.DoesNotThrow(() => p = DistributionPlots.Build(key, title, f.distributions[key], null), key);
                if (f.distributions[key].n < 5) { Assert.IsTrue(p.IsEmpty, key); StringAssert.Contains("Aún no hay datos", p.Empty); Assert.AreEqual("pocos datos", p.Badge); }
            }
            Assert.IsTrue(DistributionPlots.Build("x", "x", null, null).IsEmpty);
            Assert.IsTrue(DistributionPlots.Build("x", "x", new DistributionDto { n = 3 }, null).IsEmpty);
        }

        [Test]
        public void GoodnessBadge_IsNeutralBelow30_AndHonestAboutTheMissingKsTest()
        {
            var d = new DistributionDto { n = 12, bins = new List<double> { 0, 60, 120 }, counts = new List<int> { 7, 5 } };
            Assert.AreEqual("pocos datos", DistributionPlots.Build("a", "a", d, null).Badge);
            d.n = 80; d.counts = new List<int> { 50, 30 };
            StringAssert.Contains("sin prueba KS", DistributionPlots.Build("a", "a", d, null).Badge);
        }

        [Test]
        public void LogAxisAndCountsMode_KeepEverythingInsideThePlot()
        {
            var f = Load("S7_demo_seed3_t20000");
            foreach (var logX in new[] { false, true })
                foreach (var counts in new[] { false, true })
                {
                    var p = DistributionPlots.Build("arrival_gap", "a", f.distributions["arrival_gap"], null, logX, counts);
                    Assert.IsFalse(p.IsEmpty);
                    Assert.AreEqual(logX ? AxisKind.Log : AxisKind.Linear, p.X.Kind);
                    foreach (var q in p.Mesh.Quads) { Assert.IsFalse(float.IsNaN(q.X0) || float.IsNaN(q.X1) || float.IsNaN(q.Y1)); Assert.LessOrEqual(q.Y1, 1.01f); }
                    Assert.AreEqual(counts ? "frecuencia" : "densidad (1/min)", p.YLabel);
                }
        }

        [Test]
        public void HistogramDensity_IntegratesToOne()
        {
            var f = Load("S7_demo_seed3_t20000");
            var d = f.distributions["wait"];
            var p = DistributionPlots.Build("wait", "w", d, null);
            double width = (d.bins[1] - d.bins[0]) / 60.0;
            double area = p.Mesh.Quads.Sum(q => p.Y.Max * q.Y1 * width); // bar heights are density per minute
            Assert.AreEqual(1.0, area, 0.03);
        }

        [Test]
        public void SeriesPlot_ShadesIncidentWindows_MarksNow_AndHoverGivesValues()
        {
            var f = Load("S7_demo_seed3_t20000");
            var series = new List<(string, SeriesDto)> { ("verificación", f.series["queue_verification"]), ("mampara", f.series["queue_booth"]) };
            var windows = new List<IncidentWindow> { new IncidentWindow { Kind = "list_stall", StartT = 5400, EndT = 5880 }, new IncidentWindow { Kind = "earthquake", StartT = 7200 } };
            var p = SeriesPlot.Build(series, windows, 20000, openedAt: 600);
            Assert.IsNull(p.Empty);
            Assert.AreEqual(2, p.Mesh.Quads.Count, "one shaded rectangle per incident window (an open one runs to now)");
            Assert.AreEqual(2 + 2, p.Mesh.Polys.Count, "two lines + the opening marker + the now marker");
            Assert.AreEqual(2, p.Legend.Count);
            StringAssert.Contains("verificación", SeriesPlot.Hover(series, 7200));
            StringAssert.StartsWith("10:00", SeriesPlot.Hover(series, 7200));
            Assert.IsNotNull(SeriesPlot.Build(new List<(string, SeriesDto)>(), windows, 0).Empty, "empty state, no exception");
        }

        [Test]
        public void BarPlot_AndForestPlot_Geometry()
        {
            var bars = BarPlot.Build(new List<(string, double)> { ("a", 10), ("b", 5), ("c", 0) });
            Assert.AreEqual(3, bars.Rows.Count); Assert.AreEqual(3, bars.Mesh.Quads.Count);
            Assert.Greater(bars.Mesh.Quads[0].X1, bars.Mesh.Quads[1].X1);
            Assert.DoesNotThrow(() => BarPlot.Build(new List<(string, double)>()));
            var fp = ForestPlot.Build(0.55, 0.43, 0.65);
            StringAssert.Contains("0.550", fp.Text);
            Assert.AreEqual("—", ForestPlot.Build(null, null, null).Text, "nullable fields render as a dash");
        }

        [Test]
        public void Tiles_ShowDashesForMissingNumbers_AndWorkWithAnOldS0Run()
        {
            var f = Load("S0_seed1_t20000");
            var d = new StationModel(); d.Reset(3, 2, 1);
            var tiles = StatsLogic.Tiles(f.metrics, d);
            Assert.IsFalse(tiles.Any(t => t.Label == "Mesas abiertas"), "S0 has no officials: only the available tiles");
            Assert.IsTrue(tiles.Any(t => t.Label.StartsWith("Espera")));
            var none = StatsLogic.Tiles(new MetricsDto(), d);
            Assert.IsTrue(none.Any(t => t.Value.Contains(StatsLogic.Dash)), "nullable metrics render a dash");
            Assert.DoesNotThrow(() => StatsLogic.Tiles(null, d));
            Assert.AreEqual(3, StatsLogic.UtilizationBars(f.metrics).Count);
        }

        [Test]
        public void LiveEstimate_IsHiddenWhileTheTallyIsSecret()
        {
            var f = Load("S7_demo_seed3_t20000");
            Assert.IsFalse(StatsLogic.PHat(f.metrics).p.HasValue, "mid-day: result not revealed");
            Assert.AreEqual("disponible al cierre", StatsLogic.PHatNote(f.metrics));
            var m = JsonConvert.DeserializeObject<MetricsDto>("{\"result\":{\"revealed\":true,\"p_hat\":0.55,\"ci95\":[0.43,0.65]}}");
            var (p, lo, hi) = StatsLogic.PHat(m);
            Assert.AreEqual(0.55, p.Value); Assert.AreEqual(0.43, lo.Value); Assert.AreEqual(0.65, hi.Value);
        }

        [Test]
        public void Little_EventRows_BehaviorRows_AndOfficialRows_FromRealMetrics()
        {
            var f = Load("S7_demo_seed3_t20000");
            var little = StatsLogic.Little(f.metrics);
            Assert.AreEqual(3, little.Count);
            Assert.IsTrue(little.All(l => l.ok), "Little's law holds exactly in this discretisation");
            var ev = StatsLogic.EventRows(f.metrics);
            Assert.IsTrue(ev.Any(r => r.label.StartsWith("Sismos") && r.value == "1"));
            Assert.IsTrue(ev.Any(r => r.label.StartsWith("Fallas") && r.value.Contains("8")));
            Assert.IsTrue(StatsLogic.BehaviorRows(f.metrics).Any(r => r.label == "No se forman" && r.value > 0));
            var off = StatsLogic.OfficialRows(f.metrics);
            Assert.AreEqual(7, off.Count);
            Assert.IsTrue(off.All(o => o.Busy >= 0 && o.Busy <= 1 && o.Fatigue >= 0 && o.Fatigue <= 1));
            Assert.IsNotEmpty(StatsLogic.MessagesByKind(f.metrics, new StationModel()));
            Assert.AreEqual(0, StatsLogic.EventRows(null).Count);
        }

        [Test]
        public void OfficialLog_SamplesOncePerMinute_AndBuildsFatigueSeries()
        {
            var f = Load("S7_demo_seed3_t20000");
            var log = new OfficialLog();
            log.Add(0, f.metrics); log.Add(10, f.metrics); log.Add(70, f.metrics); log.Add(130, f.metrics);
            Assert.AreEqual(3, log.Samples.Values.First().Count, "the sample at t=10 is skipped");
            var s = log.FatigueSeries();
            Assert.AreEqual(7, s.Count);
            StringAssert.Contains("PRES", s[0].label);
            log.Clear(); Assert.AreEqual(0, log.Samples.Count);
        }

        [Test]
        public void JustificationNotes_CoverEveryComponentOfTheApiRegister_AndEveryPanel()
        {
            var notes = Notes();
            Assert.Greater(notes.Count, 15);
            foreach (var (key, _) in DistributionPlots.Panels)
            {
                var n = DistNotes.ForPanel(notes, key);
                Assert.IsNotNull(n, "no justification for the panel " + key);
                Assert.IsNotEmpty(n.justification); Assert.IsNotEmpty(n.tag);
            }
            Assert.AreEqual("[Provisional]", DistNotes.ForPanel(notes, "service_booth").tag);
            Assert.AreEqual("[Resultado]", DistNotes.ForPanel(notes, "wait").tag);
            // F3 acceptance 4: cross-check against the API's own register output (docs/distributions.md), when the repo is there
            var md = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../TC2008B.CH.api/model/docs/distributions.md"));
            if (!File.Exists(md)) { UnityEngine.Debug.LogWarning("API repo not found next to this one: register cross-check skipped"); return; }
            var comps = File.ReadAllLines(md).Where(l => l.StartsWith("| ") && !l.StartsWith("| Component") && !l.StartsWith("|---"))
                .Select(l => l.Split('|')[1].Trim()).ToList();
            Assert.Greater(comps.Count, 15);
            foreach (var c in comps) Assert.IsTrue(notes.Any(n => n.component == c), "the register lists '" + c + "' but distributions.json does not");
            foreach (var n in notes.Where(n => n.tag != "[Resultado]")) Assert.IsTrue(comps.Contains(n.component), "stale note: " + n.component);
        }

        [Test]
        public void ArrivalsPer30Minutes_SumTheMinuteSeries_AndConserveTheTotal()
        {
            var f = Load("S7_demo_seed3_t20000");
            var s = f.series["arrivals"];
            var b = ColumnPlot.Buckets(s, 1800);
            Assert.AreEqual(s.values.Sum(), b.Sum(), 1e-9);
            Assert.AreEqual(s.t.Last() / 1800 + 1, b.Count);
            var plot = ColumnPlot.Build(b, 1800);
            Assert.AreEqual(b.Count, plot.Mesh.Quads.Count);
            Assert.AreEqual(0, ColumnPlot.Buckets(null, 1800).Count);
            Assert.DoesNotThrow(() => ColumnPlot.Build(new List<double>(), 1800));
        }

        [Test]
        public void ValidationRows_ReadAsPlainText()
        {
            var r = new ValidationRow { quantity = "turnout", real = 0.62, simulated = 0.6, ci95 = new List<double?> { 0.55, 0.65 }, within_ci = true };
            StringAssert.Contains("dentro del IC", StatsLogic.ValidationRowText(r));
            r.within_ci = false; StringAssert.Contains("FUERA", StatsLogic.ValidationRowText(r));
            r.by_construction = true; StringAssert.Contains("por construcción", StatsLogic.ValidationRowText(r));
            Assert.DoesNotThrow(() => StatsLogic.ValidationRowText(new ValidationRow()));
        }

        [Test]
        public void IncidentHistory_FromEvents_HasStartAndEnd()
        {
            var f = JsonConvert.DeserializeObject<StepResult>(File.ReadAllText(Fx("S7_demo_seed3.json")).Contains("all_events") ? JObject.Parse(File.ReadAllText(Fx("S7_demo_seed3.json")))["all_events"].ToString() : "{}");
            var m = new StationModel(); m.Reset(6, 2, 1);
            foreach (var e in f.events) m.Apply(e);
            Assert.IsTrue(m.IncidentHistory.Any(w => w.Kind == "list_stall" && w.EndT.HasValue && w.EndT > w.StartT));
            Assert.IsTrue(m.IncidentHistory.Any(w => w.Kind == "earthquake"));
            Assert.GreaterOrEqual(m.OpenedT, 0);
        }
    }
}
