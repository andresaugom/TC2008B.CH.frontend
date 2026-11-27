using System;
using System.Collections.Generic;

namespace Electoral.Core
{
    public sealed class VoterRecord
    {
        public int Id;
        public bool Senior, MobilityLimited, Pregnant, Infant, Official;
        public string State = VoterState.EnCamino;
        public bool IsPriority => Senior || MobilityLimited || Pregnant || Infant || Official;
    }

    /// <summary>
    /// The logical picture of the station, rebuilt from the event stream (and from snapshots).
    /// Pure C#, no Unity types, so it is unit-testable. Two instances are used at runtime:
    /// one fed as events arrive (ingest) and one fed as the display clock plays them (display).
    /// </summary>
    public sealed class StationModel
    {
        public int ClockS;
        public int LastSeq;
        public bool Open = true;
        public bool StationOpen = true;
        public bool Finished;

        public readonly List<int>[] Queues = { new List<int>(), new List<int>(), new List<int>() };
        /// <summary>Occupant voter id per resource, 0 = idle (voter ids start at 1).</summary>
        public readonly List<int>[] Resources = { new List<int>(), new List<int>(), new List<int>() };
        public readonly Dictionary<int, VoterRecord> Inside = new Dictionary<int, VoterRecord>();
        /// <summary>Every voter seen so far, kept so a returning evacuee keeps their attributes.</summary>
        public readonly Dictionary<int, VoterRecord> Known = new Dictionary<int, VoterRecord>();

        public int Arrived, Voted, Abandoned, Invalid, AbandonedEarthquake;
        public int InsideCount => Inside.Count;

        public void Reset(int verifiers = 0, int booths = 0, int urns = 0)
        {
            ClockS = 0; LastSeq = 0; Open = true; StationOpen = true; Finished = false;
            ClearPlaces();
            Inside.Clear(); Known.Clear();
            Arrived = Voted = Abandoned = Invalid = AbandonedEarthquake = 0;
            SizeResources(Stage.Verification, verifiers);
            SizeResources(Stage.Booth, booths);
            SizeResources(Stage.Urn, urns);
        }

        void ClearPlaces()
        {
            for (int s = 0; s < Stage.Count; s++)
            {
                Queues[s].Clear();
                for (int i = 0; i < Resources[s].Count; i++) Resources[s][i] = 0;
            }
        }

        void SizeResources(int stage, int count)
        {
            var list = Resources[stage];
            list.Clear();
            for (int i = 0; i < count; i++) list.Add(0);
        }

        void EnsureResource(int stage, int index)
        {
            while (Resources[stage].Count <= index) Resources[stage].Add(0);
        }

        // ------------------------------------------------------------------ events

        /// <summary>Applies one event. Events at or below LastSeq are ignored (idempotent replay).</summary>
        public void Apply(SimEvent e)
        {
            if (e.seq <= LastSeq) return;
            LastSeq = e.seq;
            if (e.t > ClockS) ClockS = e.t;
            int id = e.VoterId;
            switch (e.type)
            {
                case EventKind.Arrival:
                    {
                        var rec = new VoterRecord
                        {
                            Id = id,
                            Senior = e.senior, MobilityLimited = e.mobility_limited,
                            Pregnant = e.pregnant, Infant = e.infant, Official = e.official,
                        };
                        Known[id] = rec;
                        Arrived++;
                        Enter(rec);
                        break;
                    }
                case EventKind.Return:
                    {
                        if (!Known.TryGetValue(id, out var rec)) { rec = new VoterRecord { Id = id }; Known[id] = rec; }
                        Enter(rec);
                        break;
                    }
                case EventKind.CollisionResolved:
                    break;
                case EventKind.Abandon:
                    Remove(id, e.reason == "return" ? VoterState.AbandonoSismo : VoterState.Abandono);
                    if (e.reason == "return") AbandonedEarthquake++; else Abandoned++;
                    break;
                case EventKind.StartVerification: StartService(Stage.Verification, e, VoterState.Verificando); break;
                case EventKind.EndVerification: EndService(Stage.Verification, e, VoterState.EsperandoMampara, Stage.Booth); break;
                case EventKind.InvalidDocument:
                    Remove(id, VoterState.DocumentoInvalido);
                    Invalid++;
                    break;
                case EventKind.StartBooth: StartService(Stage.Booth, e, VoterState.EnMampara); break;
                case EventKind.EndBooth: EndService(Stage.Booth, e, VoterState.EsperandoUrna, Stage.Urn); break;
                case EventKind.StartUrn: StartService(Stage.Urn, e, VoterState.EnUrna); break;
                case EventKind.EndUrn:
                    {
                        // The voter stays "inside" until the exit event of the same tick.
                        EnsureResource(Stage.Urn, e.Resource);
                        Resources[Stage.Urn][e.Resource] = 0;
                        break;
                    }
                case EventKind.Exit:
                    Remove(id, VoterState.Finalizado);
                    Voted++;
                    break;
                case EventKind.Close:
                    Open = false;
                    break;
                case EventKind.Earthquake:
                    StationOpen = false;
                    ClearPlaces(); // voters stay in Inside until their `evacuated` event
                    break;
                case EventKind.Evacuated:
                    {
                        bool back = e.will_return ?? false;
                        Remove(id, back ? VoterState.Evacuado : VoterState.AbandonoSismo);
                        if (!back) AbandonedEarthquake++;
                        break;
                    }
                case EventKind.StationReopened:
                    StationOpen = true;
                    break;
            }
        }

