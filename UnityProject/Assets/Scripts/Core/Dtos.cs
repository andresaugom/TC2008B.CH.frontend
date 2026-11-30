using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Electoral.Core
{
    // DTOs mirror docs/data-contract.md field by field (snake_case on purpose).
    // Nullable ints are used where the API sends null (voter_id of station events, idle resource voter).

    public sealed class SimEvent
    {
        public int seq;
        public int t;
        public string type;
        public int? voter_id;
        public int? resource;
        public int[] voter_ids;          // collision_resolved
        public int[] affected_voters;    // earthquake
        public string reason;            // abandon: queue | closed | return
        public string outcome;           // exit: voted
        public bool? will_return;        // evacuated
        public bool senior, mobility_limited, pregnant, infant, official; // arrival

        // schema_version 2 (all optional: absent on older servers, ignored when unknown)
        public int? official_id;         // official_state, recruit
        public string role, state;       // official_state; state also desk_state and station_state
        public JObject post;             // official_state: {kind, index?}
        public int? desk, booth;         // desk_state, booth_state, incident
        [JsonProperty("operator")] public int? operator_id;       // desk_state
        public string kind;              // message kind, incident kind
        public int? duration_s;          // incident
        public string severity;          // earthquake, incident
        public int? size;                // surge
        public int? from_voter, to_voter; // yield
        public int? from_desk, to_desk;   // jockey
        public bool? lost_place;          // jockey: true = went to the tail of another lane
        public int? estimate_s, patience_s; // balk, renege
        public string stage;             // requeued, prep_stage
        public string phase;             // phase
        public int? attempt;             // prep_stage, prep_failure
        public bool? injected;           // incident, surge (a manual injection)
        public JObject payload;          // message
        [JsonProperty("from")] public JToken from_ref;  // message: {kind, id}
        [JsonProperty("to")] public JToken to_ref;      // message: {kind, id}, a list, or "*"
        public int? ballots, recounts, n; // counting_done, recount
        public JObject votes;            // counting_done / acta_signed with several parties
        public int? votes_a, votes_b;    // two-party counting_done / acta_signed
        public JObject tally;            // prep_published
        public int? reception_s, publication_s; // prep_published
        public bool? detected;           // acta_error
        public int? magnitude;           // acta_error
        /// <summary>Every field this client does not know, kept so nothing is lost.</summary>
        [JsonExtensionData] public Dictionary<string, JToken> extra;
        public int VoterId => voter_id ?? 0;
        public int Resource => resource ?? 0;
    }

    public sealed class StepResult
    {
        public int clock_s;
        public bool open;
        public bool finished;
        public int seq;
        public List<SimEvent> events = new List<SimEvent>();
    }

    public sealed class LocationDto
    {
        public string zone;
        public int index;
    }

    public sealed class SnapVoter
    {
        public int id;
        public string state;
        public LocationDto location;
        public bool senior, mobility_limited, pregnant, infant, official;
        public int? patience_s, retries_left; // schema_version 2
        public int? lane;                     // per-desk lanes only
    }

    public sealed class ResourceDto
    {
        public int id;
        public string state;   // idle | busy (| closed, for a booth out of service)
        public int? voter;
        public int? busy_until; // schema_version 2: tick at which the service ends
    }

    public sealed class OfficialDto
    {
        public int id;
        public string role, state, origin;
        public JObject post;
        public double fatigue;
    }

    public sealed class DeskDto
    {
        public int index;
        public string state;
        [JsonProperty("operator")] public int? operator_id;
        public List<int> lane = new List<int>(); // voter ids, per-desk lanes only
    }

    public sealed class NoticeBoardDto
    {
        public double? verification_s, booth_s, urn_s, age_s;
        public int? open_desks;
    }

    public sealed class PrepDto
    {
        public string stage;
        public int attempt;
    }

    public sealed class ResourcesDto
    {
        public List<ResourceDto> verifiers = new List<ResourceDto>();
        public List<ResourceDto> booths = new List<ResourceDto>();
        public List<ResourceDto> urn = new List<ResourceDto>();
        public List<ResourceDto> ForStage(int stage) => stage == Stage.Verification ? verifiers : stage == Stage.Booth ? booths : urn;
    }

    public sealed class CountersDto
    {
        public int arrived, voted, abandoned, invalid, abandoned_earthquake;
    }

    public sealed class Snapshot
    {
        public int clock_s;
        public bool open;
        public bool station_open;
        public bool finished;
        public int seq;
        public Dictionary<string, List<int>> queues = new Dictionary<string, List<int>>();
        public ResourcesDto resources = new ResourcesDto();
        public List<SnapVoter> voters = new List<SnapVoter>();
        public CountersDto counters = new CountersDto();

        // schema_version 2
        public int? schema_version;
        public string phase, station_state;
        public List<OfficialDto> officials = new List<OfficialDto>();
        public List<DeskDto> desks = new List<DeskDto>();
        public NoticeBoardDto notice_board;
        public PrepDto prep;
        public bool HasV2 => (schema_version ?? 1) >= 2 && officials != null && officials.Count > 0;
    }

    public sealed class ResetResponse
    {
        public string scenario;
        public long seed;
        public JObject config;
        public Snapshot state;
    }

    public sealed class ProfileInfo
    {
        public string id, dataset;
        public int n_voters;
        public bool synthetic;
    }

    public sealed class ScenariosResponse
    {
        public List<string> scenarios = new List<string>();
        public List<ProfileInfo> profiles = new List<ProfileInfo>();
    }

    public sealed class Stat
    {
        public double? n, mean, median, p90, max;
    }

    public sealed class QueueStat
    {
        public double? max, mean;
    }

    public sealed class ThroughputDto
    {
        public double? voted_per_hour;
        public List<int> voted_by_hour_of_day = new List<int>();
    }

    public sealed class ResultDto
    {
        public bool revealed;
        public List<string> parties;
        public Dictionary<string, int> votes;
        public int? n;
        public double? se, z, p_value;
        public string winner;
        public bool tie;
        public bool multi_party;
        // Two parties: numbers. Several parties: objects keyed by party. Read via the helpers below.
        public JToken p_true, p_hat, ci95;
        public double? PTrue => Num(p_true);
        public double? PHat => Num(p_hat);
        public List<double?> Ci95 => p_hat != null && ci95 is JArray a && a.Count == 2
            ? new List<double?> { (double?)a[0], (double?)a[1] } : null;
        public Dictionary<string, double> PHatByParty => p_hat is JObject o ? o.ToObject<Dictionary<string, double>>() : null;
        static double? Num(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double?)t : null;
    }

    public sealed class MetricsDto
    {
        public int clock_s;
        public bool finished;
        public Dictionary<string, int> counts = new Dictionary<string, int>();
        public Dictionary<string, double?> outcome_rates = new Dictionary<string, double?>();
        public Dictionary<string, Stat> time_in_station_s = new Dictionary<string, Stat>();
        public Dictionary<string, Stat> wait_s = new Dictionary<string, Stat>();
        public Dictionary<string, QueueStat> queues = new Dictionary<string, QueueStat>();
        public Dictionary<string, double?> utilization = new Dictionary<string, double?>();
        public ThroughputDto throughput;
        public double? overrun_s;
        public ResultDto result;
        public JObject agents, events, post_vote; // schema_version 2, read loosely by the statistics views
        public JObject little, collisions;
    }

    // ---- statistics window (specs F3); every number is nullable and every list may be empty
    public sealed class SeriesDto
    {
        public string stat;
        public List<int> t = new List<int>();
        public List<double> values = new List<double>();
    }

    public sealed class KdeDto
    {
        public List<double> x = new List<double>(), y = new List<double>();
    }

    public sealed class TheoreticalDto
    {
        public string name;
        public JObject @params;
        public List<double> x = new List<double>(), y = new List<double>();
    }

    public sealed class DistributionDto
    {
        public int n;
        public List<double> bins = new List<double>();
        public List<int> counts = new List<int>();
        public KdeDto kde = new KdeDto();
        public TheoreticalDto theoretical;   // null when the model has no density for it
        public bool IsEmpty => n < 5 || counts.Count == 0;
    }

    public sealed class ValidationRow
    {
        public string quantity, note;
        public double? real, simulated;
        public List<double?> ci95;
        public bool? within_ci;
        public bool by_construction;
    }

    public sealed class ValidationCard
    {
        public string profile;
        public int reps;
        public List<ValidationRow> rows = new List<ValidationRow>();
        public List<string> not_validated = new List<string>();
        public List<string> assumed = new List<string>();
    }

    public sealed class ReportDto
    {
        public string scenario;
        public long seed;
        public JObject metrics, result, post_vote, event_counts, message_counts;
        public JArray prep_timeline;
    }
}
