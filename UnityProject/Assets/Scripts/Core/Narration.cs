using System;
using System.Collections.Generic;

namespace Electoral.Core
{
    /// <summary>
    /// Plain-language (Spanish) text for events: the log panel lines (F1 section 8), the demo-mode
    /// captions (F2 section 5) and the message bubbles (F1 section 4). Pure C#, unit-tested.
    /// </summary>
    public static class Narrator
    {
        /// <summary>The station opens at 08:00; ticks are simulated seconds since then.</summary>
        public static string ClockText(int tick, int startHour = 8)
        {
            int total = startHour * 3600 + Math.Max(0, tick);
            return $"{(total / 3600) % 24:00}:{(total / 60) % 60:00}";
        }

        public static string KindLabel(string kind)
        {
            switch (kind)
            {
                case "REQUEST_BREAK": return "¿Pausa?";
                case "BREAK_GRANTED": return "Pausa concedida";
                case "BREAK_DENIED": return "Sigue en su mesa";
                case "REQUEST_HELP": return "Ayuda";
                case "INCIDENT_REPORT": return "Incidente";
                case "OPEN_DESK": return "Abre mesa";
                case "CLOSE_DESK": return "Cierra mesa";
                case "ANNOUNCE_WAIT": return "Aviso de espera";
                case "YIELD_OFFER": return "Cedo el paso";
                case "YIELD_ACCEPT": return "Gracias";
                case "YIELD_DECLINE": return "No, gracias";
                case "RECRUIT_CALL": return "Se necesita escrutador";
                case "EVACUATE": return "¡Evacuar!";
                case "REOPEN": return "Reabrir";
                case "DELIVER_ACTA": return "Entrega de acta";
                case "ACK": return "Recibido";
                default: return kind ?? "?";
            }
        }

        static string Role(string role)
        {
            switch (role)
            {
                case "presidente": return "el presidente";
                case "secretario": return "el secretario";
                case "escrutador_1": return "el escrutador 1";
                case "escrutador_2": return "el escrutador 2";
                default:
                    return role != null && role.StartsWith("suplente") ? "el suplente " + role.Substring(role.IndexOf('_') + 1)
                        : role != null && role.StartsWith("temporal") ? "un elector reclutado" : role ?? "un funcionario";
            }
        }

        /// <summary>One line for the event log, or null for events with nothing to say.</summary>
        public static string Describe(SimEvent e, StationModel m = null)
        {
            string at = ClockText(e.t);
            string body = Body(e, m);
            return body == null ? null : $"{at}  {body}";
        }

