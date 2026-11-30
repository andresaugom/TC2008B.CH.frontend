using System.Collections.Generic;
using System.Linq;
using Electoral.Core;
using Electoral.State;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Keeps one <see cref="OfficialView"/> per official of the display model and sends each to the spot that
    /// <see cref="OfficialLook.Where"/> derives from events. Nothing here decides anything.
    /// </summary>
    public sealed class OfficialLayer : MonoBehaviour
    {
        SimController sim;
        StationProps props;
        VoterPool pool;
        readonly Dictionary<int, OfficialView> views = new Dictionary<int, OfficialView>();
        readonly Dictionary<int, Vector3> recruitStart = new Dictionary<int, Vector3>();
        readonly Dictionary<int, Color> recruitTint = new Dictionary<int, Color>();
        readonly Dictionary<int, string> lastRole = new Dictionary<int, string>();
        Transform root;

        public IReadOnlyDictionary<int, OfficialView> Views => views;

        public void Init(SimController sim, StationProps props, VoterPool pool)
        {
            this.sim = sim; this.props = props; this.pool = pool;
            root = new GameObject("Officials").transform;
            root.SetParent(transform, false);
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Rebuild;
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Rebuild;
        }

        public bool TryPosition(int officialId, out Vector3 head)
        {
            if (views.TryGetValue(officialId, out var v)) { head = v.Head; return true; }
            head = default; return false;
        }

        void OnEvent(SimEvent e)
        {
            if (!sim.Display.HasOfficials && e.type != EventKind.OfficialState && e.type != EventKind.Recruit) return;
            switch (e.type)
            {
                case EventKind.Recruit:
                    if (e.official_id.HasValue && pool.TryGet(e.VoterId, out var v))
                    {
                        recruitStart[e.official_id.Value] = v.transform.position;
                        sim.Display.Known.TryGetValue(e.VoterId, out var rec);
                        recruitTint[e.official_id.Value] = VisualStyle.ForState(rec != null ? rec.State : VoterState.EsperandoVerificacion);
                        pool.Release(v); // the elector votes at once and puts on the vest: now an official
                    }
                    break;
                case EventKind.OfficialState: case EventKind.DeskState: case EventKind.Incident: case EventKind.IncidentResolved:
                case EventKind.BoothState: case EventKind.Phase: case EventKind.StationState:
                    Sync(false);
                    break;
            }
        }

        void Rebuild()
        {
            foreach (var v in views.Values) if (v != null) Destroy(v.gameObject);
            views.Clear(); lastRole.Clear();
            Sync(true);
        }

        void Sync(bool teleport)
        {
            var m = sim.Display;
            var order = m.Officials.Values.Where(o => o.Role != null).OrderBy(o => o.Id).ToList();
            var alive = new HashSet<int>();
            foreach (var rec in order)
            {
                alive.Add(rec.Id);
                var spot = props.Map(OfficialLook.Where(rec, m.Desks, m.ActiveIncidents, order));
                bool created = !views.TryGetValue(rec.Id, out var view);
                if (created)
                {
                    view = OfficialView.Create(root, rec);
                    views[rec.Id] = view;
                    if (teleport) view.Teleport(spot);
                    else if (recruitStart.TryGetValue(rec.Id, out var from)) { view.Place(from, recruitTint[rec.Id]); }
                    else view.Place(rec.State == OfficialState.Llegando || rec.Origin == "fila" ? EntrancePoint() : spot);
                }
                lastRole.TryGetValue(rec.Id, out var prev);
                bool promoted = prev != null && prev != rec.Role;
                lastRole[rec.Id] = rec.Role;
                view.Apply(rec, spot, promoted);
            }
            foreach (var id in views.Keys.Where(k => !alive.Contains(k)).ToList()) { Destroy(views[id].gameObject); views.Remove(id); }
        }

        Vector3 EntrancePoint() => props.Map(new Spot(Spot.Entrance, 0));
    }
}
