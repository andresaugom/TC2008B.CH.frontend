using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Desk state on the verification line (F1 section 6): a label per desk (number, state, lane length), a closed
    /// desk is dimmed with a sign and a blocked one (list stall) shows a red stop sign.
    /// </summary>
    public sealed class DeskLayer : MonoBehaviour
    {
        sealed class DeskMark { public Transform Root; public TextMeshPro Label; public GameObject Stop; }

        SimController sim;
        StationProps props;
        readonly List<DeskMark> marks = new List<DeskMark>();
        readonly List<int> unassigned = new List<int>();
        float next;

        public void Init(SimController sim, StationProps props)
        {
            this.sim = sim; this.props = props;
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Refresh;
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Refresh;
        }

        void OnEvent(SimEvent e)
        {
            if (e.type == EventKind.DeskState || e.type == EventKind.Incident || e.type == EventKind.IncidentResolved) Refresh();
        }

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            Refresh();
        }

        void Ensure(int n)
        {
            while (marks.Count < n)
            {
                var root = new GameObject("DeskMark " + marks.Count).transform;
                root.SetParent(transform, false);
                var label = WorldKit.Text(root, "Label", "", 4.4f, Color.white, new Vector3(0, 0, 0), width: 5, height: 1);
                label.outlineWidth = 0.25f; label.outlineColor = new Color32(0, 0, 0, 255);
                label.gameObject.AddComponent<Billboard>();
                var stop = new GameObject("StopSign"); stop.transform.SetParent(root, false);
                var disk = WorldKit.Prim(PrimitiveType.Cylinder, "Disk", stop.transform, Vector3.zero, new Vector3(1.0f, 0.06f, 1.0f), WorldKit.Of(Tone.Red));
                disk.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var x = WorldKit.Text(stop.transform, "X", "STOP", 5f, Color.white, new Vector3(0, 0, -0.08f), width: 2, height: 1);
                x.fontStyle = FontStyles.Bold;
                stop.AddComponent<Billboard>();
                marks.Add(new DeskMark { Root = root, Label = label, Stop = stop });
            }
        }

        void Refresh()
        {
            if (sim == null || !sim.HasRun) return;
            var m = sim.Display;
            int n = m.Desks.Count;
            bool show = n > 0 && props.Built;
            Ensure(n);
            List<int>[] lanes = null;
            if (show && sim.PerDesk) lanes = sim.Lanes.Split(m.Queues[Stage.Verification], n, unassigned);
            var views = props != null ? FindViews() : null;
            for (int i = 0; i < marks.Count; i++)
            {
                var mk = marks[i];
                bool on = show && i < n;
                mk.Root.gameObject.SetActive(on);
                if (!on) continue;
                var d = m.Desks[i];
                var pos = props.DeskTablePos(i);
                mk.Root.position = pos + new Vector3(0f, 2.6f, 0f);
                mk.Stop.SetActive(d.State == DeskState.Blocked);
                if (mk.Stop.activeSelf) mk.Stop.transform.localPosition = new Vector3(0, 1.2f, 0);
                string state = d.State == DeskState.Closed ? "CERRADA" : d.State == DeskState.Blocked ? "DETENIDA"
                    : d.State == DeskState.Away ? "PAUSA" : d.State == DeskState.Busy ? "ATIENDE" : "LIBRE";
                string lane = lanes != null && FxSettings.LaneLabels && i < lanes.Length ? $"  fila {lanes[i].Count}" : "";
                WorldKit.SetText(mk.Label, $"Mesa {i + 1} · {state}{lane}");
                mk.Label.color = d.State == DeskState.Closed ? WorldKit.Of(Tone.Grey) : d.State == DeskState.Blocked ? WorldKit.Of(Tone.Red)
                    : d.State == DeskState.Away ? WorldKit.Of(Tone.Yellow) : Color.white;
                if (views != null && i < views.Count) views[i].SetClosed(d.State == DeskState.Closed);
            }
        }

        IReadOnlyList<ResourceView> FindViews() => FindFirstObjectByType<LocationMapper>()?.Resources(Stage.Verification);
    }
}
