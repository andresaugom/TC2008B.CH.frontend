using System;
using System.Collections.Generic;
using Electoral.Core;
using TMPro;
using UnityEngine;

namespace Electoral.UI.Charts
{
    /// <summary>Horizontal bars with the label and the value written directly on each bar (no legend to decode).</summary>
    public sealed class BarsView
    {
        public readonly ChartView View;
        readonly TextMeshProUGUI[] labels;
        readonly TextMeshProUGUI[] values;

        public BarsView(Transform parent, string name, int maxRows)
        {
            View = new ChartView(parent, name, Mathf.Max(60, maxRows * 26 + 8), axes: false);
            labels = new TextMeshProUGUI[maxRows]; values = new TextMeshProUGUI[maxRows];
            for (int i = 0; i < maxRows; i++)
            {
                labels[i] = Row(View.Plot, TextAlignmentOptions.MidlineLeft, 6f);
                values[i] = Row(View.Plot, TextAlignmentOptions.MidlineRight, -6f);
            }
        }

        TextMeshProUGUI Row(RectTransform plot, TextAlignmentOptions align, float pad)
        {
            var t = UiKit.Label(plot, "", 15f, align, Color.white, "Row");
            t.fontStyle = FontStyles.Bold;
            var r = t.rectTransform; r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(-10, 20);
            return t;
        }

        public void Show(IList<(string label, double value)> data, Func<double, string> fmt, double? fixedMax = null)
        {
            var plot = BarPlot.Build(data, fixedMax);
            if (data.Count == 0) { View.ShowEmpty("sin datos"); foreach (var l in labels) l.gameObject.SetActive(false); foreach (var l in values) l.gameObject.SetActive(false); return; }
            View.Show(plot.Mesh, null, null);
            for (int i = 0; i < labels.Length; i++)
            {
                bool on = i < plot.Rows.Count;
                labels[i].gameObject.SetActive(on); values[i].gameObject.SetActive(on);
                if (!on) continue;
                float cy = (plot.Rows[i].y0 + plot.Rows[i].y1) / 2f;
                foreach (var t in new[] { labels[i], values[i] }) { var r = t.rectTransform; r.anchorMin = new Vector2(0, cy); r.anchorMax = new Vector2(1, cy); r.anchoredPosition = Vector2.zero; }
                labels[i].text = TmpSafe.Fit(plot.Rows[i].label);
                values[i].text = TmpSafe.Fit(fmt != null ? fmt(plot.Rows[i].value) : Axis.Format(plot.Rows[i].value));
            }
        }
    }
}
