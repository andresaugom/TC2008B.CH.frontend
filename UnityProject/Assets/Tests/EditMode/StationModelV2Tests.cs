using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Electoral.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    /// <summary>
    /// schema_version 2 (specs F1/F2/F3): officials, desks, phases, messages, the new voter events.
    /// Fixtures are recorded from S7_demo and S7_full (tools/record_fixture.py).
    /// </summary>
    public class StationModelV2Tests
    {
        sealed class Fixture
        {
            public ResetResponse reset;
            public StepResult all_events;
            public List<FixtureStep> steps;
            public MetricsDto metrics;
        }

        sealed class FixtureStep
        {
            public StepResult result;
            public Snapshot snapshot;
        }

        static readonly string[] V2Names = { "S7_demo_seed3", "S7_full_seed2" };

        static string Path_(string name) => Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", name + ".json");
        static Fixture Load(string name) => JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path_(name)));

        static StationModel Fresh(Snapshot s)
        {
            var m = new StationModel();
            m.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            return m;
        }

        [Test]
        public void Replay_MatchesEverySnapshot_IncludingOfficialsDesksAndPhase([ValueSource(nameof(V2Names))] string name)
        {
            var f = Load(name);
            Assert.IsTrue(f.reset.state.HasV2, "fixture must be schema_version 2");
            var model = Fresh(f.reset.state);
            model.LoadSnapshot(f.reset.state); // bootstrap, as the client does on reset
            int checks = 0;
            foreach (var step in f.steps)
            {
                foreach (var e in step.result.events) model.Apply(e);
                model.Finished = step.result.finished;
                var diff = model.Diff(step.snapshot);
                Assert.IsEmpty(diff, $"at clock {step.result.clock_s}: {string.Join("; ", diff)}");
                checks++;
            }
            Assert.Greater(checks, 100);
            Assert.AreEqual(0, model.InsideCount);
            Assert.AreEqual(model.Arrived, model.Voted + model.Abandoned + model.Invalid + model.AbandonedEarthquake);
            Assert.AreEqual(Phase.Done, model.PhaseNow);
            Assert.AreEqual(StationPhase.Closed, model.StationState);
        }

        [Test]
        public void LoadSnapshot_MidRun_ThenReplayRest_Matches([ValueSource(nameof(V2Names))] string name)
        {
            var f = Load(name);
            foreach (int mid in new[] { 10, f.steps.Count / 2, f.steps.Count - 20 })
            {
                var model = Fresh(f.reset.state);
                model.LoadSnapshot(f.steps[mid].snapshot);
                Assert.IsEmpty(model.Diff(f.steps[mid].snapshot), $"right after load at step {mid}");
                for (int i = mid + 1; i < f.steps.Count; i++)
                {
                    foreach (var e in f.steps[i].result.events) model.Apply(e);
                    model.Finished = f.steps[i].result.finished;
                    var diff = model.Diff(f.steps[i].snapshot);
                    Assert.IsEmpty(diff, $"resync at {mid}, step {i}: {string.Join("; ", diff)}");
                }
            }
        }

        [Test]
        public void Apply_IsIdempotent_AndIgnoresUnknownEvents()
        {
            var f = Load("S7_demo_seed3");
            var model = Fresh(f.reset.state);
            model.LoadSnapshot(f.reset.state);
            foreach (var e in f.all_events.events) if (e.seq > f.reset.state.seq) model.Apply(e);
            int voted = model.Voted, messages = model.MessageLog.Count;
            foreach (var e in f.all_events.events) model.Apply(e); // all <= LastSeq now
            Assert.AreEqual(voted, model.Voted);
            Assert.AreEqual(messages, model.MessageLog.Count);

            int seq = model.LastSeq;
            var future = JsonConvert.DeserializeObject<SimEvent>(
                "{\"seq\":" + (seq + 1) + ",\"t\":99999,\"type\":\"a_type_from_the_future\",\"voter_id\":null,\"mystery\":[1,2]}");
            Assert.DoesNotThrow(() => model.Apply(future));
            Assert.AreEqual(seq + 1, model.LastSeq);
            Assert.IsTrue(future.extra.ContainsKey("mystery"));
        }

        [Test]
        public void Phases_FollowTheSpecOrder_And_BoardIsStaffed()
        {
            var f = Load("S7_demo_seed3");
            var seen = f.all_events.events.Where(e => e.type == EventKind.Phase).Select(e => e.phase).ToList();
            CollectionAssert.AreEqual(new[] { "voting", "closing", "counting", "acta", "prep", "done" }, seen);
            var model = Fresh(f.reset.state);
            model.LoadSnapshot(f.reset.state);
            Assert.AreEqual(7, model.Officials.Count);
            Assert.AreEqual(Phase.Voting, model.PhaseNow);
            // the demo forces escrutador_1 absent: a suplente is promoted and the station opens
            Assert.IsTrue(model.Officials.Values.Any(o => o.State == OfficialState.Ausente));
            Assert.IsTrue(model.Officials.Values.Any(o => o.Role == "presidente" && o.State != OfficialState.Ausente));
        }

        [Test]
        public void Behaviors_AreVisibleInTheEventStream([ValueSource(nameof(V2Names))] string name)
        {
            var f = Load(name);
            var types = new HashSet<string>(f.all_events.events.Select(e => e.type));
            foreach (var t in new[] { EventKind.Message, EventKind.OfficialState, EventKind.DeskState, EventKind.Renege,
                                      EventKind.Balk, EventKind.Yield, EventKind.RetryLeave, EventKind.Surge,
                                      EventKind.Earthquake, EventKind.CountingDone, EventKind.PrepPublished })
                Assert.IsTrue(types.Contains(t), $"{name} should contain a {t} event");
            var kinds = new HashSet<string>(f.all_events.events.Where(e => e.type == EventKind.Message).Select(e => e.kind));
            Assert.GreaterOrEqual(kinds.Count, 6, $"message kinds seen: {string.Join(",", kinds)}");
        }

        [Test]
        public void MessageLog_IsBounded_AndCountsByKind()
        {
            var f = Load("S7_full_seed2");
            var model = Fresh(f.reset.state);
            model.LoadSnapshot(f.reset.state);
            foreach (var e in f.all_events.events) if (e.seq > f.reset.state.seq) model.Apply(e);
            int total = f.all_events.events.Count(e => e.type == EventKind.Message);
            Assert.AreEqual(total, model.MessageCounts.Values.Sum());
            Assert.LessOrEqual(model.MessageLog.Count, StationModel.MessageLogCapacity);
            Assert.LessOrEqual(model.Recent.Count, StationModel.RecentCapacity);
            Assert.IsTrue(model.MessageLog.All(m => m.From != null && m.To != null && m.Kind != null));
        }

        [Test]
        public void Earthquake_UtilityModel_NullWillReturn_IsNotAnAbandonment()
        {
            var m = new StationModel();
            m.Reset(3, 2, 1);
            int seq = 0;
            SimEvent Ev(string json) => JsonConvert.DeserializeObject<SimEvent>(json.Replace("SEQ", (++seq).ToString()));
            m.Apply(Ev("{\"seq\":SEQ,\"t\":1,\"type\":\"arrival\",\"voter_id\":1}"));
            m.Apply(Ev("{\"seq\":SEQ,\"t\":5,\"type\":\"earthquake\",\"voter_id\":null,\"affected_voters\":[1]}"));
            m.Apply(Ev("{\"seq\":SEQ,\"t\":5,\"type\":\"evacuated\",\"voter_id\":1,\"will_return\":null}"));
            Assert.AreEqual(0, m.AbandonedEarthquake);
            Assert.AreEqual(VoterState.Evacuado, m.Known[1].State);
            m.Apply(Ev("{\"seq\":SEQ,\"t\":90,\"type\":\"return\",\"voter_id\":1}"));
            m.Apply(Ev("{\"seq\":SEQ,\"t\":90,\"type\":\"requeued\",\"voter_id\":1,\"stage\":\"booth\"}"));
            CollectionAssert.AreEqual(new[] { 1 }, m.Queues[Stage.Booth]);
            Assert.IsEmpty(m.Queues[Stage.Verification]);
            Assert.AreEqual(VoterState.EsperandoMampara, m.Known[1].State);
        }

        [Test]
        public void V1_Fixtures_StillWork_WithoutOfficials()
        {
            var f = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path_("S0_baseline_seed1")));
            Assert.IsFalse(f.reset.state.HasV2);
            var model = Fresh(f.reset.state);
            foreach (var e in f.all_events.events) model.Apply(e);
            Assert.IsFalse(model.HasOfficials);
            Assert.AreEqual(0, model.MessageLog.Count);
            Assert.AreEqual(StationPhase.Open, model.StationState);
        }

        [Test]
        public void Secrecy_NoFixtureEventCarriesAnIndividualVote([ValueSource(nameof(V2Names))] string name)
        {
            var raw = File.ReadAllText(Path_(name));
            Assert.IsFalse(Regex.IsMatch(raw, "\"vote\"\\s*:"), "no field named vote may appear");
            Assert.IsFalse(Regex.IsMatch(raw, "\"voted_for\"\\s*:"));
        }

        [Test]
        public void ResultDto_ReadsTwoPartyAndMultiParty()
        {
            var two = JsonConvert.DeserializeObject<ResultDto>(
                "{\"revealed\":true,\"p_hat\":0.52,\"ci95\":[0.45,0.59],\"p_true\":0.5,\"z\":0.4,\"p_value\":0.69,\"winner\":\"Rojo\",\"tie\":false,\"n\":100}");
            Assert.AreEqual(0.52, two.PHat);
            Assert.AreEqual(0.45, two.Ci95[0]);
            Assert.IsNull(two.PHatByParty);
            var multi = JsonConvert.DeserializeObject<ResultDto>(
                "{\"revealed\":true,\"multi_party\":true,\"p_hat\":{\"A\":0.5,\"B\":0.3,\"C\":0.2},\"ci95\":{\"A\":[0.4,0.6]},\"p_true\":{\"A\":0.5},\"winner\":\"A\",\"tie\":false}");
            Assert.IsNull(multi.PHat);
            Assert.IsNull(multi.Ci95);
            Assert.AreEqual(0.3, multi.PHatByParty["B"], 1e-12);
            var notYet = JsonConvert.DeserializeObject<ResultDto>("{\"revealed\":false}");
            Assert.IsFalse(notYet.revealed);
            Assert.IsNull(notYet.PHat);
        }

        [Test]
        public void StatsDtos_ParseTheApiShapes_AndEmptyStatesAreSafe()
        {
            var empty = JsonConvert.DeserializeObject<DistributionDto>(
                "{\"n\":0,\"bins\":[],\"counts\":[],\"kde\":{\"x\":[],\"y\":[]},\"theoretical\":null}");
            Assert.IsTrue(empty.IsEmpty);
            Assert.IsNull(empty.theoretical);
            var d = JsonConvert.DeserializeObject<DistributionDto>(
                "{\"n\":50,\"bins\":[0,1,2],\"counts\":[20,30],\"kde\":{\"x\":[0,1],\"y\":[0.5,0.5]},\"theoretical\":{\"name\":\"gamma\",\"params\":{\"shape\":3},\"x\":[0],\"y\":[1]}}");
            Assert.IsFalse(d.IsEmpty);
            Assert.AreEqual("gamma", d.theoretical.name);
            Assert.AreEqual(3, (int)d.theoretical.@params["shape"]);
            var s = JsonConvert.DeserializeObject<SeriesDto>("{\"stat\":\"queue_booth\",\"t\":[60,120],\"values\":[1.0,2.5]}");
            Assert.AreEqual(2, s.values.Count);
            var card = JsonConvert.DeserializeObject<ValidationCard>(
                "{\"profile\":\"x\",\"reps\":3,\"rows\":[{\"quantity\":\"turnout\",\"real\":0.6,\"simulated\":0.55,\"ci95\":[0.5,0.6],\"within_ci\":true,\"by_construction\":false,\"note\":\"\"},{\"quantity\":\"PREP delay\",\"real\":null,\"simulated\":null,\"ci95\":null,\"within_ci\":null}],\"not_validated\":[\"queue waits\"]}");
            Assert.AreEqual(2, card.rows.Count);
            Assert.IsNull(card.rows[1].within_ci);
            Assert.Contains("queue waits", card.not_validated);
        }
    }
}
