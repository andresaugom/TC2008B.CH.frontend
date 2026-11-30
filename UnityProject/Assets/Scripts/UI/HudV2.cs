using Electoral.Core;
using Electoral.State;
using Electoral.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// The HUD parts added for schema_version 2 (F1 section 8, F2): inspector, event log and layer toggles now; the
    /// inject buttons, phase bar and the count/PREP panels are added by later phases. Created lazily by <see cref="Hud"/>
    /// once the world views exist.
    /// </summary>
    public sealed class HudV2
    {
        readonly SimController sim;
        readonly Hud hud;
        readonly PhaseBar phaseBar;
        readonly IncidentBanner incidents;
        readonly CaptionStrip captions;
        readonly ControlPanel control;
        readonly CountPrepPanel countPrep;
        readonly StatsWindow stats;
        public StatsWindow Stats => stats;
        readonly StatsClient statsClient;
        bool summaryRequested;
        readonly InspectorPanel inspector;
        readonly EventLogPanel log;
        readonly RectTransform layers;
        readonly (Button b, System.Func<bool> get, System.Action<bool> set)[] toggles;

        public HudV2(RectTransform root, SimController sim, CameraRig rig, Hud hud)
        {
            this.sim = sim; this.hud = hud;
            phaseBar = new PhaseBar(root, sim);
            incidents = new IncidentBanner(root, sim);
            captions = new CaptionStrip(root, sim);
            control = new ControlPanel(root, sim, hud, captions);
            statsClient = new GameObject("StatsClient").AddComponent<StatsClient>();
            statsClient.Init(sim);
            stats = new StatsWindow(root, sim, statsClient);
            countPrep = new CountPrepPanel(root, sim, () => { summaryRequested = true; hud.Closing.Reopen(); });
            sim.RunStarted += () => summaryRequested = false;
            var picker = V2Bootstrap.Instance.Picker;
            inspector = new InspectorPanel(root, sim, picker, rig);
            log = new EventLogPanel(root, sim, picker);

            // layer toggles (F1 section 8), a strip above the bottom bar
            layers = UiKit.Box(root, "Layers", UiKit.Panel);
            UiKit.Anchor(layers, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 76), new Vector2(0, 44));
            UiKit.Horizontal(layers, 6, 6);
            layers.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            UiKit.Label(layers, "Capas", 18f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim);
            toggles = new (Button, System.Func<bool>, System.Action<bool>)[]
            {
                (UiKit.Button(layers, "Estadísticas [T]", () => stats.Toggle(), 150, 34, 17), () => stats.Open, _ => { }),
                Toggle("Mensajes", () => FxSettings.Messages, v => FxSettings.Messages = v),
                Toggle("Paciencia", () => FxSettings.PatienceBars, v => FxSettings.PatienceBars = v),
                Toggle("Filas", () => FxSettings.LaneLabels, v => FxSettings.LaneLabels = v),
                Toggle("Estelas", () => FxSettings.Trails, v => FxSettings.Trails = v),
                Toggle("Anillos", () => FxSettings.StateRings, v => FxSettings.StateRings = v),
                Toggle("Registro", () => FxSettings.LogPanel, v => FxSettings.LogPanel = v),
                Toggle("Sacudida", () => FxSettings.Shake, v => FxSettings.Shake = v),
                Toggle("Modo ligero", () => FxSettings.LiteManual, v => FxSettings.LiteManual = v),
            };
        }

        (Button, System.Func<bool>, System.Action<bool>) Toggle(string label, System.Func<bool> get, System.Action<bool> set)
        {
            var b = UiKit.Button(layers, label, () => set(!get()), 118, 34, 17);
            return (b, get, set);
        }

        /// <summary>Keyboard shortcuts of F2 section 1: ] faster, [ slower, E next event (space and 1-7 live elsewhere).</summary>
        public void HandleKeys(bool typing)
        {
            control.HandleKeys(typing);
            if (!typing && Input.GetKeyDown(KeyCode.T)) stats.Toggle();
        }

        public void Refresh()
        {
            bool v2 = sim.HasRun && sim.Display.HasOfficials;
            layers.gameObject.SetActive(v2);
            foreach (var t in toggles) UiKit.Highlight(t.b, t.get());
            phaseBar.Refresh();
            countPrep.Refresh(!stats.Open);
            hud.LegendHidden = countPrep.Visible || stats.Open;
            log.HideForStats = stats.Open;
            stats.Refresh();
            hud.Closing.Suppressed = sim.HasRun && sim.Display.PostVote.HasPostVote && !summaryRequested;
            incidents.Refresh();
            captions.Refresh();
            control.Refresh();
            inspector.Refresh();
            log.Refresh();
        }
    }
}
