using Electoral.Core;
using Electoral.State;
using Electoral.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// Control panel additions (F2 section 1): inject buttons (sismo con severidad, grupo, falla de lista, mampara,
    /// falta de funcionario) that post to /sim/inject, disable for 2 s and show the response; jump to the next event;
    /// demo mode; save and load a run. Each inject button states its effect on hover.
    /// </summary>
    public sealed class ControlPanel
    {
        readonly SimController sim;
        readonly Hud hud;
        readonly CaptionStrip captions;
        readonly RectTransform box;
        readonly Button[] inject = new Button[5];
        readonly Cooldown cooldown = new Cooldown();
        readonly TextMeshProUGUI status;
        readonly Button demoButton, severityButton, roleButton;
        int severity, role;
        bool demo;
        bool liteBefore;
        string toast = ""; float toastUntil;
        string hover = "";

        public bool Demo => demo;

        public ControlPanel(RectTransform root, SimController sim, Hud hud, CaptionStrip captions)
        {
            this.sim = sim; this.hud = hud; this.captions = captions;
            box = UiKit.Box(root, "ControlPanel", UiKit.Panel);
            UiKit.Anchor(box, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(12, 76), new Vector2(360, 0));
            UiKit.Vertical(box, 4, 10, fitHeight: true);
            UiKit.Label(box, "<b>INYECTAR</b> <size=15><color=#9AA7B2>(demo)</color></size>", 19f, TextAlignmentOptions.Left, UiKit.TextDim);

            Row(out var r1); Row(out var r2); Row(out var r3);
            for (int i = 0; i < 5; i++)
            {
                var spec = InjectCatalog.All[i];
                var parent = i < 2 ? r1 : i < 4 ? r2 : r3;
                int idx = i;
                inject[i] = UiKit.Button(parent, spec.Label, () => Inject(idx), i == 4 ? 340 : 166, 34, 17);
                UiKit.Hover(inject[i], on => hover = on ? spec.Tooltip(sim.Config) : "");
            }
            Row(out var r4);
            severityButton = UiKit.Button(r4, "Severidad: al azar", () => { severity = (severity + 1) % InjectCatalog.Severities.Length; }, 166, 30, 15);
            roleButton = UiKit.Button(r4, "Falta: escrutador_1", () => { role = (role + 1) % InjectCatalog.Roles.Length; }, 166, 30, 15);
            Row(out var r5);
            UiKit.Button(r5, "Siguiente evento [E]", () => sim.JumpToNextEvent(), 166, 32, 15);
            demoButton = UiKit.Button(r5, "Modo demo: no", ToggleDemo, 166, 32, 15);
            Row(out var r6);
            UiKit.Button(r6, "Guardar corrida", () => sim.SaveRun(Say), 166, 32, 15);
            UiKit.Button(r6, "Cargar corrida", () => Say(sim.LoadLatestRun()), 166, 32, 15);
            status = UiKit.Label(box, "", 16f, TextAlignmentOptions.TopLeft, UiKit.TextDim, "Status");
            status.textWrappingMode = TextWrappingModes.Normal;
            UiKit.FixedSize(status, -1, 62);
        }

        void Row(out RectTransform row)
        {
            row = UiKit.Rect(box, "Row");
            UiKit.Horizontal(row, 8, 0);
            UiKit.FixedSize(row, -1, 36);
        }

        void Say(string text) { toast = text; toastUntil = Time.unscaledTime + 8f; }

        void Inject(int i)
        {
            var spec = InjectCatalog.All[i];
            if (!cooldown.Ready(spec.Key, Time.unscaledTime)) return;
            cooldown.Start(spec.Key, Time.unscaledTime);
            var p = InjectCatalog.Params(spec.Key, severity, role);
            Say("enviando " + spec.Label + "...");
            sim.RequestInject(spec.Event, p, result => Say(spec.Label + ": " + result));
        }

        void ToggleDemo()
        {
            demo = !demo;
            hud.Locked = demo;
            captions.Enabled = demo;
            if (demo)
            {
                liteBefore = FxSettings.LiteManual;
                FxSettings.LiteManual = true; // demo: lite effects
                sim.RequestReset("S7_demo", 3, play: true);
                Say("modo demo: S7_demo, semilla 3, subtítulos activados");
            }
            else { FxSettings.LiteManual = liteBefore; Say("modo demo desactivado"); }
        }

        public void HandleKeys(bool typing)
        {
            if (typing) return;
            if (Input.GetKeyDown(KeyCode.RightBracket)) sim.SpeedUp();
            if (Input.GetKeyDown(KeyCode.LeftBracket)) sim.SlowDown();
            if (Input.GetKeyDown(KeyCode.E)) sim.JumpToNextEvent();
        }

        public void Refresh()
        {
            bool show = sim.HasRun;
            box.gameObject.SetActive(show);
            if (!show) return;
            bool live = !sim.Ingest.Finished;
            for (int i = 0; i < inject.Length; i++)
                inject[i].interactable = live && cooldown.Ready(InjectCatalog.All[i].Key, Time.unscaledTime);
            UiKit.SetButtonLabel(severityButton, "Severidad: " + InjectCatalog.SeverityLabels[severity]);
            UiKit.SetButtonLabel(roleButton, "Falta: " + InjectCatalog.Roles[role]);
            UiKit.SetButtonLabel(demoButton, "Modo demo: " + (demo ? "sí" : "no"));
            UiKit.Highlight(demoButton, demo);
            status.text = TmpSafe.Fit(hover.Length > 0 ? hover : Time.unscaledTime < toastUntil ? toast : "");
        }
    }
}
