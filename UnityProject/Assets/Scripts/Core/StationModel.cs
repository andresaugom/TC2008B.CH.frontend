using System;
using System.Collections.Generic;

namespace Electoral.Core
{
    public sealed class OfficialRecord
    {
        public int Id;
        public string Role, State = OfficialState.Ausente, Origin;
        public string PostKind;   // desk | coordination | none | ...
        public int PostIndex = -1;
        /// <summary>0..1, known only from snapshots (events do not carry it); -1 = not known yet.</summary>
        public double Fatigue = -1;
    }

    public sealed class DeskRecord
    {
        public int Index;
        public string State = DeskState.Idle;
        public int Operator;      // official id, 0 = none
    }

    public sealed class IncidentRecord
    {
        public string Kind;
        public int Booth = -1;
        public int StartT, DurationS;
    }

    public sealed class MessageRecord
    {
        public int Seq, T;
        public string Kind, From, To;
        public SimEvent Event;
    }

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

        // ---- schema_version 2: officials, desks, phases, communication
        public string StationState = StationPhase.Open;
        /// <summary>Last <c>phase</c> event (post-vote runs). Null until one arrives; see <see cref="PhaseNow"/>.</summary>
        public string PhaseFromEvents;
        public readonly Dictionary<int, OfficialRecord> Officials = new Dictionary<int, OfficialRecord>();
        public readonly List<DeskRecord> Desks = new List<DeskRecord>();
        public readonly HashSet<int> BoothsOut = new HashSet<int>();
        public readonly List<IncidentRecord> ActiveIncidents = new List<IncidentRecord>();
        /// <summary>Every incident of the run with its start and end (for the shaded windows of the time series).</summary>
        public readonly List<IncidentWindow> IncidentHistory = new List<IncidentWindow>();
        /// <summary>Tick at which the station opened (the opening delay), -1 until the event is seen.</summary>
        public int OpenedT = -1;
        public NoticeBoardDto NoticeBoard = new NoticeBoardDto();
        public int NoticeBoardT = -1;
        public string PrepStage;
        public int PrepAttempt;
        public bool UrnSealed;
        /// <summary>Whether the server speaks schema_version 2 with officials (else the new views stay off).</summary>
        public bool HasOfficials => Officials.Count > 0;
        /// <summary>Count, acta and PREP, from events (secrecy: only aggregates, null until revealed).</summary>
        public PostVoteState PostVote = new PostVoteState();
        /// <summary>Party names of the run (config.parties); the two-party events carry votes_a / votes_b.</summary>
        public string[] Parties = { "Rojo", "Azul" };
        public readonly Dictionary<string, int> Exits = new Dictionary<string, int>(); // abandon reasons + "voted"
        public readonly Dictionary<string, int> MessageCounts = new Dictionary<string, int>();
        public const int MessageLogCapacity = 200, RecentCapacity = 200;
        public readonly List<MessageRecord> MessageLog = new List<MessageRecord>();
        public readonly List<SimEvent> Recent = new List<SimEvent>(); // for the event log panel

        /// <summary>The phase to show: the last phase event, else derived from the basic flags.</summary>
        public string PhaseNow => PhaseFromEvents ?? (Finished ? Electoral.Core.Phase.Done
            : StationState == StationPhase.Installing ? Electoral.Core.Phase.Installing
            : !Open ? Electoral.Core.Phase.Closing : Electoral.Core.Phase.Voting);

        public void Reset(int verifiers = 0, int booths = 0, int urns = 0)
        {
            ClockS = 0; LastSeq = 0; Open = true; StationOpen = true; Finished = false;
            ClearPlaces();
            Inside.Clear(); Known.Clear();
            StationState = StationPhase.Open; PhaseFromEvents = null;
            Officials.Clear(); Desks.Clear(); BoothsOut.Clear(); ActiveIncidents.Clear(); IncidentHistory.Clear(); OpenedT = -1;
            NoticeBoard = new NoticeBoardDto(); NoticeBoardT = -1;
            PrepStage = null; PrepAttempt = 0; UrnSealed = false; PostVote = new PostVoteState();
            Exits.Clear(); MessageCounts.Clear(); MessageLog.Clear(); Recent.Clear();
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
            Recent.Add(e);
            if (Recent.Count > RecentCapacity) Recent.RemoveRange(0, Recent.Count - RecentCapacity);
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
                    Count(Exits, e.reason ?? "queue");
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
                    Count(Exits, "voted");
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
                        // will_return is null under the utility model: the decision is made on return
                        bool leaves = e.will_return == false;
                        Remove(id, leaves ? VoterState.AbandonoSismo : VoterState.Evacuado);
                        if (leaves) AbandonedEarthquake++;
                        break;
                    }
                case EventKind.StationReopened:
                    StationOpen = true;
                    break;

