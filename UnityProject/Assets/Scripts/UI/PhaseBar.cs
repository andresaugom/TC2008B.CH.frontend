using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// Segmented phase bar (F2 section 2): Instalación → Votación → Cierre → Escrutinio → Acta → PREP → Fin, the current one
    /// highlighted with a pulsing marker, the time spent in it and, during the installation, how many board posts are
    /// staffed. Driven by <see cref="StationModel.PhaseNow"/> (the last phase event), so a replay reaches the same phase.
    /// </summary>
    public sealed class PhaseBar
    {
        readonly SimController sim;
        readonly Image[] seg = new Image[Phase.Order.Length];
        readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[Phase.Order.Length];
        readonly Image marker;
        readonly TextMeshProUGUI info;
        readonly RectTransform box;
        static readonly Color Idle = new Color(0.16f, 0.18f, 0.22f, 0.9f), Done = new Color(0.20f, 0.45f, 0.30f, 0.9f), Now = new Color(0.24f, 0.55f, 0.95f, 1f);

        public PhaseBar(RectTransform root, SimController sim)
        {
            this.sim = sim;
            box = UiKit.Rect(root, "PhaseBar");
            UiKit.Anchor(box, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(980, 84));
            var row = UiKit.Rect(box, "Segments");
            UiKit.Anchor(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, 40));
            UiKit.Horizontal(row, 3, 0).childForceExpandWidth = true;
            for (int i = 0; i < seg.Length; i++)
            {
                var b = UiKit.Box(row, "Seg " + Phase.Order[i], Idle);
                seg[i] = b.GetComponent<Image>();
                labels[i] = UiKit.Label(b, Narrator.PhaseLabel(Phase.Order[i]), 20f, TextAlignmentOptions.Center, null, "Label");
                var r = labels[i].rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                b.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
            var m = UiKit.Box(box, "Marker", Color.white);
            marker = m.GetComponent<Image>();
            marker.raycastTarget = false;
            info = UiKit.Label(box, "", 19f, TextAlignmentOptions.Center, UiKit.TextDim, "Info");
            var ir = info.rectTransform; ir.anchorMin = new Vector2(0, 0); ir.anchorMax = new Vector2(1, 0); ir.pivot = new Vector2(0.5f, 0);
            ir.anchoredPosition = new Vector2(0, 2); ir.sizeDelta = new Vector2(0, 30);
        }

        public void Refresh()
        {
            bool on = sim.HasRun;
            box.gameObject.SetActive(on);
            if (!on) return;
            var m = sim.Display;
            string phase = m.PhaseNow;
            var segs = PhaseBarLogic.Build(phase);
            for (int i = 0; i < seg.Length; i++)
            {
                seg[i].color = segs[i].Current ? Now : segs[i].Done ? Done : Idle;
                labels[i].fontStyle = segs[i].Current ? FontStyles.Bold : FontStyles.Normal;
            }
            int cur = System.Array.IndexOf(Phase.Order, phase);
            marker.gameObject.SetActive(cur >= 0);
            if (cur >= 0)
            {
                var rt = marker.rectTransform;
                float w = box.rect.width / seg.Length;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 1);
                rt.sizeDelta = new Vector2(w * (0.55f + 0.2f * Mathf.Sin(Time.unscaledTime * 5f)), 5f);
                rt.anchoredPosition = new Vector2(w * (cur + 0.5f), -42);
            }
            int inPhase = PhaseBarLogic.ElapsedInPhase(m, (int)sim.DisplayTime);
            string text = $"{Narrator.PhaseLabel(phase)} · {inPhase / 3600}h {inPhase / 60 % 60:00}m en esta fase";
            if (phase == Phase.Installing && m.HasOfficials)
            {
                var (staffed, total, missing) = PhaseBarLogic.Staffing(m);
                text += $" · puestos {staffed}/{total}" + (missing.Count > 0 ? " (faltan: " + string.Join(", ", missing) + ")" : "");
            }
            info.text = TmpSafe.Fit(text);
        }
    }
}
