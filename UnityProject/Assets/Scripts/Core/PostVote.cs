using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Electoral.Core
{
    /// <summary>One PREP stage event (digitize, transmit, capture, verify_publish) as the log reports it.</summary>
    public sealed class PrepStageRecord
    {
        public string Stage, Route;
        public int Attempt, T;
        /// <summary>Station of the pipeline: 0 digitize, 1 transmit, 2 capture, 3 verify/publish, 4 the CATD fallback.</summary>
        public int Station;
    }

    /// <summary>
    /// What the count, acta and PREP views may read (F2 sections 3 and 4), rebuilt from events only. Nothing here is a
    /// single vote: the tallies are aggregates and are null until the API reveals them (secrecy rule).
    /// </summary>
    public sealed class PostVoteState
    {
        public int ClosingT = -1;
        public int? CountDoneT, ActaT, PublishedT, Ballots;
        public int Recounts, RecountT = -1;
        public string RecountReason;
        public Dictionary<string, int> Counted;     // null until counting_done
        public Dictionary<string, int> Acta;        // null until acta_signed
        public Dictionary<string, int> Published;   // null until prep_published
        public bool ResultsPosted;
        public bool? ActaErrorDetected;
        public int? ActaErrorMagnitude;
        public int ActaErrorT = -1;
        public int PrepFailures, LastFailureT = -1;
        public string PrepRoute;                     // casilla | catd, from the first stage
        public bool CatdFallback;
        public int? ReceptionS, PublicationS;
        public readonly List<PrepStageRecord> Stages = new List<PrepStageRecord>();

        public bool HasPostVote => ClosingT >= 0;
        public bool CountDone => Counted != null;
        public bool ActaSigned => Acta != null;
        public bool IsPublished => Published != null;
        public bool ActaHasError => ActaErrorMagnitude.HasValue;

        public static int StationOf(string stage, string route, int attempt)
        {
            switch (stage)
            {
                case "digitize": return 0;
                case "transmit": return route == "catd" && attempt > 4 ? 4 : 1;
                case "capture": return 2;
                case "verify_publish": return 3;
                default: return -1;
            }
        }

        public static Dictionary<string, int> TallyOf(SimEvent e, IReadOnlyList<string> parties)
        {
            if (e.votes != null) return e.votes.Properties().ToDictionary(p => p.Name, p => (int)p.Value);
            if (e.votes_a.HasValue && e.votes_b.HasValue)
                return new Dictionary<string, int> { [parties[0]] = e.votes_a.Value, [parties[1]] = e.votes_b.Value };
            return null;
        }

        public void Apply(SimEvent e, IReadOnlyList<string> parties)
        {
            switch (e.type)
            {
                case EventKind.ClosingDeclared: ClosingT = e.t; break;
                case EventKind.Recount: Recounts = e.n ?? Recounts + 1; RecountReason = e.reason; RecountT = e.t; break;
                case EventKind.CountingDone:
                    CountDoneT = e.t; Ballots = e.ballots; Counted = TallyOf(e, parties); Recounts = e.recounts ?? Recounts;
                    break;
                case EventKind.ActaSigned: ActaT = e.t; Acta = TallyOf(e, parties); break;
                case EventKind.ResultsPosted: ResultsPosted = true; break;
                case EventKind.ActaError: ActaErrorDetected = e.detected; ActaErrorMagnitude = e.magnitude ?? 0; ActaErrorT = e.t; break;
                case EventKind.PrepStage:
                    {
                        if (e.stage == "digitize" && e.extra != null && e.extra.TryGetValue("route", out var r)) PrepRoute = (string)r;
                        string route = e.extra != null && e.extra.TryGetValue("route", out var rr) ? (string)rr : null;
                        var rec = new PrepStageRecord { Stage = e.stage, Route = route, Attempt = e.attempt ?? 1, T = e.t };
                        rec.Station = StationOf(e.stage, route, rec.Attempt);
                        if (rec.Station == 4) CatdFallback = true;
                        Stages.Add(rec);
                        break;
                    }
                case EventKind.PrepFailure: PrepFailures++; LastFailureT = e.t; break;
                case EventKind.PrepPublished:
                    PublishedT = e.t; ReceptionS = e.reception_s; PublicationS = e.publication_s;
                    Published = e.tally?.Properties().ToDictionary(p => p.Name, p => (int)p.Value);
                    break;
            }
        }
    }

    /// <summary>Derived rows and text for the count, acta and PREP panels and 3D views.</summary>
    public static class PostVoteLogic
    {
        public static readonly string[] StationNames = { "Digitalizar", "Transmitir", "Capturar", "Publicar", "CATD" };

        public sealed class TallyRow
        {
            public string Party;
            public int? Counted, Acta, Published;
            public bool ActaDiffers, PublishedDiffers;
        }

        /// <summary>Party rows with the counted, acta and published tallies; a column is null until its event happened.</summary>
        public static List<TallyRow> Rows(PostVoteState s, IReadOnlyList<string> parties)
        {
            var keys = new List<string>(parties);
            foreach (var d in new[] { s.Counted, s.Acta, s.Published })
                if (d != null) foreach (var k in d.Keys) if (!keys.Contains(k)) keys.Add(k);
            // "null" ballots last
            keys.Sort((a, b) => (a == "null" ? 1 : 0).CompareTo(b == "null" ? 1 : 0));
            var rows = new List<TallyRow>();
            foreach (var k in keys)
            {
                var r = new TallyRow { Party = k };
                if (s.Counted != null) r.Counted = s.Counted.TryGetValue(k, out var c) ? c : 0;
                if (s.Acta != null) r.Acta = s.Acta.TryGetValue(k, out var a) ? a : 0;
                if (s.Published != null) r.Published = s.Published.TryGetValue(k, out var p) ? p : 0;
                r.ActaDiffers = r.Counted.HasValue && r.Acta.HasValue && r.Counted != r.Acta;
                r.PublishedDiffers = r.Counted.HasValue && r.Published.HasValue && r.Counted != r.Published;
                rows.Add(r);
            }
            return rows;
        }

        /// <summary>Bin contents (counts per party) or null while the API has not revealed them: the bins then show a progress bar.</summary>
        public static Dictionary<string, int> BinCounts(PostVoteState s) => s.Counted;

        /// <summary>"Count table" status line. During the count only the elapsed time is known, never a partial tally.</summary>
        public static string CountStatus(PostVoteState s, int nowT)
        {
            if (!s.HasPostVote) return "";
            if (!s.CountDone)
            {
                string rc = s.Recounts > 0 ? $" · recuento #{s.Recounts}" : "";
                return $"Escrutinio en curso: {Mmss(nowT - s.ClosingT)}{rc}";
            }
            return $"Escrutinio terminado en {Mmss(s.CountDoneT.Value - s.ClosingT)}: {s.Ballots} boletas" + (s.Recounts > 0 ? $", {s.Recounts} recuento(s)" : "");
        }

        public static string ActaStatus(PostVoteState s)
        {
            if (!s.ActaSigned) return s.CountDone ? "Acta: el secretario la llena" : "Acta: pendiente";
            string err = s.ActaHasError
                ? $"error de transcripción de {s.ActaErrorMagnitude} voto(s), " + (s.ActaErrorDetected == true ? "detectado por el PREP" : "no detectado")
                : "sin errores";
            return $"Acta firmada ({Narrator.ClockText(s.ActaT.Value)}) · {err}";
        }

        /// <summary>Current PREP station (0..4) or -1 before the PREP starts; the last one once published.</summary>
        public static int CurrentStation(PostVoteState s) => s.Stages.Count == 0 ? -1 : s.Stages[s.Stages.Count - 1].Station;

        /// <summary>Seconds spent at each station so far (a bounce back to transmit adds to it); index = station.</summary>
        public static int[] StationSeconds(PostVoteState s, int nowT)
        {
            var secs = new int[PostVoteLogic.StationNames.Length];
            for (int i = 0; i < s.Stages.Count; i++)
            {
                int end = i + 1 < s.Stages.Count ? s.Stages[i + 1].T : (s.PublishedT ?? nowT);
                if (s.Stages[i].Station >= 0) secs[s.Stages[i].Station] += Math.Max(0, end - s.Stages[i].T);
            }
            return secs;
        }

        public static string Mmss(int seconds) { seconds = Math.Max(0, seconds); return seconds >= 3600 ? $"{seconds / 3600}h {seconds / 60 % 60:00}m" : $"{seconds / 60}:{seconds % 60:00}"; }

        public static string PrepStatus(PostVoteState s, int nowT)
        {
            if (s.Stages.Count == 0) return "PREP: aún no empieza";
            if (s.IsPublished) return $"PREP: publicado {Mmss(s.PublicationS ?? 0)} después del cierre (recepción a los {Mmss(s.ReceptionS ?? 0)})";
            int st = CurrentStation(s);
            var last = s.Stages[s.Stages.Count - 1];
            return $"PREP: {StationNames[Math.Max(0, st)]} (intento {last.Attempt}) hace {Mmss(nowT - last.T)}"
                + (s.PrepFailures > 0 ? $" · {s.PrepFailures} falla(s)" : "") + (s.CatdFallback ? " · ruta CATD" : "");
        }

        /// <summary>The tally of the winner line, e.g. "Rojo 49 · Azul 57"; null when not known.</summary>
        public static string TallyText(Dictionary<string, int> t) => t == null ? null : string.Join(" · ", t.Select(kv => $"{kv.Key} {kv.Value}"));
    }
}