                // ---- schema_version 2
                case EventKind.Renege:
                    LeaveQueues(id);   // the abandon or retry_leave of the same tick finishes the story
                    break;
                case EventKind.RetryLeave:
                    Remove(id, VoterState.FuereReintento);
                    break;
                case EventKind.RetryReturn:
                    {
                        if (!Known.TryGetValue(id, out var rec)) { rec = new VoterRecord { Id = id }; Known[id] = rec; }
                        Enter(rec);   // like an arrival: a balk/abandon of the same tick corrects it
                        break;
                    }
                case EventKind.Requeued:
                    Requeue(id, e.stage);
                    break;
                case EventKind.Yield:
                    {
                        var q = Queues[Stage.Verification];
                        int i = q.IndexOf(e.from_voter ?? 0), j = q.IndexOf(e.to_voter ?? 0);
                        if (i >= 0 && j >= 0) { int tmp = q[i]; q[i] = q[j]; q[j] = tmp; }
                        break;
                    }
                case EventKind.Jockey:
                    if (e.lost_place == true && Queues[Stage.Verification].Remove(id)) Queues[Stage.Verification].Add(id);
                    break;
                case EventKind.OfficialState:
                    ApplyOfficial(e);
                    break;
                case EventKind.Recruit:
                    if (e.official_id.HasValue) GetOfficial(e.official_id.Value).Origin = "fila";
                    break;
                case EventKind.DeskState:
                    {
                        var d = GetDesk(e.desk ?? 0);
                        d.State = e.state ?? d.State;
                        d.Operator = e.operator_id ?? 0;
                        break;
                    }
                case EventKind.StationState:
                    StationState = e.state ?? StationState;
                    if (e.state == StationPhase.Open && OpenedT < 0) OpenedT = e.t;
                    break;
                case EventKind.BoothState:
                    if (e.state == "out") BoothsOut.Add(e.booth ?? 0); else BoothsOut.Remove(e.booth ?? 0);
                    break;
                case EventKind.Incident:
                    ActiveIncidents.Add(new IncidentRecord
                    { Kind = e.kind, Booth = e.booth ?? -1, StartT = e.t, DurationS = e.duration_s ?? 0 });
                    IncidentHistory.Add(new IncidentWindow { Kind = e.kind, StartT = e.t });
                    break;
                case EventKind.IncidentResolved:
                    {
                        int k = ActiveIncidents.FindIndex(x => x.Kind == e.kind && (e.booth == null || x.Booth == e.booth));
                        if (k >= 0) ActiveIncidents.RemoveAt(k);
                        int h = IncidentHistory.FindLastIndex(x => x.Kind == e.kind && x.EndT == null);
                        if (h >= 0) IncidentHistory[h].EndT = e.t;
                        break;
                    }
                case EventKind.UrnSealed: UrnSealed = true; break;
                case EventKind.UrnOpened: UrnSealed = false; break;
                case EventKind.Phase:
                    PhaseFromEvents = e.phase;
                    if (e.phase == Electoral.Core.Phase.Prep) { PrepStage = "digitize"; PrepAttempt = 1; }
                    break;
                case EventKind.PrepStage:
                    PrepStage = e.stage; PrepAttempt = e.attempt ?? 0;
                    PostVote.Apply(e, Parties);
                    break;
                case EventKind.Message:
                    {
                        Count(MessageCounts, e.kind ?? "?");
                        if (e.kind == "ANNOUNCE_WAIT" && e.payload != null)
                        {
                            NoticeBoard = new NoticeBoardDto
                            {
                                verification_s = (double?)e.payload["verification_s"], booth_s = (double?)e.payload["booth_s"],
                                urn_s = (double?)e.payload["urn_s"], open_desks = (int?)e.payload["open_desks"],
                            };
                            NoticeBoardT = e.t;
                        }
                        MessageLog.Add(new MessageRecord { Seq = e.seq, T = e.t, Kind = e.kind, From = RefName(e.from_ref), To = RefName(e.to_ref), Event = e });
                        if (MessageLog.Count > MessageLogCapacity) MessageLog.RemoveRange(0, MessageLog.Count - MessageLogCapacity);
                        break;
                    }
                case EventKind.ClosingDeclared: case EventKind.Recount: case EventKind.CountingDone: case EventKind.ActaSigned:
                case EventKind.ResultsPosted: case EventKind.ActaError: case EventKind.PrepFailure: case EventKind.PrepPublished:
                    PostVote.Apply(e, Parties);
                    break;
                // Everything else (balk, surge, incident details, count and PREP milestones, injected, and any
                // type added later) changes no picture here: views read it from Recent or ignore it.
            }
        }

        static void Count(Dictionary<string, int> d, string key) => d[key] = d.TryGetValue(key, out var n) ? n + 1 : 1;

        static string RefName(Newtonsoft.Json.Linq.JToken t)
        {
            if (t == null) return "?";
            if (t.Type == Newtonsoft.Json.Linq.JTokenType.String) return (string)t;       // "*"
            if (t is Newtonsoft.Json.Linq.JArray a) return a.Count + " electores";
            return $"{(string)t["kind"]} {(string)t["id"]}";
        }

        OfficialRecord GetOfficial(int id)
        {
            if (!Officials.TryGetValue(id, out var o)) { o = new OfficialRecord { Id = id }; Officials[id] = o; }
            return o;
        }

        DeskRecord GetDesk(int index)
        {
            while (Desks.Count <= index) Desks.Add(new DeskRecord { Index = Desks.Count });
            return Desks[index];
        }

        void ApplyOfficial(SimEvent e)
        {
            var o = GetOfficial(e.official_id ?? 0);
            o.Role = e.role ?? o.Role;
            o.State = e.state ?? o.State;
            if (e.post != null)
            {
                o.PostKind = (string)e.post["kind"];
                o.PostIndex = e.post["index"] != null ? (int)e.post["index"] : -1;
            }
        }

        void LeaveQueues(int id)
        {
            for (int s = 0; s < Stage.Count; s++) Queues[s].Remove(id);
        }

        void Requeue(int id, string stage)
        {
            int s = Array.IndexOf(Stage.Names, stage);
            if (s < 0) return;
            LeaveQueues(id);
            Queues[s].Add(id);
            if (Inside.TryGetValue(id, out var rec))
                rec.State = s == Stage.Verification ? VoterState.EsperandoVerificacion
                    : s == Stage.Booth ? VoterState.EsperandoMampara : VoterState.EsperandoUrna;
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
            LoadSchema2(s);
        }

        void LoadSchema2(Snapshot s)
        {
            Officials.Clear(); Desks.Clear(); BoothsOut.Clear();
            StationState = s.station_state ?? StationPhase.Open;
            PhaseFromEvents = s.phase == Electoral.Core.Phase.Counting || s.phase == Electoral.Core.Phase.Acta
                || s.phase == Electoral.Core.Phase.Prep ? s.phase : null;
            if (s.officials != null)
                foreach (var o in s.officials)
                {
                    var r = GetOfficial(o.id);
                    r.Role = o.role; r.State = o.state; r.Origin = o.origin; r.Fatigue = o.fatigue;
                    r.PostKind = o.post != null ? (string)o.post["kind"] : null;
                    r.PostIndex = o.post != null && o.post["index"] != null ? (int)o.post["index"] : -1;
                }
            if (s.desks != null)
                foreach (var d in s.desks) { var r = GetDesk(d.index); r.State = d.state; r.Operator = d.operator_id ?? 0; }
            foreach (var b in s.resources.booths) if (b.state == "closed") BoothsOut.Add(b.id);
            if (s.notice_board != null)
            {
                NoticeBoard = s.notice_board;
                NoticeBoardT = s.notice_board.age_s.HasValue ? s.clock_s - (int)s.notice_board.age_s.Value : -1;
            }
            PrepStage = s.prep?.stage; PrepAttempt = s.prep?.attempt ?? 0;
        }

        /// <summary>Takes the fatigue of every official from a snapshot (the only place it is published).</summary>
        public void AdoptFatigue(Snapshot s)
        {
            if (s.officials == null) return;
            foreach (var o in s.officials) if (Officials.TryGetValue(o.id, out var r)) r.Fatigue = o.fatigue;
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

            if (s.HasV2) DiffSchema2(s, Add);

            var c = s.counters;
            if (c.arrived != Arrived) Add($"counter arrived: model {Arrived}, snapshot {c.arrived}");
            if (c.voted != Voted) Add($"counter voted: model {Voted}, snapshot {c.voted}");
            if (c.abandoned != Abandoned) Add($"counter abandoned: model {Abandoned}, snapshot {c.abandoned}");
            if (c.invalid != Invalid) Add($"counter invalid: model {Invalid}, snapshot {c.invalid}");
            if (c.abandoned_earthquake != AbandonedEarthquake)
                Add($"counter abandoned_earthquake: model {AbandonedEarthquake}, snapshot {c.abandoned_earthquake}");
            return d;
        }

        void DiffSchema2(Snapshot s, Action<string> add)
        {
            if (s.station_state != StationState) add($"station_state: model {StationState}, snapshot {s.station_state}");
            if (s.phase != PhaseNow) add($"phase: model {PhaseNow}, snapshot {s.phase}");
            var seen = new HashSet<int>();
            foreach (var o in s.officials)
            {
                seen.Add(o.id);
                if (!Officials.TryGetValue(o.id, out var m)) { add($"official {o.id}: in snapshot, not in model"); continue; }
                if (m.Role != o.role || m.State != o.state)
                    add($"official {o.id}: model {m.Role}/{m.State}, snapshot {o.role}/{o.state}");
            }
            foreach (var id in Officials.Keys) if (!seen.Contains(id)) add($"official {id}: in model, not in snapshot");
            if (s.desks.Count != Desks.Count) add($"desks: model {Desks.Count}, snapshot {s.desks.Count}");
            foreach (var d in s.desks)
            {
                if (d.index >= Desks.Count) continue;
                var m = Desks[d.index];
                if (m.State != d.state || m.Operator != (d.operator_id ?? 0))
                    add($"desk {d.index}: model {m.State}/{m.Operator}, snapshot {d.state}/{d.operator_id ?? 0}");
            }
        }

        static bool SameList(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
