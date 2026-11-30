using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Electoral.Core;
using Electoral.UI.Charts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    public sealed partial class StatsWindow
    {
        // ------------------------------------------------------------------ tab 2: distributions (F3 2.2, the core)

        sealed class DistCard
        {
            public string Key, Title; public ChartView View; public TextMeshProUGUI Header, Line1, Line2; public RectTransform Root;
            public DistPlot Plot;
        }

        readonly List<DistCard> distCards = new List<DistCard>();
        List<DistNote> notes;
        bool logX, counts;
        string detailKey;
        RectTransform distGrid, detailRoot;
        ChartView detailView, arrivalsView;
        TextMeshProUGUI detailTitle, detailText, noteText;
        Button logButton, yButton;

        List<DistNote> Notes()
        {
            if (notes != null) return notes;
            try
            {
                var path = Path.Combine(Application.streamingAssetsPath, "distributions.json");
                notes = File.Exists(path) ? DistNotes.Parse(File.ReadAllText(path)) : new List<DistNote>();
            }
            catch (Exception) { notes = new List<DistNote>(); }
            return notes;
        }

        void BuildDistributions(RectTransform tabRoot)
        {
            var bar = UiKit.Rect(tabRoot, "Toggles");
            UiKit.Horizontal(bar, 8, 0);
            UiKit.FixedSize(bar, -1, 36);
            logButton = UiKit.Button(bar, "Eje x: lineal", () => { logX = !logX; lastVersion = -1; }, 170, 32, 16);
            yButton = UiKit.Button(bar, "Eje y: densidad", () => { counts = !counts; lastVersion = -1; }, 190, 32, 16);
            noteText = Text(bar, "", 14f, UiKit.TextDim);
            UiKit.FixedSize(noteText, 330, 34);

            distGrid = UiKit.Rect(tabRoot, "Grid");
            var g = distGrid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(352, 262); g.spacing = new Vector2(6, 6); g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 2;
            distGrid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            foreach (var (key, title) in DistributionPlots.Panels)
            {
                var card = new DistCard { Key = key, Title = title };
                card.Root = UiKit.Box(distGrid, "Panel " + key, UiKit.PanelLight);
                UiKit.Vertical(card.Root, 3, 6);
                var row = UiKit.Rect(card.Root, "Row");
                UiKit.Horizontal(row, 4, 0); UiKit.FixedSize(row, -1, 28);
                card.Header = UiKit.Label(row, title, 17f, TextAlignmentOptions.MidlineLeft, Color.white, "Header");
                card.Header.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                string k = key;
                UiKit.Button(row, "Ampliar", () => { detailKey = k; lastVersion = -1; }, 80, 26, 14);
                card.View = new ChartView(card.Root, "Chart " + key, 126, axes: true, left: 40, bottom: 18);
                card.Line1 = Text(card.Root, "", 14f, UiKit.Text, 38f);
                card.Line2 = Text(card.Root, "", 13f, UiKit.TextDim, 40f);
                distCards.Add(card);
            }

            detailRoot = UiKit.Rect(tabRoot, "Detail");
            UiKit.Vertical(detailRoot, 6, 2, fitHeight: true);
            var dh = UiKit.Rect(detailRoot, "Head");
            UiKit.Horizontal(dh, 8, 0); UiKit.FixedSize(dh, -1, 34);
            detailTitle = UiKit.Label(dh, "", 20f, TextAlignmentOptions.MidlineLeft, Color.white, "Title");
            detailTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            detailView = new ChartView(detailRoot, "Detail chart", 320, axes: true, left: 52, bottom: 20);
            UiKit.Button(dh, "Copiar PNG", () => sim.StartCoroutine(detailView.CapturePng(p => Say("guardado: " + p))), 120, 30, 15);
            UiKit.Button(dh, "Cerrar", () => { detailKey = null; lastVersion = -1; }, 84, 30, 15);
            detailText = Text(detailRoot, "", 16f, UiKit.Text);
            UiKit.FixedSize(detailText, -1, 300);
            Heading(detailRoot, "Llegadas por 30 minutos");
            arrivalsView = new ChartView(detailRoot, "Arrivals 30", 150, axes: true, left: 40, bottom: 18);
            detailRoot.gameObject.SetActive(false);
        }

        void RefreshDistributions()
        {
            SetText(((TextMeshProUGUI)logButton.GetComponentInChildren<TextMeshProUGUI>()), logX ? "Eje x: logarítmico" : "Eje x: lineal");
            SetText(yButton.GetComponentInChildren<TextMeshProUGUI>(), counts ? "Eje y: frecuencia" : "Eje y: densidad");
            SetText(noteText, stats.Distributions.Count == 0 ? "Esperando datos de la API..." : "Histograma (barras), densidad kernel (línea), densidad teórica (discontinua).");
            bool detail = detailKey != null;
            distGrid.gameObject.SetActive(!detail); detailRoot.gameObject.SetActive(detail);
            foreach (var c in distCards)
            {
                stats.Distributions.TryGetValue(c.Key, out var d);
                var note = DistNotes.ForPanel(Notes(), c.Key);
                var p = DistributionPlots.Build(c.Key, c.Title, d, note, logX, counts);
                c.Plot = p;
                if (!detail) FillCard(c.View, c.Header, c.Line1, c.Line2, p, c.Title);
                else if (c.Key == detailKey) { FillCard(detailView, detailTitle, null, null, p, c.Title); FillDetail(p, note); }
            }
        }

        void FillCard(ChartView view, TextMeshProUGUI header, TextMeshProUGUI l1, TextMeshProUGUI l2, DistPlot p, string title)
        {
            SetText(header, title + (p.Tag != null ? "  <size=70%><color=#9AA7B2>" + p.Tag + "</color></size>" : ""));
            if (p.IsEmpty) { view.ShowEmpty(p.Empty); if (l1 != null) { SetText(l1, $"n = {p.N}"); SetText(l2, p.Badge); } return; }
            view.Show(p.Mesh, p.X, p.Y, null, null, p.XLabel, p.YLabel);
            if (l1 == null) return;
            string emp = p.EmpiricalMean.HasValue ? $"media ≈ {Axis.Format(Math.Round(p.EmpiricalMean.Value, 2))} min" : "";
            string th = p.TheoreticalMean.HasValue ? $" · teórica {Axis.Format(Math.Round(p.TheoreticalMean.Value, 2))} min" : "";
            SetText(l1, $"n = {p.N} · {emp}{th}\n<color=#FFC857>{p.Badge}</color>");
            SetText(l2, (p.Subtitle ?? "") + (p.TheoryNote != null ? "\n" + p.TheoryNote : ""));
        }

        void FillDetail(DistPlot p, DistNote note)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"<b>Muestra:</b> n = {p.N}.   <b>Estado:</b> {p.Tag ?? "—"}   <b>Bondad de ajuste:</b> {p.Badge}");
            sb.AppendLine($"<b>Distribución:</b> {p.Subtitle}");
            if (p.EmpiricalMean.HasValue) sb.AppendLine($"<b>Media empírica</b> (aprox. desde el histograma): {Axis.Format(Math.Round(p.EmpiricalMean.Value, 2))} min" + (p.TheoreticalMean.HasValue ? $" · <b>media teórica:</b> {Axis.Format(Math.Round(p.TheoreticalMean.Value, 2))} min" : ""));
            if (note != null)
            {
                sb.AppendLine();
                sb.AppendLine($"<b>{note.component}</b>  {note.tag}");
                sb.AppendLine($"Por qué: {note.justification}");
                sb.AppendLine($"Validación: {note.validation}");
                sb.AppendLine("<size=80%><color=#9AA7B2>Texto del registro de distribuciones del modelo (docs/distributions.md).</color></size>");
            }
            else sb.AppendLine("\nSin justificación registrada para este componente.");
            SetText(detailText, sb.ToString());
            stats.Series.TryGetValue("arrivals", out var arr);
            if (detailKey == "arrival_gap" && arr != null)
            {
                var cp = ColumnPlot.Build(ColumnPlot.Buckets(arr, 1800), 1800);
                arrivalsView.Show(cp.Mesh, cp.X, cp.Y, TimeAxis.Label, null, "hora del día", "llegadas / 30 min");
                arrivalsView.Root.gameObject.SetActive(true);
            }
            else arrivalsView.Root.gameObject.SetActive(false);
        }

        void HoverDistributions()
        {
            if (detailKey == null) return;
            var plot = distCards.FirstOrDefault(c => c.Key == detailKey)?.Plot;
            if (plot == null || plot.IsEmpty) return;
            if (!detailView.TryHover(out var u)) { detailView.SetReadout("", null); return; }
            double x = detailView.XValue(u.x);
            detailView.SetReadout($"{Axis.Format(Math.Round(x, 2))} min", u.x);
        }

        // ------------------------------------------------------------------ tab 4: events and agents (F3 2.4)

        TextMeshProUGUI eventsText, behaviorText, fairnessText, officialsText, studyNote;
        BarsView messageBars; LegendChart fatigueChart;

        void BuildEvents(RectTransform tabRoot)
        {
            Heading(tabRoot, "Eventos aleatorios de esta corrida");
            eventsText = Text(tabRoot, "", 17f, UiKit.Text, 150f);
            Heading(tabRoot, "Comportamiento de los electores");
            behaviorText = Text(tabRoot, "", 17f, UiKit.Text, 210f);
            fairnessText = Text(tabRoot, "", 16f, UiKit.TextDim, 44f);
            Heading(tabRoot, "Mensajes por tipo");
            messageBars = new BarsView(tabRoot, "Messages", 12);
            Heading(tabRoot, "Funcionarios (fracción ocupada, fatiga, pausas)");
            officialsText = Text(tabRoot, "", 16f, UiKit.Text, 200f);
            fatigueChart = NewChart(tabRoot, "Fatigue", 150, "Fatiga de los funcionarios en el tiempo");
            studyNote = Text(tabRoot, "<b>Estudio offline</b> (30 réplicas, results/final): sólo los grupos masivos (surge) superan el criterio de significancia del estudio; las fallas de lista, las de mampara, las faltas y el sismo tienen efectos cuyo intervalo incluye el cero. Las tasas del modelo son provisionales y no se ajustaron para obtener efectos.", 14f, UiKit.TextDim, 90f);
        }

        void RefreshEvents()
        {
            var m = sim.Metrics;
            var ev = StatsLogic.EventRows(m);
            SetText(eventsText, ev.Count == 0 ? "—  (sin eventos aleatorios en esta corrida)" : string.Join("\n", ev.Select(r => $"{r.label}<pos=420>{r.value}")));
            var beh = StatsLogic.BehaviorRows(m);
            SetText(behaviorText, beh.Count == 0 ? "—" : string.Join("\n", beh.Select(r => $"{r.label}<pos=420>{r.value}")));
            SetText(fairnessText, "Equidad (espera de prioritarios sobre la del resto): —   <size=85%>la API todavía no entrega este indicador</size>");
            var msgs = StatsLogic.MessagesByKind(m, sim.Display);
            messageBars.Show(msgs.Take(12).ToList(), v => v.ToString("0"));
            var rows = StatsLogic.OfficialRows(m);
            SetText(officialsText, rows.Count == 0 ? "—" : "<color=#9AA7B2>Puesto<pos=190>Ocupado<pos=300>Fatiga<pos=410>Pausas<pos=500>Mensajes</color>\n"
                + string.Join("\n", rows.Select(r => $"{OfficialLook.Abbrev(r.Role)} ({r.Id})<pos=190>{r.Busy * 100:0}%<pos=300>{r.Fatigue:0.00}<pos=410>{r.Breaks}<pos=500>{r.Messages}")));
            var fat = stats.Officials.FatigueSeries();
            var plot = SeriesPlot.Build(fat, new List<IncidentWindow>(), sim.DisplayTime);
            if (plot.Empty != null) { fatigueChart.View.ShowEmpty("la fatiga se registra en cada consulta; avance la simulación"); SetText(fatigueChart.Legend, ""); }
            else
            {
                fatigueChart.View.Show(plot.Mesh, plot.X, plot.Y, TimeAxis.Label, null, "hora del día", "fatiga (0 a 1)");
                SetText(fatigueChart.Legend, string.Join("  ", plot.Legend.Select(l => $"<mark={Hex(l.color)}FF>  </mark> {l.label}")));
            }
        }

        // ------------------------------------------------------------------ tab 5: results and validation (F3 2.5)

        TextMeshProUGUI resultsText, validationText; Button validationButton; ChartView resultsForest;

        void BuildResults(RectTransform tabRoot)
        {
            resultsText = Text(tabRoot, "", 17f, UiKit.Text, 420f);
            Heading(tabRoot, "Estimación y su intervalo");
            resultsForest = new ChartView(tabRoot, "Results forest", 74, axes: true, left: 20, bottom: 18);
            Heading(tabRoot, "Tarjeta de validación (real contra simulado)");
            validationButton = UiKit.Button(tabRoot, "Cargar tarjeta de validación", () => stats.LoadValidation(), 300, 34, 16);
            validationText = Text(tabRoot, "", 16f, UiKit.Text, 330f);
        }

        void RefreshResults()
        {
            var m = sim.Display; var pv = m.PostVote;
            var fm = sim.FinalMetrics;
            var sb = new StringBuilder();
            if (!sim.DisplayFinished) sb.AppendLine("<color=#FFC857>La corrida sigue en curso: los resultados finales aparecen al terminar.</color>\n");
            sb.AppendLine("<b>Conteo</b>   <color=#9AA7B2>(escrutinio verdadero · acta · publicado en el PREP)</color>");
            foreach (var r in PostVoteLogic.Rows(pv, m.Parties))
                sb.AppendLine($"  {(r.Party == "null" ? "Nulos" : r.Party)}<pos=190>{Cell(r.Counted)}<pos=290>{Cell(r.Acta)}<pos=390>{Cell(r.Published)}" + (r.ActaDiffers || r.PublishedDiffers ? "  <color=#FF8A00>difiere</color>" : ""));
            if (!pv.HasPostVote) sb.AppendLine("  —  (esta corrida no simula el conteo ni el PREP)");
            var res = fm?.result;
            if (res != null && res.revealed && res.PHat.HasValue)
                sb.AppendLine($"\n<b>Estimador</b>  p-hat = {res.PHat:0.000}  IC 95% [{res.Ci95?[0] ?? 0:0.000}, {res.Ci95?[1] ?? 0:0.000}]  n = {res.n}\n  z = {res.z ?? 0:0.00}, valor p = {res.p_value ?? 0:0.000}  →  " + (res.tie ? "<b>empate</b>" : $"gana <b>{res.winner}</b>"));
            else sb.AppendLine("\n<b>Estimador</b>  disponible al cierre");
            sb.AppendLine("\n<b>Línea de tiempo del PREP</b>");
            var stages = pv.Stages;
            if (stages.Count == 0) sb.AppendLine("  —");
            for (int i = 0; i < stages.Count; i++)
            {
                int end = i + 1 < stages.Count ? stages[i + 1].T : pv.PublishedT ?? stages[i].T;
                sb.AppendLine($"  {Narrator.ClockText(stages[i].T)}  {PostVoteLogic.StationNames[Math.Max(0, stages[i].Station)]} (intento {stages[i].Attempt}) · {PostVoteLogic.Mmss(end - stages[i].T)}");
            }
            if (pv.IsPublished) sb.AppendLine($"  publicado a los {PostVoteLogic.Mmss(pv.PublicationS ?? 0)} del cierre (recepción a los {PostVoteLogic.Mmss(pv.ReceptionS ?? 0)})");
            sb.AppendLine("\n<size=85%><color=#9AA7B2>Retraso del PREP frente a la distribución real ajustada: requiere un perfil de calibración con datos reales (no hay ninguno cargado). Las esperas y el abandono no están validados con datos reales.</color></size>");
            SetText(resultsText, sb.ToString());
            var (p, lo, hi) = StatsLogic.PHat(fm ?? sim.Metrics);
            var fp = ForestPlot.Build(p, lo, hi);
            resultsForest.Show(fp.Mesh, fp.Axis, null);

            UiKit.SetButtonLabel(validationButton, stats.ValidationLoading ? "Cargando..." : "Cargar tarjeta de validación");
            var v = stats.Validation;
            if (stats.ValidationError != null) SetText(validationText, "<color=#FFC857>" + stats.ValidationError + "</color>");
            else if (v == null) SetText(validationText, "Se calcula con réplicas en el servidor; requiere un perfil de calibración.");
            else
            {
                var vb = new StringBuilder($"Perfil {v.profile} · {v.reps} réplicas\n");
                foreach (var r in v.rows) vb.AppendLine(StatsLogic.ValidationRowText(r));
                if (v.not_validated.Count > 0) vb.AppendLine("\n<b>No validado:</b> " + string.Join(", ", v.not_validated));
                if (v.assumed.Count > 0) vb.AppendLine("<b>Supuesto:</b> " + string.Join(", ", v.assumed));
                SetText(validationText, vb.ToString());
            }
        }

        static string Cell(int? v) => v.HasValue ? v.ToString() : "—";

        // ------------------------------------------------------------------ tab 6: figure gallery (F3 2.6, offline study)

        sealed class Figure { public string File, Id, Caption; }
        List<Figure> figures;
        RectTransform galleryList; RawImage galleryImage; TextMeshProUGUI galleryCaption, galleryNote;
        Texture2D galleryTexture;

        void BuildGallery(RectTransform tabRoot)
        {
            galleryNote = Text(tabRoot, "", 16f, UiKit.TextDim, 60f);
            galleryList = UiKit.Rect(tabRoot, "Figures");
            var g = galleryList.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(112, 34); g.spacing = new Vector2(6, 6);
            galleryList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            galleryCaption = Text(tabRoot, "", 16f, UiKit.Text, 90f);
            var img = UiKit.Rect(tabRoot, "Image");
            galleryImage = img.gameObject.AddComponent<RawImage>();
            galleryImage.raycastTarget = false;
            var fit = img.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight; fit.aspectRatio = 1.5f;
            UiKit.FixedSize(img, -1, 430);
            img.gameObject.SetActive(false);
        }

        static string FiguresDir => Path.Combine(Application.streamingAssetsPath, "figures");

        void LoadFigures()
        {
            if (figures != null) return;
            figures = new List<Figure>();
            try
            {
                var captions = new Dictionary<string, string>();
                var cp = Path.Combine(FiguresDir, "figures.json");
                if (File.Exists(cp)) captions = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(cp)) ?? captions;
                if (Directory.Exists(FiguresDir))
                    foreach (var f in Directory.GetFiles(FiguresDir, "*.png").OrderBy(x => FigureNumber(Path.GetFileName(x))))
                    {
                        string name = Path.GetFileNameWithoutExtension(f), id = name.Split('_')[0];
                        figures.Add(new Figure { File = f, Id = id, Caption = captions.TryGetValue(id, out var c) ? c : name });
                    }
            }
            catch (Exception) { }
            foreach (Transform c in galleryList) UnityEngine.Object.Destroy(c.gameObject);
            foreach (var f in figures) { var fig = f; UiKit.Button(galleryList, fig.Id, () => ShowFigure(fig), 112, 34, 16); }
        }

        static int FigureNumber(string file)
        {
            var id = file.Split('_')[0].TrimStart('F');
            return int.TryParse(id, out var n) ? n : 99;
        }

        void RefreshGallery()
        {
            LoadFigures();
            SetText(galleryNote, figures.Count == 0
                ? "No hay figuras copiadas. Ejecute tools/copy_figures.sh (copia results/final/figures del repositorio de la API a StreamingAssets/figures) y vuelva a abrir esta pestaña. Estas figuras vienen del estudio offline; la aplicación no repite el estudio (POST /sim/replications no está implementado)."
                : "Figuras del estudio offline (30 réplicas, results/final). Elija una.");
        }

        void ShowFigure(Figure f)
        {
            try
            {
                if (galleryTexture == null) galleryTexture = new Texture2D(2, 2);
                galleryTexture.LoadImage(File.ReadAllBytes(f.File));
                galleryImage.texture = galleryTexture;
                galleryImage.gameObject.SetActive(true);
                var fit = galleryImage.GetComponent<AspectRatioFitter>(); fit.aspectRatio = galleryTexture.width / (float)Mathf.Max(1, galleryTexture.height);
                SetText(galleryCaption, $"<b>{f.Id}</b>  {f.Caption}");
            }
            catch (Exception e) { SetText(galleryCaption, "No se pudo abrir la figura: " + e.Message); }
        }
    }
}
