using Electoral.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI.Charts
{
    /// <summary>
    /// One mesh per chart (F3 section 3): draws the quads and polylines of a <see cref="ChartMesh"/> inside its rect,
    /// no GameObject per bar. The mesh is rebuilt only when <see cref="SetMesh"/> is called (new data), never per frame.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ChartGraphic : MaskableGraphic
    {
        ChartMesh data;
        const int MaxVertices = 60000;
        const float DashPx = 7f, GapPx = 5f;

        public void SetMesh(ChartMesh mesh) { data = mesh; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (data == null) return;
            var r = GetPixelAdjustedRect();
            Vector2 P(float x, float y) => new Vector2(r.xMin + x * r.width, r.yMin + y * r.height);
            foreach (var q in data.Quads)
            {
                if (vh.currentVertCount > MaxVertices) return;
                AddQuad(vh, P(q.X0, q.Y0), P(q.X0, q.Y1), P(q.X1, q.Y1), P(q.X1, q.Y0), q.Color);
            }
            foreach (var poly in data.Polys)
            {
                var pts = poly.Points;
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    if (vh.currentVertCount > MaxVertices) return;
                    var a = P(pts[i].x, pts[i].y); var b = P(pts[i + 1].x, pts[i + 1].y);
                    if (!poly.Dashed) AddSegment(vh, a, b, poly.WidthPx, poly.Color);
                    else
                    {
                        float len = Vector2.Distance(a, b);
                        if (len < 0.01f) continue;
                        var dir = (b - a) / len;
                        for (float s = 0; s < len; s += DashPx + GapPx) AddSegment(vh, a + dir * s, a + dir * Mathf.Min(len, s + DashPx), poly.WidthPx, poly.Color);
                    }
                }
            }
        }

        static void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Rgba c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
            AddQuad(vh, a - n, a + n, b + n, b - n, c);
        }

        static void AddQuad(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Rgba c)
        {
            int i = vh.currentVertCount;
            var col = new Color32(c.R, c.G, c.B, c.A);
            vh.AddVert(p0, col, Vector2.zero); vh.AddVert(p1, col, Vector2.zero); vh.AddVert(p2, col, Vector2.zero); vh.AddVert(p3, col, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
