using System.Collections.Generic;
using System.Text;

namespace Electoral.Core
{
    /// <summary>
    /// The default TextMeshPro font (Liberation Sans SDF, static) covers Latin text only; any other glyph shows as a
    /// square. The logic layer uses nice Unicode icons; views pass every string through <see cref="Fit"/>.
    /// </summary>
    public static class TmpSafe
    {
        static readonly Dictionary<char, string> Map = new Dictionary<char, string>
        {
            ['→'] = "->", ['←'] = "<-", ['↑'] = "^", ['↓'] = "v", ['…'] = "...", ['—'] = "-", ['–'] = "-",
            ['☕'] = "Z", ['⚠'] = "!", ['✓'] = "ok", ['♥'] = "<3", ['⏱'] = "min", ['⛔'] = "X", ['✎'] = "#", ['●'] = "o",
            ['⚙'] = "*", ['⇱'] = "<", ['⇪'] = ">>", ['↺'] = "<<", ['▤'] = "[]", ['▲'] = "^", ['✕'] = "x", ['≥'] = ">=", ['≤'] = "<=",
            ['“'] = "\"", ['”'] = "\"", ['‘'] = "'", ['’'] = "'", ['•'] = "*",
        };

        /// <summary>Latin-1 and Latin Extended are kept (¿ ¡ é ñ · ×); everything else is mapped or becomes '?'.</summary>
        public static string Fit(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            StringBuilder sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < 0x250) { sb?.Append(c); continue; }
                if (sb == null) { sb = new StringBuilder(s.Length + 8); sb.Append(s, 0, i); }
                sb.Append(Map.TryGetValue(c, out var r) ? r : "?");
            }
            return sb == null ? s : sb.ToString();
        }
    }
}