        void Enter(VoterRecord rec)
        {
            rec.State = VoterState.EsperandoVerificacion;
            Inside[rec.Id] = rec;
            Queues[Stage.Verification].Add(rec.Id);
        }

        void StartService(int stage, SimEvent e, string state)
        {
            int id = e.VoterId;
            Queues[stage].Remove(id);
            EnsureResource(stage, e.Resource);
            Resources[stage][e.Resource] = id;
            if (Inside.TryGetValue(id, out var rec)) rec.State = state;
        }

        void EndService(int stage, SimEvent e, string state, int nextQueue)
        {
            int id = e.VoterId;
            EnsureResource(stage, e.Resource);
            Resources[stage][e.Resource] = 0;
            if (Inside.TryGetValue(id, out var rec)) rec.State = state;
            Queues[nextQueue].Add(id);
        }

        /// <summary>Takes a voter out of every queue and resource and records their final state.</summary>
        void Remove(int id, string finalState)
        {
            if (Inside.TryGetValue(id, out var rec)) rec.State = finalState;
            else if (Known.TryGetValue(id, out rec)) rec.State = finalState;
            Inside.Remove(id);
            for (int s = 0; s < Stage.Count; s++)
            {
                Queues[s].Remove(id);
                var r = Resources[s];
                for (int i = 0; i < r.Count; i++) if (r[i] == id) r[i] = 0;
            }
        }

        // ------------------------------------------------------------------ reading

        /// <summary>Calls back once per voter that has a place: queue slot or resource.</summary>
        public void ForEachLocation(Action<int, string, int> visit)
        {
            for (int s = 0; s < Stage.Count; s++)
            {
                var q = Queues[s];
                for (int i = 0; i < q.Count; i++) visit(q[i], Stage.QueueZones[s], i);
                var r = Resources[s];
                for (int i = 0; i < r.Count; i++) if (r[i] != 0) visit(r[i], Stage.ResourceZones[s], i);
            }
        }

        public bool TryGetLocation(int id, out string zone, out int index)
        {
            for (int s = 0; s < Stage.Count; s++)
            {
                int qi = Queues[s].IndexOf(id);
                if (qi >= 0) { zone = Stage.QueueZones[s]; index = qi; return true; }
                int ri = Resources[s].IndexOf(id);
                if (ri >= 0) { zone = Stage.ResourceZones[s]; index = ri; return true; }
            }
            zone = null; index = -1;
            return false;
        }

        // ------------------------------------------------------------------ snapshots

