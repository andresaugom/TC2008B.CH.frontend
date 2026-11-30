using System.Collections.Generic;
using System.Linq;
using Electoral.Core;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Everything the schema_version 2 views need that the whitebox scene does not have yet: up to six desks, the
    /// coordination podium, the break area, the notice board spot, the count table, the PREP corner and the area
    /// outside for voters who retry. Built at runtime (F1 section 2 asks for it in SceneBuilder; doing it here
    /// leaves Main.unity untouched), and the single place that turns a logical <see cref="Spot"/> into a position.
    /// The numbers follow the whitebox layout of SceneBuilder (floor x -23..25, z -11..11).
    /// </summary>
    public sealed class StationProps : MonoBehaviour
    {
        public static readonly Vector3 BoardCenter = new Vector3(-15f, 4.7f, 9.8f);
        public static readonly Vector3 CoordinationPos = new Vector3(-2f, 0f, -8.2f);
        public static readonly Vector3 BreakPos = new Vector3(-16f, 0f, -8f);
        public static readonly Vector3 CountTablePos = new Vector3(11f, 0f, -8f);
        public static readonly Vector3 PrepPos = new Vector3(15.8f, 0f, -8f);
        public static readonly Vector3 RetryPos = new Vector3(-4f, 0f, 16f); // outside, behind the back wall
        const float PrepStep = 1.95f;
        public const int PrepStations = 5; // digitize, transmit, capture, verify_publish, and the CATD fallback

        LocationMapper mapper;
        bool built;
        Transform root;
        readonly List<ResourceView> deskViews = new List<ResourceView>();
        int desksLaidOut;

        public Transform CountTable { get; private set; }
        public Transform BallotPile { get; private set; }
        public IReadOnlyList<Transform> Bins => bins;
        readonly List<Transform> bins = new List<Transform>();
        public Transform ActaSheet { get; private set; }
        readonly Transform[] prepPads = new Transform[PrepStations];

        public Vector3 Prep(int station) => PrepPos + new Vector3(station * PrepStep, 0f, 0f);
        public Vector3 CountSpot => CountTablePos;
        public bool Built => built;

        public void Build(LocationMapper mapper)
        {
            if (built) return;
            this.mapper = mapper;
            built = true;
            root = new GameObject("V2 props").transform;
            root.SetParent(transform, false);

            // presidency podium
            WorldKit.Prim(PrimitiveType.Cube, "Podium", root, CoordinationPos + new Vector3(0, 0.5f, -0.9f), new Vector3(1.6f, 1f, 0.8f), new Color(0.38f, 0.30f, 0.22f));
            Label("PRESIDENCIA", CoordinationPos + new Vector3(0, 2.3f, -0.9f));

            // break area: rug and two benches
            WorldKit.Prim(PrimitiveType.Cube, "BreakRug", root, BreakPos + new Vector3(0, 0.02f, 0), new Vector3(5.5f, 0.04f, 3.4f), new Color(0.55f, 0.42f, 0.25f));
            WorldKit.Prim(PrimitiveType.Cube, "Bench 1", root, BreakPos + new Vector3(0, 0.3f, -1.4f), new Vector3(4.2f, 0.4f, 0.5f), new Color(0.35f, 0.25f, 0.18f));
            Label("DESCANSO", BreakPos + new Vector3(0, 2.0f, -1.4f));

            // count table with the ballot pile and the party bins (filled by CountView)
            CountTable = WorldKit.Prim(PrimitiveType.Cube, "CountTable", root, CountTablePos + new Vector3(0, 0.45f, 0), new Vector3(5.0f, 0.9f, 1.6f), new Color(0.55f, 0.40f, 0.26f)).transform;
            BallotPile = WorldKit.Prim(PrimitiveType.Cube, "BallotPile", root, CountTablePos + new Vector3(-1.7f, 0.95f, 0), new Vector3(0.8f, 0.05f, 1.0f), new Color(0.97f, 0.97f, 0.92f)).transform;
            for (int i = 0; i < 4; i++)
                bins.Add(WorldKit.Prim(PrimitiveType.Cube, "Bin " + i, root, CountTablePos + new Vector3(-0.3f + i * 0.75f, 0.95f, 0.1f), new Vector3(0.6f, 0.05f, 0.6f), new Color(0.80f, 0.82f, 0.86f)).transform);
            ActaSheet = WorldKit.Prim(PrimitiveType.Cube, "ActaSheet", root, CountTablePos + new Vector3(1.9f, 0.93f, -0.3f), new Vector3(0.7f, 0.02f, 0.5f), Color.white).transform;
            Label("ESCRUTINIO", CountTablePos + new Vector3(0, 2.3f, -0.9f));
            WorldKit.Prim(PrimitiveType.Cube, "CountMat", root, CountTablePos + new Vector3(0, 0.015f, 0), new Vector3(6.5f, 0.03f, 4.2f), new Color(0.24f, 0.26f, 0.30f));

            // PREP corner: one pad per stage
            string[] names = { "DIGITALIZAR", "TRANSMITIR", "CAPTURAR", "PUBLICAR", "CATD" };
            for (int i = 0; i < PrepStations; i++)
            {
                var p = Prep(i);
                prepPads[i] = WorldKit.Prim(PrimitiveType.Cylinder, "PrepPad " + i, root, p + new Vector3(0, 0.03f, 0), new Vector3(1.6f, 0.03f, 1.6f), new Color(0.30f, 0.34f, 0.42f)).transform;
                Label(names[i], p + new Vector3(0, 1.6f, 0), 3.2f);
            }

            // outside waiting area for voters who left to retry
            WorldKit.Prim(PrimitiveType.Cube, "RetryRug", root, RetryPos + new Vector3(0, 0.02f, 0), new Vector3(9f, 0.04f, 4.5f), new Color(0.32f, 0.38f, 0.34f));
            Label("AFUERA (reintento)", RetryPos + new Vector3(0, 2.0f, 0), 6f);
        }

        void Label(string text, Vector3 pos, float size = 5f)
        {
            var t = WorldKit.Text(root, "Sign " + text, text, size, Color.white, pos, width: 8, height: 1.2f);
            t.gameObject.AddComponent<Billboard>();
        }

        public Transform PrepPad(int station) => prepPads[Mathf.Clamp(station, 0, PrepStations - 1)];

        // ------------------------------------------------------------------ desks

        /// <summary>
        /// Makes sure there is a verifier table for each desk the API reports (the whitebox scene has three). Extra
        /// tables are clones of the first; with more than three desks they are re-spaced along the verification line.
        /// </summary>
        public void EnsureDesks(int count)
        {
            if (mapper == null || count <= 0) return;
            var views = mapper.Resources(Stage.Verification).ToList();
            if (views.Count == 0) return;
            while (views.Count < count)
            {
                var clone = Instantiate(views[0].gameObject, views[0].transform.parent);
                clone.name = "Verifier " + views.Count;
                var rv = clone.GetComponent<ResourceView>();
                rv.index = views.Count;
                views.Add(rv);
            }
            if (count > 3 && desksLaidOut != count)
            {
                for (int i = 0; i < count; i++)
                {
                    var p = views[i].transform.position;
                    views[i].transform.position = new Vector3(p.x, p.y, DeskZ(i, count));
                }
            }
            desksLaidOut = count;
            deskViews.Clear();
            deskViews.AddRange(views);
            mapper.Gather();
        }

        static float DeskZ(int i, int count) => count <= 3 ? (i - 1) * 4f : -7.5f + i * (15f / (count - 1));

        public int DeskCount => deskViews.Count;

        public Vector3 DeskTablePos(int desk)
        {
            var list = mapper != null ? mapper.Resources(Stage.Verification) : null;
            return list != null && desk >= 0 && desk < list.Count ? list[desk].transform.position : CoordinationPos;
        }

        /// <summary>Where the official of a desk stands: behind the table (+X side, where the staff capsule is).</summary>
        public Vector3 DeskOperatorPos(int desk) => DeskTablePos(desk) + new Vector3(1.9f, 0f, 0f);

        /// <summary>Lane slot k of desk i (per-desk mode): a line leaving the desk toward the entrance side (-X).</summary>
        public Vector3 DeskLaneSlot(int desk, int k)
        {
            var t = DeskTablePos(desk);
            const int perRow = 13;
            int row = k / perRow, col = k % perRow;
            return new Vector3(t.x - 2.6f - col * 0.8f, 0f, t.z + (row % 2 == 0 ? 1 : -1) * ((row + 1) / 2) * 0.7f);
        }

        /// <summary>Voters whose lane is not known yet wait here, by the entrance (see LaneBook).</summary>
        public Vector3 HoldingSlot(int k)
        {
            int col = k / 12, row = k % 12;
            return new Vector3(-21.5f - col * 0.8f, 0f, 5.5f - row * 0.8f);
        }

        public Vector3 RetrySlot(int k) => RetryPos + new Vector3((k % 10 - 4.5f) * 0.85f, 0f, (k / 10 % 4 - 1.5f) * 0.9f);

        // ------------------------------------------------------------------ logical spots

        public Vector3 Map(Spot s)
        {
            switch (s.Zone)
            {
                case Spot.Desk: return DeskOperatorPos(s.Index);
                case Spot.Booth:
                    {
                        var list = mapper.Resources(Stage.Booth);
                        return s.Index >= 0 && s.Index < list.Count ? list[s.Index].transform.position + new Vector3(-2.2f, 0f, 1.0f) : CoordinationPos;
                    }
                case Spot.Coordination: return CoordinationPos;
                case Spot.Break: return BreakPos + new Vector3((s.Index % 4 - 1.5f) * 1.2f, 0f, (s.Index / 4) * 1.1f);
                case Spot.CountTable: return CountTablePos + new Vector3(-1.6f + 1.1f * (s.Index % 5), 0f, -1.5f);
                case Spot.Prep: return Prep(0) + new Vector3(0f, 0f, -1.6f);
                case Spot.Entrance: return mapper.Entrance;
                case Spot.Exit: return mapper.Exit;
                case Spot.Away: return mapper.Entrance + new Vector3(-6f, 0f, 0f);
                case Spot.Board: return new Vector3(BoardCenter.x, 0f, BoardCenter.z - 1.5f);
                default: return CoordinationPos;
            }
        }
    }
}
