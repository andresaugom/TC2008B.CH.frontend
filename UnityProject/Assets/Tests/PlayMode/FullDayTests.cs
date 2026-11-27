using System;
using System.Collections;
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
    /// Integration tests against a REAL API on http://127.0.0.1:5000 (start it first:
    /// <c>uv run flask --app electoral_api:create_app run</c> in the API repo).
    /// </summary>
    public class FullDayTests
    {
        IEnumerator LoadMain()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            yield return null;
        }

        static SimController Sim => UnityEngine.Object.FindFirstObjectByType<SimController>();

        [UnityTest, Timeout(240000)]
        public IEnumerator FullDay_At3000x_ReachesClosingPanel_WithoutMismatch()
        {
            yield return LoadMain();
            var sim = Sim;
            Assert.NotNull(sim);
            var pool = UnityEngine.Object.FindFirstObjectByType<VoterPool>();
            sim.SetSpeed(3000f);
            sim.ReconcileEverySeconds = 1f;

            float deadline = Time.realtimeSinceStartup + 200f;
            int maxActive = 0;
            while (sim.State != RunState.Closed || sim.FinalMetrics == null)
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"timeout: state={sim.State} connected={sim.Connected} clock={sim.DisplayTime} err={sim.LastError}");
                maxActive = Mathf.Max(maxActive, pool.ActiveCount);
                yield return null;
            }

            Assert.AreEqual(0, sim.ReconcileMismatches, sim.LastMismatch);
            Assert.Greater(sim.ReconcileChecks, 3, "reconciliation must have run");
            Assert.IsTrue(sim.FinalMetrics.result.revealed);
            Assert.AreEqual(sim.FinalMetrics.counts["voted"], sim.Display.Voted);
            Assert.AreEqual(sim.FinalMetrics.counts["arrived"], sim.Display.Arrived);
            Assert.AreEqual(0, sim.Display.InsideCount);
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.Greater(maxActive, 5, "voters should have been spawned");
            yield return new WaitForSeconds(1f);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator Reset_MidRun_StartsCleanRun_AndPauseHolds()
        {
            yield return LoadMain();
            var sim = Sim;
            sim.SetSpeed(600f);
            float dbg = Time.realtimeSinceStartup;
            while (sim.DisplayTime < 1200)
            {
                if (Time.realtimeSinceStartup - dbg > 2f) { dbg = Time.realtimeSinceStartup; Debug.Log($"[test] t={sim.DisplayTime} state={sim.State} conn={sim.Connected} hasRun={sim.HasRun} playing={sim.Playing} err={sim.LastError}"); }
                yield return null;
            }
            Debug.Log("[test] A reached 1200");
            sim.Pause();
            yield return null;
            double frozen = sim.DisplayTime;
            yield return new WaitForSeconds(0.7f);
            Debug.Log("[test] B after wait");
            Assert.AreEqual(frozen, sim.DisplayTime, 1e-6, "paused clock must not move");

            sim.RequestReset("S3_opening_rush", 42, play: false);
            float t0 = Time.realtimeSinceStartup;
            while (sim.Seed != 42 || !sim.HasRun || sim.DisplayTime > 0.5)
            {
                Assert.Less(Time.realtimeSinceStartup - t0, 20f, "reset did not complete");
                yield return null;
            }
            Debug.Log("[test] C reset done");
            Assert.AreEqual("S3_opening_rush", sim.Scenario);
            Assert.AreEqual(RunState.Paused, sim.State);
            Assert.AreEqual(0, sim.Display.Voted);
            sim.Play();
            float d2 = Time.realtimeSinceStartup;
            while (sim.DisplayTime < 300)
            {
                if (Time.realtimeSinceStartup - d2 > 2f) { d2 = Time.realtimeSinceStartup; Debug.Log($"[test] t={sim.DisplayTime} server={sim.Ingest.ClockS} state={sim.State} playing={sim.Playing} speed={sim.Speed} fin={sim.Ingest.Finished} err={sim.LastError} buf={sim.Buffer.Count}"); }
                yield return null;
            }
            Assert.AreEqual(0, sim.ReconcileMismatches, sim.LastMismatch);
        }

        /// <summary>Opt-in: run with ELECTORAL_OUTAGE_TEST=1 while a script kills and restarts the API.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator ApiOutage_ShowsBanner_AndRecovers()
        {
            if (Environment.GetEnvironmentVariable("ELECTORAL_OUTAGE_TEST") != "1") Assert.Ignore("set ELECTORAL_OUTAGE_TEST=1");
            yield return LoadMain();
            var sim = Sim;
            sim.SetSpeed(200f);
            bool sawDown = false, recovered = false;
            float deadline = Time.realtimeSinceStartup + 300f;
            while (!(sim.State == RunState.Closed && sim.FinalMetrics != null))
            {
                if (!sim.Connected) sawDown = true;
                else if (sawDown) recovered = true;
                Assert.Less(Time.realtimeSinceStartup, deadline, $"timeout state={sim.State} err={sim.LastError}");
                yield return null;
            }
            Assert.IsTrue(sawDown, "the outage must have been noticed");
            Assert.IsTrue(recovered);
            Assert.AreEqual(sim.FinalMetrics.counts["voted"], sim.Display.Voted);
        }

        /// <summary>Opt-in: ELECTORAL_SHOTS_DIR=/some/dir (needs a graphics device, i.e. no -nographics).</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator Screenshots()
        {
            string dir = Environment.GetEnvironmentVariable("ELECTORAL_SHOTS_DIR");
            if (string.IsNullOrEmpty(dir)) Assert.Ignore("set ELECTORAL_SHOTS_DIR");
            System.IO.Directory.CreateDirectory(dir);
            yield return LoadMain();
            var sim = Sim;
            sim.RequestReset("S6_earthquake", 16, play: true);
            sim.SetSpeed(60f);
            while (!sim.HasRun || sim.Seed != 16) yield return null;
            var cam = UnityEngine.Object.FindFirstObjectByType<CameraRig>();

            IEnumerator Shot(string name)
            {
                // WaitForEndOfFrame/ScreenCapture do not complete in batch mode: render offscreen instead,
                // with the HUD canvas temporarily attached to the camera.
                var camera = Camera.main;
                var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                camera.targetTexture = rt;
                yield return null;
                camera.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                camera.targetTexture = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
                rt.Release();
            }

            while (sim.DisplayTime < 600) yield return null;
            yield return Shot("1_overview_early");
            while (sim.DisplayTime < 7000) yield return null;
            yield return Shot("2_overview_busy");
            cam.SetPreset(CameraPreset.TopDown);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("3_topdown_busy");
            cam.SetPreset(CameraPreset.Overview);
            float t0 = Time.realtimeSinceStartup;
            while (sim.Display.StationOpen && Time.realtimeSinceStartup - t0 < 120) yield return null;
            yield return new WaitForSeconds(1.0f);
            yield return Shot("4_earthquake");
            sim.SetSpeed(3000f);
            while (!(sim.State == RunState.Closed && sim.FinalMetrics != null)) yield return null;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("5_closing");
        }
    }
}
