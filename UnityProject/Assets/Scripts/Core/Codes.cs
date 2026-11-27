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
