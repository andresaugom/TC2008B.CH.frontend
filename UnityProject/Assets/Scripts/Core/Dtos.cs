using System.Collections.Generic;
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
    }

    public sealed class ResourceDto
    {
        public int id;
        public string state;   // idle | busy
        public int? voter;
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
    }

    public sealed class ResetResponse
    {
        public string scenario;
        public long seed;
        public JObject config;
        public Snapshot state;
    }

    public sealed class ScenariosResponse
    {
        public List<string> scenarios = new List<string>();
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
        public double? p_true, p_hat, se, z, p_value;
        public List<double?> ci95;
        public string winner;
        public bool tie;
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
    }
}