        /// <summary>Replaces the whole picture with a snapshot (connect, reset, hard resync).</summary>
        public void LoadSnapshot(Snapshot s)
        {
            ClockS = s.clock_s; LastSeq = s.seq; Open = s.open; StationOpen = s.station_open; Finished = s.finished;
            for (int st = 0; st < Stage.Count; st++)
            {
                Queues[st].Clear();
                if (s.queues != null && s.queues.TryGetValue(Stage.Names[st], out var q)) Queues[st].AddRange(q);
                var res = s.resources.ForStage(st);
                SizeResources(st, res.Count);
                foreach (var r in res) { EnsureResource(st, r.id); Resources[st][r.id] = r.voter ?? 0; }
            }
            Inside.Clear();
            foreach (var v in s.voters)
            {
                if (!Known.TryGetValue(v.id, out var rec)) { rec = new VoterRecord { Id = v.id }; Known[v.id] = rec; }
                rec.Senior = v.senior; rec.MobilityLimited = v.mobility_limited;
                rec.Pregnant = v.pregnant; rec.Infant = v.infant; rec.Official = v.official;
                rec.State = v.state;
                Inside[v.id] = rec;
            }
            var c = s.counters;
            Arrived = c.arrived; Voted = c.voted; Abandoned = c.abandoned; Invalid = c.invalid;
            AbandonedEarthquake = c.abandoned_earthquake;
        }

        /// <summary>
        /// Compares this picture with a snapshot taken at the same <c>seq</c>.
        /// Returns human-readable mismatches (empty = identical). The clock is not compared.
        /// </summary>
        public List<string> Diff(Snapshot s, int maxMessages = 12)
        {
            var d = new List<string>();
            void Add(string m) { if (d.Count < maxMessages) d.Add(m); }

            if (s.seq != LastSeq) Add($"seq: model {LastSeq}, snapshot {s.seq}");
            if (s.open != Open) Add($"open: model {Open}, snapshot {s.open}");
            if (s.station_open != StationOpen) Add($"station_open: model {StationOpen}, snapshot {s.station_open}");

            for (int st = 0; st < Stage.Count; st++)
            {
                var want = s.queues != null && s.queues.TryGetValue(Stage.Names[st], out var q) ? q : new List<int>();
                if (!SameList(Queues[st], want))
                    Add($"queue {Stage.Names[st]}: model [{string.Join(",", Queues[st])}], snapshot [{string.Join(",", want)}]");
                var res = s.resources.ForStage(st);
                if (res.Count != Resources[st].Count) Add($"resources {Stage.Names[st]}: model {Resources[st].Count}, snapshot {res.Count}");
                foreach (var r in res)
                {
                    int have = r.id < Resources[st].Count ? Resources[st][r.id] : 0;
                    if (have != (r.voter ?? 0)) Add($"{Stage.ResourceZones[st]} {r.id}: model voter {have}, snapshot {r.voter ?? 0}");
                }
            }

            var snapIds = new HashSet<int>();
            foreach (var v in s.voters)
            {
                snapIds.Add(v.id);
                if (!Inside.TryGetValue(v.id, out var rec)) { Add($"voter {v.id}: in snapshot, not in model"); continue; }
                if (rec.State != v.state) Add($"voter {v.id} state: model {rec.State}, snapshot {v.state}");
                if (rec.Senior != v.senior || rec.MobilityLimited != v.mobility_limited || rec.Pregnant != v.pregnant
                    || rec.Infant != v.infant || rec.Official != v.official) Add($"voter {v.id}: attribute flags differ");
                if (TryGetLocation(v.id, out var zone, out var index))
                {
                    if (zone != v.location.zone || index != v.location.index)
                        Add($"voter {v.id} location: model {zone}/{index}, snapshot {v.location.zone}/{v.location.index}");
                }
                else Add($"voter {v.id}: no location in model");
            }
            foreach (var id in Inside.Keys) if (!snapIds.Contains(id)) Add($"voter {id}: in model, not in snapshot");

            var c = s.counters;
            if (c.arrived != Arrived) Add($"counter arrived: model {Arrived}, snapshot {c.arrived}");
            if (c.voted != Voted) Add($"counter voted: model {Voted}, snapshot {c.voted}");
            if (c.abandoned != Abandoned) Add($"counter abandoned: model {Abandoned}, snapshot {c.abandoned}");
            if (c.invalid != Invalid) Add($"counter invalid: model {Invalid}, snapshot {c.invalid}");
            if (c.abandoned_earthquake != AbandonedEarthquake)
                Add($"counter abandoned_earthquake: model {AbandonedEarthquake}, snapshot {c.abandoned_earthquake}");
            return d;
        }

        static bool SameList(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
