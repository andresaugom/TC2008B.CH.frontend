using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Voter behavior visuals (F1 section 5): courtesy (step aside + heart), jockeying (dotted trail), balk and renege
    /// thought bubbles ("42 > 25 min"), retry and return decisions, patience bars. Events are queued and handled in
    /// Update so the voter views already exist (StationView spawns and moves them in the same frame).
    /// </summary>
    public sealed class VoterFx : MonoBehaviour
    {
        sealed class Trail { public LineRenderer Line; public VoterView Follow; public double Born; public bool Alive; public readonly List<Vector3> Pts = new List<Vector3>(); public double LastSample; }

        SimController sim;
        VoterPool pool;
        StationProps props;
        FloatingText floating;
        readonly Queue<SimEvent> queue = new Queue<SimEvent>();
        readonly Trail[] trails = new Trail[4];
        double fxClock;
        bool barsWereOn;

        public int SelectedVoter { get; set; }

        public void Init(SimController sim, VoterPool pool, StationProps props, FloatingText floating)
        {
            this.sim = sim; this.pool = pool; this.props = props; this.floating = floating;
            for (int i = 0; i < trails.Length; i++)
            {
                var l = WorldKit.NewLine(transform, "Trail " + i, 0.1f);
                trails[i] = new Trail { Line = l };
            }
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += OnResync;
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= OnResync;
        }

        void OnResync()
        {
            queue.Clear();
            foreach (var t in trails) { t.Alive = false; t.Line.gameObject.SetActive(false); }
            floating.Clear();
        }

        void OnEvent(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.Yield: case EventKind.Jockey: case EventKind.Balk: case EventKind.Renege:
                case EventKind.RetryLeave: case EventKind.Return: case EventKind.Abandon:
                    if (queue.Count < 64) queue.Enqueue(e); // a burst at 3000x is dropped, effects are decorative
                    break;
            }
        }

        bool Active(int id, out VoterView v) => pool.TryGet(id, out v) && v != null;

        void Update()
        {
            fxClock += Time.unscaledDeltaTime * FxSettings.Scale(sim.Speed);
            bool skip = FxSettings.IconsOnly(sim.Speed) && sim.Speed >= 60f;
            while (queue.Count > 0)
            {
                var e = queue.Dequeue();
                if (skip && e.type != EventKind.Abandon) continue;
                Handle(e);
            }
            UpdateTrails();
            UpdateBars();
        }

        void Handle(SimEvent e)
        {
            switch (VoterFxLogic.Of(e))
            {
                case FxKind.Yield:
                    if (Active(e.from_voter ?? 0, out var yielder))
                    {
                        yielder.SideStep(Vector3.forward * 0.9f, 1.0f);
                        floating.Show("<3", WorldKit.Of(Tone.Teal), default, yielder.transform, 1.5f);
                    }
                    if (Active(e.to_voter ?? 0, out var front)) front.SideStep(Vector3.back * 0.5f, 1.0f);
                    break;
                case FxKind.Jockey:
                    if (FxSettings.Trails && !FxSettings.Lite && Active(e.VoterId, out var jv)) StartTrail(jv);
                    break;
                case FxKind.Balk:
                case FxKind.Renege:
                    if (Active(e.VoterId, out var v))
                        floating.Show(ExitStyle.Thought(e), WorldKit.Of(ExitStyle.ToneOf(e.type == EventKind.Balk ? "balk" : "renege")), default, v.transform, 2.0f, false);
                    break;
                case FxKind.RetryLeave:
                    if (Active(e.VoterId, out var rv)) floating.Show("reintento", WorldKit.Of(Tone.Teal), default, rv.transform, 2.0f);
                    break;
            }
            if (e.type == EventKind.Return)
            {
                if (Active(e.VoterId, out var back)) floating.Show(ExitStyle.ReturnDecision(e, true), WorldKit.Of(Tone.Green), default, back.transform, 2.2f);
            }
            else if (e.type == EventKind.Abandon && e.reason == "return")
            {
                floating.Show(ExitStyle.ReturnDecision(e, false), WorldKit.Of(Tone.Purple), props.Map(new Spot(Spot.Entrance, 0)) + Vector3.up * 2.6f, null, 2.2f);
            }
        }

        void StartTrail(VoterView v)
        {
            Trail t = null;
            foreach (var x in trails) if (!x.Alive) { t = x; break; }
            if (t == null) return;
            t.Alive = true; t.Follow = v; t.Born = fxClock; t.LastSample = -1; t.Pts.Clear();
            t.Pts.Add(v.transform.position + Vector3.up * 0.1f);
            t.Line.gameObject.SetActive(true);
            t.Line.startColor = t.Line.endColor = WorldKit.Of(Tone.Orange);
        }

        void UpdateTrails()
        {
            foreach (var t in trails)
            {
                if (!t.Alive) continue;
                double age = fxClock - t.Born;
                if (age > 1.0 || t.Follow == null || !t.Follow.gameObject.activeInHierarchy) { t.Alive = false; t.Line.gameObject.SetActive(false); continue; }
                if (fxClock - t.LastSample > 0.05) { t.LastSample = fxClock; t.Pts.Add(t.Follow.transform.position + Vector3.up * 0.1f); if (t.Pts.Count > 30) t.Pts.RemoveAt(0); }
                t.Line.positionCount = t.Pts.Count;
                for (int i = 0; i < t.Pts.Count; i++) t.Line.SetPosition(i, t.Pts[i]);
                t.Line.material.mainTextureScale = new Vector2(Mathf.Max(1f, t.Pts.Count), 1f);
                var c = WorldKit.Of(Tone.Orange); c.a = 1f - (float)age; t.Line.startColor = t.Line.endColor = c;
            }
        }

        void UpdateBars()
        {
            bool on = FxSettings.PatienceBars;
            if (!on && !barsWereOn && SelectedVoter == 0) return;
            foreach (var kv in pool.Active)
            {
                int p = sim.Lanes.PatienceOf(kv.Key);
                bool visible = (on || kv.Key == SelectedVoter) && p >= 0;
                kv.Value.SetPatienceBar(p / 1200f, visible);
            }
            barsWereOn = on;
        }
    }
}
