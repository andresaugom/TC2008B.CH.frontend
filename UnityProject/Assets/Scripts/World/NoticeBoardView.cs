using Electoral.Core;
using Electoral.State;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// The notice board (F1 section 6): the posted wait estimates with the age of the information, the open desks
    /// and a trend arrow, plus a banner line for broadcast messages. Text comes from the display model only.
    /// </summary>
    public sealed class NoticeBoardView : MonoBehaviour
    {
        SimController sim;
        TextMeshPro title, body, banner;
        GameObject frame;
        NoticeBoardDto previous;
        int lastBoardT = -2;
        float bannerLeft, nextRefresh;

        public Vector3 Anchor => StationProps.BoardCenter;

        public void Init(SimController sim)
        {
            this.sim = sim;
            frame = new GameObject("NoticeBoard");
            frame.transform.SetParent(transform, false);
            frame.transform.position = StationProps.BoardCenter;
            WorldKit.Prim(PrimitiveType.Cube, "Panel", frame.transform, Vector3.zero, new Vector3(9.6f, 3.6f, 0.15f), new Color(0.10f, 0.16f, 0.24f));
            WorldKit.Prim(PrimitiveType.Cube, "Frame", frame.transform, new Vector3(0, 0, 0.05f), new Vector3(9.9f, 3.9f, 0.08f), new Color(0.75f, 0.75f, 0.78f));
            WorldKit.Prim(PrimitiveType.Cube, "PoleL", frame.transform, new Vector3(-4.2f, -3.6f, 0.1f), new Vector3(0.15f, 3.6f, 0.15f), new Color(0.4f, 0.4f, 0.42f));
            WorldKit.Prim(PrimitiveType.Cube, "PoleR", frame.transform, new Vector3(4.2f, -3.6f, 0.1f), new Vector3(0.15f, 3.6f, 0.15f), new Color(0.4f, 0.4f, 0.42f));
            // text faces the camera at -Z; the panel is thin so the text sits just in front of it
            title = WorldKit.Text(frame.transform, "Title", "AVISO A LOS ELECTORES", 4.6f, new Color(1f, 0.85f, 0.3f), new Vector3(0, 1.4f, -0.1f), width: 9, height: 0.8f);
            body = WorldKit.Text(frame.transform, "Body", "", 3.6f, Color.white, new Vector3(0, 0.0f, -0.1f), width: 9, height: 2.4f);
            banner = WorldKit.Text(frame.transform, "Banner", "", 4f, new Color(1f, 0.45f, 0.4f), new Vector3(0, -1.45f, -0.1f), width: 9, height: 0.8f);
            sim.DisplayEvent += OnEvent;
            sim.SceneResync += Refresh;
            Refresh();
        }

        void OnDestroy()
        {
            if (sim == null) return;
            sim.DisplayEvent -= OnEvent;
            sim.SceneResync -= Refresh;
        }

        void OnEvent(SimEvent e)
        {
            if (e.type != EventKind.Message) return;
            if (e.kind == "ANNOUNCE_WAIT") Refresh();
            if (FxSettings.Messages && MessageStyle.IsBroadcast(e))
            {
                WorldKit.SetText(banner, MessageStyle.Glyph(e.kind) + " " + Narrator.KindLabel(e.kind));
                banner.color = WorldKit.Of(MessageStyle.ToneOf(e.kind));
                bannerLeft = 4f;
            }
        }

        void Update()
        {
            frame.SetActive(sim.HasRun && sim.Display.HasOfficials);
            if (bannerLeft > 0f) { bannerLeft -= Time.deltaTime * FxSettings.Scale(sim.Speed); if (bannerLeft <= 0f) WorldKit.SetText(banner, ""); }
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.5f; Refresh(); }
        }

        void Refresh()
        {
            if (sim == null || !sim.HasRun) return;
            var m = sim.Display;
            if (m.NoticeBoardT != lastBoardT)
            {
                if (lastBoardT >= 0) previous = new NoticeBoardDto { verification_s = m.NoticeBoard.verification_s };
                lastBoardT = m.NoticeBoardT;
            }
            var t = BoardText.From(m.NoticeBoard, m.NoticeBoardT, (int)sim.DisplayTime, previous);
            WorldKit.SetText(body, t.HasData
                ? $"Verificación: {t.Verification}   {t.Trend}\nMampara: {t.Booth}\nUrna: {t.Urn}\nMesas abiertas: {t.OpenDesks}   ({t.Age})"
                : "Espera estimada: sin aviso todavía");
        }
    }
}
