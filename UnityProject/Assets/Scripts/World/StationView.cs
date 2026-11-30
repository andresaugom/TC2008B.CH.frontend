using Electoral.Core;
using Electoral.State;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Turns display events into scene changes. All decisions come from the display model
    /// (<see cref="StationModel"/>); this class only maps them to positions, colors and walks.
    /// </summary>
    public sealed class StationView : MonoBehaviour
    {
        [SerializeField] SimController sim;
        [SerializeField] LocationMapper mapper;
        [SerializeField] VoterPool pool;
        [SerializeField, Tooltip("Real seconds an invalid-document voter pauses at the booth lane")] float invalidPauseSeconds = 1.5f;
        [SerializeField] float spawnStagger = 0.7f;

        int staggerTime = -1, staggerCount;
        StationProps props;
        readonly System.Collections.Generic.List<int> unassigned = new System.Collections.Generic.List<int>();
        readonly System.Collections.Generic.Dictionary<int, VoterView> retrying = new System.Collections.Generic.Dictionary<int, VoterView>();

        void Awake()
        {
            if (sim == null) sim = FindFirstObjectByType<SimController>();
            if (mapper == null) mapper = FindFirstObjectByType<LocationMapper>();
            if (pool == null) pool = FindFirstObjectByType<VoterPool>();
        }

        void OnEnable()
        {
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Rebuild;
        }

        void OnDisable()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Rebuild;
        }

        void Update()
        {
            VoterView.SpeedFactor = Mathf.Clamp(sim.Speed, 1f, 6f);
        }

        void OnEvent(SimEvent e)
        {
            var model = sim.Display;
            switch (e.type)
            {
                case EventKind.Arrival:
                case EventKind.Return:
                    if (model.Inside.TryGetValue(e.VoterId, out var rec)) pool.Spawn(rec, SpawnPoint(e.t));
                    break;
                case EventKind.Abandon:
                    {
                        // a voter back from waiting outside is a normal queue voter again before it leaves
                        if (retrying.TryGetValue(e.VoterId, out var back)) { retrying.Remove(e.VoterId); pool.Reattach(e.VoterId, back); }
                        var gone = Leave(e.VoterId, e.reason == "return" ? VoterState.AbandonoSismo : VoterState.Abandono, 0f);
                        if (gone != null && e.reason != null && e.reason != "return") gone.Tint(WorldKit.Of(ExitStyle.ToneOf(e.reason)));
                        break;
                    }
                case EventKind.RetryLeave:
                    {
                        var v = pool.Detach(e.VoterId);
                        if (v != null)
                        {
                            retrying[e.VoterId] = v;
                            v.WalkTo(Props != null ? Props.RetrySlot(retrying.Count) : mapper.Exit);
                            v.SetState(VoterState.FuereReintento);
                        }
                        break;
                    }
                case EventKind.RetryReturn:
                    if (retrying.TryGetValue(e.VoterId, out var wait)) { retrying.Remove(e.VoterId); pool.Reattach(e.VoterId, wait); }
                    else if (model.Inside.TryGetValue(e.VoterId, out var rr)) pool.Spawn(rr, Props != null ? Props.RetrySlot(0) : SpawnPoint(e.t));
                    break;
                case EventKind.InvalidDocument:
                    Leave(e.VoterId, VoterState.DocumentoInvalido, invalidPauseSeconds);
                    break;
                case EventKind.Exit:
                    Leave(e.VoterId, VoterState.Finalizado, 0f);
                    break;
                case EventKind.Evacuated:
                    Leave(e.VoterId, (e.will_return ?? false) ? VoterState.Evacuado : VoterState.AbandonoSismo, 0f);
                    break;
                case EventKind.CollisionResolved:
                case EventKind.Close:
                    return; // nothing to move
            }
            Relayout();
        }

        Vector3 SpawnPoint(int t)
        {
            if (t != staggerTime) { staggerTime = t; staggerCount = 0; }
            // Voters arriving on the same tick come in admission order, one behind the other.
            var back = mapper.entrance != null ? -mapper.entrance.forward : Vector3.back;
            return mapper.Entrance + back * (staggerCount++ * spawnStagger);
        }

        VoterView Leave(int id, string finalState, float pause)
        {
            var v = pool.Detach(id);
            if (v != null) v.Leave(mapper.Exit, finalState, pause);
            return v;
        }

        StationProps Props => props != null ? props : (props = V2Bootstrap.Instance != null ? V2Bootstrap.Instance.Props : null);

        /// <summary>Per-desk lanes need the props (extra desks) and a run that uses them.</summary>
        bool PerDeskNow => sim.PerDesk && Props != null && Props.Built && sim.Display.Resources[Stage.Verification].Count > 1;

        void LayoutLanes(bool teleport)
        {
            var model = sim.Display;
            var lanes = sim.Lanes.Split(model.Queues[Stage.Verification], model.Resources[Stage.Verification].Count, unassigned);
            for (int d = 0; d < lanes.Length; d++)
                for (int k = 0; k < lanes[d].Count; k++) PlaceVoter(lanes[d][k], Props.DeskLaneSlot(d, k), teleport);
            for (int k = 0; k < unassigned.Count; k++) PlaceVoter(unassigned[k], Props.HoldingSlot(k), teleport);
        }

        void PlaceVoter(int id, Vector3 where, bool teleport)
        {
            if (!pool.TryGet(id, out var v)) return;
            if (teleport) v.Teleport(where); else v.SetTarget(where);
            if (sim.Display.Inside.TryGetValue(id, out var rec)) v.SetState(rec.State);
        }

        /// <summary>Points every voter and resource at the place the display model says it is in.</summary>
        void Relayout()
        {
            var model = sim.Display;
            bool lanes = PerDeskNow;
            model.ForEachLocation((id, zone, index) =>
            {
                if (lanes && zone == Zone.QueueVerification) return; // placed by LayoutLanes
                if (!pool.TryGet(id, out var v)) return;
                v.SetTarget(mapper.Map(zone, index));
                if (model.Inside.TryGetValue(id, out var rec)) v.SetState(rec.State);
                v.SetServing(zone == Zone.Verifier || zone == Zone.Booth || zone == Zone.Urn);
            });
            if (lanes) LayoutLanes(false);
            UpdateResources();
        }

        void UpdateResources()
        {
            var model = sim.Display;
            for (int s = 0; s < Stage.Count; s++)
            {
                var views = mapper.Resources(s);
                for (int i = 0; i < views.Count; i++)
                    views[i].SetBusy(i < model.Resources[s].Count && model.Resources[s][i] != 0);
            }
        }

        /// <summary>Hard rebuild from the display model: reset, reconnect or a reconciliation mismatch.</summary>
        void Rebuild()
        {
            pool.ReleaseAll();
            retrying.Clear();
            var model = sim.Display;
            bool lanes = PerDeskNow;
            model.ForEachLocation((id, zone, index) =>
            {
                if (!model.Inside.TryGetValue(id, out var rec)) return;
                var p = mapper.Map(zone, index);
                pool.Spawn(rec, p).SetServing(zone == Zone.Verifier || zone == Zone.Booth || zone == Zone.Urn);
            });
            if (lanes) LayoutLanes(true);
            UpdateResources();
        }
    }
}
