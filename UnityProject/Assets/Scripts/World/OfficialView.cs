using Electoral.Core;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// One polling-station official: a taller capsule with a colored cap, a floating tag (role abbreviation and a
    /// state glyph), a state ring under the feet and a thin fatigue bar. It only walks to the spot it is given.
    /// </summary>
    public sealed class OfficialView : MonoBehaviour
    {
        public int OfficialId { get; private set; }
        public string Role { get; private set; }
        public string State { get; private set; }

        Renderer bodyR, capR, ringR;
        TextMeshPro nameTag;
        Transform fatigueFill, fatigueBack, tagRoot;
        Transform ringT;
        MaterialPropertyBlock block;
        Vector3 target;
        float flash, tintLeft;
        Color tintColor;
        static readonly Color Vest = new Color(0.20f, 0.30f, 0.62f);
        static readonly Color Cap = new Color(0.95f, 0.78f, 0.12f);

        public Vector3 Head => transform.position + Vector3.up * 2.4f;
        public bool Visible => gameObject.activeSelf;

        public static OfficialView Create(Transform parent, OfficialRecord rec)
        {
            var go = new GameObject("Official " + rec.Id);
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<OfficialView>();
            v.Build();
            return v;
        }

        void Build()
        {
            block = new MaterialPropertyBlock();
            bodyR = WorldKit.Prim(PrimitiveType.Capsule, "Body", transform, new Vector3(0, 1.1f, 0), new Vector3(0.62f, 1.1f, 0.62f), Vest).GetComponent<Renderer>();
            capR = WorldKit.Prim(PrimitiveType.Sphere, "Cap", transform, new Vector3(0, 2.15f, 0), new Vector3(0.52f, 0.22f, 0.52f), Cap).GetComponent<Renderer>();
            var ring = WorldKit.Prim(PrimitiveType.Cylinder, "StateRing", transform, new Vector3(0, 0.03f, 0), new Vector3(1.5f, 0.012f, 1.5f), Color.gray);
            ringT = ring.transform; ringR = ring.GetComponent<Renderer>();
            tagRoot = new GameObject("Tag").transform;
            tagRoot.SetParent(transform, false);
            tagRoot.localPosition = new Vector3(0, 3.0f, 0);
            tagRoot.gameObject.AddComponent<Billboard>();
            nameTag = WorldKit.Text(tagRoot, "Text", "?", 5.5f, Color.white, Vector3.zero, width: 5, height: 1);
            nameTag.fontStyle = FontStyles.Bold;
            nameTag.outlineWidth = 0.25f; nameTag.outlineColor = new Color32(0, 0, 0, 255);
            fatigueBack = WorldKit.Prim(PrimitiveType.Cube, "FatigueBack", tagRoot, new Vector3(0, -0.42f, 0), new Vector3(1.0f, 0.1f, 0.02f), new Color(0.1f, 0.1f, 0.1f)).transform;
            fatigueFill = WorldKit.Prim(PrimitiveType.Cube, "FatigueFill", tagRoot, new Vector3(-0.5f, -0.42f, -0.01f), new Vector3(0.001f, 0.08f, 0.02f), new Color(0.95f, 0.55f, 0.15f)).transform;
        }

        /// <summary>Starts at <paramref name="start"/>, optionally looking like the recruited voter for a moment.</summary>
        public void Place(Vector3 start, Color? voterTint = null)
        {
            transform.position = start; target = start;
            if (voterTint.HasValue) { tintColor = voterTint.Value; tintLeft = 1.2f; }
        }

        public void Apply(OfficialRecord rec, Vector3 spot, bool promoted)
        {
            bool roleChanged = Role != null && rec.Role != Role;
            OfficialId = rec.Id; Role = rec.Role; State = rec.State;
            WorldKit.SetText(nameTag, OfficialLook.Tag(rec) + " " + OfficialLook.RingGlyph(rec.State));
            var tone = WorldKit.Of(OfficialLook.Ring(rec.State));
            WorldKit.Paint(ringR, tone, block);
            ringT.gameObject.SetActive(FxSettings.StateRings);
            nameTag.color = Color.Lerp(Color.white, tone, 0.35f);
            target = spot;
            if (promoted || roleChanged) flash = 1f;
            SetFatigue(rec.Fatigue);
            gameObject.SetActive(OfficialLook.OnSite(rec.State));
        }

        void SetFatigue(double f)
        {
            bool known = f >= 0;
            fatigueBack.gameObject.SetActive(known); fatigueFill.gameObject.SetActive(known);
            if (!known) return;
            float w = Mathf.Clamp01((float)f);
            fatigueFill.localScale = new Vector3(Mathf.Max(0.001f, w * 1.0f), 0.08f, 0.02f);
            fatigueFill.localPosition = new Vector3(-0.5f + w * 0.5f, -0.42f, -0.01f);
        }

        public void Teleport(Vector3 p) { transform.position = p; target = p; }

        void Update()
        {
            var pos = transform.position;
            var flat = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
            float step = 2.6f * VoterView.SpeedFactor * Time.deltaTime;
            if (flat.magnitude <= step) transform.position = new Vector3(target.x, pos.y, target.z);
            else
            {
                var dir = flat.normalized;
                transform.position = pos + dir * step;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
            }
            if (tintLeft > 0f)
            {
                tintLeft -= Time.deltaTime;
                WorldKit.Paint(bodyR, tintColor, block);
                if (tintLeft <= 0f) WorldKit.Paint(bodyR, Vest, block);
            }
            if (flash > 0f)
            {
                flash -= Time.deltaTime * 1.5f;
                float k = 1f + 0.35f * Mathf.Sin(Mathf.Clamp01(flash) * Mathf.PI);
                tagRoot.localScale = Vector3.one * k;
                WorldKit.Paint(capR, flash > 0.5f ? Color.white : Cap, block);
            }
        }
    }
}
