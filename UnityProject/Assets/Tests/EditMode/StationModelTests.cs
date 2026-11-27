using System.Collections.Generic;
using System.IO;
using Electoral.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    /// <summary>
    /// Replays recorded API runs (tools/record_fixture.py) through the pure C# model and checks it
    /// against every recorded /sim/state snapshot: the reconciliation test of the spec, offline.
    /// </summary>
    public class StationModelTests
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

        static readonly string[] Names =
        {
            "S0_baseline_seed1", "S3_opening_rush_seed7", "S6_earthquake_seed16",
        };

        static Fixture Load(string name)
        {
            var path = Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", name + ".json");
            return JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(path));
        }

        static StationModel Fresh(Snapshot s)
        {
            var m = new StationModel();
            m.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            return m;
        }

        [Test]
        public void Fixtures_Exist_And_Parse([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            Assert.NotNull(f.reset.state);
            Assert.Greater(f.all_events.events.Count, 1000);
            Assert.IsTrue(f.steps[f.steps.Count - 1].result.finished);
            Assert.IsTrue(f.metrics.result.revealed);
            Assert.AreEqual(2, f.metrics.result.votes.Count);
        }

        [Test]
        public void Replay_MatchesEverySnapshot([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var model = Fresh(f.reset.state);

            // reset: the tick-0 events are only available through /sim/events?since=0
            foreach (var e in f.all_events.events) if (e.seq <= f.reset.state.seq) model.Apply(e);
            Assert.IsEmpty(model.Diff(f.reset.state), "after reset");

            int checks = 0;
            foreach (var step in f.steps)
            {
                foreach (var e in step.result.events) model.Apply(e);
                var diff = model.Diff(step.snapshot);
                Assert.IsEmpty(diff, $"at clock {step.result.clock_s}: {string.Join("; ", diff)}");
                checks++;
            }
            Assert.Greater(checks, 100);
            Assert.AreEqual(200, model.Arrived);
            Assert.AreEqual(f.metrics.counts["voted"], model.Voted);
            Assert.AreEqual(0, model.InsideCount);
        }

        [Test]
        public void Replay_EventByEvent_NeverThrows_AndFinishesEmpty([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var model = Fresh(f.reset.state);
            int lastSeq = 0;
            foreach (var e in f.all_events.events)
            {
                Assert.AreEqual(lastSeq + 1, e.seq, "events must be gapless");
                lastSeq = e.seq;
                model.Apply(e);
                Assert.LessOrEqual(model.InsideCount, 200);
            }
            Assert.AreEqual(0, model.InsideCount);
            Assert.AreEqual(model.Arrived, model.Voted + model.Abandoned + model.Invalid + model.AbandonedEarthquake);
        }

        [Test]
        public void LoadSnapshot_MidRun_ThenReplayRest_Matches([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            int mid = f.steps.Count / 2;
            var model = Fresh(f.reset.state);
            model.LoadSnapshot(f.steps[mid].snapshot);
            Assert.IsEmpty(model.Diff(f.steps[mid].snapshot), "right after load");
            for (int i = mid + 1; i < f.steps.Count; i++)
            {
                foreach (var e in f.steps[i].result.events) model.Apply(e);
                var diff = model.Diff(f.steps[i].snapshot);
                Assert.IsEmpty(diff, $"step {i}: {string.Join("; ", diff)}");
            }
        }

        [Test]
        public void Apply_IsIdempotent_ForReplayedEvents()
        {
            var f = Load("S3_opening_rush_seed7");
            var model = Fresh(f.reset.state);
            foreach (var e in f.all_events.events) model.Apply(e);
            int arrived = model.Arrived;
            foreach (var e in f.all_events.events) model.Apply(e); // everything is <= LastSeq now
            Assert.AreEqual(arrived, model.Arrived);
        }

        [Test]
        public void Diff_DetectsCorruption()
        {
            var f = Load("S3_opening_rush_seed7");
            var model = Fresh(f.reset.state);
            var step = f.steps[40];
            foreach (var e in f.all_events.events) if (e.seq <= step.result.seq) model.Apply(e);
            Assert.IsEmpty(model.Diff(step.snapshot));
            model.Voted++;
            Assert.IsNotEmpty(model.Diff(step.snapshot));
            model.Voted--;
            if (model.Queues[Stage.Verification].Count > 1)
            {
                var q = model.Queues[Stage.Verification];
                (q[0], q[1]) = (q[1], q[0]);
                Assert.IsNotEmpty(model.Diff(step.snapshot));
            }
        }

        [Test]
        public void Earthquake_EmptiesStation_AndReturnsKeepAttributes()
        {
            var f = Load("S6_earthquake_seed16");
            var model = Fresh(f.reset.state);
            bool sawQuake = false, sawReturn = false, sawReopen = false;
            foreach (var e in f.all_events.events)
            {
                model.Apply(e);
                if (e.type == EventKind.Earthquake)
                {
                    sawQuake = true;
                    Assert.IsFalse(model.StationOpen);
                    for (int s = 0; s < Stage.Count; s++) Assert.AreEqual(0, model.Queues[s].Count);
                }
                if (e.type == EventKind.StationReopened) { sawReopen = true; Assert.IsTrue(model.StationOpen); }
                if (e.type == EventKind.Return)
                {
                    sawReturn = true;
                    Assert.IsTrue(model.Inside.ContainsKey(e.VoterId));
                    Assert.Contains(e.VoterId, model.Queues[Stage.Verification]);
                }
            }
            Assert.IsTrue(sawQuake && sawReturn && sawReopen);
            Assert.Greater(model.AbandonedEarthquake, 0);
        }

        [Test]
        public void Snapshot_Parses_NullVoterAndDictionaries()
        {
            const string json = @"{""clock_s"":5,""open"":true,""station_open"":true,""finished"":false,""seq"":2,
              ""queues"":{""verification"":[1],""booth"":[],""urn"":[]},
              ""resources"":{""verifiers"":[{""id"":0,""state"":""idle"",""voter"":null}],""booths"":[],""urn"":[]},
              ""voters"":[{""id"":1,""state"":""ESPERANDO_VERIFICACION"",""location"":{""zone"":""queue_verification"",""index"":0},
                 ""senior"":true,""mobility_limited"":false,""pregnant"":false,""infant"":false,""official"":false}],
              ""counters"":{""arrived"":1,""voted"":0,""abandoned"":0,""invalid"":0,""abandoned_earthquake"":0}}";
            var s = JsonConvert.DeserializeObject<Snapshot>(json);
            Assert.IsNull(s.resources.verifiers[0].voter);
            Assert.AreEqual(1, s.queues["verification"][0]);
            var m = new StationModel();
            m.LoadSnapshot(s);
            Assert.IsEmpty(m.Diff(s));
            Assert.IsTrue(m.Inside[1].Senior);
        }

        [Test]
        public void Event_NullVoterId_IsZero()
        {
            var e = JsonConvert.DeserializeObject<SimEvent>(@"{""seq"":9,""t"":3,""type"":""close"",""voter_id"":null}");
            Assert.AreEqual(0, e.VoterId);
        }
    }

    public class PlaybackTests
    {
        static SimEvent Ev(int seq, int t) => new SimEvent { seq = seq, t = t, type = EventKind.Close };

        [Test]
        public void Buffer_IgnoresDuplicates_AndFlagsGaps()
        {
            var b = new EventBuffer();
            Assert.AreEqual(3, b.Ingest(new[] { Ev(1, 0), Ev(2, 0), Ev(3, 1) }));
            Assert.AreEqual(1, b.Ingest(new[] { Ev(3, 1), Ev(4, 2) }));
            Assert.IsFalse(b.HasGap);
            b.Ingest(new[] { Ev(7, 5) });
            Assert.IsTrue(b.HasGap);
            Assert.AreEqual(4, b.LastIngestedSeq);
        }

        [Test]
        public void Buffer_PopsOnlyDueEvents_InOrder()
        {
            var b = new EventBuffer();
            b.Ingest(new[] { Ev(1, 0), Ev(2, 5), Ev(3, 5), Ev(4, 9) });
            var got = new List<int>();
            while (b.TryPopDue(5, out var e)) got.Add(e.seq);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, got);
            Assert.IsFalse(b.TryPopDue(8.9, out _));
            Assert.IsTrue(b.TryPopDue(9, out var last));
            Assert.AreEqual(4, last.seq);
        }

        [Test]
        public void Clock_NeverPassesServer_AndPauses()
        {
            var c = new DisplayClock { Speed = 60, Paused = false };
            c.Advance(0.5, 100);
            Assert.AreEqual(30, c.Time, 1e-9);
            c.Advance(10, 100);
            Assert.AreEqual(100, c.Time, 1e-9);
            c.Paused = true;
            c.Advance(1, 1000);
            Assert.AreEqual(100, c.Time, 1e-9);
        }

        [Test]
        public void Planner_KeepsServerAhead_ByLead()
        {
            Assert.AreEqual(60, StepPlanner.TicksToRequest(0, 0, 60, 1.0));
            Assert.AreEqual(0, StepPlanner.TicksToRequest(0, 60, 60, 1.0));
            Assert.AreEqual(1, StepPlanner.TicksToRequest(10, 10, 1, 1.0));
            Assert.AreEqual(StepPlanner.MaxTicksPerRequest, StepPlanner.TicksToRequest(0, 0, 300, 100));
        }
    }
}
