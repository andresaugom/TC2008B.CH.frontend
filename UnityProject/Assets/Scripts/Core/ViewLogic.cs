using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Electoral.Core
{
    // Pure decisions behind the views of specs F1/F2 (no Unity types, unit-tested with dotnet).
    // MonoBehaviours only map these results to colors, positions and text objects.

    /// <summary>Semantic colors; the views map them to real Colors (one place: World/VisualStyle).</summary>
    public enum Tone { Green, Blue, Yellow, Orange, Red, Grey, Purple, Teal, White }

    /// <summary>A logical spot in the station that a view maps to a world position.</summary>
    public readonly struct Spot : IEquatable<Spot>
    {
        public const string Desk = "desk", Coordination = "coordination", Break = "break", CountTable = "count_table";
        public const string Prep = "prep", Entrance = "entrance", Exit = "exit", Away = "away", Booth = "booth", Board = "board";
        public readonly string Zone;
        public readonly int Index;
        public Spot(string zone, int index = 0) { Zone = zone; Index = index; }
        public bool Equals(Spot o) => Zone == o.Zone && Index == o.Index;
        public override bool Equals(object o) => o is Spot s && Equals(s);
        public override int GetHashCode() => (Zone ?? "").GetHashCode() * 31 + Index;
        public override string ToString() => $"{Zone}/{Index}";
    }

    public static class OfficialLook
    {
        /// <summary>Name tag (F1 section 3): PRES, SEC, ESC1, ESC2, SUP1..3, TMP.</summary>
        public static string Abbrev(string role)
        {
            if (role == null) return "?";
            switch (role)
            {
                case "presidente": return "PRES";
                case "secretario": return "SEC";
                case "escrutador_1": return "ESC1";
                case "escrutador_2": return "ESC2";
            }
            if (role.StartsWith("suplente")) return "SUP" + role.Substring(role.IndexOf('_') + 1);
            if (role.StartsWith("temporal")) return "TMP";
            return role.Length > 4 ? role.Substring(0, 4).ToUpperInvariant() : role.ToUpperInvariant();
        }

        /// <summary>Tag shown for a record: recruited officials keep TMP even after taking a board role.</summary>
        public static string Tag(OfficialRecord o) => o.Origin == "fila" ? "TMP" : Abbrev(o.Role);

        /// <summary>State ring color (F1 section 3). Shape, not just color: see <see cref="RingGlyph"/>.</summary>
        public static Tone Ring(string state)
        {
            switch (state)
            {
                case OfficialState.Libre: case OfficialState.Instalando: return Tone.Green;
                case OfficialState.Atendiendo: case OfficialState.Escrutinio: case OfficialState.Acta: case OfficialState.Entrega: return Tone.Blue;
                case OfficialState.Descanso: return Tone.Yellow;
                case OfficialState.Traslado: return Tone.Orange;
                case OfficialState.Incidente: return Tone.Red;
                default: return Tone.Grey; // AUSENTE, LLEGANDO, EVACUADO, FIN
            }
        }

        /// <summary>A short glyph so state never relies on color alone.</summary>
        public static string RingGlyph(string state)
        {
            switch (state)
            {
                case OfficialState.Libre: return "●";
                case OfficialState.Instalando: return "⚙";
                case OfficialState.Atendiendo: case OfficialState.Escrutinio: case OfficialState.Acta: return "✎";
                case OfficialState.Descanso: return "☕";
                case OfficialState.Traslado: return "→";
                case OfficialState.Incidente: return "!";
                case OfficialState.Ausente: return "✕";
                case OfficialState.Llegando: return "…";
                case OfficialState.Evacuado: return "⇱";
                case OfficialState.Entrega: return "⇪";
                default: return "";
            }
        }

        /// <summary>Absent officials are not on site; everyone else has an avatar.</summary>
        public static bool OnSite(string state) => state != OfficialState.Ausente;

        /// <summary>
        /// Where an official stands. Derived only from their state, post and the active incidents (all of it
        /// comes from events); returns the spot and whether it is a walk to somewhere else (an incident).
        /// </summary>
        public static Spot Where(OfficialRecord o, IReadOnlyList<DeskRecord> desks, IReadOnlyList<IncidentRecord> incidents,
            IReadOnlyList<OfficialRecord> inOrder)
        {
            switch (o.State)
            {
                case OfficialState.Descanso: return new Spot(Spot.Break, Rank(o, inOrder, s => s == OfficialState.Descanso));
                case OfficialState.Evacuado: return new Spot(Spot.Exit, 0);
                case OfficialState.Llegando: return new Spot(Spot.Entrance, 0);
                case OfficialState.Ausente: return new Spot(Spot.Away, 0);
                case OfficialState.Escrutinio: return new Spot(Spot.CountTable, Rank(o, inOrder, s => s == OfficialState.Escrutinio || s == OfficialState.Acta));
                case OfficialState.Acta: return new Spot(Spot.CountTable, Rank(o, inOrder, s => s == OfficialState.Escrutinio || s == OfficialState.Acta));
                case OfficialState.Entrega: return new Spot(Spot.Prep, 0);
                case OfficialState.Incidente:
                    {
                        // the presidente walks to the blocked desk or the broken booth; else stays at coordination
                        foreach (var inc in incidents)
                        {
                            if (inc.Kind == "list_stall")
                            {
                                int blocked = desks.ToList().FindIndex(d => d.State == DeskState.Blocked);
                                return blocked >= 0 ? new Spot(Spot.Desk, blocked) : new Spot(Spot.Coordination, 0);
                            }
                            if (inc.Kind == "booth" && inc.Booth >= 0) return new Spot(Spot.Booth, inc.Booth);
                        }
                        return new Spot(Spot.Coordination, 0);
                    }
                case OfficialState.Traslado:
                    {
                        foreach (var inc in incidents) if (inc.Kind == "booth" && inc.Booth >= 0) return new Spot(Spot.Booth, inc.Booth);
                        return new Spot(Spot.Coordination, 0);
                    }
            }
            switch (o.PostKind)
            {
                case "desk": return new Spot(Spot.Desk, Math.Max(0, o.PostIndex));
                case "coordination": return new Spot(Spot.Coordination, 0);
                default: return new Spot(Spot.Break, 8 + Rank(o, inOrder, s => true)); // on site, no post: wait in the reserve area
            }
        }

        static int Rank(OfficialRecord o, IReadOnlyList<OfficialRecord> inOrder, Func<string, bool> same)
        {
            int r = 0;
            foreach (var x in inOrder)
            {
                if (x.Id == o.Id) return r;
                if (same(x.State) && x.State != OfficialState.Ausente) r++;
            }
            return r;
        }
    }

    public static class MessageStyle
    {
        /// <summary>Icon of a message kind (Unicode glyphs available in the default TMP font set or plain ASCII fallbacks).</summary>
        public static string Glyph(string kind)
        {
            switch (kind)
            {
                case "REQUEST_BREAK": return "☕";
                case "BREAK_GRANTED": case "BREAK_DENIED": case "ACK": case "YIELD_ACCEPT": return "✓";
                case "REQUEST_HELP": return "?!";
                case "INCIDENT_REPORT": return "!";
                case "OPEN_DESK": case "CLOSE_DESK": return "▤";
                case "ANNOUNCE_WAIT": return "⏱";
                case "YIELD_OFFER": case "YIELD_DECLINE": return "♥";
                case "RECRUIT_CALL": return "+1";
                case "EVACUATE": return "⚠";
                case "REOPEN": return "↺";
                case "DELIVER_ACTA": return "⇪";
                default: return "…";
            }
        }

        public static Tone ToneOf(string kind)
        {
            switch (kind)
            {
                case "EVACUATE": case "INCIDENT_REPORT": return Tone.Red;
                case "REQUEST_HELP": case "RECRUIT_CALL": return Tone.Orange;
                case "REQUEST_BREAK": case "BREAK_GRANTED": case "BREAK_DENIED": return Tone.Yellow;
                case "YIELD_OFFER": case "YIELD_ACCEPT": case "YIELD_DECLINE": return Tone.Teal;
                case "ANNOUNCE_WAIT": case "OPEN_DESK": case "CLOSE_DESK": return Tone.Blue;
                default: return Tone.White;
            }
        }

        /// <summary>Broadcast (to "*"): a ring pulse plus a banner on the notice board instead of an arc.</summary>
        public static bool IsBroadcast(SimEvent e) => e.to_ref != null && e.to_ref.Type == Newtonsoft.Json.Linq.JTokenType.String && (string)e.to_ref == "*";

        /// <summary>Which agent (kind, id) a ref points at; false for "*" and lists.</summary>
        public static bool TryRef(Newtonsoft.Json.Linq.JToken t, out string kind, out int id)
        {
            kind = null; id = 0;
            if (t is Newtonsoft.Json.Linq.JObject o && o["kind"] != null)
            {
                kind = (string)o["kind"]; id = o["id"] != null ? (int)o["id"] : 0;
                return true;
            }
            return false;
        }

        /// <summary>Stable key for the bubble budget: who sent it.</summary>
        public static string SenderKey(SimEvent e) => TryRef(e.from_ref, out var k, out var id) ? k + ":" + id : "?";
    }

    /// <summary>What a notice board shows (F1 section 6), with the age of the information and a trend.</summary>
    public sealed class BoardText
    {
        public string Verification, Booth, Urn, Age, OpenDesks, Trend;
        public bool HasData;

        public static BoardText From(NoticeBoardDto b, int boardT, int nowT, NoticeBoardDto previous = null)
        {
            var t = new BoardText { Verification = "—", Booth = "—", Urn = "—", Age = "sin aviso", OpenDesks = "—", Trend = "" };
            if (b == null || boardT < 0) return t;
            t.HasData = true;
            t.Verification = Min(b.verification_s); t.Booth = Min(b.booth_s); t.Urn = Min(b.urn_s);
            int age = Math.Max(0, nowT - boardT);
            t.Age = age < 90 ? $"hace {age} s" : $"hace {age / 60} min";
            t.OpenDesks = b.open_desks.HasValue ? b.open_desks.Value.ToString() : "—";
            if (previous != null && b.verification_s.HasValue && previous.verification_s.HasValue)
            {
                double d = b.verification_s.Value - previous.verification_s.Value;
                t.Trend = d > 30 ? "↑" : d < -30 ? "↓" : "→";
            }
            return t;
        }

        static string Min(double? s) => s.HasValue ? $"{s.Value / 60.0:0} min" : "—";

        public string Headline => HasData
            ? $"Espera estimada: verificación {Verification}, mampara {Booth}, urna {Urn}"
            : "Espera estimada: sin aviso todavía";
    }

    /// <summary>Banner text and countdown for an active incident (F1 section 7), in display seconds.</summary>
    public static class IncidentText
    {
        public static string Title(IncidentRecord i, string resumePolicy = null)
        {
            switch (i.Kind)
            {
                case "list_stall": return "Falla de la lista nominal: verificación detenida";
                case "booth": return $"Mampara {i.Booth} fuera de servicio";
                case "earthquake": return "SISMO: casilla evacuada" + (resumePolicy != null ? " · " + resumePolicy : "");
                default: return "Incidente: " + i.Kind;
            }
        }

        /// <summary>The resume policy of the earthquake response, as the banner shows it (F1 section 7).</summary>
        public static string ResumePolicy(string policy) => policy == "restart" ? "reinicio" : policy == "continue_stage" ? "continuar etapa" : null;

        public static string Glyph(string kind) => kind == "list_stall" ? "⛔" : kind == "booth" ? "▲" : kind == "earthquake" ? "⚠" : "!";

        /// <summary>Seconds left, never negative; null when the incident has no known duration.</summary>
        public static int? Remaining(IncidentRecord i, int nowT) => i.DurationS > 0 ? Math.Max(0, i.StartT + i.DurationS - nowT) : (int?)null;

        public static string Countdown(int? seconds) => seconds.HasValue ? $"{seconds.Value / 60}:{seconds.Value % 60:00}" : "";
    }

    /// <summary>Event log panel filters (F1 section 8): voters, officials, messages, incidents, PREP.</summary>
    [Flags] public enum LogFilter { None = 0, Voters = 1, Officials = 2, Messages = 4, Incidents = 8, Prep = 16, All = 31 }

    public static class EventLogLogic
    {
        public static LogFilter Category(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.Message: return LogFilter.Messages;
                case EventKind.OfficialState: case EventKind.Recruit: case EventKind.DeskState: return LogFilter.Officials;
                case EventKind.Incident: case EventKind.IncidentResolved: case EventKind.Surge: case EventKind.Earthquake:
                case EventKind.StationReopened: case EventKind.UrnSealed: case EventKind.UrnOpened: case EventKind.BoothState:
                case EventKind.Injected: case EventKind.Evacuated:
                    return LogFilter.Incidents;
                case EventKind.Phase: case EventKind.ClosingDeclared: case EventKind.Recount: case EventKind.CountingDone:
                case EventKind.ActaSigned: case EventKind.ResultsPosted: case EventKind.ActaError: case EventKind.PrepStage:
                case EventKind.PrepFailure: case EventKind.PrepPublished:
                    return LogFilter.Prep;
                default: return e.voter_id.HasValue || e.from_voter.HasValue ? LogFilter.Voters : LogFilter.None;
            }
        }

        /// <summary>The last <paramref name="max"/> lines that pass the filter, newest last. Events with nothing to say are skipped.</summary>
        public static List<(SimEvent ev, string line)> Lines(IReadOnlyList<SimEvent> recent, LogFilter filter, StationModel m, int max = 100)
        {
            var res = new List<(SimEvent, string)>();
            for (int i = recent.Count - 1; i >= 0 && res.Count < max; i--)
            {
                var e = recent[i];
                if ((Category(e) & filter) == 0) continue;
                var line = Narrator.Describe(e, m);
                if (line != null) res.Add((e, line));
            }
            res.Reverse();
            return res;
        }

        /// <summary>The agents an event is about, for "click a line to focus the actors".</summary>
        public static List<(string kind, int id)> Actors(SimEvent e)
        {
            var r = new List<(string, int)>();
            if (e.type == EventKind.Message)
            {
                if (MessageStyle.TryRef(e.from_ref, out var k1, out var i1)) r.Add((k1, i1));
                if (MessageStyle.TryRef(e.to_ref, out var k2, out var i2)) r.Add((k2, i2));
                return r;
            }
            if (e.official_id.HasValue) r.Add(("official", e.official_id.Value));
            if (e.voter_id.HasValue) r.Add(("voter", e.voter_id.Value));
            if (e.from_voter.HasValue) r.Add(("voter", e.from_voter.Value));
            if (e.to_voter.HasValue) r.Add(("voter", e.to_voter.Value));
            return r;
        }
    }

    /// <summary>Exit cause (F1 section 5): color-coded so the cause is readable, plus the cumulative counter.</summary>
    public static class ExitStyle
    {
        public static readonly string[] Reasons = { "balk", "renege", "queue", "closed", "return", "voted" };

        public static Tone ToneOf(string reason)
        {
            switch (reason)
            {
                case "balk": return Tone.Orange;
                case "renege": return Tone.Red;
                case "closed": return Tone.Grey;
                case "return": return Tone.Purple;
                case "voted": return Tone.Green;
                default: return Tone.Red;
            }
        }

        public static string Label(string reason)
        {
            switch (reason)
            {
                case "balk": return "no se forma";
                case "renege": return "se retira";
                case "queue": return "abandona";
                case "closed": return "casilla cerrada";
                case "return": return "no vuelve (sismo)";
                case "voted": return "votó";
                default: return reason;
            }
        }

        /// <summary>"42 > 25 min": perceived estimate against patience, shown in the thought bubble.</summary>
        public static string Thought(SimEvent e)
        {
            if (!e.estimate_s.HasValue || !e.patience_s.HasValue) return "…";
            return $"{Math.Round(e.estimate_s.Value / 60.0)} > {Math.Round(e.patience_s.Value / 60.0)} min";
        }

        /// <summary>
        /// The evacuee's return decision. The API does not send the probability (known gap, listed as an API
        /// request), so only the outcome is shown unless an event carries <c>p_return</c>.
        /// </summary>
        public static string ReturnDecision(SimEvent e, bool returns)
        {
            string outcome = returns ? "sí" : "no";
            return e.extra != null && e.extra.TryGetValue("p_return", out var p)
                ? $"volver {(double)p:0.00} → {outcome}" : returns ? "vuelve" : "no vuelve";
        }
    }

    /// <summary>
    /// Visual effects of a voter-level event, as data for <c>VoterFx</c>. Built from events only.
    /// </summary>
    public enum FxKind { None, Yield, Jockey, Balk, Renege, RetryLeave, RetryReturn, Recruit, Surge }

    public static class VoterFxLogic
    {
        public static FxKind Of(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.Yield: return FxKind.Yield;
                case EventKind.Jockey: return e.lost_place == true ? FxKind.Jockey : FxKind.None;
                case EventKind.Balk: return FxKind.Balk;
                case EventKind.Renege: return FxKind.Renege;
                case EventKind.RetryLeave: return FxKind.RetryLeave;
                case EventKind.RetryReturn: return FxKind.RetryReturn;
                case EventKind.Recruit: return FxKind.Recruit;
                case EventKind.Surge: return FxKind.Surge;
                default: return FxKind.None;
            }
        }

        /// <summary>Surge toast: "+12 electores".</summary>
        public static string SurgeToast(SimEvent e) => e.size.HasValue ? $"+{e.size.Value} electores" : "+ electores";
    }

    /// <summary>
    /// Per-desk lanes (F1 section 6). Events do not carry lanes, so the lane of a voter is known only from
    /// the last snapshot the display reached plus the events since (jockey, service start). Unknown = -1.
    /// </summary>
    public sealed class LaneBook
    {
        readonly Dictionary<int, int> lane = new Dictionary<int, int>();
        readonly Dictionary<int, int> patience = new Dictionary<int, int>();

        public void Clear() { lane.Clear(); patience.Clear(); }
        /// <summary>Declared patience in seconds of a voter, known only from snapshots; -1 when unknown.</summary>
        public int PatienceOf(int voterId) => patience.TryGetValue(voterId, out var p) ? p : -1;
        public int LaneOf(int voterId) => lane.TryGetValue(voterId, out var l) ? l : -1;

        public void AdoptSnapshot(Snapshot s)
        {
            lane.Clear();
            foreach (var v in s.voters) if (v.patience_s.HasValue) patience[v.id] = v.patience_s.Value;
            foreach (var v in s.voters) if (v.lane.HasValue) lane[v.id] = v.lane.Value;
            foreach (var d in s.desks) foreach (var id in d.lane) lane[id] = d.index;
        }

        public void Apply(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.Jockey: if (e.to_desk.HasValue) lane[e.VoterId] = e.to_desk.Value; break;
                case EventKind.StartVerification: lane[e.VoterId] = e.Resource; break;
                case EventKind.Abandon: case EventKind.Exit: case EventKind.InvalidDocument: case EventKind.Evacuated:
                case EventKind.RetryLeave: lane.Remove(e.VoterId); break;
                case EventKind.Earthquake: lane.Clear(); break;
            }
        }

        /// <summary>
        /// Ordered members of each lane within the verification queue: <c>result[desk]</c> keeps queue order.
        /// Voters whose lane is not known go to <paramref name="unassigned"/>.
        /// </summary>
        public List<int>[] Split(IReadOnlyList<int> verificationQueue, int deskCount, List<int> unassigned)
        {
            var r = new List<int>[Math.Max(1, deskCount)];
            for (int i = 0; i < r.Length; i++) r[i] = new List<int>();
            unassigned.Clear();
            foreach (var id in verificationQueue)
            {
                int l = LaneOf(id);
                if (l >= 0 && l < r.Length) r[l].Add(id); else unassigned.Add(id);
            }
            return r;
        }
    }

    /// <summary>Phase bar content (F2 section 2).</summary>
    public static class PhaseBarLogic
    {
        public sealed class Segment { public string Phase, Label; public bool Current, Done; }

        public static List<Segment> Build(string current)
        {
            int cur = Array.IndexOf(Phase.Order, current);
            var list = new List<Segment>();
            for (int i = 0; i < Phase.Order.Length; i++)
                list.Add(new Segment { Phase = Phase.Order[i], Label = Narrator.PhaseLabel(Phase.Order[i]), Current = i == cur, Done = cur >= 0 && i < cur });
            return list;
        }

        static readonly string[] BoardPosts = { "presidente", "secretario", "escrutador_1", "escrutador_2" };

        /// <summary>"3/4" staffed board posts and the roles still missing (during installation).</summary>
        public static (int staffed, int total, List<string> missing) Staffing(StationModel m)
        {
            var missing = new List<string>();
            foreach (var role in BoardPosts)
            {
                bool ok = m.Officials.Values.Any(o => o.Role == role && OfficialLook.OnSite(o.State) && o.State != OfficialState.Llegando);
                if (!ok) missing.Add(role);
            }
            return (BoardPosts.Length - missing.Count, BoardPosts.Length, missing);
        }

        /// <summary>Elapsed simulated seconds in the current phase, from the log of events; 0 if unknown.</summary>
        public static int ElapsedInPhase(StationModel m, int nowT)
        {
            for (int i = m.Recent.Count - 1; i >= 0; i--)
                if (m.Recent[i].type == EventKind.Phase) return Math.Max(0, nowT - m.Recent[i].t);
            return nowT;
        }
    }
}

