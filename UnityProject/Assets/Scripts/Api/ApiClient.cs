using System;
using System.Collections;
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
