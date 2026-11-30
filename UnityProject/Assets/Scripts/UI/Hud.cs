using System.Text;
using Electoral.Core;
using Electoral.State;
using Electoral.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// The whole HUD, built at runtime: top bar (time, state, speed), left panel (queues, resources,
    /// utilization, counters), right panel (legend), bottom bar (reset, cameras), banners and the closing panel.
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        [SerializeField] SimController sim;
        [SerializeField] CameraRig cameraRig;
        [SerializeField, Tooltip("Assumed opening time of the station (placeholder, spec 5.1)")] float dayStartHour = 8f;
        [SerializeField] float refreshSeconds = 0.1f;

        TextMeshProUGUI timeText, stateText, runText, leftText, banner, debugText;
        Button playButton;
        readonly Button[] speedButtons = new Button[SimController.SpeedSteps.Length];
        readonly Button[] cameraButtons = new Button[7];
        static readonly CameraPreset[] CamOrder = { CameraPreset.Overview, CameraPreset.QueueArea, CameraPreset.Desks, CameraPreset.BoothsUrn, CameraPreset.CountPrep, CameraPreset.TopDown, CameraPreset.Orbit };
        static readonly string[] CamNames = { "Panorama [1]", "Filas [2]", "Mesas [3]", "Mamparas [4]", "Escrutinio [5]", "Cenital [6]", "Órbita [7]" };
        public bool Locked { get; set; }
        public RectTransform Root => root;
        RectTransform legendPanel;
        /// <summary>The legend gives its place to the count/PREP panel and the statistics window (F2 section 6).</summary>
        public bool LegendHidden { set { if (legendPanel != null) legendPanel.gameObject.SetActive(!value); } }
        public ClosingPanel Closing => closing;
        public HudV2 V2 => v2;
        TextMeshProUGUI scenarioLabel;
        TMPro.TMP_InputField seedInput;
        RectTransform bannerBox;
        ClosingPanel closing;
        RectTransform root;
        HudV2 v2;
        int scenarioIndex; // -1 = server default
        float nextRefresh;
        readonly StringBuilder sb = new StringBuilder(1024);

        void Awake()
        {
            if (sim == null) sim = FindFirstObjectByType<SimController>();
            if (cameraRig == null) cameraRig = FindFirstObjectByType<CameraRig>();
            scenarioIndex = -1;
            Build();
        }

        // ------------------------------------------------------------------ construction

        void Build()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root = (RectTransform)canvasGo.transform;

            BuildTopBar(root);
            BuildLeftPanel(root);
            BuildRightPanel(root);
            BuildBottomBar(root);
            BuildBanner(root);
            closing = new ClosingPanel(root, sim, () => NewRun(randomSeed: true));
        }

        void BuildTopBar(RectTransform root)
        {
            var bar = UiKit.Box(root, "TopBar", UiKit.Panel);
            UiKit.Anchor(bar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, 64));
            UiKit.Horizontal(bar, 14, 10);

            timeText = UiKit.Label(bar, "--:--:--", 32f, TextAlignmentOptions.MidlineLeft, null, "Time");
            UiKit.FixedSize(timeText, 170, -1);
            stateText = UiKit.Label(bar, "", 24f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim, "State");
            UiKit.FixedSize(stateText, 150, -1);

            playButton = UiKit.Button(bar, "Play", () => sim.TogglePlay(), 110);
            for (int i = 0; i < speedButtons.Length; i++)
            {
                float speed = SimController.SpeedSteps[i];
                speedButtons[i] = UiKit.Button(bar, speed + "×", () => sim.SetSpeed(speed), 84);
            }
            var spacer = UiKit.Rect(bar, "Spacer");
            spacer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            runText = UiKit.Label(bar, "", 22f, TextAlignmentOptions.MidlineRight, UiKit.TextDim, "Run");
            UiKit.FixedSize(runText, 420, -1);
        }

        void BuildLeftPanel(RectTransform root)
        {
            var panel = UiKit.Box(root, "LeftPanel", UiKit.Panel);
            UiKit.Anchor(panel, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -76), new Vector2(360, 0));
            UiKit.Vertical(panel, 2, 14, fitHeight: true);
            leftText = UiKit.Label(panel, "", 18f, TextAlignmentOptions.TopLeft, null, "Stats");
            leftText.enableWordWrapping = false;
        }

        void BuildRightPanel(RectTransform root)
        {
            var panel = UiKit.Box(root, "RightPanel", UiKit.Panel);
            legendPanel = panel;
            UiKit.Anchor(panel, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -76), new Vector2(330, 0));
            UiKit.Vertical(panel, 3, 14, fitHeight: true);
            UiKit.Label(panel, "<b>LEGEND</b>", 20f, TextAlignmentOptions.Left, UiKit.TextDim);
            foreach (var (label, color) in VisualStyle.Legend) Swatch(panel, label, color);
            UiKit.Label(panel, "<b>MARKERS</b> (above head)", 20f, TextAlignmentOptions.Left, UiKit.TextDim);
            foreach (var (label, color) in VisualStyle.Badges) Swatch(panel, label, color);
            debugText = UiKit.Label(panel, "", 16f, TextAlignmentOptions.TopLeft, UiKit.TextDim, "Debug");
            debugText.enableWordWrapping = true;
            UiKit.FixedSize(debugText, -1, 70);
        }

        static void Swatch(RectTransform parent, string label, Color color)
        {
            var row = UiKit.Rect(parent, "Row " + label);
            UiKit.Horizontal(row, 10, 0);
            var sw = UiKit.Box(row, "Swatch", color);
            UiKit.FixedSize(sw, 20, 20);
            var t = UiKit.Label(row, label, 19f, TextAlignmentOptions.MidlineLeft);
            UiKit.FixedSize(row, -1, 26);
            var h = row.GetComponent<HorizontalLayoutGroup>(); h.childAlignment = TextAnchor.MiddleLeft; h.childForceExpandHeight = false;
            UiKit.FixedSize(sw, 20, 20);
        }

        void BuildBottomBar(RectTransform root)
        {
            var bar = UiKit.Box(root, "BottomBar", UiKit.Panel);
            UiKit.Anchor(bar, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, 64));
            UiKit.Horizontal(bar, 10, 10);

            UiKit.Label(bar, "Scenario", 20f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim);
            UiKit.Button(bar, "<", () => CycleScenario(-1), 44);
            scenarioLabel = UiKit.Label(bar, "(server default)", 22f, TextAlignmentOptions.Midline, null, "ScenarioName");
            UiKit.FixedSize(scenarioLabel, 280, -1);
            UiKit.Button(bar, ">", () => CycleScenario(+1), 44);
            UiKit.Label(bar, "Seed", 20f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim);
            seedInput = UiKit.IntInput(bar, "random", 170);
            UiKit.Button(bar, "Reset", () => NewRun(randomSeed: false), 110);

            var spacer = UiKit.Rect(bar, "Spacer");
            spacer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            UiKit.Label(bar, "Cámara", 20f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim);
            for (int i = 0; i < CamOrder.Length; i++)
            {
                var preset = CamOrder[i];
                cameraButtons[i] = UiKit.Button(bar, CamNames[i], () => cameraRig.SetPreset(preset), 128, 44, 18);
            }
        }

        void BuildBanner(RectTransform root)
        {
            bannerBox = UiKit.Box(root, "Banner", new Color(0.75f, 0.16f, 0.16f, 0.92f));
            UiKit.Anchor(bannerBox, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -196), new Vector2(760, 52));
            banner = UiKit.Label(bannerBox, "", 26f, TextAlignmentOptions.Center, Color.white, "BannerText");
            var r = banner.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            bannerBox.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ actions

        void CycleScenario(int dir)
        {
            int n = sim.Scenarios.Count;
            if (n == 0) return;
            scenarioIndex += dir;
            if (Locked) return;
            if (scenarioIndex >= n) scenarioIndex = -1;
            if (scenarioIndex < -1) scenarioIndex = n - 1;
        }

        string SelectedScenario => scenarioIndex >= 0 && scenarioIndex < sim.Scenarios.Count ? sim.Scenarios[scenarioIndex] : null;

        void NewRun(bool randomSeed)
        {
            if (Locked) { sim.RequestReset("S7_demo", 3, play: true); return; } // demo mode: the seed is locked
            long? seed = null;
            if (!randomSeed && long.TryParse(seedInput.text, out var s) && s >= 0 && s <= uint.MaxValue) seed = s;
            string scenario = randomSeed ? sim.Scenario : SelectedScenario;
            sim.RequestReset(string.IsNullOrEmpty(scenario) ? null : scenario, seed, play: false);
        }

        // ------------------------------------------------------------------ refresh

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space) && !seedInput.isFocused) sim.TogglePlay();
            v2?.HandleKeys(seedInput.isFocused);
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshSeconds;
            Refresh();
        }

        static string Fmt(double s)
        {
            int t = (int)System.Math.Max(0, s);
            return $"{t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}";
        }

        void Refresh()
        {
            var m = sim.Display;
            double clock = sim.HasRun ? sim.DisplayTime : 0;
            timeText.text = Fmt(dayStartHour * 3600 + clock).Substring(0, 8);
            var state = sim.State;
            stateText.text = state == RunState.Running ? "<color=#5BE37D>RUNNING</color>"
                : state == RunState.Paused ? "<color=#FFC857>PAUSED</color>"
                : state == RunState.Closed ? "<color=#9AA7B2>CLOSED</color>" : "Connecting...";
            UiKit.SetButtonLabel(playButton, sim.Playing ? "Pause" : "Play");
            for (int i = 0; i < speedButtons.Length; i++) UiKit.Highlight(speedButtons[i], Mathf.Approximately(sim.Speed, SimController.SpeedSteps[i]));
            for (int i = 0; i < cameraButtons.Length; i++) UiKit.Highlight(cameraButtons[i], cameraRig.Preset == CamOrder[i]);
            runText.text = sim.HasRun ? $"{(string.IsNullOrEmpty(sim.Scenario) ? "default config" : sim.Scenario)} · seed {sim.Seed} · sim t={Fmt(clock)}" : "";
            scenarioLabel.text = Locked ? "S7_demo (modo demo)" : SelectedScenario ?? "(server default)";
            seedInput.interactable = !Locked;

            sb.Clear();
            sb.AppendLine("<b>QUEUES</b>");
            for (int s = 0; s < Stage.Count; s++) sb.AppendLine($"  {Cap(Stage.Names[s])}<pos=225>{m.Queues[s].Count}");
            sb.AppendLine("<b>RESOURCES</b>");
            AppendResources(sb, "Verifiers", Stage.Verification, m);
            AppendResources(sb, "Booths", Stage.Booth, m);
            AppendResources(sb, "Urn", Stage.Urn, m);
            sb.AppendLine("<b>UTILIZATION</b> <size=16><color=#9AA7B2>(server)</color></size>");
            for (int s = 0; s < Stage.Count; s++)
            {
                string v = sim.Metrics != null && sim.Metrics.utilization.TryGetValue(Stage.Names[s], out var u) && u.HasValue ? $"{u.Value * 100:0}%" : "-";
                sb.AppendLine($"  {Cap(Stage.Names[s])}<pos=225>{v}");
            }
            sb.AppendLine("<b>COUNTERS</b>");
            sb.AppendLine($"  Arrived<pos=225>{m.Arrived}{(sim.TotalVoters > 0 ? " / " + sim.TotalVoters : "")}");
            sb.AppendLine($"  In station<pos=225>{m.InsideCount}");
            sb.AppendLine($"  Voted<pos=225>{m.Voted}");
            sb.AppendLine($"  Abandoned<pos=225>{m.Abandoned}");
            sb.AppendLine($"  Invalid document<pos=225>{m.Invalid}");
            sb.AppendLine($"  Left after quake<pos=225>{m.AbandonedEarthquake}");
            if (m.HasOfficials)
            {
                sb.AppendLine("<b>EXIT CAUSES</b>");
                foreach (var reason in ExitStyle.Reasons)
                    if (m.Exits.TryGetValue(reason, out var n) && n > 0) sb.AppendLine($"  {ExitStyle.Label(reason)}<pos=225>{n}");
                int msgs = 0; foreach (var c in m.MessageCounts.Values) msgs += c;
                sb.AppendLine($"  Messages sent<pos=225>{msgs}");
            }
            leftText.text = sb.ToString();

            // banner: connection problems first, then the earthquake closure
            string msg = null;
            if (!sim.Connected) msg = "API unreachable - retrying...";
            else if (sim.HasRun && !m.StationOpen && !m.HasOfficials) msg = "EARTHQUAKE - station evacuated"; // schema 2 has its own banner (IncidentBanner)
            bannerBox.gameObject.SetActive(msg != null);
            if (msg != null) banner.text = msg;

            debugText.text = $"reconcile: {sim.ReconcileChecks} checks, {sim.ReconcileMismatches} mismatches"
                + (sim.ReconcileMismatches > 0 ? "\n" + Trunc(sim.LastMismatch, 90) : "")
                + $"\nbuffer: {sim.Buffer.Count} events";

            closing.Refresh();

            // schema_version 2 panels need the world views, which the bootstrap creates after the scene loads
            if (v2 == null && V2Bootstrap.Instance != null) v2 = new HudV2(root, sim, cameraRig, this);
            v2?.Refresh();
        }

        static string Cap(string s) => char.ToUpper(s[0]) + s.Substring(1);
        static string Trunc(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "...";

        static void AppendResources(StringBuilder sb, string name, int stage, StationModel m)
        {
            sb.Append($"  {name}<pos=130>");
            var r = m.Resources[stage];
            for (int i = 0; i < r.Count; i++) sb.Append(r[i] != 0 ? " <color=#FFB000>[X]</color>" : " <color=#5C6B73>[ ]</color>");
            sb.AppendLine();
        }
    }
}