namespace Electoral.Core
{
    using Newtonsoft.Json.Linq;

    /// <summary>
    /// Text of the agent inspector (F1 section 8) from <c>GET /sim/agent/{kind}/{id}</c>. The API never sends a vote;
    /// this only formats what it sends (attributes, state and the last decisions with their perceived inputs).
    /// </summary>
    public static class InspectorText
    {
        /// <summary>The decision rules of the model (agency.py), in plain Spanish.</summary>
        public static string RuleLabel(string rule)
        {
            switch (rule)
            {
                case "V1": return "¿Me formo? (espera estimada vs. paciencia)";
                case "V3": return "¿Sigo esperando? (espera restante vs. paciencia)";
                case "V4": return "Cede su lugar";
                case "V5": return "¿Cambio de fila?";
                case "V7": return "Llamado a ser funcionario";
                case "V8": return "¿Vuelvo tras el sismo?";
                case "P4": return "Petición de abrir o cerrar mesa";
                case "state": return "Cambio de estado";
                default: return rule ?? "?";
            }
        }

        static string Minutes(JToken s) => s == null || s.Type == JTokenType.Null ? "—" : $"{(double)s / 60.0:0.#} min";

        /// <summary>The perceived inputs of one decision, as "espera 3 min, p(quedarse) 0.87".</summary>
        public static string Inputs(JObject inputs)
        {
            if (inputs == null || inputs.Count == 0) return "";
            var parts = new List<string>();
            foreach (var p in inputs.Properties())
            {
                switch (p.Name)
                {
                    case "wait_est_s": parts.Add("espera " + Minutes(p.Value)); break;
                    case "p_stay": parts.Add("p(quedarse) " + ((double)p.Value).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); break;
                    case "p_return": parts.Add("p(volver) " + ((double)p.Value).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); break;
                    case "source": parts.Add("fuente " + ((string)p.Value == "board" ? "tablero" : "propia")); break;
                    case "open_after": parts.Add("mesas abiertas " + p.Value); break;
                    default: parts.Add(p.Name + " " + p.Value); break;
                }
            }
            return string.Join(", ", parts);
        }

