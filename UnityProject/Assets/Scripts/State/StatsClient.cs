using System;
using System.Collections;
using System.Collections.Generic;
using Electoral.Core;
using UnityEngine;

namespace Electoral.State
{
    /// <summary>
    /// Fetches what the statistics window shows (F3 section 3): /sim/distributions and /sim/series every 2 s of wall time
    /// while the window is open and the simulation runs, once more at the end, plus the report at the end. The API owns the
    /// numbers (nothing is computed here). Requests go through the controller's network loop, one at a time, so they never
    /// overlap a step; data may be a little stale. Metrics come from <see cref="SimController.Metrics"/>.
    /// </summary>
    public sealed class StatsClient : MonoBehaviour
    {
        public static readonly string[] AllSeries =
        {
            "arrivals", "wait_p50", "queue_verification", "queue_booth", "queue_urn",
            "utilization_verification", "utilization_booth", "utilization_urn",
        };

        public const int Bins = 20;

        SimController sim;
        public bool Wanted { get; set; }
        /// <summary>Series to refresh now (the open tab asks for its own); empty = all.</summary>
        public HashSet<string> SeriesNeeded { get; } = new HashSet<string>();
        public Dictionary<string, DistributionDto> Distributions { get; private set; } = new Dictionary<string, DistributionDto>();
        public Dictionary<string, SeriesDto> Series { get; } = new Dictionary<string, SeriesDto>();
        public ReportDto Report { get; private set; }
        public ValidationCard Validation { get; private set; }
        public string ValidationError { get; private set; }
        public bool ValidationLoading { get; private set; }
        public readonly OfficialLog Officials = new OfficialLog();
        /// <summary>Bumped whenever new data arrives (the window redraws on change, not every frame).</summary>
        public int Version { get; private set; }
        public string LastError { get; private set; }

        float next;
        bool pending, finalDone;
        MetricsDto lastMetrics;

        public void Init(SimController sim)
        {
            this.sim = sim;
            sim.RunStarted += Clear;
        }

        void OnDestroy() { if (sim != null) sim.RunStarted -= Clear; }

        void Clear()
        {
            Distributions = new Dictionary<string, DistributionDto>(); Series.Clear(); Report = null; Validation = null; ValidationError = null;
            Officials.Clear(); finalDone = false; Version++;
        }

        void Update()
        {
            if (sim == null || !sim.HasRun) return;
            if (sim.Metrics != null && !ReferenceEquals(sim.Metrics, lastMetrics)) { lastMetrics = sim.Metrics; Officials.Add(sim.Metrics.clock_s, sim.Metrics); }
            if (!Wanted || pending || !sim.Connected || Time.unscaledTime < next) return;
            bool running = !sim.Ingest.Finished;
            bool needFinal = sim.DisplayFinished && !finalDone;
            if (!running && !needFinal && Distributions.Count > 0) return;
            next = Time.unscaledTime + 2f;
            pending = true;
            sim.RequestTask(Fetch);
        }

        IEnumerator Fetch()
        {
            bool final = sim.DisplayFinished;
            yield return sim.Api.Distributions(Bins, d => { Distributions = d; Version++; }, f => LastError = f.ToString());
            foreach (var stat in AllSeries)
            {
                if (SeriesNeeded.Count > 0 && !SeriesNeeded.Contains(stat) && Series.ContainsKey(stat)) continue;
                yield return sim.Api.Series(stat, null, s => { Series[stat] = s; Version++; }, f => LastError = f.ToString());
            }
            if (final && Report == null)
                yield return sim.Api.Report(r => { Report = r; Version++; }, f => { if (f.Status != 409) LastError = f.ToString(); });
            if (final) finalDone = true;
            pending = false;
        }

        /// <summary>The validation card runs replications on the server, so it is requested on demand (404 without a profile).</summary>
        public void LoadValidation()
        {
            if (ValidationLoading || sim == null) return;
            ValidationLoading = true; ValidationError = null;
            sim.RequestTask(ValidationTask);
        }

        IEnumerator ValidationTask()
        {
            yield return sim.Api.Validation(10, v => { Validation = v; Version++; },
                f => { ValidationError = f.Status == 404 ? "sin perfil de calibración cargado (no hay datos reales que comparar)" : f.ToString(); Version++; });
            ValidationLoading = false;
        }
    }
}
