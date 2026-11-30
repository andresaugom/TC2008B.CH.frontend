using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// The count table and the PREP corner (F2 sections 3 and 4). Everything comes from <see cref="PostVoteState"/>:
    /// the ballot pile (a count of ballots, never a vote), party bins that show a progress bar until the API reveals the
    /// tally, the acta sheet filling line by line, and the acta token travelling through the PREP stations.
    /// </summary>
    public sealed class CountPrepView : MonoBehaviour
    {
        SimController sim;
        StationProps props;
        CameraRig rig;
        FloatingText floating;

        TextMeshPro[] binLabels, padTimes;
        Transform[] binBars;
        Transform progress, token, spinner;
        TextMeshPro actaText, bannerText;
        Renderer tokenR, sheetR;
        MaterialPropertyBlock block;
        double fxClock;
        float growFrom = -1f, errorFlash, failFlash;
        float bannerLeft;
        Vector3 tokenTarget;
        float bounce;
        int lastStageCount;
        float pileShown;

        public void Init(SimController sim, StationProps props, CameraRig rig, FloatingText floating)
        {
            this.sim = sim; this.props = props; this.rig = rig; this.floating = floating;
            block = new MaterialPropertyBlock();
            var root = new GameObject("CountPrepView").transform;
            root.SetParent(transform, false);
            // bins: labels above each, a bar that grows with the (revealed) count
            int n = props.Bins.Count;
            binLabels = new TextMeshPro[n]; binBars = new Transform[n];
            for (int i = 0; i < n; i++)
            {
                var b = props.Bins[i];
                binLabels[i] = WorldKit.Text(root, "BinLabel " + i, "", 3.4f, Color.white, b.position + new Vector3(0, 1.5f, 0), width: 2.5f, height: 1);
                binLabels[i].gameObject.AddComponent<Billboard>();
                binBars[i] = WorldKit.Prim(PrimitiveType.Cube, "BinBar " + i, root, b.position + new Vector3(0, 0.1f, 0), new Vector3(0.5f, 0.01f, 0.5f), WorldKit.Of(Tone.Blue)).transform;
            }
            progress = WorldKit.Prim(PrimitiveType.Cube, "CountProgress", root, props.CountSpot + new Vector3(0, 1.1f, 0.75f), new Vector3(0.8f, 0.06f, 0.08f), WorldKit.Of(Tone.Yellow)).transform;
            actaText = WorldKit.Text(root, "ActaText", "", 3.2f, Color.white, props.CountSpot + new Vector3(2.2f, 2.5f, -0.3f), width: 4.5f, height: 3);
            actaText.gameObject.AddComponent<Billboard>();
            bannerText = WorldKit.Text(root, "CountBanner", "", 5f, WorldKit.Of(Tone.Orange), props.CountSpot + new Vector3(0, 3.4f, 0), width: 8, height: 1);
            bannerText.gameObject.AddComponent<Billboard>();
            sheetR = props.ActaSheet.GetComponent<Renderer>();

            // PREP: acta token, spinner and an elapsed-time label per pad
            token = WorldKit.Prim(PrimitiveType.Cube, "ActaToken", root, Vector3.zero, new Vector3(0.7f, 0.06f, 0.5f), Color.white).transform;
            tokenR = token.GetComponent<Renderer>();
            token.gameObject.SetActive(false);
            spinner = WorldKit.Prim(PrimitiveType.Cube, "Spinner", root, Vector3.zero, new Vector3(0.9f, 0.05f, 0.12f), WorldKit.Of(Tone.Yellow)).transform;
            spinner.gameObject.SetActive(false);
            padTimes = new TextMeshPro[StationProps.PrepStations];
            for (int i = 0; i < padTimes.Length; i++)
            {
                padTimes[i] = WorldKit.Text(root, "PadTime " + i, "", 3.4f, Color.white, props.Prep(i) + new Vector3(0, 2.3f, 0), width: 2.3f, height: 1);
                padTimes[i].gameObject.AddComponent<Billboard>();
            }
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Clear;
            sim.RunStarted += Clear;
            Clear();
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Clear;
            sim.RunStarted -= Clear;
        }

        void Clear()
        {
            growFrom = -1f; lastStageCount = 0; pileShown = 0f; bannerLeft = 0f;
            if (token != null) token.gameObject.SetActive(false);
        }

        void OnEvent(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.ClosingDeclared:
                    growFrom = (float)fxClock;
                    if (rig != null && rig.Preset == CameraPreset.Overview) rig.SetPreset(CameraPreset.CountPrep); // the camera glides to the count table
                    Banner("CIERRE: ESCRUTINIO", 4f);
                    break;
                case EventKind.Recount:
                    growFrom = (float)fxClock; pileShown = 0f; // the ballots go back on the table
                    Banner($"RECUENTO #{e.n}", 5f);
                    break;
                case EventKind.ActaError: errorFlash = 1.5f; break;
                case EventKind.PrepFailure:
                    failFlash = 1.2f; bounce = 1f;
                    floating.Show($"falla (intento {e.attempt})", WorldKit.Of(Tone.Red), props.Prep(1) + Vector3.up * 2.8f, null, 2.5f, true, 5f);
                    break;
                case EventKind.PrepPublished:
                    floating.Show("PUBLICADO", WorldKit.Of(Tone.Green), props.Prep(3) + Vector3.up * 3f, null, 3.5f, true, 6f);
                    break;
            }
        }

        void Banner(string text, float seconds) { bannerLeft = seconds; WorldKit.SetText(bannerText, text); }

        void Update()
        {
            fxClock += Time.unscaledDeltaTime * FxSettings.Scale(sim.Speed);
            var m = sim.Display;
            var pv = m.PostVote;
            bool on = sim.HasRun && pv.HasPostVote;
            props.BallotPile.gameObject.SetActive(on);
            progress.gameObject.SetActive(on && !pv.CountDone);
            spinner.gameObject.SetActive(false);
            for (int i = 0; i < binBars.Length; i++) { binBars[i].gameObject.SetActive(on); binLabels[i].gameObject.SetActive(on); }
            actaText.gameObject.SetActive(on);
            if (bannerLeft > 0f) { bannerLeft -= Time.deltaTime * FxSettings.Scale(sim.Speed); if (bannerLeft <= 0f) WorldKit.SetText(bannerText, ""); }
            if (!on) { token.gameObject.SetActive(false); foreach (var t in padTimes) WorldKit.SetText(t, ""); PaintPads(null, -1); return; }

            // ballot pile: height follows the number of ballots (an aggregate), and goes down once the tally is known
            int ballots = pv.Ballots ?? m.Voted;
            float want = pv.CountDone ? 0f : Mathf.Clamp(0.02f + ballots * 0.006f, 0.02f, 0.9f);
            float grow = growFrom >= 0f ? Mathf.Clamp01((float)(fxClock - growFrom) / 1.5f) : 1f;
            pileShown = Mathf.MoveTowards(pileShown, want * grow, Time.deltaTime * 0.5f);
            props.BallotPile.localScale = new Vector3(0.8f, Mathf.Max(0.02f, pileShown), 1.0f);
            props.BallotPile.position = props.CountSpot + new Vector3(-1.7f, 0.9f + pileShown * 0.5f, 0f);

            // bins
            var rows = PostVoteLogic.Rows(pv, m.Parties);
            var counts = PostVoteLogic.BinCounts(pv);
            if (!pv.CountDone)
            {
                float k = Mathf.PingPong(Time.time * 0.8f, 1f);
                progress.position = props.CountSpot + new Vector3(Mathf.Lerp(-0.4f, 2.0f, k), 1.1f, 0.85f); // indeterminate: no partial counts exist
            }
            for (int i = 0; i < binBars.Length; i++)
            {
                bool has = i < rows.Count;
                binLabels[i].gameObject.SetActive(has);
                if (!has) { binBars[i].gameObject.SetActive(false); continue; }
                string name = rows[i].Party == "null" ? "Nulos" : rows[i].Party;
                if (counts == null) { WorldKit.SetText(binLabels[i], name + "\n..."); binBars[i].localScale = new Vector3(0.5f, 0.01f, 0.5f); }
                else
                {
                    int v = counts.TryGetValue(rows[i].Party, out var c) ? c : 0;
                    float h = Mathf.Clamp(v / (float)Mathf.Max(1, pv.Ballots ?? 1), 0.02f, 1f) * 1.2f;
                    WorldKit.SetText(binLabels[i], $"{name}\n{v}");
                    binBars[i].localScale = new Vector3(0.5f, h, 0.5f);
                    binBars[i].position = props.Bins[i].position + new Vector3(0, 0.05f + h * 0.5f, 0);
                }
            }

            // acta sheet fills line by line after the count; every line is an aggregate
            var sb = new System.Text.StringBuilder();
            if (pv.CountDone)
            {
                int lines = pv.ActaSigned ? rows.Count : Mathf.Min(rows.Count, 1 + (int)((m.ClockS - pv.CountDoneT.Value) / 15));
                sb.AppendLine("ACTA");
                for (int i = 0; i < lines; i++) sb.AppendLine($"{rows[i].Party}: {(pv.Acta != null ? rows[i].Acta : rows[i].Counted)}");
                if (pv.ActaSigned) sb.AppendLine(pv.ActaHasError ? "FIRMADA (con error)" : "FIRMADA");
            }
            WorldKit.SetText(actaText, sb.ToString());
            errorFlash = Mathf.Max(0f, errorFlash - Time.deltaTime);
            WorldKit.Paint(sheetR, errorFlash > 0f && (int)(errorFlash * 6) % 2 == 0 ? WorldKit.Of(Tone.Red) : Color.white, block);
            actaText.color = pv.ActaHasError && pv.ActaSigned ? WorldKit.Of(Tone.Orange) : Color.white;

            UpdatePrep(pv, m);
        }

        void UpdatePrep(PostVoteState pv, StationModel m)
        {
            int station = PostVoteLogic.CurrentStation(pv);
            var secs = PostVoteLogic.StationSeconds(pv, (int)sim.DisplayTime);
            for (int i = 0; i < padTimes.Length; i++)
                WorldKit.SetText(padTimes[i], secs[i] > 0 || i == station ? PostVoteLogic.Mmss(secs[i]) + (i == 1 && pv.PrepFailures > 0 ? $"  x{pv.PrepFailures + 1}" : "") : "");
            PaintPads(pv, station);
            token.gameObject.SetActive(station >= 0);
            if (station < 0) return;
            if (pv.Stages.Count != lastStageCount) { if (lastStageCount == 0) token.position = props.Prep(0) + Vector3.up * 0.2f; lastStageCount = pv.Stages.Count; }
            tokenTarget = props.Prep(station) + Vector3.up * (0.2f + (bounce > 0f ? Mathf.Sin(bounce * Mathf.PI) * 1.2f : 0f));
            token.position = Vector3.MoveTowards(token.position, tokenTarget, 6f * Time.deltaTime * FxSettings.Scale(sim.Speed));
            bounce = Mathf.Max(0f, bounce - Time.deltaTime * 1.2f);
            failFlash = Mathf.Max(0f, failFlash - Time.deltaTime);
            WorldKit.Paint(tokenR, failFlash > 0f ? WorldKit.Of(Tone.Red) : Color.white, block);
            if (!pv.IsPublished)
            {
                spinner.gameObject.SetActive(true);
                spinner.position = props.Prep(station) + Vector3.up * 1.2f;
                spinner.rotation = Quaternion.Euler(0, Time.time * 240f, 0);
            }
        }

        void PaintPads(PostVoteState pv, int station)
        {
            for (int i = 0; i < StationProps.PrepStations; i++)
            {
                var r = props.PrepPad(i).GetComponent<Renderer>();
                Color c = new Color(0.30f, 0.34f, 0.42f);
                if (pv != null)
                {
                    bool visited = pv.Stages.Exists(s => s.Station == i);
                    c = i == station && !pv.IsPublished ? WorldKit.Of(Tone.Blue) : pv.IsPublished && visited ? WorldKit.Of(Tone.Green) : visited ? new Color(0.25f, 0.5f, 0.35f) : c;
                    if (i == 4 && (pv.PrepRoute == "catd" || pv.CatdFallback) && !visited) c = WorldKit.Of(Tone.Yellow);
                    if (i == 1 && failFlash > 0f) c = WorldKit.Of(Tone.Red);
                }
                WorldKit.Paint(r, c, block);
            }
        }
    }
}
