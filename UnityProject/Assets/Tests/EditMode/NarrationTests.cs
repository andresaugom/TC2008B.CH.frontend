using System.Collections.Generic;
using System.IO;
using System.Linq;
using Electoral.Core;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    public class NarrationTests
    {
        sealed class Fixture { public StepResult all_events; }

        static List<SimEvent> Events(string name) =>
            JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(
                Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", name + ".json"))).all_events.events;

        static SimEvent Ev(string json) => JsonConvert.DeserializeObject<SimEvent>(json);

        [Test]
        public void ClockText_StartsAtEightAndWraps()
        {
            Assert.AreEqual("08:00", Narrator.ClockText(0));
            Assert.AreEqual("09:30", Narrator.ClockText(5400));
            Assert.AreEqual("18:00", Narrator.ClockText(36000));
            Assert.AreEqual("00:00", Narrator.ClockText(16 * 3600));
        }

        [Test]
        public void EveryEventOfARecordedDay_DescribesWithoutThrowing_AndMessagesAreAlwaysDescribed([ValueSource(nameof(Names))] string name)
        {
            var evs = Events(name);
            int described = 0;
            foreach (var e in evs)
            {
                string line = null;
                Assert.DoesNotThrow(() => line = Narrator.Describe(e), $"{e.type} at seq {e.seq}");
                if (line != null) { described++; StringAssert.StartsWith(Narrator.ClockText(e.t), line); }
                if (e.type == EventKind.Message) Assert.IsNotNull(line);
                Assert.DoesNotThrow(() => Narrator.Caption(e));
            }
            Assert.Greater(described, 100);
        }

        static readonly string[] Names = { "S7_demo_seed3", "S7_full_seed2" };

        [Test]
        public void Captions_CoverTheNotableMoments_OfTheDemo()
        {
            var caps = Events("S7_demo_seed3").Select(Narrator.Caption).Where(c => c != null).ToList();
            Assert.IsTrue(caps.Any(c => c.StartsWith("Falta")), "absence");
            Assert.IsTrue(caps.Any(c => c.StartsWith("Sismo")), "earthquake");
            Assert.IsTrue(caps.Any(c => c.Contains("lista nominal")), "stall");
            Assert.IsTrue(caps.Any(c => c.Contains("PREP")), "PREP result");
            Assert.LessOrEqual(caps.Count, 40, "captions are for notable events only");
        }

        [Test]
        public void KnownTexts()
        {
            Assert.AreEqual("¿Pausa?", Narrator.KindLabel("REQUEST_BREAK"));
            Assert.AreEqual("¡Evacuar!", Narrator.KindLabel("EVACUATE"));
            Assert.AreEqual("SOMETHING_NEW", Narrator.KindLabel("SOMETHING_NEW"));
            var line = Narrator.Describe(Ev("{\"seq\":1,\"t\":3600,\"type\":\"yield\",\"voter_id\":null,\"from_voter\":4,\"to_voter\":9}"));
            Assert.AreEqual("09:00  El elector 4 cede su lugar al elector 9", line);
            Assert.IsNull(Narrator.Describe(Ev("{\"seq\":1,\"t\":0,\"type\":\"a_type_from_the_future\"}")));
            Assert.AreEqual("Fase: Escrutinio", Narrator.Describe(Ev("{\"seq\":1,\"t\":0,\"type\":\"phase\",\"phase\":\"counting\"}")).Substring(7));
        }

        [Test]
        public void BubbleBudget_CapsAtSix_Coalesces_AndLetsUrgentMessagesIn()
        {
            var b = new BubbleBudget();
            for (int i = 0; i < 6; i++) Assert.IsTrue(b.TryShow("ANNOUNCE_WAIT", "s" + i, 0));
            Assert.IsFalse(b.TryShow("ANNOUNCE_WAIT", "s9", 0.1), "full of equals: dropped");
            Assert.IsFalse(b.TryShow("ANNOUNCE_WAIT", "s0", 0.2), "same kind and sender: coalesced");
            Assert.AreEqual(6, b.Alive.Count);
            Assert.IsTrue(b.TryShow("EVACUATE", "pres", 0.3), "an urgent message takes the lowest-priority slot");
            Assert.AreEqual(6, b.Alive.Count);
            Assert.IsTrue(b.Alive.Any(x => x.Kind == "EVACUATE"));
            Assert.IsTrue(b.TryShow("ANNOUNCE_WAIT", "late", 5.0), "old bubbles expire");
            Assert.LessOrEqual(b.Alive.Count, BubbleBudget.MaxAlive);
        }

        [Test]
        public void BubbleBudget_PriorityOrderMatchesTheSpec()
        {
            var order = new[] { "EVACUATE", "INCIDENT_REPORT", "REQUEST_HELP", "RECRUIT_CALL", "YIELD_OFFER", "REQUEST_BREAK", "ANNOUNCE_WAIT" };
            for (int i = 1; i < order.Length; i++)
                Assert.Less(BubbleBudget.Priority(order[i - 1]), BubbleBudget.Priority(order[i]), order[i]);
            Assert.Greater(BubbleBudget.Priority("UNKNOWN"), BubbleBudget.Priority("ANNOUNCE_WAIT"));
        }
    }
}
