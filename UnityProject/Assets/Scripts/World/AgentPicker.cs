using System;
using Electoral.Core;
using Electoral.State;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Electoral.World
{
    /// <summary>
    /// Click a voter or an official to inspect it (F1 section 8). Picking is by screen distance to the agent (no
    /// colliders). A ring follows the selected agent; <see cref="Target"/> is what the camera follows.
    /// </summary>
    public sealed class AgentPicker : MonoBehaviour
    {
        const float PickRadiusPx = 42f;

        SimController sim;
        VoterPool pool;
        OfficialLayer officials;
        Transform ring;

        public string Kind { get; private set; }
        public int Id { get; private set; }
        public bool Has => Kind != null;
        public event Action Changed;

        public void Init(SimController sim, VoterPool pool, OfficialLayer officials)
        {
            this.sim = sim; this.pool = pool; this.officials = officials;
            var r = WorldKit.Prim(PrimitiveType.Cylinder, "SelectionRing", transform, Vector3.zero, new Vector3(1.9f, 0.015f, 1.9f), new Color(1f, 0.9f, 0.2f));
            ring = r.transform; ring.gameObject.SetActive(false);
            sim.RunStarted += Clear;
        }

        void OnDestroy() { if (sim != null) sim.RunStarted -= Clear; }

        public Transform Target
        {
            get
            {
                if (Kind == "voter") return pool != null && pool.TryGet(Id, out var v) && v != null ? v.transform : null;
                if (Kind == "official") return officials != null && officials.Views.TryGetValue(Id, out var o) && o != null && o.Visible ? o.transform : null;
                return null;
            }
        }

        public void Select(string kind, int id)
        {
            if (Kind == kind && Id == id) return;
            Kind = kind; Id = id;
            var fx = V2Bootstrap.Instance != null ? V2Bootstrap.Instance.VoterEffects : null;
            if (fx != null) fx.SelectedVoter = kind == "voter" ? id : 0;
            Changed?.Invoke();
        }

        public void Clear()
        {
            if (Kind == null) return;
            Kind = null; Id = 0;
            var fx = V2Bootstrap.Instance != null ? V2Bootstrap.Instance.VoterEffects : null;
            if (fx != null) fx.SelectedVoter = 0;
            Changed?.Invoke();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Clear();
            if (Input.GetMouseButtonDown(0) && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())) TryPick(Input.mousePosition);
        }

        void LateUpdate()
        {
            var t = Target;
            ring.gameObject.SetActive(t != null && FxSettings.StateRings);
            if (t != null) ring.position = new Vector3(t.position.x, 0.04f, t.position.z);
        }

        void TryPick(Vector2 mouse)
        {
            var cam = Camera.main;
            if (cam == null) return;
            float best = PickRadiusPx * PickRadiusPx; string kind = null; int id = 0;
            void Consider(string k, int i, Vector3 world)
            {
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f) return;
                float d = ((Vector2)sp - mouse).sqrMagnitude;
                if (d < best) { best = d; kind = k; id = i; }
            }
            foreach (var kv in pool.Active) if (kv.Value != null && kv.Value.gameObject.activeInHierarchy) Consider("voter", kv.Key, kv.Value.transform.position + Vector3.up);
            foreach (var kv in officials.Views) if (kv.Value != null && kv.Value.Visible) Consider("official", kv.Key, kv.Value.transform.position + Vector3.up * 1.3f);
            if (kind != null) Select(kind, id);
            else Clear();
        }
    }
}
