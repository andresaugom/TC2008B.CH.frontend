using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Electoral.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    /// <summary>Count, acta and PREP views (F2 sections 3 and 4): state from events, and the secrecy rule.</summary>
    public class PostVoteTests
    {
        sealed class Fixture { public ResetResponse reset; public StepResult all_events; }
        static readonly string[] Names = { "S7_demo_seed3", "S7_full_seed2" };
        static Fixture Load(string n) => JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(
            Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", n + ".json")));

        static StationModel Fresh(Fixture f)
        {
            var s = f.reset.state;
            var m = new StationModel();
            m.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            var p = f.reset.config?["parties"] as JArray;
            if (p != null) m.Parties = new[] { (string)p[0], (string)p[1] };
            return m;
        }

        [Test]
        public void Replay_RevealsEachTallyOnlyAtItsEvent_NeverBefore([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var m = Fresh(f);
            var sawCount = false; var sawActa = false; var sawPub = false;
            foreach (var e in f.all_events.events)
            {
                var before = m.PostVote;
                // what a view may read before the event is applied: nothing about a tally that did not happen yet
                if (e.type != EventKind.CountingDone && !sawCount) Assert.IsNull(PostVoteLogic.BinCounts(m.PostVote), $"bins before counting_done (seq {e.seq})");
                if (!sawActa) Assert.IsNull(m.PostVote.Acta, $"acta before acta_signed (seq {e.seq})");
                if (!sawPub) Assert.IsNull(m.PostVote.Published, $"published before prep_published (seq {e.seq})");
                m.Apply(e);
                if (e.type == EventKind.CountingDone) { sawCount = true; Assert.IsNotNull(m.PostVote.Counted); }
                if (e.type == EventKind.ActaSigned) { sawActa = true; Assert.IsNotNull(m.PostVote.Acta); }
                if (e.type == EventKind.PrepPublished) { sawPub = true; Assert.IsNotNull(m.PostVote.Published); }
            }
            Assert.IsTrue(sawCount && sawActa && sawPub, "the day must reach the PREP");
        }

        [Test]
        public void FinalState_MatchesTheRecordedEvents_AndRowsFlagDifferences([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var m = Fresh(f);
            foreach (var e in f.all_events.events) m.Apply(e);
            var pv = m.PostVote;
            Assert.IsTrue(pv.HasPostVote);
            var done = f.all_events.events.First(e => e.type == EventKind.CountingDone);
            Assert.AreEqual(done.ballots, pv.Ballots);
            Assert.AreEqual(done.ballots, pv.Counted.Values.Sum(), "the counted tally adds up to the ballots");
            var rows = PostVoteLogic.Rows(pv, m.Parties);
            Assert.AreEqual(m.Parties.Length, rows.Count(r => r.Party != "null"));
            foreach (var r in rows) Assert.AreEqual(r.Counted != r.Acta, r.ActaDiffers);
            Assert.AreEqual(f.all_events.events.Count(e => e.type == EventKind.Recount) > 0, pv.Recounts > 0);
            Assert.AreEqual(f.all_events.events.Count(e => e.type == EventKind.PrepFailure), pv.PrepFailures);
            Assert.IsNotNull(pv.PrepRoute);
            Assert.AreEqual(3, PostVoteLogic.CurrentStation(pv), "the last stage is verify/publish");
            var secs = PostVoteLogic.StationSeconds(pv, 999999);
            Assert.AreEqual(pv.PublishedT.Value - pv.Stages[0].T, secs.Sum(), "stage times add up to the whole PREP");
            StringAssert.Contains("publicado", PostVoteLogic.PrepStatus(pv, 0));
        }

        [Test]
        public void CountStatus_DuringTheCount_ShowsOnlyElapsedTime()
        {
            var pv = new PostVoteState { ClosingT = 1000 };
            var s = PostVoteLogic.CountStatus(pv, 1300);
            StringAssert.Contains("en curso", s); StringAssert.Contains("5:00", s);
            Assert.IsNull(PostVoteLogic.BinCounts(pv));
            pv.Recounts = 1;
            StringAssert.Contains("recuento #1", PostVoteLogic.CountStatus(pv, 1400));
            Assert.AreEqual("", PostVoteLogic.CountStatus(new PostVoteState(), 5), "no post-vote phase: nothing to show");
        }

        [Test]
        public void StationMapping_FourStations_PlusTheCatdFallback()
        {
            Assert.AreEqual(0, PostVoteState.StationOf("digitize", "catd", 1));
            Assert.AreEqual(1, PostVoteState.StationOf("transmit", null, 2));
            Assert.AreEqual(4, PostVoteState.StationOf("transmit", "catd", 5), "fourth failure falls back to the CATD");
            Assert.AreEqual(2, PostVoteState.StationOf("capture", null, 1));
            Assert.AreEqual(3, PostVoteState.StationOf("verify_publish", null, 1));
            Assert.AreEqual(-1, PostVoteState.StationOf("???", null, 1));
        }

        [Test]
        public void MultiPartyTallyAndNullBallots_AreRowsToo()
        {
            var m = new StationModel(); m.Reset();
            m.Apply(JsonConvert.DeserializeObject<SimEvent>("{\"seq\":1,\"t\":10,\"type\":\"closing_declared\"}"));
            m.Apply(JsonConvert.DeserializeObject<SimEvent>("{\"seq\":2,\"t\":20,\"type\":\"counting_done\",\"ballots\":10,\"recounts\":0,\"votes\":{\"A\":4,\"B\":3,\"C\":2,\"null\":1}}"));
            var rows = PostVoteLogic.Rows(m.PostVote, new[] { "A", "B" });
            CollectionAssert.AreEqual(new[] { "A", "B", "C", "null" }, rows.Select(r => r.Party).ToArray());
            Assert.AreEqual(10, rows.Sum(r => r.Counted ?? 0));
            m.Apply(JsonConvert.DeserializeObject<SimEvent>("{\"seq\":3,\"t\":30,\"type\":\"acta_signed\",\"votes\":{\"A\":6,\"B\":3,\"C\":2,\"null\":1}}"));
            Assert.IsTrue(PostVoteLogic.Rows(m.PostVote, new[] { "A", "B" }).First(r => r.Party == "A").ActaDiffers);
        }

        [Test]
        public void SecrecyByConstruction_NoTypeTheViewsReadHasAPerVoterVoteField()
        {
            // F2 acceptance 3: the views never display individual votes. The types they read must not even have the field.
            var bad = new[] { "vote", "choice", "party", "candidate", "ballot" };
            foreach (var t in new[] { typeof(VoterRecord), typeof(SnapVoter), typeof(OfficialRecord) })
                foreach (var mem in t.GetMembers(BindingFlags.Public | BindingFlags.Instance).Where(x => x is FieldInfo || x is PropertyInfo))
                    foreach (var b in bad) StringAssert.DoesNotContain(b, mem.Name.ToLower(), $"{t.Name}.{mem.Name}");
            // and the recorded API never sends one: no voter-level event carries a vote field
            foreach (var name in Names)
                foreach (var e in Load(name).all_events.events.Where(e => e.voter_id.HasValue))
                    Assert.IsTrue(e.votes == null && e.votes_a == null && e.votes_b == null && e.tally == null, $"{e.type} seq {e.seq}");
        }
    }
}
