using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Layer toggles of the HUD (F1 section 8) and the automatic "lite mode" (F1 section 9): decorative effects are
    /// skipped when the frame time stays above 20 ms for 2 s, or when the user asks for it.
    /// </summary>
    public static class FxSettings
    {
        public static bool Shake = true;
        public static bool Messages = true, PatienceBars = false, LaneLabels = true, Trails = true, StateRings = true, LogPanel = true;
        public static bool LiteManual;
        public static bool LiteAuto { get; private set; }
        public static bool Lite => LiteManual || LiteAuto;

        static float slowFor, fastFor;

        /// <summary>Called once per frame by <see cref="V2Bootstrap"/>.</summary>
        public static void Tick(float unscaledDt)
        {
            if (unscaledDt > 0.020f) { slowFor += unscaledDt; fastFor = 0f; } else { fastFor += unscaledDt; slowFor = 0f; }
            if (!LiteAuto && slowFor >= 2f) LiteAuto = true;
            else if (LiteAuto && fastFor >= 6f) LiteAuto = false;
        }

        /// <summary>Fraction of real speed the effects run at: they shorten when the simulation is fast.</summary>
        public static float Scale(float simSpeed) => Mathf.Clamp(simSpeed / 10f, 1f, 6f);

        /// <summary>At 60x or more only icons over agents and the counters stay (F1 section 9).</summary>
        public static bool IconsOnly(float simSpeed) => simSpeed >= 60f || Lite;
    }
}
