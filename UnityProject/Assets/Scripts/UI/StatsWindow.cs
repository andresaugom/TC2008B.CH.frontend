using System;
using System.Collections.Generic;
using System.Linq;
using Electoral.Core;
using Electoral.State;
using Electoral.UI.Charts;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>Drag a panel by its header (the floating statistics window).</summary>
    public sealed class DragHandle : MonoBehaviour, IDragHandler
    {
        public RectTransform Target;
        public Canvas Canvas;
        public void OnDrag(PointerEventData e)
        {
            if (Target == null) return;
            float k = Canvas != null ? Canvas.scaleFactor : 1f;
            Target.anchoredPosition += e.delta / k;
        }
    }

    /// <summary>
    /// The statistics window (F3): tabs for live indicators, the distributions (histogram, kernel density and theoretical
    /// density of every model component), time series, events and agents, results and validation, and the figure gallery.
    /// Docked at 40% of the right side (the 3D viewport shrinks) or floating. The numbers come from the API through
    /// <see cref="StatsClient"/>; the geometry from the pure code in Core.
    /// </summary>
    public sealed partial class StatsWindow
    {
        public static readonly string[] TabNames = { "Indicadores", "Distribuciones", "Series", "Eventos y agentes", "Resultados", "Galería" };
        static int rememberedTab;

        readonly SimController sim;
        readonly StatsClient stats;
        readonly RectTransform root;
        readonly Canvas canvas;
        RectTransform box;
        Button[] tabButtons;
        RectTransform[] tabRoots;
        TextMeshProUGUI toast;
        bool open, floating;
        float nextRefresh;
        int lastVersion = -1;
        int tab;
        Camera cam, backdrop;

        public bool Open => open;

        public StatsWindow(RectTransform root, SimController sim, StatsClient stats)
        {
            this.root = root; this.sim = sim; this.stats = stats;
            canvas = root.GetComponent<Canvas>();
            tab = rememberedTab;
            box = UiKit.Box(root, "StatsWindow", new Color(0.07f, 0.08f, 0.10f, 0.97f));
            Dock();
            var head = UiKit.Rect(box, "Head");
            UiKit.Anchor(head, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -4), new Vector2(-12, 40));
            UiKit.Horizontal(head, 8, 0);
            var drag = head.gameObject.AddComponent<DragHandle>(); drag.Target = box; drag.Canvas = canvas;
            head.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.001f); // so the header can be grabbed
            var title = UiKit.Label(head, "<b>ESTADÍSTICAS</b>", 22f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim, "Title");
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            toast = UiKit.Label(head, "", 15f, TextAlignmentOptions.MidlineRight, UiKit.TextDim, "Toast");
            UiKit.FixedSize(toast, 250, 34);
            UiKit.Button(head, "Flotar", ToggleFloating, 84, 34, 16);
            UiKit.Button(head, "X", Toggle, 44, 34, 16);

            var tabs = UiKit.Rect(box, "Tabs");
            UiKit.Anchor(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -48), new Vector2(-12, 36));
            UiKit.Horizontal(tabs, 4, 0);
            tabButtons = new Button[TabNames.Length];
            for (int i = 0; i < TabNames.Length; i++) { int idx = i; tabButtons[i] = UiKit.Button(tabs, TabNames[i], () => SelectTab(idx), 118, 34, 15); }

            var (scroll, content) = UiKit.Scroll(box, "Scroll", new Color(0, 0, 0, 0.25f));
            var sr = (RectTransform)scroll.transform;
            sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = new Vector2(6, 6); sr.offsetMax = new Vector2(-6, -90);
            UiKit.Vertical(content, 8, 6);
            tabRoots = new RectTransform[TabNames.Length];
            for (int i = 0; i < tabRoots.Length; i++)
            {
                tabRoots[i] = UiKit.Rect(content, "Tab " + TabNames[i]);
                UiKit.Vertical(tabRoots[i], 8, 2, fitHeight: true);
            }
            BuildIndicators(tabRoots[0]);
            BuildDistributions(tabRoots[1]);
            BuildSeries(tabRoots[2]);
            BuildEvents(tabRoots[3]);
            BuildResults(tabRoots[4]);
            BuildGallery(tabRoots[5]);
            box.gameObject.SetActive(false);
            SelectTab(tab);
        }

        void Dock()
        {
            floating = false;
            box.anchorMin = new Vector2(1, 0); box.anchorMax = new Vector2(1, 1); box.pivot = new Vector2(1, 0.5f);
            box.anchoredPosition = Vector2.zero;
            float w = Mathf.Round(Mathf.Max(600f, root.rect.width * 0.4f)); // 40% of the canvas (1920 reference: 768)
            box.sizeDelta = new Vector2(w, -128);
            box.anchoredPosition = new Vector2(0, 0);
        }

        void ToggleFloating()
        {
            floating = !floating;
            if (floating)
            {
                box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f); box.pivot = new Vector2(0.5f, 0.5f);
                box.anchoredPosition = new Vector2(-180, 0); box.sizeDelta = new Vector2(760, 760);
            }
            else Dock();
            ApplyViewport();
        }

        public void Toggle()
        {
            open = !open;
            if (open && !floating) Dock(); // the canvas has its real size by now
            box.gameObject.SetActive(open);
            stats.Wanted = open;
            if (open) { lastVersion = -1; nextRefresh = 0; UpdateNeeds(); }
            ApplyViewport();
        }

        /// <summary>The 3D scene resizes with the docked window (F3 section 3, Docking).</summary>
        void ApplyViewport()
        {
            if (cam == null) cam = Camera.main;
            if (cam != null && backdrop == null)
            {
                // a smaller viewport leaves the rest of the screen uncleared: a second camera paints it
                var go = new GameObject("StatsBackdropCamera");
                backdrop = go.AddComponent<Camera>();
                backdrop.clearFlags = CameraClearFlags.SolidColor; backdrop.backgroundColor = new Color(0.07f, 0.08f, 0.10f);
                backdrop.cullingMask = 0; backdrop.depth = cam.depth - 5; backdrop.useOcclusionCulling = false;
                go.SetActive(false);
            }
            if (backdrop != null) backdrop.gameObject.SetActive(open && !floating);
            if (cam != null) cam.rect = open && !floating ? new Rect(0f, 0f, 0.6f, 1f) : new Rect(0f, 0f, 1f, 1f);
        }

        public void SelectTab(int i)
        {
            tab = i; rememberedTab = i;
            for (int k = 0; k < tabRoots.Length; k++) { tabRoots[k].gameObject.SetActive(k == i); UiKit.Highlight(tabButtons[k], k == i); }
            lastVersion = -1; nextRefresh = 0;
            UpdateNeeds();
        }

        /// <summary>Only the series of the open tab are refreshed every 2 s (the others keep their last data).</summary>
        void UpdateNeeds()
        {
            stats.SeriesNeeded.Clear();
            if (tab == 0) { stats.SeriesNeeded.Add("queue_verification"); stats.SeriesNeeded.Add("queue_booth"); stats.SeriesNeeded.Add("queue_urn"); }
            else if (tab == 1) stats.SeriesNeeded.Add("arrivals");
        }

        void Say(string text) { toast.text = TmpSafe.Fit(text); }

        public void Refresh()
        {
            if (!open) return;
            HandleHover();
            if (Time.unscaledTime < nextRefresh && stats.Version == lastVersion) return;
            if (Time.unscaledTime < nextRefresh) { if (tab != 4 && tab != 3) return; }
            nextRefresh = Time.unscaledTime + 0.5f; lastVersion = stats.Version;
            switch (tab)
            {
                case 0: RefreshIndicators(); break;
                case 1: RefreshDistributions(); break;
                case 2: RefreshSeries(); break;
                case 3: RefreshEvents(); break;
                case 4: RefreshResults(); break;
                case 5: RefreshGallery(); break;
            }
        }

        // ------------------------------------------------------------------ small widgets

        static string Hex(Rgba c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        static Color ToColor(Rgba c) => new Color32(c.R, c.G, c.B, c.A);

        static TextMeshProUGUI Text(Transform parent, string text, float size = 17f, Color? color = null, float height = -1f)
        {
            var t = UiKit.Label(parent, text, size, TextAlignmentOptions.TopLeft, color ?? UiKit.Text, "Text");
            t.textWrappingMode = TextWrappingModes.Normal;
            if (height > 0) UiKit.FixedSize(t, -1, height);
            return t;
        }

        static TextMeshProUGUI Heading(Transform parent, string text)
        {
            var t = UiKit.Label(parent, "<b>" + text + "</b>", 20f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim, "Heading");
            UiKit.FixedSize(t, -1, 28);
            return t;
        }

        static void SetText(TextMeshProUGUI t, string s) { s = TmpSafe.Fit(s); if (t.text != s) t.text = s; }

        /// <summary>A chart with a legend line (colored names) above it.</summary>
        sealed class LegendChart
        {
            public ChartView View; public TextMeshProUGUI Legend;
        }

        LegendChart NewChart(Transform parent, string name, float height, string title)
        {
            Heading(parent, title);
            var lc = new LegendChart { Legend = Text(parent, "", 16f, UiKit.TextDim, 22f) };
            lc.View = new ChartView(parent, name, height);
            return lc;
        }

        Button CopyButton(Transform parent, ChartView v)
        {
            return UiKit.Button(parent, "Copiar PNG", () => sim.StartCoroutine(v.CapturePng(p => Say("guardado: " + p))), 120, 30, 15);
        }

        // ------------------------------------------------------------------ tab 1: live indicators (F3 2.1)

        readonly List<(TextMeshProUGUI label, TextMeshProUGUI value, TextMeshProUGUI hint)> cards = new List<(TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();
        RectTransform cardGrid;
        BarsView utilBars;
        readonly ChartView[] spark = new ChartView[3];
        readonly TextMeshProUGUI[] sparkLabel = new TextMeshProUGUI[3];
        ChartView forest; TextMeshProUGUI forestText, littleText, indNote;

        void BuildIndicators(RectTransform tabRoot)
        {
            cardGrid = UiKit.Rect(tabRoot, "Cards");
            var grid = cardGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(352, 64); grid.spacing = new Vector2(6, 6); grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            cardGrid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            for (int i = 0; i < 12; i++)
            {
                var c = UiKit.Box(cardGrid, "Card", UiKit.PanelLight);
                var l = UiKit.Label(c, "", 15f, TextAlignmentOptions.TopLeft, UiKit.TextDim, "Label");
                var v = UiKit.Label(c, "", 24f, TextAlignmentOptions.Left, Color.white, "Value");
                var h = UiKit.Label(c, "", 13f, TextAlignmentOptions.BottomLeft, UiKit.TextDim, "Hint");
                foreach (var t in new[] { l, v, h }) { var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(8, 2); r.offsetMax = new Vector2(-6, -2); }
                v.rectTransform.offsetMin = new Vector2(8, 14);
                cards.Add((l, v, h));
            }
            Heading(tabRoot, "Utilización por recurso");
            utilBars = new BarsView(tabRoot, "Utilization", 3);
            Heading(tabRoot, "Largo de las filas (personas)");
            string[] names = { "Verificación", "Mampara", "Urna" };
            for (int i = 0; i < 3; i++)
            {
                sparkLabel[i] = Text(tabRoot, names[i], 15f, UiKit.TextDim, 20f);
                spark[i] = new ChartView(tabRoot, "Spark " + names[i], 46, axes: false);
            }
            Heading(tabRoot, "Proporción de votos (p-hat) con IC 95%");
            forest = new ChartView(tabRoot, "Forest", 74, axes: true, left: 20, bottom: 18);
            forestText = Text(tabRoot, "", 17f, UiKit.Text, 24f);
            Heading(tabRoot, "Ley de Little");
            littleText = Text(tabRoot, "", 16f, UiKit.Text, 70f);
            indNote = Text(tabRoot, "Los parámetros del modelo son provisionales: estos números describen la simulación, no una casilla real.", 14f, UiKit.TextDim, 40f);
        }

        void RefreshIndicators()
        {
            var m = sim.Display;
            var tiles = StatsLogic.Tiles(sim.Metrics, m);
            for (int i = 0; i < cards.Count; i++)
            {
                bool on = i < tiles.Count;
                cards[i].label.transform.parent.gameObject.SetActive(on);
                if (!on) continue;
                SetText(cards[i].label, tiles[i].Label); SetText(cards[i].value, tiles[i].Value); SetText(cards[i].hint, tiles[i].Hint ?? "");
            }
            utilBars.Show(StatsLogic.UtilizationBars(sim.Metrics), v => $"{v * 100:0}%", 1.0);
            string[] stats_ = { "queue_verification", "queue_booth", "queue_urn" };
            for (int i = 0; i < 3; i++)
            {
                stats.Series.TryGetValue(stats_[i], out var s);
                var plot = SeriesPlot.Build(new List<(string, SeriesDto)> { ("", s) }, sim.Display.IncidentHistory, sim.DisplayTime);
                if (plot.Empty != null) { spark[i].ShowEmpty("sin datos"); SetText(sparkLabel[i], ((string[])new[] { "Verificación", "Mampara", "Urna" })[i]); continue; }
                spark[i].Show(plot.Mesh, null, null);
                SetText(sparkLabel[i], $"{new[] { "Verificación", "Mampara", "Urna" }[i]}: {Axis.Format(s.values.Last())} ahora · máximo {Axis.Format(s.values.Max())}");
            }
            var (p, lo, hi) = StatsLogic.PHat(sim.Metrics);
            var fp = ForestPlot.Build(p, lo, hi);
            forest.Show(fp.Mesh, fp.Axis, null);
            SetText(forestText, p.HasValue ? $"{fp.Text}   (se ve ancho cuando hay pocos votos)" : "p-hat: " + StatsLogic.PHatNote(sim.Metrics) + " (el escrutinio es secreto hasta el cierre)");
            var little = StatsLogic.Little(sim.Metrics);
            SetText(littleText, little.Count == 0 ? "—" : string.Join("\n", little.Select(l => $"<color={(l.ok ? "#5BE37D" : "#FF5C5C")}>{(l.ok ? "OK" : "REVISAR")}</color>  {l.text}")));
        }

        // ------------------------------------------------------------------ tab 3: time series (F3 2.3)

        sealed class SeriesChart { public LegendChart Chart; public string[] Stats; public string[] Labels; public double Scale = 1; public double? Pinned; public string Title; public string Unit; }
        readonly List<SeriesChart> seriesCharts = new List<SeriesChart>();

        void BuildSeries(RectTransform tabRoot)
        {
            (string title, string[] st, string[] lb, double scale, string unit)[] defs =
            {
                ("Largo de las filas (personas)", new[] { "queue_verification", "queue_booth", "queue_urn" }, new[] { "verificación", "mampara", "urna" }, 1, ""),
                ("Utilización por recurso (0 a 1)", new[] { "utilization_verification", "utilization_booth", "utilization_urn" }, new[] { "verificación", "mampara", "urna" }, 1, ""),
                ("Llegadas por minuto", new[] { "arrivals" }, new[] { "llegadas" }, 1, ""),
                ("Espera mediana (min)", new[] { "wait_p50" }, new[] { "mediana" }, 1.0 / 60, ""),
            };
            foreach (var d in defs)
            {
                var sc = new SeriesChart { Chart = NewChart(tabRoot, "Series " + d.title, 170, d.title), Stats = d.st, Labels = d.lb, Scale = d.scale, Title = d.title };
                CopyButton(tabRoot, sc.Chart.View);
                seriesCharts.Add(sc);
            }
            Text(tabRoot, "Franjas naranja: fallas de la lista o de mampara; rojo: sismo; línea verde: apertura de la casilla; línea blanca: ahora. Pase el cursor para ver los valores; un clic fija la lectura (no se puede rebobinar la reproducción).", 14f, UiKit.TextDim, 60f);
        }

        List<(string label, SeriesDto s)> SeriesFor(SeriesChart sc)
        {
            var list = new List<(string, SeriesDto)>();
            for (int i = 0; i < sc.Stats.Length; i++)
            {
                if (!stats.Series.TryGetValue(sc.Stats[i], out var s) || s == null) continue;
                var scaled = sc.Scale == 1 ? s : new SeriesDto { stat = s.stat, t = s.t, values = s.values.Select(v => v * sc.Scale).ToList() };
                list.Add((sc.Labels[i], scaled));
            }
            return list;
        }

        void RefreshSeries()
        {
            foreach (var sc in seriesCharts)
            {
                var list = SeriesFor(sc);
                var plot = SeriesPlot.Build(list, sim.Display.IncidentHistory, sim.DisplayTime, sim.Display.OpenedT, sim.Ingest.ClockS);
                if (plot.Empty != null) { sc.Chart.View.ShowEmpty(plot.Empty); SetText(sc.Chart.Legend, ""); continue; }
                sc.Chart.View.Show(plot.Mesh, plot.X, plot.Y, TimeAxis.Label, null, "hora del día", sc.Title);
                SetText(sc.Chart.Legend, string.Join("   ", plot.Legend.Select(l => $"<mark={Hex(l.color)}FF>  </mark> {l.label}")));
            }
        }

        void HandleHover()
        {
            if (tab == 2)
                foreach (var sc in seriesCharts)
                {
                    if (!sc.Chart.View.TryHover(out var u)) { if (!sc.Pinned.HasValue) sc.Chart.View.SetReadout("", null); continue; }
                    double t = sc.Chart.View.XValue(u.x);
                    if (Input.GetMouseButtonDown(0)) sc.Pinned = t;
                    double shown = sc.Pinned ?? t;
                    sc.Chart.View.SetReadout(SeriesPlot.Hover(SeriesFor(sc), shown), (float)(shown / Math.Max(1, sc.Chart.View.XValue(1f))));
                }
            if (tab == 1) HoverDistributions();
        }
    }
}
