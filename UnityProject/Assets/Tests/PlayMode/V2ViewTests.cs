using System;
using System.Collections;
using System.Linq;
using Electoral.Core;
using Electoral.State;
using Electoral.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Electoral.Tests
{
    /// <summary>
    /// Runtime smoke tests of the schema_version 2 views against a REAL API on http://127.0.0.1:5000
    /// (S7_demo). Unity fails a test on any exception or error log, so a clean run also means no missing
    /// references. Optional screenshots: ELECTORAL_SHOTS_DIR=/some/dir (needs a graphics device).
    /// </summary>
    public class V2ViewTests
    {
        static SimController Sim => UnityEngine.Object.FindFirstObjectByType<SimController>();

        IEnumerator LoadMain()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
        }

        IEnumerator StartDemo(SimController sim, float speed)
        {
            sim.RequestReset("S7_demo", 3, play: true);
            sim.SetSpeed(speed);
            float t0 = Time.realtimeSinceStartup;
            while (!sim.HasRun || sim.Seed != 3 || sim.Scenario != "S7_demo")
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 30f, "reset did not complete: " + sim.LastError);
                yield return null;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator DemoDay_RunsToTheEnd_WithOfficialsMessagesAndBoard()
        {
            yield return LoadMain();
            var sim = Sim;
            Assert.NotNull(V2Bootstrap.Instance, "the V2 views must start themselves");
            sim.ReconcileEverySeconds = 1f;
            yield return StartDemo(sim, 1500f);

            var v2 = V2Bootstrap.Instance;
            int maxOfficials = 0, maxBubbles = 0, maxDeskViews = 0;
            v2.Picker.Select("official", 1); // the inspector panel fetches /sim/agent/official/1 while the day runs
            float deadline = Time.realtimeSinceStartup + 240f;
            while (sim.State != RunState.Closed || sim.FinalMetrics == null)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, $"timeout: state={sim.State} t={sim.DisplayTime} err={sim.LastError}");
                maxOfficials = Mathf.Max(maxOfficials, v2.Officials.Views.Values.Count(o => o.Visible));
                maxBubbles = Mathf.Max(maxBubbles, v2.Messages.AliveBubbles);
                maxDeskViews = Mathf.Max(maxDeskViews, v2.Props.DeskCount);
                yield return null;
            }
            Assert.AreEqual(0, sim.ReconcileMismatches, sim.LastMismatch);
            Assert.GreaterOrEqual(maxOfficials, 5, "officials should be on screen");
            Assert.LessOrEqual(maxBubbles, BubbleBudget.MaxAlive, "bubble budget");
            Assert.AreEqual(6, maxDeskViews, "S7_demo has six desks");
            Assert.Greater(sim.Display.MessageCounts.Values.Sum(), 20);
            Assert.AreEqual(Phase.Done, sim.Display.PhaseNow);
            var pv = sim.Display.PostVote;
            Assert.IsTrue(pv.CountDone && pv.ActaSigned && pv.IsPublished, "count, acta and PREP reached");
            Assert.AreEqual(pv.Ballots, pv.Counted.Values.Sum());
            Assert.AreEqual(CameraPreset.CountPrep, UnityEngine.Object.FindFirstObjectByType<CameraRig>().Preset, "the camera glided to the count table at closing");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator InjectButtons_ProduceTheirEventsWithinOneStep_AndRunsCanBeSavedAndReplayed()
        {
            yield return LoadMain();
            var sim = Sim;
            yield return StartDemo(sim, 120f);
            while (sim.DisplayTime < 200) yield return null;

            string[] results = new string[5];
            var specs = InjectCatalog.All;
            for (int i = 0; i < specs.Length; i++)
            {
                int k = i;
                sim.RequestInject(specs[i].Event, InjectCatalog.Params(specs[i].Key, 2, 1), r => results[k] = r);
                float t0 = Time.realtimeSinceStartup;
                while (results[k] == null) { Assert.Less(Time.realtimeSinceStartup - t0, 10f, "no answer for " + specs[k].Key); yield return null; }
                StringAssert.DoesNotContain("error", results[k], specs[k].Key + ": " + results[k]);
            }
            // every injected event is in the ingest log right away (within the same step) and then played
            Assert.AreEqual(5, sim.Ingest.Recent.Count(e => e.type == EventKind.Injected));

            float t1 = Time.realtimeSinceStartup;
            while (sim.Display.Recent.Count(e => e.type == EventKind.Injected) < 5)
            {
                Assert.Less(Time.realtimeSinceStartup - t1, 30f, "injections were not played");
                yield return null;
            }
            Assert.IsTrue(sim.Display.Recent.Any(e => e.type == EventKind.Surge && e.injected == true));
            Assert.IsTrue(sim.Display.Recent.Any(e => e.type == EventKind.Earthquake));

            // save the run, then replay it: same scenario and seed, with the five injections
            string saved = null;
            sim.SaveRun(p => saved = p);
            while (saved == null) yield return null;
            StringAssert.StartsWith("guardada", saved);
            var run = RunFile.Parse(System.IO.File.ReadAllText(saved.Substring("guardada: ".Length)));
            Assert.AreEqual(5, run.injections.Count);
            StringAssert.StartsWith("cargada", sim.LoadLatestRun());
            float t2 = Time.realtimeSinceStartup;
            while (!sim.HasRun || sim.DisplayTime > 5 || sim.Seed != 3) { Assert.Less(Time.realtimeSinceStartup - t2, 20f); yield return null; }
            sim.SetSpeed(3000f);
            while (sim.Display.Recent.Count(e => e.type == EventKind.Injected) < 5 && sim.State != RunState.Closed) { Assert.Less(Time.realtimeSinceStartup - t2, 120f); yield return null; }
            Assert.GreaterOrEqual(sim.Display.Recent.Count(e => e.type == EventKind.Injected), 5, "the replay reproduces the injections");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator StatisticsWindow_FillsEveryTab_FromTheRealApi_AndDocksTheViewport()
        {
            yield return LoadMain();
            var sim = Sim;
            yield return StartDemo(sim, 600f);
            while (sim.DisplayTime < 9000) yield return null;
            var hud = UnityEngine.Object.FindFirstObjectByType<Electoral.UI.Hud>();
            float t0 = Time.realtimeSinceStartup;
            while (hud.V2 == null) { Assert.Less(Time.realtimeSinceStartup - t0, 10f); yield return null; }
            var stats = UnityEngine.Object.FindFirstObjectByType<StatsClient>();
            hud.V2.Stats.Toggle();
            Assert.IsTrue(hud.V2.Stats.Open);
            Assert.AreEqual(0.6f, Camera.main.rect.width, 1e-3f, "the 3D viewport shrinks with the docked window");
            for (int tab = 0; tab < Electoral.UI.StatsWindow.TabNames.Length; tab++)
            {
                hud.V2.Stats.SelectTab(tab);
                yield return new WaitForSeconds(2.6f);
            }
            Assert.AreEqual(7, stats.Distributions.Count, "all seven distributions fetched");
            Assert.AreEqual(8, stats.Series.Count, "all series fetched");
            Assert.IsTrue(stats.Distributions.Values.All(d => d.n >= 0));
            Assert.Greater(stats.Officials.Samples.Count, 0, "officials are sampled for the fatigue chart");
            hud.V2.Stats.Toggle();
            Assert.AreEqual(1f, Camera.main.rect.width, 1e-3f);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator Screenshots()
        {
            string dir = Environment.GetEnvironmentVariable("ELECTORAL_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) Assert.Ignore("set ELECTORAL_SHOTS_DIR");
            System.IO.Directory.CreateDirectory(dir);
            yield return LoadMain();
            var sim = Sim;
            yield return StartDemo(sim, 60f);
            var cam = UnityEngine.Object.FindFirstObjectByType<CameraRig>();

            IEnumerator Shot(string name)
            {
                var camera = Camera.main;
                var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                camera.targetTexture = rt;
                yield return null;
                camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
                RenderTexture.active = null; camera.targetTexture = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex); rt.Release();
            }

            // moments of S7_demo: install, a message, the surge/stall, the earthquake, counting, PREP
            float[] stops = { 120, 900, 3700, 5450, 7250, 36300, 36500, 36800, 37700, 38600 };
            string[] names = { "1_install", "2_messages", "3_surge", "4_stall", "5_quake", "6_count_start", "6b_recount", "6c_counted", "7_prep", "8_done" };
            for (int i = 0; i < stops.Length; i++)
            {
                if (i == 1) V2Bootstrap.Instance.Picker.Select("official", 1);
                if (i == 3) V2Bootstrap.Instance.Picker.Select("voter", 9);
                sim.SetSpeed(i == 0 ? 60f : 400f);
                float t0 = Time.realtimeSinceStartup;
                while (sim.DisplayTime < stops[i] && Time.realtimeSinceStartup - t0 < 150) yield return null;
                sim.SetSpeed(1f);
                yield return new WaitForSeconds(0.6f);
                yield return Shot(names[i]);
            }
            var hud = UnityEngine.Object.FindFirstObjectByType<Electoral.UI.Hud>();
            hud.V2.Stats.Toggle();
            string[] tabShots = { "9a_indicators", "9b_distributions", "9c_series", "9d_events", "9e_results", "9f_gallery" };
            for (int tab = 0; tab < tabShots.Length; tab++)
            {
                hud.V2.Stats.SelectTab(tab);
                yield return new WaitForSeconds(3f);
                yield return Shot(tabShots[tab]);
            }
        }
    }
}