        public static string Outcome(string o)
        {
            switch (o)
            {
                case "stay": return "se queda"; case "balk": return "no se forma"; case "return": return "vuelve"; case "leave": return "no vuelve";
                case "yielded": return "cedió"; case "accept": return "acepta"; case "decline": return "rechaza"; case "granted": return "concedido"; case "denied": return "negado";
                default: return o ?? "?";
            }
        }

        public static string CivicBand(double civic) => civic < 0.34 ? "baja" : civic < 0.67 ? "media" : "alta";

        /// <summary>Header and attribute lines of an inspected agent; never throws on missing fields.</summary>
        public static List<string> Summary(JObject a)
        {
            var l = new List<string>();
            if (a == null) return l;
            string kind = (string)a["kind"]; int id = a["id"] != null ? (int)a["id"] : 0;
            var at = a["attributes"] as JObject;
            if (kind == "official")
            {
                l.Add($"Funcionario {id}: {(string)a["role"] ?? "?"}");
                l.Add($"Estado: {(string)a["state"] ?? "?"}   origen: {(string)a["origin"] ?? "?"}");
                var post = a["post"] as JObject;
                if (post != null) l.Add("Puesto: " + (string)post["kind"] + (post["index"] != null ? " " + (int)post["index"] : ""));
                if (at != null) l.Add($"Fatiga: {(at["fatigue"] != null ? ((double)at["fatigue"]).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "—")}   habilidad: {(at["skill"] != null ? ((double)at["skill"]).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "—")}");
                var st = a["stats"] as JObject;
                if (st != null) l.Add($"Pausas: {st["breaks"]}   mensajes enviados: {st["messages_sent"]}");
            }
            else
            {
                l.Add($"Elector {id}");
                l.Add($"Estado: {(string)a["state"] ?? "?"}");
                if (at != null)
                {
                    var flags = new List<string>();
                    if ((bool?)at["senior"] == true) flags.Add("adulto mayor");
                    if ((bool?)at["mobility_limited"] == true) flags.Add("movilidad limitada");
                    if ((bool?)at["pregnant"] == true) flags.Add("embarazo");
                    if ((bool?)at["infant"] == true) flags.Add("con infante");
                    if ((bool?)at["official"] == true) flags.Add("funcionario");
                    l.Add("Prioridad: " + (flags.Count == 0 ? "ninguna" : string.Join(", ", flags)));
                    l.Add($"Paciencia: {Minutes(at["patience_s"])}   civismo: {(at["civic"] != null ? CivicBand((double)at["civic"]) : "—")}");
                    string lane = at["lane"] != null && at["lane"].Type != JTokenType.Null ? "   mesa " + ((int)at["lane"] + 1) : "";
                    l.Add($"Reintentos restantes: {at["retries_left"]}{lane}");
                }
            }
            return l;
        }

        /// <summary>The last decisions, newest first: "08:12  ¿Me formo? → se queda (espera 1.5 min, p(quedarse) 0.99)".</summary>
        public static List<string> Decisions(JObject a, int max = 8)
        {
            var l = new List<string>();
            if (!(a?["decisions"] is JArray arr)) return l;
            for (int i = arr.Count - 1; i >= 0 && l.Count < max; i--)
            {
                var d = (JObject)arr[i];
                string rule = (string)d["rule"], outcome = (string)d["outcome"];
                string inputs = Inputs(d["inputs"] as JObject);
                string what = rule == "state" ? $"{(string)d["role"]} → {outcome}" : $"{RuleLabel(rule)} → {Outcome(outcome)}";
                l.Add($"{Narrator.ClockText(d["t"] != null ? (int)d["t"] : 0)}  {what}{(inputs.Length > 0 ? " (" + inputs + ")" : "")}");
            }
            return l;
        }
    }
}