        static string Body(SimEvent e, StationModel m)
        {
            switch (e.type)
            {
                case EventKind.Arrival: return $"Llega el elector {e.VoterId}";
                case EventKind.Abandon:
                    return e.reason == "balk" ? $"El elector {e.VoterId} no se forma (espera estimada demasiado larga)"
                        : e.reason == "renege" ? $"El elector {e.VoterId} se retira de la fila"
                        : e.reason == "closed" ? $"El elector {e.VoterId} llega con la casilla cerrada"
                        : e.reason == "return" ? $"El elector {e.VoterId} decide no volver tras el sismo"
                        : $"El elector {e.VoterId} abandona por la fila";
                case EventKind.Balk: return $"Elector {e.VoterId}: espera estimada {Min(e.estimate_s)} > paciencia {Min(e.patience_s)}";
                case EventKind.Renege: return $"Elector {e.VoterId}: espera restante {Min(e.estimate_s)} > paciencia {Min(e.patience_s)}";
                case EventKind.Yield: return $"El elector {e.from_voter} cede su lugar al elector {e.to_voter}";
                case EventKind.Jockey: return $"El elector {e.VoterId} cambia de la mesa {e.from_desk} a la mesa {e.to_desk}";
                case EventKind.RetryLeave: return $"El elector {e.VoterId} sale y volverá a intentarlo";
                case EventKind.RetryReturn: return $"El elector {e.VoterId} regresa";
                case EventKind.Recruit: return $"El elector {e.VoterId} es reclutado como funcionario de casilla";
                case EventKind.Exit: return $"El elector {e.VoterId} votó";
                case EventKind.InvalidDocument: return $"El elector {e.VoterId} no presentó documento válido";
                case EventKind.OfficialState:
                    return e.state == OfficialState.Ausente ? $"Falta {Role(e.role)}"
                        : e.state == OfficialState.Descanso ? $"{Cap(Role(e.role))} toma una pausa"
                        : e.state == OfficialState.Incidente ? $"{Cap(Role(e.role))} atiende un incidente"
                        : e.state == OfficialState.Evacuado ? $"{Cap(Role(e.role))} evacúa"
                        : e.state == OfficialState.Traslado ? $"{Cap(Role(e.role))} va a apoyar la mampara"
                        : e.state == OfficialState.Escrutinio ? $"{Cap(Role(e.role))} participa en el escrutinio"
                        : null; // routine state changes are shown by the state ring, not the log
                case EventKind.StationState:
                    return e.state == StationPhase.Installing ? "La casilla se está instalando"
                        : e.state == StationPhase.Open ? "La casilla abre" : null;
                case EventKind.DeskState:
                    return e.state == DeskState.Blocked ? $"La mesa {e.desk} se detiene" : e.state == DeskState.Closed ? $"La mesa {e.desk} cierra" : null;
                case EventKind.Incident:
                    return e.kind == "list_stall" ? $"Falla en la lista nominal: la verificación se detiene {Min(e.duration_s)}"
                        : e.kind == "booth" ? $"La mampara {e.booth} queda fuera de servicio {Min(e.duration_s)}"
                        : e.kind == "earthquake" ? $"Sismo ({e.severity}): la casilla cierra {Min(e.duration_s)}" : "Incidente";
                case EventKind.IncidentResolved: return "Incidente resuelto";
                case EventKind.Surge: return $"Llega un grupo de {e.size} electores";
                case EventKind.Earthquake: return "¡Sismo! Se evacúa la casilla";
                case EventKind.Return: return $"El elector {e.VoterId} vuelve tras el sismo";
                case EventKind.StationReopened: return "La casilla reabre";
                case EventKind.Close: return "Termina la hora de votación";
                case EventKind.Phase: return $"Fase: {PhaseLabel(e.phase)}";
                case EventKind.Recount: return $"Recuento #{e.n}: los totales no cuadran";
                case EventKind.CountingDone: return $"Escrutinio terminado ({e.ballots} boletas)";
                case EventKind.ActaSigned: return "Se firma el acta";
                case EventKind.ResultsPosted: return "Se publican los resultados afuera de la casilla";
                case EventKind.ActaError: return e.detected == true ? "Error de transcripción en el acta (el PREP lo detectará)" : "Error de transcripción en el acta";
                case EventKind.PrepStage: return $"PREP: {StageLabel(e.stage)} (intento {e.attempt})";
                case EventKind.PrepFailure: return $"PREP: falla la transmisión (intento {e.attempt})";
                case EventKind.PrepPublished: return $"PREP: resultado publicado tras {Min(e.publication_s)}";
                case EventKind.Injected: return "Evento inyectado manualmente";
                case EventKind.Message: return $"{Cap(Who(e.from_ref))} → {Who(e.to_ref)}: {KindLabel(e.kind)}";
                default: return null;
            }
        }

        /// <summary>Demo-mode caption for the notable events only (F2 section 5); null otherwise.</summary>
        public static string Caption(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.OfficialState when e.state == OfficialState.Ausente: return $"Falta {Role(e.role)}: se aplica la sustitución";
                case EventKind.Recruit: return "Faltan funcionarios: se recluta a un elector de la fila";
                case EventKind.Surge: return $"Llega un grupo de {e.size} electores a la vez";
                case EventKind.Incident when e.kind == "list_stall": return "Falla la lista nominal: se detiene la verificación";
                case EventKind.Incident when e.kind == "booth": return "Una mampara queda fuera de servicio";
                case EventKind.Earthquake: return "Sismo: la presidencia ordena evacuar";
                case EventKind.StationReopened: return "La casilla reabre tras la inspección";
                case EventKind.Close: return "Se acaba la hora de votación";
                case EventKind.CountingDone: return $"Escrutinio terminado: {e.ballots} boletas";
                case EventKind.Recount: return "Los totales no cuadran: recuento";
                case EventKind.ActaSigned: return "Se firma el acta de escrutinio y cómputo";
                case EventKind.PrepPublished: return $"Se publicó el resultado en el PREP tras {Min(e.publication_s)}";
                default: return null;
            }
        }

