using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Electoral.Api;
using Electoral.Core;
using UnityEngine;

namespace Electoral.State
{
    public enum RunState { Connecting, Paused, Running, Closed }

    /// <summary>
    /// Owns the connection to the API and the playback pipeline:
    /// API -> ingest model + EventBuffer -> (display clock) -> display model -> views.
    /// Unity drives the simulation clock (POST /sim/step), staying a little ahead of the display clock.
    /// </summary>
    public sealed class SimController : MonoBehaviour
    {
        [Header("API")]
        [SerializeField] string baseUrl = "http://127.0.0.1:5000";
        [SerializeField, Min(1)] float networkHz = 10f;
        [SerializeField, Tooltip("How many real seconds the server runs ahead of the display clock")] float leadSeconds = 1f;
        [SerializeField] float reconcileEverySeconds = 5f;
        [SerializeField] float metricsEverySeconds = 2f;

        [Header("Run")]
        [SerializeField] string defaultScenario = "";
        [SerializeField, Tooltip("-1 = let the server pick")] long defaultSeed = -1;
        [SerializeField] bool autoStart = true;
        [SerializeField] float defaultSpeed = 60f;

        public float ReconcileEverySeconds { get => reconcileEverySeconds; set => reconcileEverySeconds = value; }

        public static readonly float[] SpeedSteps = { 1f, 10f, 60f, 300f };

        public ApiClient Api { get; private set; }
        public StationModel Ingest { get; } = new StationModel();
        public StationModel Display { get; } = new StationModel();
        public EventBuffer Buffer { get; } = new EventBuffer();
        public DisplayClock Clock { get; } = new DisplayClock();

        public bool Connected { get; private set; }
        public bool HasRun { get; private set; }
        public bool Playing { get; private set; }
        public string Scenario { get; private set; } = "";
        public long Seed { get; private set; }
        public int TotalVoters { get; private set; }
        public List<string> Scenarios { get; } = new List<string>();
        /// <summary>Lane of each voter in per-desk mode (snapshots + events), see <see cref="LaneBook"/>.</summary>
        public LaneBook Lanes { get; } = new LaneBook();
        /// <summary>The run uses one lane per desk (agents.queue_discipline == per_desk).</summary>
        public bool PerDesk { get; private set; }
        /// <summary>The effective config of the current run (from the reset response); null before the first reset.</summary>
        public Newtonsoft.Json.Linq.JObject Config { get; private set; }
        public string ResumePolicy => (string)Config?["earthquake_response"]?["resume_policy"];
        public MetricsDto Metrics { get; private set; }
        public MetricsDto FinalMetrics { get; private set; }
        public string LastError { get; private set; } = "";
        public float Speed => (float)Clock.Speed;

        // reconciliation bookkeeping (acceptance criterion: scene always matches /sim/state)
        public int ReconcileChecks { get; private set; }
        public int ReconcileMismatches { get; private set; }
        public string LastMismatch { get; private set; } = "";

        /// <summary>Display model finished: all events played and the server says the day is over.</summary>
        public bool DisplayFinished => HasRun && Ingest.Finished && Buffer.Count == 0 && Clock.Time >= Ingest.ClockS;
        public RunState State => !Connected && !HasRun ? RunState.Connecting
            : DisplayFinished ? RunState.Closed : Playing ? RunState.Running : RunState.Paused;
        public double DisplayTime => Clock.Time;

        /// <summary>A display event was just applied to <see cref="Display"/>.</summary>
        public event Action<SimEvent> DisplayEvent;
        /// <summary>The scene must be rebuilt from <see cref="Display"/> (reset, resync, mismatch).</summary>
        public event Action SceneResync;
        /// <summary>A brand-new run started (clear any per-run view state).</summary>
        public event Action RunStarted;

        readonly Queue<Snapshot> pending = new Queue<Snapshot>();
        bool resetRequested;
        string resetScenario; long? resetSeed; bool resetPlay;
        bool needResume;
        bool finalFetched;

        void Awake()
        {
            Api = new ApiClient(baseUrl);
            Clock.Speed = defaultSpeed;
            Clock.Paused = true;
            Application.runInBackground = true;
        }

        void OnEnable() { StartCoroutine(NetLoop()); }

        // ------------------------------------------------------------------ UI-facing commands

        public void Play() { if (HasRun && !Ingest.Finished) Playing = true; }
        public void Pause() { Playing = false; }
        public void TogglePlay() { if (Playing) Pause(); else Play(); }

        public void SetSpeed(float speed) { Clock.Speed = Mathf.Max(0.1f, speed); }
        public void SpeedUp() => SetSpeed(Playback.StepSpeed(SpeedSteps, Speed, +1));
        public void SlowDown() => SetSpeed(Playback.StepSpeed(SpeedSteps, Speed, -1));

