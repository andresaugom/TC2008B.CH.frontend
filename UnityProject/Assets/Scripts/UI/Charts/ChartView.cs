using System;
using System.Collections;
using System.IO;
using Electoral.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI.Charts
{
    /// <summary>
    /// A chart frame (F3 section 3): background, plot area with grid and nice ticks, axis titles, an empty-state message,
    /// a hover readout and "copy as PNG". The kit's LineChart, BarChart, HistogramChart, Sparkline and ForestPlot are all
    /// this frame fed with a <see cref="ChartMesh"/> built by the pure code in Core (labelled axes with units, direct labels,
    /// colorblind-safe palette, no decoration).
    /// </summary>
    public sealed class ChartView
    {
        public readonly RectTransform Root, Plot;
        readonly ChartGraphic grid, graphic;
        readonly TextMeshProUGUI[] xt = new TextMeshProUGUI[10], yt = new TextMeshProUGUI[10];
        readonly TextMeshProUGUI xTitle, yTitle, empty, tip;
        readonly RectTransform cursor;
        Axis lastX, lastY;
        bool showAxes;

        public ChartView(Transform parent, string name, float height, bool axes = true, float left = 44f, float bottom = 22f)
        {
            showAxes = axes;
            Root = UiKit.Box(parent, name, new Color(0.04f, 0.05f, 0.07f, 0.55f));
            UiKit.FixedSize(Root, -1, height);
            Plot = UiKit.Rect(Root, "Plot");
            Plot.anchorMin = Vector2.zero; Plot.anchorMax = Vector2.one;
            Plot.offsetMin = axes ? new Vector2(left, bottom + 14) : new Vector2(3, 3);
            Plot.offsetMax = axes ? new Vector2(-8, -24) : new Vector2(-3, -3);
            grid = Layer("Grid"); graphic = Layer("Chart");
            if (axes)
            {
                for (int i = 0; i < xt.Length; i++) { xt[i] = Tick(i, true); yt[i] = Tick(i, false); }
                xTitle = UiKit.Label(Root, "", 15f, TextAlignmentOptions.Center, UiKit.TextDim, "XTitle");
                var xr = xTitle.rectTransform; xr.anchorMin = new Vector2(0, 0); xr.anchorMax = new Vector2(1, 0); xr.pivot = new Vector2(0.5f, 0); xr.anchoredPosition = new Vector2(0, 0); xr.sizeDelta = new Vector2(0, 16);
                yTitle = UiKit.Label(Root, "", 15f, TextAlignmentOptions.TopLeft, UiKit.TextDim, "YTitle");
                var yr = yTitle.rectTransform; yr.anchorMin = new Vector2(0, 1); yr.anchorMax = new Vector2(1, 1); yr.pivot = new Vector2(0, 1); yr.anchoredPosition = new Vector2(4, -1); yr.sizeDelta = new Vector2(-8, 16);
            }
            empty = UiKit.Label(Root, "", 17f, TextAlignmentOptions.Center, UiKit.TextDim, "Empty");
            var er = empty.rectTransform; er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one; er.offsetMin = new Vector2(10, 4); er.offsetMax = new Vector2(-10, -4);
            empty.textWrappingMode = TextWrappingModes.Normal;
            tip = UiKit.Label(Root, "", 15f, TextAlignmentOptions.TopLeft, Color.white, "Tooltip");
            var tr = tip.rectTransform; tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1); tr.pivot = new Vector2(0, 1); tr.anchoredPosition = new Vector2(6, -2); tr.sizeDelta = new Vector2(-12, 40);
            tip.textWrappingMode = TextWrappingModes.Normal;
            var cur = UiKit.Box(Plot, "Cursor", new Color(1, 1, 1, 0.4f));
            cursor = cur; cur.GetComponent<Image>().raycastTarget = false;
            cursor.anchorMin = new Vector2(0, 0); cursor.anchorMax = new Vector2(0, 1); cursor.pivot = new Vector2(0.5f, 0.5f); cursor.sizeDelta = new Vector2(1.5f, 0);
            cursor.gameObject.SetActive(false);
        }

        ChartGraphic Layer(string name)
        {
            var rt = UiKit.Rect(Plot, name);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var g = rt.gameObject.AddComponent<ChartGraphic>();
            g.raycastTarget = false;
            return g;
        }

        TextMeshProUGUI Tick(int i, bool x)
        {
            var t = UiKit.Label(Plot, "", 14f, x ? TextAlignmentOptions.Top : TextAlignmentOptions.MidlineRight, UiKit.TextDim, x ? "XTick" : "YTick");
            var r = t.rectTransform;
            r.pivot = x ? new Vector2(0.5f, 1) : new Vector2(1, 0.5f);
            r.sizeDelta = new Vector2(x ? 70 : 44, 16);
            t.gameObject.SetActive(false);
            return t;
        }

        /// <summary>Draws a chart. <paramref name="x"/> / <paramref name="y"/> give the ticks; formatters turn tick values into text.</summary>
        public void Show(ChartMesh mesh, Axis x, Axis y, Func<double, string> xFmt = null, Func<double, string> yFmt = null, string xTitleText = null, string yTitleText = null)
        {
            empty.text = ""; empty.gameObject.SetActive(false);
            lastX = x; lastY = y;
            var g = new ChartMesh();
            if (x != null) foreach (var t in x.Ticks) { float u = (float)x.ToUnit(t); g.Line(new[] { (u, 0f), (u, 1f) }, Palette.Grid, 1f); }
            if (y != null) foreach (var t in y.Ticks) { float u = (float)y.ToUnit(t); g.Line(new[] { (0f, u), (1f, u) }, Palette.Grid, 1f); }
            g.Line(new[] { (0f, 0f), (1f, 0f) }, Palette.Text.WithAlpha(120), 1.5f);
            grid.SetMesh(g);
            graphic.SetMesh(mesh);
            if (!showAxes) return;
            Place(xt, x, xFmt, true); Place(yt, y, yFmt, false);
            xTitle.text = TmpSafe.Fit(xTitleText ?? ""); yTitle.text = TmpSafe.Fit(yTitleText ?? "");
        }

        void Place(TextMeshProUGUI[] labels, Axis a, Func<double, string> fmt, bool isX)
        {
            for (int i = 0; i < labels.Length; i++)
            {
                bool on = a != null && i < a.Ticks.Count;
                labels[i].gameObject.SetActive(on);
                if (!on) continue;
                float u = (float)a.ToUnit(a.Ticks[i]);
                var r = labels[i].rectTransform;
                r.anchorMin = r.anchorMax = isX ? new Vector2(u, 0) : new Vector2(0, u);
                r.anchoredPosition = isX ? new Vector2(0, -3) : new Vector2(-4, 0);
                string s = fmt != null ? fmt(a.Ticks[i]) : Axis.Format(a.Ticks[i]);
                s = TmpSafe.Fit(s);
                if (labels[i].text != s) labels[i].text = s;
            }
        }

        public void ShowEmpty(string message)
        {
            graphic.SetMesh(null); grid.SetMesh(null);
            if (showAxes) foreach (var t in xt) t.gameObject.SetActive(false);
            if (showAxes) foreach (var t in yt) t.gameObject.SetActive(false);
            empty.text = TmpSafe.Fit(message); empty.gameObject.SetActive(true);
            if (showAxes) { xTitle.text = ""; yTitle.text = ""; }
        }

        /// <summary>Pointer position as a fraction of the plot (0..1), when the pointer is over it.</summary>
        public bool TryHover(out Vector2 unit)
        {
            unit = default;
            if (!Root.gameObject.activeInHierarchy) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Plot, Input.mousePosition, null, out var local)) return false;
            var r = Plot.rect;
            if (!r.Contains(local)) return false;
            unit = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            return true;
        }

        public void SetReadout(string text, float? cursorUnitX)
        {
            tip.text = TmpSafe.Fit(text ?? "");
            cursor.gameObject.SetActive(cursorUnitX.HasValue);
            if (cursorUnitX.HasValue) { cursor.anchorMin = new Vector2(cursorUnitX.Value, 0); cursor.anchorMax = new Vector2(cursorUnitX.Value, 1); cursor.anchoredPosition = Vector2.zero; }
        }

        /// <summary>Data value under a unit x (inverse of the linear axis), for hover readouts.</summary>
        public double XValue(float unit) => lastX == null ? 0 : lastX.Kind == AxisKind.Log
            ? Math.Pow(10, Math.Log10(lastX.Min) + unit * (Math.Log10(lastX.Max) - Math.Log10(lastX.Min))) : lastX.Min + unit * (lastX.Max - lastX.Min);

        /// <summary>"Copy chart as PNG" (F3 section 3): saves this chart's screen rectangle to persistentDataPath/screenshots.</summary>
        public IEnumerator CapturePng(Action<string> done)
        {
            yield return new WaitForEndOfFrame();
            var corners = new Vector3[4];
            Root.GetWorldCorners(corners); // overlay canvas: world corners are pixels
            int x = Mathf.Clamp(Mathf.RoundToInt(corners[0].x), 0, Screen.width - 1), y = Mathf.Clamp(Mathf.RoundToInt(corners[0].y), 0, Screen.height - 1);
            int w = Mathf.Clamp(Mathf.RoundToInt(corners[2].x - corners[0].x), 1, Screen.width - x), h = Mathf.Clamp(Mathf.RoundToInt(corners[2].y - corners[0].y), 1, Screen.height - y);
            var full = ScreenCapture.CaptureScreenshotAsTexture();
            var crop = new Texture2D(w, h, TextureFormat.RGB24, false);
            crop.SetPixels(full.GetPixels(x, y, w, h)); crop.Apply();
            string dir = Path.Combine(Application.persistentDataPath, "screenshots");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"chart_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            File.WriteAllBytes(path, crop.EncodeToPNG());
            UnityEngine.Object.Destroy(full); UnityEngine.Object.Destroy(crop);
            done?.Invoke(path);
        }
    }
}
