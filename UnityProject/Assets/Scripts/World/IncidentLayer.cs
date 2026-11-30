using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Incident markers in the scene (F1 section 7): a cone over a booth that is out of service, the padlock on the
    /// sealed urn during an earthquake, and the surge arrow at the entrance with its "+12 electores" toast. The
    /// banner with the countdown and the red vignette are HUD elements (UI/IncidentBanner).
    /// </summary>
    public sealed class IncidentLayer : MonoBehaviour
    {
        SimController sim;
        StationProps props;
        LocationMapper mapper;
        FloatingText floating;
        readonly Dictionary<int, GameObject> cones = new Dictionary<int, GameObject>();
        GameObject lockIcon, surgeArrow;
        double fxClock, surgeUntil;

        public void Init(SimController sim, StationProps props, LocationMapper mapper, FloatingText floating)
        {
            this.sim = sim; this.props = props; this.mapper = mapper; this.floating = floating;
            lockIcon = new GameObject("UrnLock"); lockIcon.transform.SetParent(transform, false);
            WorldKit.Prim(PrimitiveType.Cube, "Body", lockIcon.transform, new Vector3(0, 0, 0), new Vector3(0.9f, 0.7f, 0.4f), new Color(0.9f, 0.7f, 0.1f));
            var t = WorldKit.Text(lockIcon.transform, "Text", "SELLADA", 4f, Color.white, new Vector3(0, 0.9f, 0), width: 4, height: 1);
            t.gameObject.AddComponent<Billboard>();
            lockIcon.SetActive(false);
            surgeArrow = new GameObject("SurgeArrow"); surgeArrow.transform.SetParent(transform, false);
            for (int i = 0; i < 3; i++)
            {
                var c = WorldKit.Prim(PrimitiveType.Cube, "Chevron " + i, surgeArrow.transform, new Vector3(i * 1.1f, 0.2f, 0), new Vector3(0.25f, 0.2f, 1.6f), WorldKit.Of(Tone.Green));
                c.transform.localRotation = Quaternion.Euler(0, 45, 0);
            }
            surgeArrow.SetActive(false);
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Sync;
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Sync;
        }

        void OnEvent(SimEvent e)
        {
            switch (e.type)
            {
                case EventKind.Surge:
                    {
                        var at = props.Map(new Spot(Spot.Entrance, 0));
                        surgeArrow.transform.position = at + new Vector3(0.5f, 0, -2f);
                        surgeArrow.SetActive(true); surgeUntil = fxClock + 4;
                        floating.Show(VoterFxLogic.SurgeToast(e), WorldKit.Of(Tone.Green), at + Vector3.up * 3.2f, null, 3.5f, true, 7f);
                        break;
                    }
                case EventKind.Incident: case EventKind.IncidentResolved: case EventKind.BoothState: case EventKind.UrnSealed:
                case EventKind.UrnOpened: case EventKind.Earthquake: case EventKind.StationReopened:
                    Sync();
                    break;
            }
        }

        void Sync()
        {
            if (sim == null || !sim.HasRun) return;
            var m = sim.Display;
            var booths = mapper.Resources(Stage.Booth);
            for (int i = 0; i < booths.Count; i++)
            {
                bool out_ = m.BoothsOut.Contains(i);
                if (!cones.TryGetValue(i, out var cone))
                {
                    cone = new GameObject("Cone " + i); cone.transform.SetParent(transform, false);
                    WorldKit.Prim(PrimitiveType.Cylinder, "Base", cone.transform, new Vector3(0, 0.05f, 0), new Vector3(0.9f, 0.05f, 0.9f), WorldKit.Of(Tone.Orange));
                    WorldKit.Prim(PrimitiveType.Cylinder, "Body", cone.transform, new Vector3(0, 0.4f, 0), new Vector3(0.45f, 0.35f, 0.45f), WorldKit.Of(Tone.Orange));
                    WorldKit.Prim(PrimitiveType.Cylinder, "Tip", cone.transform, new Vector3(0, 0.85f, 0), new Vector3(0.2f, 0.12f, 0.2f), WorldKit.Of(Tone.Orange));
                    cones[i] = cone;
                }
                cone.SetActive(out_);
                if (out_) cone.transform.position = booths[i].transform.position + new Vector3(-1.6f, 0f, 0f);
            }
            var urn = mapper.Resources(Stage.Urn);
            lockIcon.SetActive(m.UrnSealed && urn.Count > 0);
            if (m.UrnSealed && urn.Count > 0) lockIcon.transform.position = urn[0].transform.position + new Vector3(0.6f, 2.0f, 0f);
        }

        void Update()
        {
            fxClock += Time.unscaledDeltaTime * FxSettings.Scale(sim.Speed);
            if (surgeArrow.activeSelf)
            {
                if (fxClock > surgeUntil) surgeArrow.SetActive(false);
                else surgeArrow.transform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin((float)fxClock * 8f));
            }
        }
    }
}