        /// <summary>Skips a quiet stretch: moves the display clock to the next notable buffered event, else to the server clock.</summary>
        public bool JumpToNextEvent()
        {
            if (!HasRun) return false;
            if (Buffer.TryFindNext(Playback.IsNotable, Clock.Time, out var t)) { Clock.Time = t; return true; }
            if (Ingest.ClockS > Clock.Time + 1) { Clock.Time = Ingest.ClockS; return true; }
            return false;
        }

        readonly Queue<Func<IEnumerator>> tasks = new Queue<Func<IEnumerator>>();
        /// <summary>Runs a read-only network task (statistics polling) between steps, never concurrently with one.</summary>
        public void RequestTask(Func<IEnumerator> task) { if (tasks.Count < 4) tasks.Enqueue(task); }

        sealed class InjectRequest { public string Name; public JObject Params; public Action<string> Done; }
        readonly Queue<InjectRequest> injects = new Queue<InjectRequest>();

        /// <summary>Injects an event on the next network turn (never concurrently with a step). The callback gets a one-line result.</summary>
        public void RequestInject(string eventName, JObject parameters, Action<string> done)
        {
            if (!HasRun || Ingest.Finished) { done?.Invoke("la simulación ya terminó"); return; }
            injects.Enqueue(new InjectRequest { Name = eventName, Params = parameters, Done = done });
        }

        IEnumerator DoInject(InjectRequest req)
        {
            StepResult r = null; string err = null;
            yield return Api.Inject(req.Name, req.Params, x => r = x, f => err = f.Status == 409 ? "la simulación ya terminó" : f.ToString());
            if (r == null) { req.Done?.Invoke("error: " + err); yield break; }
            Ingest.ClockS = Math.Max(Ingest.ClockS, r.clock_s);
            foreach (var e in r.events) Ingest.Apply(e);
            Ingest.Open = r.open; Ingest.Finished = r.finished;
            Buffer.Ingest(r.events);
            if (Buffer.HasGap) yield return Resume();
            req.Done?.Invoke(InjectCatalog.Summarize(r, Ingest));
        }

        // ---- replay files (F2 section 1, [Should])
        public static string RunsDirectory => System.IO.Path.Combine(Application.persistentDataPath, "runs");

        /// <summary>Writes {scenario, seed, config, injections} of the current run; the callback gets the path or an error.</summary>
        public void SaveRun(Action<string> done) { if (HasRun) StartCoroutine(DoSaveRun(done)); else done?.Invoke("no hay corrida"); }

        IEnumerator DoSaveRun(Action<string> done)
        {
            JObject cfg = null; string err = null;
            yield return Api.Config(x => cfg = x, f => err = f.ToString());
            if (cfg == null) { done?.Invoke("error: " + err); yield break; }
            try
            {
                var run = RunFile.FromConfigResponse(cfg);
                System.IO.Directory.CreateDirectory(RunsDirectory);
                var path = System.IO.Path.Combine(RunsDirectory, run.FileName);
                System.IO.File.WriteAllText(path, run.ToJson());
                done?.Invoke("guardada: " + path);
            }
            catch (Exception e) { done?.Invoke("error: " + e.Message); }
        }

