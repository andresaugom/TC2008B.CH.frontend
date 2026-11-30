using System.Collections.Generic;
using System.IO;
using System.Linq;
using Electoral.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Electoral.Tests
{
    /// <summary>The pure logic behind the officials, messages, notice board, incidents, lanes, log and phase bar.</summary>
    public class ViewLogicTests
    {
        sealed class Fixture { public ResetResponse reset; public StepResult all_events; public List<FixtureStep> steps; }
        sealed class FixtureStep { public StepResult result; public Snapshot snapshot; }

        static readonly string[] Names = { "S7_demo_seed3", "S7_full_seed2" };
        static Fixture Load(string n) => JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(
            Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", n + ".json")));
        static SimEvent Ev(string json) => JsonConvert.DeserializeObject<SimEvent>(json);

        static StationModel Replay(Fixture f, int untilT = int.MaxValue)
        {
            var s = f.reset.state;
            var m = new StationModel();
            m.Reset(s.resources.verifiers.Count, s.resources.booths.Count, s.resources.urn.Count);
            foreach (var e in f.all_events.events) { if (e.t > untilT) break; m.Apply(e); }
            return m;
        }

        [TestCase("presidente", "PRES")] [TestCase("secretario", "SEC")] [TestCase("escrutador_1", "ESC1")]
        [TestCase("escrutador_2", "ESC2")] [TestCase("suplente_3", "SUP3")] [TestCase("temporal_1", "TMP")]
        public void Abbrev_FollowsTheSpec(string role, string tag) => Assert.AreEqual(tag, OfficialLook.Abbrev(role));

        [Test]
        public void RecruitedOfficialKeepsTheTmpTag()
        {
            var o = new OfficialRecord { Role = "escrutador_1", Origin = "fila" };
            Assert.AreEqual("TMP", OfficialLook.Tag(o));
            o.Origin = "board";
            Assert.AreEqual("ESC1", OfficialLook.Tag(o));
        }

        [Test]
        public void RingColors_MatchTheSpec()
        {
            Assert.AreEqual(Tone.Green, OfficialLook.Ring(OfficialState.Libre));
            Assert.AreEqual(Tone.Green, OfficialLook.Ring(OfficialState.Instalando));
            Assert.AreEqual(Tone.Blue, OfficialLook.Ring(OfficialState.Atendiendo));
            Assert.AreEqual(Tone.Yellow, OfficialLook.Ring(OfficialState.Descanso));
            Assert.AreEqual(Tone.Orange, OfficialLook.Ring(OfficialState.Traslado));
            Assert.AreEqual(Tone.Red, OfficialLook.Ring(OfficialState.Incidente));
            foreach (var s in new[] { OfficialState.Ausente, OfficialState.Llegando, OfficialState.Evacuado })
                Assert.AreEqual(Tone.Grey, OfficialLook.Ring(s));
        }

        [Test]
        public void EveryStateHasAGlyphOrIsDeliberatelyPlain_SoColorIsNeverAlone()
        {
            foreach (var s in new[] { OfficialState.Libre, OfficialState.Atendiendo, OfficialState.Descanso, OfficialState.Traslado,
                OfficialState.Incidente, OfficialState.Ausente, OfficialState.Llegando, OfficialState.Evacuado, OfficialState.Instalando })
                Assert.IsNotEmpty(OfficialLook.RingGlyph(s), s);
        }

        [Test]
        public void EveryRecordedOfficialHasASpot_AndDeskOperatorsStandAtTheirDesk([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            // check at several moments of the day, not only the end
            foreach (var t in new[] { 100, 3000, 5500, 7300, 20000, 36500, int.MaxValue })
            {
                var m = Replay(f, t);
                var order = m.Officials.Values.OrderBy(o => o.Id).ToList();
                foreach (var o in order)
                {
                    Spot sp = default;
                    Assert.DoesNotThrow(() => sp = OfficialLook.Where(o, m.Desks, m.ActiveIncidents, order), $"{o.Role} {o.State} at {t}");
                    Assert.IsNotNull(sp.Zone);
                    if (o.State == OfficialState.Atendiendo && o.PostKind == "desk")
                        Assert.AreEqual(new Spot(Spot.Desk, o.PostIndex), sp);
                }
            }
        }

        [Test]
        public void BreakAndEvacuationAndAbsence_GoToTheirAreas()
        {
            var order = new List<OfficialRecord>();
            OfficialRecord Make(int id, string state, string post = "desk", int idx = 0)
            { var o = new OfficialRecord { Id = id, Role = "escrutador_1", State = state, PostKind = post, PostIndex = idx }; order.Add(o); return o; }
            var a = Make(1, OfficialState.Descanso); var b = Make(2, OfficialState.Descanso);
            var c = Make(3, OfficialState.Evacuado); var d = Make(4, OfficialState.Ausente);
            var none = new List<DeskRecord>(); var inc = new List<IncidentRecord>();
            Assert.AreEqual(new Spot(Spot.Break, 0), OfficialLook.Where(a, none, inc, order));
            Assert.AreEqual(new Spot(Spot.Break, 1), OfficialLook.Where(b, none, inc, order), "two on break do not overlap");
            Assert.AreEqual(Spot.Exit, OfficialLook.Where(c, none, inc, order).Zone);
            Assert.AreEqual(Spot.Away, OfficialLook.Where(d, none, inc, order).Zone);
            Assert.IsFalse(OfficialLook.OnSite(OfficialState.Ausente));
        }

        [Test]
        public void PresidentGoesToTheBlockedDeskDuringAListStall()
        {
            var p = new OfficialRecord { Id = 1, Role = "presidente", State = OfficialState.Incidente, PostKind = "coordination" };
            var desks = new List<DeskRecord> { new DeskRecord { Index = 0 }, new DeskRecord { Index = 1, State = DeskState.Blocked } };
            var inc = new List<IncidentRecord> { new IncidentRecord { Kind = "list_stall" } };
            Assert.AreEqual(new Spot(Spot.Desk, 1), OfficialLook.Where(p, desks, inc, new List<OfficialRecord> { p }));
            // no incident known: stays at coordination, nothing invented
            Assert.AreEqual(new Spot(Spot.Coordination, 0), OfficialLook.Where(p, desks, new List<IncidentRecord>(), new List<OfficialRecord> { p }));
        }

        [Test]
        public void MessageGlyphsAndBroadcast()
        {
            foreach (var k in new[] { "REQUEST_BREAK", "REQUEST_HELP", "YIELD_OFFER", "RECRUIT_CALL", "EVACUATE", "INCIDENT_REPORT", "ANNOUNCE_WAIT" })
                Assert.AreNotEqual("…", MessageStyle.Glyph(k), k);
            var bc = Ev("{\"seq\":1,\"t\":1,\"type\":\"message\",\"kind\":\"EVACUATE\",\"from\":{\"id\":1,\"kind\":\"official\"},\"to\":\"*\"}");
            Assert.IsTrue(MessageStyle.IsBroadcast(bc));
            Assert.AreEqual("official:1", MessageStyle.SenderKey(bc));
            var dm = Ev("{\"seq\":2,\"t\":1,\"type\":\"message\",\"kind\":\"CLOSE_DESK\",\"from\":{\"id\":1,\"kind\":\"official\"},\"to\":{\"id\":5,\"kind\":\"official\"}}");
            Assert.IsFalse(MessageStyle.IsBroadcast(dm));
            Assert.IsTrue(MessageStyle.TryRef(dm.to_ref, out var k2, out var id2)); Assert.AreEqual(("official", 5), (k2, id2));
        }

        [Test]
        public void RecordedMessages_AlwaysHaveASenderAndAnIcon([ValueSource(nameof(Names))] string name)
        {
            int n = 0;
            foreach (var e in Load(name).all_events.events.Where(x => x.type == EventKind.Message))
            {
                n++;
                Assert.AreNotEqual("?", MessageStyle.SenderKey(e), $"seq {e.seq}");
                Assert.IsNotEmpty(MessageStyle.Glyph(e.kind));
            }
            Assert.Greater(n, 20);
        }

        [Test]
        public void NoticeBoard_ShowsAgeDashesAndTrend()
        {
            var empty = BoardText.From(new NoticeBoardDto(), -1, 100);
            Assert.IsFalse(empty.HasData);
            StringAssert.Contains("sin aviso", empty.Headline);
            var b = new NoticeBoardDto { verification_s = 600, booth_s = null, urn_s = 120, open_desks = 4 };
            var prev = new NoticeBoardDto { verification_s = 300 };
            var t = BoardText.From(b, 1000, 1045, prev);
            Assert.IsTrue(t.HasData);
            Assert.AreEqual("10 min", t.Verification); Assert.AreEqual("—", t.Booth); Assert.AreEqual("hace 45 s", t.Age);
            Assert.AreEqual("↑", t.Trend); Assert.AreEqual("4", t.OpenDesks);
            Assert.AreEqual("hace 5 min", BoardText.From(b, 1000, 1300).Age);
        }

        [Test]
        public void IncidentCountdown_NeverGoesNegative()
        {
            var i = new IncidentRecord { Kind = "list_stall", StartT = 100, DurationS = 480 };
            Assert.AreEqual(380, IncidentText.Remaining(i, 200));
            Assert.AreEqual(0, IncidentText.Remaining(i, 9999));
            Assert.AreEqual("6:20", IncidentText.Countdown(380));
            Assert.IsNull(IncidentText.Remaining(new IncidentRecord { Kind = "x" }, 5));
            StringAssert.Contains("Mampara 1", IncidentText.Title(new IncidentRecord { Kind = "booth", Booth = 1 }));
        }

        [Test]
        public void EventLog_FiltersByCategory_AndFindsActors([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var m = Replay(f);
            var msgs = EventLogLogic.Lines(m.Recent, LogFilter.Messages, m, 500);
            Assert.IsTrue(msgs.All(x => x.ev.type == EventKind.Message));
            var none = EventLogLogic.Lines(m.Recent, LogFilter.None, m);
            Assert.AreEqual(0, none.Count);
            var all = EventLogLogic.Lines(m.Recent, LogFilter.All, m, 100);
            Assert.LessOrEqual(all.Count, 100);
            for (int i = 1; i < all.Count; i++) Assert.LessOrEqual(all[i - 1].ev.seq, all[i].ev.seq, "oldest first");
            var msg = f.all_events.events.First(e => e.type == EventKind.Message && e.to_ref != null && e.to_ref.Type == Newtonsoft.Json.Linq.JTokenType.Object);
            Assert.AreEqual(2, EventLogLogic.Actors(msg).Count);
        }

        [Test]
        public void EveryEventCategorised_IncidentsAndPrepGoToTheirChips()
        {
            Assert.AreEqual(LogFilter.Incidents, EventLogLogic.Category(Ev("{\"seq\":1,\"t\":1,\"type\":\"incident\",\"kind\":\"list_stall\"}")));
            Assert.AreEqual(LogFilter.Prep, EventLogLogic.Category(Ev("{\"seq\":1,\"t\":1,\"type\":\"prep_stage\",\"stage\":\"digitize\"}")));
            Assert.AreEqual(LogFilter.Officials, EventLogLogic.Category(Ev("{\"seq\":1,\"t\":1,\"type\":\"official_state\",\"official_id\":2}")));
            Assert.AreEqual(LogFilter.Voters, EventLogLogic.Category(Ev("{\"seq\":1,\"t\":1,\"type\":\"renege\",\"voter_id\":2}")));
        }

        [Test]
        public void ExitStyle_ThoughtBubbleAndColorsAreDistinct()
        {
            Assert.AreEqual("9 > 8 min", ExitStyle.Thought(Ev("{\"seq\":1,\"t\":1,\"type\":\"renege\",\"voter_id\":2,\"estimate_s\":520,\"patience_s\":509}")));
            Assert.AreEqual("…", ExitStyle.Thought(Ev("{\"seq\":1,\"t\":1,\"type\":\"balk\",\"voter_id\":2}")));
            Assert.AreNotEqual(ExitStyle.ToneOf("balk"), ExitStyle.ToneOf("renege"));
            Assert.AreNotEqual(ExitStyle.ToneOf("closed"), ExitStyle.ToneOf("return"));
        }

        [Test]
        public void ReturnDecision_IsOnlyShownWhenTheApiSentTheProbability()
        {
            var plain = Ev("{\"seq\":1,\"t\":1,\"type\":\"return\",\"voter_id\":2}");
            Assert.AreEqual("vuelve", ExitStyle.ReturnDecision(plain, true), "no p_return field: only the outcome, no invented number");
            Assert.AreEqual("no vuelve", ExitStyle.ReturnDecision(plain, false));
            var withP = Ev("{\"seq\":1,\"t\":1,\"type\":\"return\",\"voter_id\":2,\"p_return\":0.72}");
            Assert.AreEqual("volver 0.72 → sí", ExitStyle.ReturnDecision(withP, true));
        }

        [Test]
        public void VoterFx_OnlyTheRightEventsProduceEffects()
        {
            Assert.AreEqual(FxKind.Yield, VoterFxLogic.Of(Ev("{\"seq\":1,\"t\":1,\"type\":\"yield\",\"from_voter\":1,\"to_voter\":2}")));
            Assert.AreEqual(FxKind.Jockey, VoterFxLogic.Of(Ev("{\"seq\":1,\"t\":1,\"type\":\"jockey\",\"voter_id\":1,\"lost_place\":true}")));
            Assert.AreEqual(FxKind.None, VoterFxLogic.Of(Ev("{\"seq\":1,\"t\":1,\"type\":\"jockey\",\"voter_id\":1,\"lost_place\":false}")), "reassignment is not a choice");
            Assert.AreEqual("+14 electores", VoterFxLogic.SurgeToast(Ev("{\"seq\":1,\"t\":1,\"type\":\"surge\",\"size\":14}")));
        }

        [Test]
        public void LaneBook_ComesFromSnapshotsAndEvents_AndUnknownVotersAreUnassigned([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var withLanes = f.steps.Select(s => s.snapshot).FirstOrDefault(s => s.voters.Any(v => v.lane.HasValue));
            Assert.IsNotNull(withLanes, "the fixture must have a per-desk snapshot");
            var book = new LaneBook();
            book.AdoptSnapshot(withLanes);
            foreach (var v in withLanes.voters.Where(v => v.lane.HasValue)) Assert.AreEqual(v.lane.Value, book.LaneOf(v.id));
            var unassigned = new List<int>();
            var q = withLanes.queues["verification"].Concat(new[] { 99999 }).ToList();
            var lanes = book.Split(q, withLanes.desks.Count, unassigned);
            Assert.AreEqual(withLanes.desks.Count, lanes.Length);
            CollectionAssert.Contains(unassigned, 99999);
            Assert.AreEqual(q.Count, lanes.Sum(l => l.Count) + unassigned.Count, "every voter is in exactly one place");
            // jockey moves a voter; leaving forgets them
            var some = lanes.First(l => l.Count > 0)[0];
            book.Apply(Ev($"{{\"seq\":1,\"t\":1,\"type\":\"jockey\",\"voter_id\":{some},\"from_desk\":0,\"to_desk\":5,\"lost_place\":true}}"));
            Assert.AreEqual(5, book.LaneOf(some));
            book.Apply(Ev($"{{\"seq\":2,\"t\":2,\"type\":\"abandon\",\"voter_id\":{some},\"reason\":\"renege\"}}"));
            Assert.AreEqual(-1, book.LaneOf(some));
        }

        [Test]
        public void PhaseBar_HighlightsTheCurrentPhase_AndPhaseAlwaysMatchesTheLastPhaseEvent([ValueSource(nameof(Names))] string name)
        {
            var seg = PhaseBarLogic.Build(Phase.Counting);
            Assert.AreEqual(7, seg.Count);
            Assert.AreEqual(Phase.Counting, seg.Single(s => s.Current).Phase);
            Assert.IsTrue(seg.Take(3).All(s => s.Done)); Assert.IsFalse(seg.Skip(3).Any(s => s.Done));
            Assert.IsFalse(PhaseBarLogic.Build(null).Any(s => s.Current));
            var f = Load(name);
            var m = Replay(f);
            var last = f.all_events.events.Last(e => e.type == EventKind.Phase).phase;
            Assert.AreEqual(last, m.PhaseNow, "F2 acceptance 2: replay from zero reaches the same phase");
        }

        [Test]
        public void Staffing_CountsBoardPostsPresentAndNamesTheMissingOnes()
        {
            var m = new StationModel();
            m.Reset();
            void Off(int id, string role, string state) => m.Apply(Ev($"{{\"seq\":{id},\"t\":0,\"type\":\"official_state\",\"official_id\":{id},\"role\":\"{role}\",\"state\":\"{state}\",\"post\":{{\"kind\":\"none\"}}}}"));
            Off(1, "presidente", "INSTALANDO"); Off(2, "secretario", "INSTALANDO"); Off(3, "escrutador_1", "AUSENTE"); Off(4, "escrutador_2", "LLEGANDO");
            var (staffed, total, missing) = PhaseBarLogic.Staffing(m);
            Assert.AreEqual((2, 4), (staffed, total));
            CollectionAssert.AreEquivalent(new[] { "escrutador_1", "escrutador_2" }, missing);
        }
    
        [Test]
        public void Fatigue_IsUnknownFromEvents_AndComesFromSnapshots([ValueSource(nameof(Names))] string name)
        {
            var f = Load(name);
            var m = Replay(f, 5000);
            Assert.IsTrue(m.Officials.Values.All(o => o.Fatigue < 0), "events do not carry fatigue: nothing is invented");
            var snap = f.steps.Select(s => s.snapshot).Last(s => s.seq <= m.LastSeq && s.officials.Count > 0);
            m.AdoptFatigue(snap);
            foreach (var o in snap.officials) if (m.Officials.TryGetValue(o.id, out var r)) Assert.AreEqual(o.fatigue, r.Fatigue, 1e-9);
        }

        [Test]
        public void ResumePolicyText_AndPatienceFromSnapshots([ValueSource(nameof(Names))] string name)
        {
            Assert.AreEqual("reinicio", IncidentText.ResumePolicy("restart"));
            Assert.AreEqual("continuar etapa", IncidentText.ResumePolicy("continue_stage"));
            Assert.IsNull(IncidentText.ResumePolicy(null));
            var f = Load(name);
            var snap = f.steps.Select(s => s.snapshot).First(s => s.voters.Any(v => v.patience_s.HasValue));
            var book = new LaneBook();
            Assert.AreEqual(-1, book.PatienceOf(snap.voters[0].id), "unknown before a snapshot");
            book.AdoptSnapshot(snap);
            foreach (var v in snap.voters.Where(v => v.patience_s.HasValue)) Assert.AreEqual(v.patience_s.Value, book.PatienceOf(v.id));
            book.Clear();
            Assert.AreEqual(-1, book.PatienceOf(snap.voters[0].id));
        }

        static JObject AgentFixture(string key) => (JObject)JObject.Parse(File.ReadAllText(
            Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", "agents_S7_demo_seed3_t9000.json")))[key];

        [Test]
        public void Inspector_ShowsAVoterDecisionHistoryWithItsInputs_AndNeverAVote()
        {
            var a = AgentFixture("return_voter");
            var summary = InspectorText.Summary(a);
            StringAssert.Contains("Elector 28", summary[0]);
            Assert.IsTrue(summary.Any(x => x.StartsWith("Paciencia")));
            var dec = InspectorText.Decisions(a);
            Assert.AreEqual(2, dec.Count);
            StringAssert.Contains("¿Vuelvo tras el sismo?", dec[0], "newest first");
            StringAssert.Contains("p(volver) 0.55", dec[0]);
            StringAssert.Contains("no vuelve", dec[0]);
            StringAssert.Contains("p(quedarse) 1.00", dec[1]);
            foreach (var line in summary.Concat(dec)) StringAssert.DoesNotContain("vot_", line.ToLower());
            Assert.IsNull(a["vote"], "the API must not send a vote");
        }

        [Test]
        public void Inspector_ShowsAnOfficialWithStateFatigueAndDecisions()
        {
            var off = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/EditMode/Fixtures", "agents_S7_demo_seed3_t9000.json")))["officials"];
            Assert.Greater(off.Count, 3);
            foreach (JObject o in off)
            {
                var s = InspectorText.Summary(o);
                StringAssert.StartsWith("Funcionario", s[0]);
                Assert.IsTrue(s.Any(x => x.StartsWith("Fatiga")));
                foreach (var d in InspectorText.Decisions(o)) Assert.IsNotEmpty(d);
            }
        }

        [Test]
        public void Inspector_ToleratesMissingFields()
        {
            Assert.AreEqual(0, InspectorText.Summary(null).Count);
            Assert.AreEqual(0, InspectorText.Decisions(new JObject()).Count);
            Assert.DoesNotThrow(() => InspectorText.Summary(JObject.Parse("{\"kind\":\"voter\",\"id\":3}")));
            Assert.DoesNotThrow(() => InspectorText.Summary(JObject.Parse("{\"kind\":\"official\",\"id\":3}")));
            Assert.AreEqual("media", InspectorText.CivicBand(0.5));
        }

        [Test]
        public void InjectButtons_SendTheDocumentedParams_AndStateTheirEffect()
        {
            Assert.AreEqual(5, InjectCatalog.All.Length);
            CollectionAssert.AreEquivalent(new[] { "earthquake", "surge", "list_stall", "booth_incident", "official_absence" }, InjectCatalog.All.Select(x => x.Event));
            Assert.IsNull(InjectCatalog.Params(InjectCatalog.Quake, 0), "random severity sends no params");
            Assert.AreEqual("strong", (string)InjectCatalog.Params(InjectCatalog.Quake, 2)["severity"]);
            Assert.AreEqual("escrutador_1", (string)InjectCatalog.Params(InjectCatalog.Absence, 0, 0)["role"]);
            Assert.AreEqual("presidente", (string)InjectCatalog.Params(InjectCatalog.Absence, 0, 3)["role"]);
            Assert.IsNull(InjectCatalog.Params(InjectCatalog.Stall));
            foreach (var spec in InjectCatalog.All) Assert.IsNotEmpty(spec.Tooltip(null));
            var cfg = JObject.Parse("{\"earthquake_response\":{\"closure_min\":{\"minor\":8,\"strong\":25}}}");
            StringAssert.Contains("25 min", InjectCatalog.All[0].Tooltip(cfg));
        }

        [Test]
        public void InjectSummary_SkipsTheInjectedEchoAndDescribesTheEffect()
        {
            var r = new StepResult { events = new List<SimEvent> {
                Ev("{\"seq\":1,\"t\":5,\"type\":\"injected\",\"event\":\"surge\"}"),
                Ev("{\"seq\":2,\"t\":5,\"type\":\"surge\",\"size\":12}") } };
            StringAssert.Contains("12", InjectCatalog.Summarize(r));
            Assert.AreEqual("sin respuesta", InjectCatalog.Summarize(null));
            Assert.AreEqual("evento inyectado", InjectCatalog.Summarize(new StepResult { events = new List<SimEvent>() }));
        }

        [Test]
        public void Cooldown_DisablesAButtonForTwoSeconds()
        {
            var c = new Cooldown();
            Assert.IsTrue(c.Ready("surge", 0));
            c.Start("surge", 10);
            Assert.IsFalse(c.Ready("surge", 11.9)); Assert.IsTrue(c.Ready("surge", 12.0)); Assert.IsTrue(c.Ready("other", 10.5));
        }

        [Test]
        public void Captions_ShowAtMostTwo_ExpireAndCanBeSkipped()
        {
            var q = new CaptionQueue();
            q.Add("uno", 0); q.Add("dos", 1); q.Add("tres", 2);
            CollectionAssert.AreEqual(new[] { "dos", "tres" }, q.Current(3).ToArray());
            q.Add("tres", 3);
            Assert.AreEqual(2, q.Current(3).Count, "a repeated caption is not shown twice");
            Assert.AreEqual(1, q.Current(8.5).Count, "the older one expired after 7 s");
            q.Skip();
            Assert.AreEqual(0, q.Current(3).Count);
            q.Add(null, 0); q.Add("", 0);
            Assert.AreEqual(0, q.Current(0).Count);
        }

        [Test]
        public void EveryDemoCaptionComesFromARealEvent_AndNotableEventsExistInTheDay([ValueSource(nameof(Names))] string name)
        {
            var evs = Load(name).all_events.events;
            var q = new CaptionQueue();
            int captions = evs.Count(e => Narrator.Caption(e) != null);
            Assert.Greater(captions, 5, "a demo day needs captions");
            Assert.Greater(evs.Count(Playback.IsNotable), captions - 1);
            Assert.IsFalse(Playback.IsNotable(Ev("{\"seq\":1,\"t\":1,\"type\":\"arrival\",\"voter_id\":1}")));
        }

        [Test]
        public void SpeedKeys_StepThroughTheSpeedList()
        {
            var steps = new[] { 1f, 10f, 60f, 300f };
            Assert.AreEqual(300f, Playback.StepSpeed(steps, 60f, +1)); Assert.AreEqual(300f, Playback.StepSpeed(steps, 300f, +1));
            Assert.AreEqual(10f, Playback.StepSpeed(steps, 60f, -1)); Assert.AreEqual(1f, Playback.StepSpeed(steps, 1f, -1));
            Assert.AreEqual(60f, Playback.StepSpeed(steps, 3000f, -1));
        }

        [Test]
        public void RunFile_RoundTrips_AndRejectsGarbage()
        {
            var r = RunFile.FromConfigResponse(JObject.Parse("{\"scenario\":\"S7_demo\",\"seed\":3,\"config\":{\"n_voters\":160},\"injections\":[{\"tick\":100,\"event\":\"surge\",\"params\":{}}]}"));
            var back = RunFile.Parse(r.ToJson());
            Assert.AreEqual("S7_demo", back.scenario); Assert.AreEqual(3, back.seed);
            Assert.AreEqual(160, (int)back.config["n_voters"]); Assert.AreEqual(1, back.injections.Count);
            Assert.AreEqual("run_S7_demo_seed3.json", back.FileName);
            Assert.IsNull(RunFile.Parse("not json")); Assert.IsNull(RunFile.Parse("{\"seed\":1}")); Assert.IsNull(RunFile.Parse("[]"));
        }

        [Test]
        public void TmpSafe_LeavesSpanishAlone_AndNoIconSurvivesOutsideTheFontRange()
        {
            Assert.AreEqual("¿Pausa? ¡Evacuar! año", TmpSafe.Fit("¿Pausa? ¡Evacuar! año"));
            Assert.AreEqual("a -> b", TmpSafe.Fit("a → b"));
            Assert.AreEqual("?", TmpSafe.Fit("\u4e2d"));
            var kinds = new[] { "REQUEST_BREAK", "BREAK_GRANTED", "REQUEST_HELP", "INCIDENT_REPORT", "OPEN_DESK", "ANNOUNCE_WAIT", "YIELD_OFFER",
                "RECRUIT_CALL", "EVACUATE", "REOPEN", "DELIVER_ACTA", "ACK", "NOPE" };
            foreach (var k in kinds) foreach (var ch in TmpSafe.Fit(MessageStyle.Glyph(k))) Assert.Less(ch, (char)0x250, k);
            foreach (var st in new[] { OfficialState.Libre, OfficialState.Instalando, OfficialState.Atendiendo, OfficialState.Descanso,
                OfficialState.Traslado, OfficialState.Incidente, OfficialState.Ausente, OfficialState.Llegando, OfficialState.Evacuado, OfficialState.Entrega })
                foreach (var ch in TmpSafe.Fit(OfficialLook.RingGlyph(st))) Assert.Less(ch, (char)0x250, st);
            foreach (var ch in TmpSafe.Fit(string.Concat(Narrator.KindLabel("EVACUATE"), IncidentText.Glyph("list_stall"), IncidentText.Glyph("earthquake"))))
                Assert.Less(ch, (char)0x250);
        }
    }
}
