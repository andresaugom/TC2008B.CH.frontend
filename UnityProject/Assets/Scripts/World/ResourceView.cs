using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// A verifier table, a booth or the urn. Children found by name: "VoterPoint" (where the served voter
    /// stands), "Indicator" (renderer that shows idle/busy) and optionally "Staff" (verifier agent).
    /// </summary>
    public sealed class ResourceView : MonoBehaviour
    {
        [Tooltip("0 verifier, 1 booth, 2 urn")] public int stage;
        public int index;

        Transform voterPoint;
        Renderer indicator;
        Renderer staff;
        MaterialPropertyBlock block;
        bool busy;
        bool inited;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public Vector3 VoterPosition
        {
            get { Init(); return (voterPoint != null ? voterPoint : transform).position; }
        }

        void Awake() { Init(); }

        void Init()
        {
            if (inited) return;
            inited = true;
            voterPoint = transform.Find("VoterPoint");
            indicator = transform.Find("Indicator")?.GetComponent<Renderer>();
            staff = transform.Find("Staff")?.GetComponent<Renderer>();
            deskBody = transform.Find("Desk")?.GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
            SetBusy(false, force: true);
        }

        /// <summary>A closed desk is dimmed (the "Desk" child, if the prefab has one).</summary>
        public void SetClosed(bool closed)
        {
            Init();
            if (deskBody == null || dimmed == closed) return;
            dimmed = closed;
            Paint(deskBody, closed ? new Color(0.22f, 0.22f, 0.24f) : new Color(0.55f, 0.40f, 0.26f));
        }

        Renderer deskBody;
        bool dimmed;

        public void SetBusy(bool value, bool force = false)
        {
            Init();
            if (!force && busy == value) return;
            busy = value;
            Paint(indicator, value ? VisualStyle.ResourceBusy : VisualStyle.ResourceIdle);
            Paint(staff, value ? VisualStyle.ResourceBusy : VisualStyle.ResourceIdle);
        }

        void Paint(Renderer r, Color c)
        {
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColor, c);
            block.SetColor(ColorId, c);
            r.SetPropertyBlock(block);
        }

        void Update()
        {
            if (busy && indicator != null) // no service duration in the API: an indeterminate pulse
            {
                float k = 1f + 0.12f * Mathf.Sin(Time.time * 6f);
                indicator.transform.localScale = new Vector3(k, 1f, k);
            }
        }
    }
}
