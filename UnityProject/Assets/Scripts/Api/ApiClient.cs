using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;
using Electoral.Core;

namespace Electoral.Api
{
    public readonly struct ApiFailure
    {
        public readonly long Status;      // HTTP status, 0 when the server was not reached
        public readonly string Message;
        public bool IsNetwork => Status == 0;
        public ApiFailure(long status, string message) { Status = status; Message = message; }
        public override string ToString() => Status == 0 ? $"network: {Message}" : $"HTTP {Status}: {Message}";
    }

    /// <summary>
    /// Thin wrapper over UnityWebRequest for the Flask API (docs/data-contract.md). Every call is a
    /// coroutine that ends in exactly one callback: onOk(result) or onFail(failure).
    /// </summary>
    public sealed class ApiClient
    {
        // The API sends null for statistics that do not exist yet (e.g. a mean over zero voters).
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore };

        public string BaseUrl;
        public int TimeoutSeconds = 5;

        public ApiClient(string baseUrl) { BaseUrl = baseUrl.TrimEnd('/'); }

        public IEnumerator Health(Action onOk, Action<ApiFailure> onFail)
            => Send<JObject>("GET", "/health", null, _ => onOk(), onFail);

        public IEnumerator Scenarios(Action<ScenariosResponse> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/scenarios", null, ok, fail);

        public IEnumerator Reset(string scenario, long? seed, Action<ResetResponse> ok, Action<ApiFailure> fail)
        {
            var body = new JObject();
            if (!string.IsNullOrEmpty(scenario)) body["scenario"] = scenario;
            if (seed.HasValue) body["seed"] = seed.Value;
            return Send("POST", "/sim/reset", body.ToString(Formatting.None), ok, fail);
        }

        /// <summary>Reset with a calibration profile and/or injections to replay (schema_version 2).</summary>
        public IEnumerator Reset(string scenario, long? seed, string profile, JArray injections,
            Action<ResetResponse> ok, Action<ApiFailure> fail)
        {
            var body = new JObject();
            if (!string.IsNullOrEmpty(scenario)) body["scenario"] = scenario;
            if (seed.HasValue) body["seed"] = seed.Value;
            if (!string.IsNullOrEmpty(profile)) body["profile"] = profile;
            if (injections != null && injections.Count > 0) body["injections"] = injections;
            return Send("POST", "/sim/reset", body.ToString(Formatting.None), ok, fail);
        }

        /// <summary>Reset replaying a saved run: the effective config of that run plus its injections.</summary>
        public IEnumerator Reset(string scenario, long? seed, JObject config, string profile, JArray injections,
            Action<ResetResponse> ok, Action<ApiFailure> fail)
        {
            var body = new JObject();
            if (!string.IsNullOrEmpty(scenario)) body["scenario"] = scenario;
            if (seed.HasValue) body["seed"] = seed.Value;
            if (config != null) body["config"] = config;
            if (!string.IsNullOrEmpty(profile)) body["profile"] = profile;
            if (injections != null && injections.Count > 0) body["injections"] = injections;
            return Send("POST", "/sim/reset", body.ToString(Formatting.None), ok, fail);
        }

        /// <summary>{scenario, seed, config, injections} of the current run (what a replay needs).</summary>
        public IEnumerator Config(Action<JObject> ok, Action<ApiFailure> fail) => Send("GET", "/sim/config", null, ok, fail);

        /// <summary>Injects an event now: earthquake, surge, list_stall, booth_incident or official_absence.
        /// The result's events (the first is "injected") are the ones to apply, like a step result.</summary>
        public IEnumerator Inject(string eventName, JObject parameters, Action<StepResult> ok, Action<ApiFailure> fail)
        {
            var body = new JObject { ["event"] = eventName };
            if (parameters != null) body["params"] = parameters;
            return Send("POST", "/sim/inject", body.ToString(Formatting.None), ok, fail);
        }

        /// <summary>Inspector view of a voter or an official: state, attributes (never a vote), last decisions.</summary>
        public IEnumerator Agent(string kind, int id, Action<JObject> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/agent/" + kind + "/" + id, null, ok, fail);

        public IEnumerator Series(string stat, int? bins, Action<SeriesDto> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/series?stat=" + stat + (bins.HasValue ? "&bins=" + bins.Value : ""), null, ok, fail);

        public IEnumerator Distributions(int bins, Action<Dictionary<string, DistributionDto>> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/distributions?bins=" + bins, null, ok, fail);

        /// <summary>The validation card; fails with HTTP 404 when no calibration profile is in use.</summary>
        public IEnumerator Validation(int reps, Action<ValidationCard> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/validation?reps=" + reps, null, ok, fail);

        /// <summary>Final summary; fails with HTTP 409 until the simulation is finished.</summary>
        public IEnumerator Report(Action<ReportDto> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/report", null, ok, fail);

        public IEnumerator Step(int ticks, Action<StepResult> ok, Action<ApiFailure> fail)
            => Send("POST", "/sim/step", "{\"ticks\":" + ticks + "}", ok, fail);

        public IEnumerator State(Action<Snapshot> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/state", null, ok, fail);

        public IEnumerator Events(int since, Action<StepResult> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/events?since=" + since, null, ok, fail);

        public IEnumerator Metrics(Action<MetricsDto> ok, Action<ApiFailure> fail)
            => Send("GET", "/sim/metrics", null, ok, fail);

        IEnumerator Send<T>(string method, string path, string json, Action<T> ok, Action<ApiFailure> fail)
        {
            using (var req = new UnityWebRequest(BaseUrl + path, method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = TimeoutSeconds;
                if (json != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.SetRequestHeader("Content-Type", "application/json");
                }
                yield return req.SendWebRequest();

                string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError
                    || (req.result == UnityWebRequest.Result.ProtocolError && req.responseCode == 0))
                {
                    fail(new ApiFailure(0, req.error));
                }
                else if (req.responseCode >= 400)
                {
                    fail(new ApiFailure(req.responseCode, ErrorMessage(text) ?? req.error));
                }
                else
                {
                    T value;
                    try { value = JsonConvert.DeserializeObject<T>(text, Settings); }
                    catch (Exception e) { fail(new ApiFailure(-1, "bad JSON from " + path + ": " + e.Message)); yield break; }
                    ok(value);
                }
            }
        }

        static string ErrorMessage(string text)
        {
            try { return JObject.Parse(text)?["error"]?.ToString(); } catch { return null; }
        }
    }
}
