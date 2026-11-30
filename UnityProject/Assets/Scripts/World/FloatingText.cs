using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Pooled billboard texts for short-lived world annotations: thought bubbles ("42 > 25 min"), the "+12 electores"
    /// toast, evacuee decisions, retry clocks. Lifetime runs on effect time (shorter at high playback speeds).
    /// </summary>
    public sealed class FloatingText : MonoBehaviour
    {
        const int Size = 14;

        sealed class Item
        {
            public Transform Root; public TextMeshPro Text; public bool Alive; public double Born, Life;
            public Transform Follow; public Vector3 Offset; public bool Rise;
        }

        SimController sim;
        readonly Item[] items = new Item[Size];
        double fxClock;

        public void Init(SimController sim)
        {
            this.sim = sim;
            for (int i = 0; i < Size; i++)
            {
                var root = new GameObject("Float " + i).transform;
                root.SetParent(transform, false);
                root.gameObject.AddComponent<Billboard>();
                var t = WorldKit.Text(root, "Text", "", 5f, Color.white, Vector3.zero, width: 8, height: 1.2f);
                t.fontStyle = FontStyles.Bold; t.outlineWidth = 0.3f; t.outlineColor = new Color32(0, 0, 0, 255);
                items[i] = new Item { Root = root, Text = t };
                root.gameObject.SetActive(false);
            }
        }

        /// <summary>Shows <paramref name="text"/> at a point, or above <paramref name="follow"/> while it moves.</summary>
        public void Show(string text, Color color, Vector3 at, Transform follow = null, float lifeSeconds = 1.8f, bool rise = true, float size = 5f)
        {
            Item it = null;
            foreach (var x in items) if (!x.Alive) { it = x; break; }
            if (it == null) { it = items[0]; foreach (var x in items) if (x.Born < it.Born) it = x; }
            it.Alive = true; it.Born = fxClock; it.Life = lifeSeconds; it.Follow = follow; it.Rise = rise;
            it.Offset = follow != null ? Vector3.up * 2.6f : Vector3.zero;
            WorldKit.SetText(it.Text, text);
            it.Text.color = color; it.Text.fontSize = size;
            it.Root.position = follow != null ? follow.position + it.Offset : at;
            it.Root.gameObject.SetActive(true);
        }

        public void Clear() { foreach (var x in items) { x.Alive = false; x.Root.gameObject.SetActive(false); } }

        void Update()
        {
            fxClock += Time.unscaledDeltaTime * FxSettings.Scale(sim.Speed);
            foreach (var it in items)
            {
                if (!it.Alive) continue;
                double age = fxClock - it.Born;
                if (age >= it.Life) { it.Alive = false; it.Root.gameObject.SetActive(false); continue; }
                if (it.Follow != null && it.Follow.gameObject.activeInHierarchy) it.Root.position = it.Follow.position + it.Offset + Vector3.up * (it.Rise ? (float)age * 0.3f : 0f);
                else if (it.Rise) it.Root.position += Vector3.up * (0.3f * Time.unscaledDeltaTime);
                var c = it.Text.color; c.a = Mathf.Clamp01((float)((it.Life - age) / it.Life) * 2f); it.Text.color = c;
            }
        }
    }
}
