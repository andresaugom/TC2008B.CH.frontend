using System.Collections.Generic;
using Electoral.Core;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// One voter in the scene. It only moves toward targets given by StationView; it never decides anything.
    /// Children found by name: Body (renderer), Badge_Senior/Mobility/Pregnant/Infant/Official, ServingRing,
    /// InvalidMarker.
    /// </summary>
    public sealed class VoterView : MonoBehaviour
    {
        public const float BaseSpeed = 2.2f;
        /// <summary>Walking speed multiplier tied to the simulation speed (set by StationView).</summary>
        public static float SpeedFactor = 1f;

        public int VoterId { get; private set; }
        public VoterPool Pool;

        Renderer body;
        Transform[] badges;
        Transform ring, marker;
        MaterialPropertyBlock block;
        readonly List<Vector3> path = new List<Vector3>();
        float hold;
        bool leaving, serving;
        static readonly string[] BadgeNames = { "Badge_Senior", "Badge_Mobility", "Badge_Pregnant", "Badge_Infant", "Badge_Official" };
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Awake()
        {
            body = transform.Find("Body")?.GetComponent<Renderer>();
            ring = transform.Find("ServingRing");
            marker = transform.Find("InvalidMarker");
            badges = new Transform[BadgeNames.Length];
            for (int i = 0; i < badges.Length; i++) badges[i] = transform.Find(BadgeNames[i]);
            block = new MaterialPropertyBlock();
        }

        public void Init(int id, VoterRecord rec, Vector3 position, string state)
        {
            VoterId = id; leaving = false; serving = false; hold = 0;
            path.Clear();
            transform.position = position;
            bool[] flags = { rec.Senior, rec.MobilityLimited, rec.Pregnant, rec.Infant, rec.Official };
            int shown = 0;
            for (int i = 0; i < badges.Length; i++)
            {
                if (badges[i] == null) continue;
                badges[i].gameObject.SetActive(flags[i]);
                if (flags[i]) { var p = badges[i].localPosition; badges[i].localPosition = new Vector3(0.18f * shown - 0.09f, p.y, p.z); shown++; }
            }
            if (ring != null) ring.gameObject.SetActive(false);
            if (marker != null) marker.gameObject.SetActive(false);
            SetState(state);
        }

        public void SetState(string state) => Paint(VisualStyle.ForState(state));

        void Paint(Color c)
        {
            if (body == null) return;
            body.GetPropertyBlock(block);
            block.SetColor(BaseColor, c);
            block.SetColor(ColorId, c);
            body.SetPropertyBlock(block);
        }

        public void SetServing(bool value)
        {
            serving = value;
            if (ring != null) ring.gameObject.SetActive(value);
        }

        public void SetTarget(Vector3 target)
        {
            if (leaving) return;
            if (path.Count == 1 && (path[0] - target).sqrMagnitude < 1e-4f) return;
            path.Clear();
            path.Add(target);
        }

        public void Teleport(Vector3 position) { transform.position = position; path.Clear(); }

        /// <summary>Leave the station: optionally pause with a marker first, then walk to the exit and despawn.</summary>
        public void Leave(Vector3 exit, string finalState, float markerSeconds)
        {
            leaving = true;
            SetServing(false);
            SetState(finalState);
            path.Clear();
            path.Add(exit);
            hold = markerSeconds;
            if (marker != null) marker.gameObject.SetActive(markerSeconds > 0f);
        }

        void Update()
        {
            if (ring != null && serving) ring.Rotate(0f, 180f * Time.deltaTime, 0f, Space.Self);
            if (hold > 0f)
            {
                hold -= Time.deltaTime * Mathf.Min(SpeedFactor, 3f);
                if (hold <= 0f && marker != null) marker.gameObject.SetActive(false);
                return;
            }
            if (path.Count == 0) return;
            var pos = transform.position;
            var next = path[0];
            var flat = new Vector3(next.x - pos.x, 0f, next.z - pos.z);
            float step = BaseSpeed * SpeedFactor * Time.deltaTime;
            if (flat.magnitude <= step)
            {
                transform.position = new Vector3(next.x, pos.y, next.z);
                path.RemoveAt(0);
                if (path.Count == 0 && leaving && Pool != null) Pool.Release(this);
                return;
            }
            var dir = flat.normalized;
            transform.position = pos + dir * step;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
        }
    }
}
