using Electoral.Core;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>Colors of the visual language (FRONTEND_SPEC section 5). One place so art can retune them.</summary>
    public static class VisualStyle
    {
        static Color C(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        public static readonly Color WaitVerification = C("#7FB2F0");
        public static readonly Color Verifying = C("#2F7FD8");
        public static readonly Color WaitBooth = C("#B59AF0");
        public static readonly Color InBooth = C("#7A4FD8");
        public static readonly Color WaitUrn = C("#6FD6C8");
        public static readonly Color InUrn = C("#1FA394");
        public static readonly Color Voted = C("#3DDC6B");
        public static readonly Color Abandoned = C("#E5484D");
        public static readonly Color InvalidDoc = C("#FF8A00");
        public static readonly Color Evacuated = C("#C9C9C9");
        public static readonly Color AbandonedQuake = C("#7A7A7A");

        public static readonly Color ResourceIdle = C("#5C6B73");
        public static readonly Color ResourceBusy = C("#FFB000");

        public static readonly Color BadgeSenior = C("#FFD60A");
        public static readonly Color BadgeMobility = C("#00D1FF");
        public static readonly Color BadgePregnant = C("#FF5CA8");
        public static readonly Color BadgeInfant = C("#FFFFFF");
        public static readonly Color BadgeOfficial = C("#2B2B2B");

        public static Color ForState(string state)
        {
            switch (state)
            {
                case VoterState.EsperandoVerificacion: return WaitVerification;
                case VoterState.Verificando: return Verifying;
                case VoterState.EsperandoMampara: return WaitBooth;
                case VoterState.EnMampara: return InBooth;
                case VoterState.EsperandoUrna: return WaitUrn;
                case VoterState.EnUrna: return InUrn;
                case VoterState.Finalizado: return Voted;
                case VoterState.Abandono: return Abandoned;
                case VoterState.DocumentoInvalido: return InvalidDoc;
                case VoterState.Evacuado: return Evacuated;
                case VoterState.AbandonoSismo: return AbandonedQuake;
                default: return Color.white;
            }
        }

        /// <summary>Legend rows: label and color. Used by the HUD.</summary>
        public static readonly (string label, Color color)[] Legend =
        {
            ("Waiting: verification", WaitVerification), ("Being verified", Verifying),
            ("Waiting: booth", WaitBooth), ("In booth", InBooth),
            ("Waiting: urn", WaitUrn), ("At the urn", InUrn),
            ("Voted", Voted), ("Abandoned", Abandoned), ("Invalid document", InvalidDoc),
            ("Evacuated (earthquake)", Evacuated), ("Left after earthquake", AbandonedQuake),
        };

        public static readonly (string label, Color color)[] Badges =
        {
            ("Senior", BadgeSenior), ("Mobility limited", BadgeMobility), ("Pregnant", BadgePregnant),
            ("With infant", BadgeInfant), ("Polling official", BadgeOfficial),
        };
    }
}