        /// <summary>Replays the newest saved run (reset with its config and injections).</summary>
        public string LoadLatestRun()
        {
            try
            {
                if (!System.IO.Directory.Exists(RunsDirectory)) return "no hay corridas guardadas";
                var files = new System.IO.DirectoryInfo(RunsDirectory).GetFiles("run_*.json");
                System.Array.Sort(files, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                foreach (var f in files)
                {
                    var run = RunFile.Parse(System.IO.File.ReadAllText(f.FullName));
                    if (run == null) continue;
                    RequestReplay(run, true);
                    return "cargada: " + f.Name;
                }
                return "ningún archivo válido en " + RunsDirectory;
            }
            catch (Exception e) { return "error: " + e.Message; }
        }

        RunFile replay;

        public void RequestReplay(RunFile run, bool play = true)
        {
            replay = run;
            RequestReset(run.scenario, run.seed, play);
            replay = run; // RequestReset clears it
        }

        /// <summary>Asks for a new run; it is executed by the network loop (one request at a time).</summary>
        public void RequestReset(string scenario, long? seed, bool play = false)
        {
            resetRequested = true; resetScenario = scenario; resetSeed = seed; resetPlay = play; replay = null;
        }

        // ------------------------------------------------------------------ playback (every frame)

        void Update()
        {
            if (!HasRun) return;
            Clock.Paused = !Playing;
            Clock.Advance(Time.unscaledDeltaTime, Ingest.ClockS);
            while (Buffer.TryPopDue(Clock.Time, out var e))
            {
                Display.Apply(e);
                Lanes.Apply(e);
                DisplayEvent?.Invoke(e);
                CheckPending();
            }
            Display.ClockS = (int)Clock.Time;
            if (DisplayFinished) { Display.Finished = true; Playing = false; }
        }

        void CheckPending()
        {
            while (pending.Count > 0)
            {
                var snap = pending.Peek();
                if (snap.seq > Display.LastSeq) return;     // display has not reached it yet
                pending.Dequeue();
                if (snap.seq < Display.LastSeq) continue;   // display moved past it, cannot compare
                ReconcileChecks++;
                var diff = Display.Diff(snap);
                if (diff.Count == 0)
                {
                    // the picture is right: take what events do not carry (lanes, fatigue) from the snapshot
                    Lanes.AdoptSnapshot(snap);
                    Display.AdoptFatigue(snap);
                    continue;
                }
                ReconcileMismatches++;
                LastMismatch = $"seq {snap.seq}: {string.Join("; ", diff)}";
                Debug.LogWarning("[reconcile] display differs from /sim/state, resyncing scene. " + LastMismatch);
                Display.LoadSnapshot(snap);
                Lanes.AdoptSnapshot(snap);
                SceneResync?.Invoke();
            }
        }

        // ------------------------------------------------------------------ network loop

        IEnumerator NetLoop()
        {
            var tick = new WaitForSecondsRealtime(1f / networkHz);
            float nextReconcile = 0, nextMetrics = 0;
            while (true)
            {
                if (!Connected)
                {
                    yield return Connect();
                    if (!Connected) { yield return new WaitForSecondsRealtime(2f); continue; }
                }

                if (resetRequested || !HasRun)
                {
                    bool asked = resetRequested;
                    resetRequested = false;
                    yield return DoReset(asked ? resetScenario : defaultScenario,
                        asked ? resetSeed : (defaultSeed >= 0 ? defaultSeed : (long?)null),
                        asked ? resetPlay : autoStart);
                }
                else if (needResume)
                {
                    yield return Resume();
                }
                else
                {
                    if (injects.Count > 0) yield return DoInject(injects.Dequeue());
                    if (tasks.Count > 0) yield return tasks.Dequeue()();
                    if (!Ingest.Finished)
                    {
                        int ticks = StepPlanner.TicksToRequest(Clock.Time, Ingest.ClockS, Clock.Speed, leadSeconds);
                        if (ticks > 0) yield return DoStep(ticks);
                    }
                    if (Connected && Time.realtimeSinceStartup >= nextReconcile)
                    {
                        nextReconcile = Time.realtimeSinceStartup + reconcileEverySeconds;
                        yield return Reconcile();
                    }
                    if (Connected && HasRun && Time.realtimeSinceStartup >= nextMetrics && !finalFetched)
                    {
                        nextMetrics = Time.realtimeSinceStartup + metricsEverySeconds;
                        bool final = Ingest.Finished && DisplayFinished;
                        yield return FetchMetrics(final);
                    }
                    else if (Connected && DisplayFinished && !finalFetched)
                    {
                        yield return FetchMetrics(true);
                    }
                }
                yield return tick;
            }
        }

        void Fail(ApiFailure f)
        {
            LastError = f.ToString();
            if (f.IsNetwork || f.Status >= 500)
            {
                if (Connected) Debug.LogWarning("[api] connection lost: " + LastError);
                Connected = false;
                needResume = true;
            }
            else Debug.LogWarning("[api] " + LastError);
        }

        IEnumerator Connect()
        {
            bool ok = false;
            yield return Api.Health(() => ok = true, f => LastError = f.ToString());
            if (!ok) yield break;
            Connected = true;
            if (Scenarios.Count == 0)
                yield return Api.Scenarios(r => { Scenarios.Clear(); Scenarios.AddRange(r.scenarios); }, Fail);
        }

        IEnumerator DoReset(string scenario, long? seed, bool play)
        {
            ResetResponse resp = null;
            var rp = replay; replay = null;
            if (rp != null) yield return Api.Reset(scenario, seed, rp.config, null, rp.injections, r => resp = r, Fail);
            else yield return Api.Reset(string.IsNullOrEmpty(scenario) ? null : scenario, seed, r => resp = r, Fail);
            if (resp == null) yield break;

            Scenario = resp.scenario ?? ""; Seed = resp.seed;
            Config = resp.config;
            var parties = resp.config?["parties"] as JArray;
            var names = parties != null && parties.Count >= 2 ? new[] { (string)parties[0], (string)parties[1] } : new[] { "Rojo", "Azul" };
            Ingest.Parties = names; Display.Parties = names;
            PerDesk = (string)resp.config?["agents"]?["queue_discipline"] == "per_desk";
            Lanes.Clear();
            TotalVoters = resp.config != null ? (int?)resp.config["n_voters"] ?? 0 : 0;
            var s = resp.state;
            Ingest.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            Display.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            Buffer.Reset(0);
            pending.Clear();
            Clock.Reset(0);
            Metrics = null; FinalMetrics = null; finalFetched = false;
            Playing = false; needResume = false;
            HasRun = false;

            // The reset response carries the snapshot at tick 0, but the tick-0 events (arrivals at
            // the very start of the day) are only available through the event log.
            StepResult log = null;
            yield return Api.Events(0, r => log = r, Fail);
            if (log == null) yield break;
            Ingest.ClockS = log.clock_s;
            foreach (var e in log.events) Ingest.Apply(e);
            Buffer.Ingest(log.events);
            Ingest.Open = log.open; Ingest.Finished = log.finished;
            Ingest.ClockS = s.clock_s;
            var diff = Ingest.Diff(s);
            if (diff.Count > 0) { LastMismatch = "reset: " + string.Join("; ", diff); Debug.LogWarning("[reconcile] " + LastMismatch); }
            pending.Enqueue(s);

            HasRun = true;
            Playing = play && !Ingest.Finished;
            RunStarted?.Invoke();
            SceneResync?.Invoke();
        }

        IEnumerator DoStep(int ticks)
        {
            StepResult r = null;
            yield return Api.Step(ticks, x => r = x, Fail);
            if (r == null) yield break;
            if (r.seq < Ingest.LastSeq || r.clock_s < Ingest.ClockS) { yield return Resume(); yield break; } // run replaced under us
            Ingest.ClockS = r.clock_s;
            foreach (var e in r.events) Ingest.Apply(e);
            Ingest.Open = r.open; Ingest.Finished = r.finished;
            Buffer.Ingest(r.events);
            if (Buffer.HasGap) yield return Resume();
        }

        /// <summary>Full snapshot compared with the ingest model: catches anything events missed.</summary>
        IEnumerator Reconcile()
        {
            Snapshot snap = null;
            yield return Api.State(s => snap = s, Fail);
            if (snap == null) yield break;
            if (snap.seq != Ingest.LastSeq)
            {
                // someone else advanced or replaced the run: resynchronise instead of comparing
                yield return Resume();
                yield break;
            }
            var diff = Ingest.Diff(snap);
            if (diff.Count > 0)
            {
                ReconcileMismatches++;
                LastMismatch = "ingest: " + string.Join("; ", diff);
                Debug.LogWarning("[reconcile] ingest model differs from /sim/state. " + LastMismatch);
                yield return HardResync(snap);
                yield break;
            }
            pending.Enqueue(snap); // the display model is checked when it reaches snap.seq
        }

        /// <summary>After an outage or an external change: pick the run up again.</summary>
        IEnumerator Resume()
        {
            Snapshot snap = null;
            ApiFailure? failure = null;
            yield return Api.State(s => snap = s, f => failure = f);
            if (failure.HasValue)
            {
                if (failure.Value.Status == 409) // server restarted: no simulation any more
                {
                    Debug.LogWarning("[api] server has no simulation, starting a new run with the same scenario and seed");
                    needResume = false;
                    yield return DoReset(Scenario, HasRun ? Seed : (long?)null, Playing || autoStart);
                }
                else Fail(failure.Value);
                yield break;
            }
            needResume = false;
            if (snap.seq < Ingest.LastSeq || snap.clock_s < Ingest.ClockS || !HasRun)
            {
                yield return HardResync(snap); // a different (or restarted) run
                yield break;
            }
            // Same run: replay whatever was missed from the event log.
            StepResult log = null;
            yield return Api.Events(Buffer.LastIngestedSeq, r => log = r, Fail);
            if (log == null) yield break;
            Buffer.Ingest(log.events);
            Ingest.ClockS = log.clock_s;
            foreach (var e in log.events) Ingest.Apply(e);
            Ingest.Open = log.open; Ingest.Finished = log.finished;
        }

        IEnumerator HardResync(Snapshot snap)
        {
            Ingest.LoadSnapshot(snap);
            Display.LoadSnapshot(snap);
            Lanes.AdoptSnapshot(snap);
            Buffer.Reset(snap.seq);
            pending.Clear();
            Clock.Reset(snap.clock_s);
            Display.ClockS = snap.clock_s;
            HasRun = true;
            SceneResync?.Invoke();
            yield break;
        }

        IEnumerator FetchMetrics(bool final)
        {
            MetricsDto m = null;
            yield return Api.Metrics(x => m = x, Fail);
            if (m == null) yield break;
            Metrics = m;
            if (final && m.finished) { FinalMetrics = m; finalFetched = true; }
        }
    }
}
