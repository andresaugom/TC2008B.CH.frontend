using System.Collections;
using System.Collections.Generic;
using System.Text;
using Electoral.Core;
using Electoral.State;
using Electoral.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Electoral.UI
{
    /// <summary>
    /// Agent inspector (F1 section 8): state, attributes and the last decisions with their perceived inputs, from
    /// GET /sim/agent/{kind}/{id}, refreshed every 2 s while open. The text itself is <see cref="InspectorText"/>.
    /// </summary>
    public sealed class InspectorPanel
    {
        readonly SimController sim;
        readonly AgentPicker picker;
        readonly CameraRig rig;
        readonly RectTransform box;
        readonly TextMeshProUGUI body;
        string key;
        JObject data;
        string error;
        float nextFetch;
        bool fetching;
        string shown;
        readonly StringBuilder sb = new StringBuilder(512);

        public InspectorPanel(RectTransform root, SimController sim, AgentPicker picker, CameraRig rig)
        {
            this.sim = sim; this.picker = picker; this.rig = rig;
            box = UiKit.Box(root, "Inspector", UiKit.Panel);
            UiKit.Anchor(box, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(384, 124), new Vector2(520, 0));
            UiKit.Vertical(box, 6, 12, fitHeight: true);
            var head = UiKit.Rect(box, "Head");
            UiKit.Horizontal(head, 8, 0);
            UiKit.FixedSize(head, -1, 40);
            var title = UiKit.Label(head, "<b>INSPECTOR</b>", 22f, TextAlignmentOptions.MidlineLeft, UiKit.TextDim, "Title");
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            UiKit.Button(head, "Seguir", () => { var t = picker.Target; if (t != null) rig.Follow(t); }, 96, 36, 18);
            UiKit.Button(head, "X", () => picker.Clear(), 44, 36, 18);
            body = UiKit.Label(box, "", 19f, TextAlignmentOptions.TopLeft, null, "Body");
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Overflow;
            UiKit.FixedSize(body, -1, 250);
            box.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (!picker.Has) { key = null; box.gameObject.SetActive(false); return; }
            box.gameObject.SetActive(true);
            string k = picker.Kind + ":" + picker.Id;
            if (k != key) { key = k; data = null; error = null; nextFetch = 0f; shown = null; }
            if (Time.unscaledTime >= nextFetch && !fetching && sim.Connected)
            {
                nextFetch = Time.unscaledTime + 2f;
                fetching = true;
                sim.StartCoroutine(Fetch(picker.Kind, picker.Id, k));
            }
            sb.Clear();
            if (data != null)
            {
                foreach (var l in InspectorText.Summary(data)) sb.AppendLine(l);
                sb.AppendLine();
                sb.AppendLine("<b>Últimas decisiones</b>");
                var dec = InspectorText.Decisions(data, 8);
                if (dec.Count == 0) sb.AppendLine("  (ninguna todavía)");
                foreach (var d in dec) sb.AppendLine("  " + d);
            }
            else sb.AppendLine(error != null ? $"{picker.Kind} {picker.Id}: {error}" : "Cargando...");
            var text = TmpSafe.Fit(sb.ToString());
            if (text != shown) { shown = text; body.text = text; }
        }

        IEnumerator Fetch(string kind, int id, string forKey)
        {
            JObject result = null; string err = null;
            yield return sim.Api.Agent(kind, id, r => result = r, f => err = f.Status == 404 ? "sin datos (aún no existe)" : f.ToString());
            fetching = false;
            if (forKey != key) yield break;
            if (result != null) { data = result; error = null; } else error = err;
        }
    }
}