        public static string PhaseLabel(string phase)
        {
            switch (phase)
            {
                case Phase.Installing: return "Instalación";
                case Phase.Voting: return "Votación";
                case Phase.Closing: return "Cierre";
                case Phase.Counting: return "Escrutinio";
                case Phase.Acta: return "Acta";
                case Phase.Prep: return "PREP";
                case Phase.Done: return "Fin";
                default: return phase ?? "?";
            }
        }

        public static string StageLabel(string stage)
        {
            switch (stage)
            {
                case "digitize": return "digitalizar";
                case "transmit": return "transmitir";
                case "capture": return "capturar";
                case "verify_publish": return "verificar y publicar";
                default: return stage ?? "?";
            }
        }

        static string Min(int? seconds) => seconds.HasValue ? $"{seconds.Value / 60.0:0.#} min" : "?";
        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        static string Who(Newtonsoft.Json.Linq.JToken t)
        {
            if (t == null) return "?";
            if (t.Type == Newtonsoft.Json.Linq.JTokenType.String) return (string)t == "*" ? "todos" : (string)t;
            if (t is Newtonsoft.Json.Linq.JArray a) return a.Count + " electores";
            string kind = (string)t["kind"], id = (string)t["id"];
            return kind == "official" ? $"funcionario {id}" : kind == "voter" ? $"elector {id}" : $"{kind} {id}";
        }
    }

    /// <summary>
    /// Decides which message bubbles to draw (F1 section 4): at most <see cref="MaxAlive"/> at once,
    /// repeated messages of one kind from one sender coalesced, higher-priority kinds win a full board.
    /// Times are display seconds.
    /// </summary>
    public sealed class BubbleBudget
    {
        public const int MaxAlive = 6;
        public const double Lifetime = 1.5;

        static readonly string[] PriorityOrder =
        {
            "EVACUATE", "INCIDENT_REPORT", "REQUEST_HELP", "RECRUIT_CALL", "YIELD_OFFER", "YIELD_ACCEPT",
            "YIELD_DECLINE", "REQUEST_BREAK", "ANNOUNCE_WAIT",
        };

        public sealed class Bubble
        {
            public string Kind, Sender;
            public double Born;
        }

        readonly List<Bubble> alive = new List<Bubble>();
        public IReadOnlyList<Bubble> Alive => alive;

        /// <summary>Lower number = more important. Unlisted kinds rank last.</summary>
        public static int Priority(string kind)
        {
            int i = Array.IndexOf(PriorityOrder, kind);
            return i < 0 ? PriorityOrder.Length : i;
        }

        /// <summary>Returns true if a bubble should be drawn for this message.</summary>
        public bool TryShow(string kind, string sender, double now)
        {
            alive.RemoveAll(b => now - b.Born >= Lifetime);
            foreach (var b in alive)
                if (b.Kind == kind && b.Sender == sender) { b.Born = now; return false; } // coalesce: refresh only
            if (alive.Count >= MaxAlive)
            {
                int worst = 0;
                for (int i = 1; i < alive.Count; i++)
                    if (Priority(alive[i].Kind) > Priority(alive[worst].Kind)) worst = i;
                if (Priority(kind) >= Priority(alive[worst].Kind)) return false; // not more important
                alive.RemoveAt(worst);
            }
            alive.Add(new Bubble { Kind = kind, Sender = sender, Born = now });
            return true;
        }
    }
}
