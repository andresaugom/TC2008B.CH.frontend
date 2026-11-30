using System.Collections.Generic;
using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// The visible communication (F1 section 4): a speech bubble over the sender and a dashed arc to the receiver;
    /// broadcasts draw an outward ring pulse. <see cref="BubbleBudget"/> decides which messages get a bubble
    /// (at most six alive, repeated ones coalesced, important kinds first). Everything is pooled.
    /// </summary>
    public sealed class MessageLayer : MonoBehaviour
    {
        const int PoolSize = 8;

        sealed class Bubble
        {
            public Transform Root; public TextMeshPro Text; public LineRenderer Arc;
            public double Born; public bool Alive; public string Kind, Sender;
            public Vector3 From, To; public bool HasArc; public Transform Follow;
        }

        sealed class Pulse { public LineRenderer Line; public double Born; public Vector3 Center; public Color Color; public bool Alive; }

        SimController sim;
        StationProps props;
        VoterPool pool;
        OfficialLayer officials;
        readonly BubbleBudget budget = new BubbleBudget();
        readonly Bubble[] bubbles = new Bubble[PoolSize];
        readonly Pulse[] pulses = new Pulse[4];
        double fxClock;

        public int AliveBubbles { get { int n = 0; foreach (var b in bubbles) if (b.Alive) n++; return n; } }

        public void Init(SimController sim, StationProps props, VoterPool pool, OfficialLayer officials)
        {
            this.sim = sim; this.props = props; this.pool = pool; this.officials = officials;
            for (int i = 0; i < PoolSize; i++)
            {
                var root = new GameObject("Bubble " + i).transform;
                root.SetParent(transform, false);
                root.gameObject.AddComponent<Billboard>();
                var text = WorldKit.Text(root, "Text", "", 6f, Color.white, Vector3.zero, width: 8, height: 1.2f);
                text.fontStyle = FontStyles.Bold; text.outlineWidth = 0.3f; text.outlineColor = new Color32(0, 0, 0, 255);
                bubbles[i] = new Bubble { Root = root, Text = text, Arc = WorldKit.NewLine(transform, "Arc " + i, 0.12f) };
                root.gameObject.SetActive(false);
            }
            for (int i = 0; i < pulses.Length; i++)
            {
                var l = WorldKit.NewLine(transform, "Pulse " + i, 0.15f);
                l.loop = true; l.positionCount = 32;
                pulses[i] = new Pulse { Line = l };
            }
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Clear;
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Clear;
        }

        void Clear()
        {
            foreach (var b in bubbles) { b.Alive = false; b.Root.gameObject.SetActive(false); b.Arc.gameObject.SetActive(false); }
            foreach (var p in pulses) { p.Alive = false; p.Line.gameObject.SetActive(false); }
        }

        bool Locate(JTokenRef r, out Vector3 head)
        {
            head = default;
            switch (r.Kind)
            {
                case "official": return officials.TryPosition(r.Id, out head);
                case "voter":
                    if (pool.TryGet(r.Id, out var v)) { head = v.transform.position + Vector3.up * 2.3f; return true; }
                    return false;
                case "prep": head = props.Prep(0) + Vector3.up * 2.2f; return true;
                default: return false;
            }
        }

        struct JTokenRef { public string Kind; public int Id; }

        void OnEvent(SimEvent e)
        {
            if (e.type != EventKind.Message || !FxSettings.Messages) return;
            if (!MessageStyle.TryRef(e.from_ref, out var fk, out var fid)) return;
            string sender = fk + ":" + fid;
            if (!budget.TryShow(e.kind, sender, fxClock)) return;
            if (!Locate(new JTokenRef { Kind = fk, Id = fid }, out var from)) return;

            bool iconsOnly = FxSettings.IconsOnly(sim.Speed);
            var b = Take();
            b.Alive = true; b.Born = fxClock; b.Kind = e.kind; b.Sender = sender;
            string glyph = MessageStyle.Glyph(e.kind);
            WorldKit.SetText(b.Text, iconsOnly ? glyph : glyph + " " + Narrator.KindLabel(e.kind));
            var tone = WorldKit.Of(MessageStyle.ToneOf(e.kind));
            b.Text.color = tone;
            b.Root.position = from + Vector3.up * 0.4f;
            b.Root.gameObject.SetActive(true);

            b.HasArc = false;
            if (MessageStyle.IsBroadcast(e))
            {
                if (!iconsOnly) StartPulse(from - Vector3.up * 2.2f, tone);
            }
            else if (!iconsOnly && MessageStyle.TryRef(e.to_ref, out var tk, out var tid) && Locate(new JTokenRef { Kind = tk, Id = tid }, out var to))
            {
                b.HasArc = true; b.From = from; b.To = to;
                DrawArc(b, tone, 1f);
                b.Arc.gameObject.SetActive(true);
            }
            else b.Arc.gameObject.SetActive(false);
        }

        Bubble Take()
        {
            foreach (var b in bubbles) if (!b.Alive) return b;
            // pool exhausted (should not happen: the budget allows six, the pool has eight): reuse the oldest
            var oldest = bubbles[0];
            foreach (var b in bubbles) if (b.Born < oldest.Born) oldest = b;
            return oldest;
        }

        void StartPulse(Vector3 center, Color tone)
        {
            Pulse p = null;
            foreach (var x in pulses) if (!x.Alive) { p = x; break; }
            if (p == null) return;
            p.Alive = true; p.Born = fxClock; p.Center = center; p.Color = tone;
            p.Line.gameObject.SetActive(true);
        }

        static void DrawArc(Bubble b, Color tone, float alpha)
        {
            const int n = 14;
            var lr = b.Arc;
            if (lr.positionCount != n) lr.positionCount = n;
            float len = Vector3.Distance(b.From, b.To);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                var p = Vector3.Lerp(b.From, b.To, t);
                p.y += Mathf.Sin(t * Mathf.PI) * Mathf.Min(2.5f, 0.25f * len + 0.5f);
                lr.SetPosition(i, p);
            }
            var c = new Color(tone.r, tone.g, tone.b, alpha);
            lr.startColor = lr.endColor = c;
            lr.material.mainTextureScale = new Vector2(len * 2f, 1f);
        }

        void Update()
        {
            fxClock += Time.unscaledDeltaTime * FxSettings.Scale(sim.Speed);
            foreach (var b in bubbles)
            {
                if (!b.Alive) continue;
                double age = fxClock - b.Born;
                if (age >= BubbleBudget.Lifetime) { b.Alive = false; b.Root.gameObject.SetActive(false); b.Arc.gameObject.SetActive(false); continue; }
                float k = 1f - (float)(age / BubbleBudget.Lifetime);
                b.Root.position += Vector3.up * (0.4f * Time.unscaledDeltaTime);
                var c = b.Text.color; c.a = Mathf.Clamp01(k * 2f); b.Text.color = c;
                if (b.HasArc) { var ac = b.Arc.startColor; ac.a = k; b.Arc.startColor = b.Arc.endColor = ac; }
            }
            foreach (var p in pulses)
            {
                if (!p.Alive) continue;
                double age = fxClock - p.Born;
                if (age >= 1.5) { p.Alive = false; p.Line.gameObject.SetActive(false); continue; }
                float k = (float)(age / 1.5), r = Mathf.Lerp(0.6f, 7f, k);
                for (int i = 0; i < 32; i++)
                {
                    float a = i / 32f * Mathf.PI * 2f;
                    p.Line.SetPosition(i, p.Center + new Vector3(Mathf.Cos(a) * r, 0.1f, Mathf.Sin(a) * r));
                }
                var c = new Color(p.Color.r, p.Color.g, p.Color.b, 1f - k);
                p.Line.startColor = p.Line.endColor = c;
            }
        }
    }
}
