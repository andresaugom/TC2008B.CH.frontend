using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Electoral.Core
{
    /// <summary>One inject button of the control panel (F2 section 1).</summary>
    public sealed class InjectSpec
    {
        public string Key, Label, Event;
        public string Tooltip(JObject config) => InjectCatalog.TooltipFor(this, config);
    }

    public static class InjectCatalog
    {
        public const string Quake = "earthquake", Surge = "surge", Stall = "list_stall", Booth = "booth_incident", Absence = "official_absence";

        public static readonly InjectSpec[] All =
        {
            new InjectSpec { Key = Quake, Label = "Sismo", Event = Quake },
            new InjectSpec { Key = Surge, Label = "Grupo", Event = Surge },
            new InjectSpec { Key = Stall, Label = "Falla de lista", Event = Stall },
            new InjectSpec { Key = Booth, Label = "Mampara", Event = Booth },
            new InjectSpec { Key = Absence, Label = "Falta funcionario", Event = Absence },
        };

        public static readonly string[] Severities = { null, "minor", "strong" };
        public static readonly string[] SeverityLabels = { "al azar", "leve", "fuerte" };
        public static readonly string[] Roles = { "escrutador_1", "escrutador_2", "secretario", "presidente", "suplente_1" };

        /// <summary>Params of the POST /sim/inject body; null when the button sends none.</summary>
        public static JObject Params(string key, int severityIndex = 0, int roleIndex = 0)
        {
            switch (key)
            {
                case Quake:
                    return severityIndex > 0 && severityIndex < Severities.Length ? new JObject { ["severity"] = Severities[severityIndex] } : null;
                case Absence:
                    return new JObject { ["role"] = Roles[Math.Max(0, Math.Min(roleIndex, Roles.Length - 1))] };
                default: return null;
            }
        }

        /// <summary>
        /// The effect stated before pressing (tooltip). Numbers come from the run's effective config when it is
        /// known, else from the API defaults documented in data-contract.md.
        /// </summary>
        public static string TooltipFor(InjectSpec s, JObject config)
        {
            switch (s.Key)
            {
                case Quake:
                    {
                        var c = config?["earthquake_response"]?["closure_min"];
                        string minor = c?["minor"] != null ? (string)c["minor"] : "8", strong = c?["strong"] != null ? (string)c["strong"] : "25";
                        return $"evacúa la casilla y la cierra {minor} min (leve) o {strong} min (fuerte)";
                    }
                case Surge: return "llegan 12 electores casi a la vez";
                case Stall: return "detiene la verificación 8 min (falla de la lista nominal)";
                case Booth: return "deja una mampara fuera de servicio 12 min; un escrutador va a apoyar";
                case Absence: return "el funcionario elegido falta: se aplica la sustitución";
                default: return "";
            }
        }

        /// <summary>One line for the toast after the API answered: the effect in plain Spanish, from the emitted events.</summary>
        public static string Summarize(StepResult r, StationModel m = null)
        {
            if (r?.events == null) return "sin respuesta";
            foreach (var e in r.events)
            {
                if (e.type == EventKind.Injected) continue;
                var line = Narrator.Caption(e) ?? Narrator.Describe(e, m);
                if (line != null) return line;
            }
            return "evento inyectado";
        }
    }

    /// <summary>Disables a button for a while after it is pressed (F2: 2 s). Times in real seconds.</summary>
    public sealed class Cooldown
    {
        readonly Dictionary<string, double> until = new Dictionary<string, double>();
        public double Seconds = 2.0;
        public void Start(string key, double now) => until[key] = now + Seconds;
        public bool Ready(string key, double now) => !until.TryGetValue(key, out var t) || now >= t;
    }

    /// <summary>
    /// Demo-mode captions (F2 section 5): at most two at a time, each for a few real seconds, skippable.
    /// </summary>
    public sealed class CaptionQueue
    {
        public const int MaxShown = 2;
        public double Ttl = 7.0;
        readonly List<(string text, double until)> shown = new List<(string, double)>();

        public void Add(string text, double now)
        {
            if (string.IsNullOrEmpty(text)) return;
            Expire(now);
            if (shown.Any(s => s.text == text)) return;
            shown.Add((text, now + Ttl));
            while (shown.Count > MaxShown) shown.RemoveAt(0);
        }

        public IReadOnlyList<string> Current(double now) { Expire(now); return shown.Select(s => s.text).ToList(); }
        public void Skip() => shown.Clear();
        void Expire(double now) => shown.RemoveAll(s => s.until <= now);
    }

    public static class Playback
    {
        /// <summary>Events worth jumping to ("next event" skips the quiet stretches).</summary>
        public static bool IsNotable(SimEvent e)
        {
            if (Narrator.Caption(e) != null) return true;
            switch (e.type)
            {
                case EventKind.Incident: case EventKind.IncidentResolved: case EventKind.Surge: case EventKind.Recruit:
                case EventKind.Renege: case EventKind.Yield: case EventKind.Phase: case EventKind.RetryLeave: case EventKind.Evacuated:
                    return true;
                case EventKind.Jockey: return e.lost_place == true;
                case EventKind.OfficialState: return e.state == OfficialState.Descanso || e.state == OfficialState.Incidente || e.state == OfficialState.Traslado;
                case EventKind.Message: return e.kind == "EVACUATE" || e.kind == "RECRUIT_CALL" || e.kind == "REQUEST_HELP";
                default: return false;
            }
        }

        /// <summary>Next speed step up or down from the current speed (keys ] and [).</summary>
        public static float StepSpeed(float[] steps, float current, int dir)
        {
            int idx = 0;
            for (int i = 0; i < steps.Length; i++) if (steps[i] <= current + 1e-3f) idx = i;
            return steps[Math.Max(0, Math.Min(steps.Length - 1, idx + dir))];
        }
    }

    /// <summary>The replay file (F2 section 1, [Should]): {scenario, seed, config, injections} as GET /sim/config returns it.</summary>
    public sealed class RunFile
    {
        public string scenario;
        public long seed;
        public JObject config;
        public JArray injections;

        public static RunFile FromConfigResponse(JObject r) => new RunFile
        {
            scenario = (string)r["scenario"], seed = r["seed"] != null ? (long)r["seed"] : 0,
            config = r["config"] as JObject, injections = r["injections"] as JArray ?? new JArray(),
        };

        public string ToJson() => JsonConvert.SerializeObject(new { app = "polling-station-run", version = 1, scenario, seed, config, injections }, Formatting.Indented);

        /// <summary>Parses a saved run; null (never an exception) when the text is not a run file.</summary>
        public static RunFile Parse(string json)
        {
            try
            {
                var o = JObject.Parse(json);
                if ((string)o["app"] != "polling-station-run" || o["seed"] == null) return null;
                return new RunFile { scenario = (string)o["scenario"], seed = (long)o["seed"], config = o["config"] as JObject, injections = o["injections"] as JArray ?? new JArray() };
            }
            catch (Exception) { return null; }
        }

        public string FileName => $"run_{(string.IsNullOrEmpty(scenario) ? "default" : scenario)}_seed{seed}.json";
    }
}
