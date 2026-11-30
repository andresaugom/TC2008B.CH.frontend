namespace Electoral.Core
{
    /// <summary>Stable codes from the API data contract (docs/data-contract.md in the API repo).</summary>
    public static class Zone
    {
        public const string QueueVerification = "queue_verification";
        public const string Verifier = "verifier";
        public const string QueueBooth = "queue_booth";
        public const string Booth = "booth";
        public const string QueueUrn = "queue_urn";
        public const string Urn = "urn";
        public const string OutsideRetry = "outside_retry"; // reserved: voters waiting to retry are not in snapshots
    }

    public static class VoterState
    {
        public const string EnCamino = "EN_CAMINO";
        public const string EsperandoVerificacion = "ESPERANDO_VERIFICACION";
        public const string Verificando = "VERIFICANDO";
        public const string EsperandoMampara = "ESPERANDO_MAMPARA";
        public const string EnMampara = "EN_MAMPARA";
        public const string EsperandoUrna = "ESPERANDO_URNA";
        public const string EnUrna = "EN_URNA";
        public const string Finalizado = "FINALIZADO";
        public const string Abandono = "ABANDONO";
        public const string DocumentoInvalido = "DOCUMENTO_INVALIDO";
        public const string Evacuado = "EVACUADO";
        public const string AbandonoSismo = "ABANDONO_SISMO";
        public const string FuereReintento = "FUERA_REINTENTO";
    }

    public static class OfficialState
    {
        public const string Ausente = "AUSENTE", Llegando = "LLEGANDO", Instalando = "INSTALANDO";
        public const string Libre = "LIBRE", Atendiendo = "ATENDIENDO", Descanso = "DESCANSO";
        public const string Traslado = "TRASLADO", Incidente = "INCIDENTE", Evacuado = "EVACUADO";
        public const string Escrutinio = "ESCRUTINIO", Acta = "ACTA", Entrega = "ENTREGA", Fin = "FIN";
    }

    public static class DeskState
    {
        public const string Closed = "closed", Idle = "idle", Busy = "busy", Blocked = "blocked", Away = "away";
    }

    public static class Phase
    {
        public const string Installing = "installing", Voting = "voting", Closing = "closing";
        public const string Counting = "counting", Acta = "acta", Prep = "prep", Done = "done";
        public static readonly string[] Order = { Installing, Voting, Closing, Counting, Acta, Prep, Done };
    }

    public static class StationPhase
    {
        public const string Installing = "installing", Open = "open", Closing = "closing", Closed = "closed";
    }

    public static class EventKind
    {
        public const string Arrival = "arrival";
        public const string CollisionResolved = "collision_resolved";
        public const string Abandon = "abandon";
        public const string StartVerification = "start_verification";
        public const string EndVerification = "end_verification";
        public const string InvalidDocument = "invalid_document";
        public const string StartBooth = "start_booth";
        public const string EndBooth = "end_booth";
        public const string StartUrn = "start_urn";
        public const string EndUrn = "end_urn";
        public const string Exit = "exit";
        public const string Close = "close";
        public const string Earthquake = "earthquake";
        public const string Evacuated = "evacuated";
        public const string StationReopened = "station_reopened";
        public const string Return = "return";

        // schema_version 2 (additive; clients ignore anything they do not know)
        public const string Message = "message";
        public const string OfficialState = "official_state";
        public const string StationState = "station_state";
        public const string DeskState = "desk_state";
        public const string BoothState = "booth_state";
        public const string Incident = "incident";
        public const string IncidentResolved = "incident_resolved";
        public const string Surge = "surge";
        public const string Recruit = "recruit";
        public const string Balk = "balk";
        public const string Renege = "renege";
        public const string Yield = "yield";
        public const string Jockey = "jockey";
        public const string RetryLeave = "retry_leave";
        public const string RetryReturn = "retry_return";
        public const string Requeued = "requeued";
        public const string UrnSealed = "urn_sealed";
        public const string UrnOpened = "urn_opened";
        public const string Phase = "phase";
        public const string ClosingDeclared = "closing_declared";
        public const string Recount = "recount";
        public const string CountingDone = "counting_done";
        public const string ActaSigned = "acta_signed";
        public const string ResultsPosted = "results_posted";
        public const string ActaError = "acta_error";
        public const string PrepStage = "prep_stage";
        public const string PrepFailure = "prep_failure";
        public const string PrepPublished = "prep_published";
        public const string Injected = "injected";
    }

    /// <summary>The three service stages, in the order of the voter's path. Index = stage id.</summary>
    public static class Stage
    {
        public const int Verification = 0;
        public const int Booth = 1;
        public const int Urn = 2;
        public const int Count = 3;

        public static readonly string[] Names = { "verification", "booth", "urn" };
        public static readonly string[] QueueZones = { Zone.QueueVerification, Zone.QueueBooth, Zone.QueueUrn };
        public static readonly string[] ResourceZones = { Zone.Verifier, Zone.Booth, Zone.Urn };
    }
}
