using System.Collections.Generic;
using System.Globalization;

namespace BlackThunder.GeoSystem.Gdl
{
    // Writes the parts of sentences.
    internal static class GdlText
    {
        public static string Write(IEnumerable<GdlTerm> terms) => string.Join(", ", terms);

        // Reading it gives exactly the same number. Sentences have no exponents, so all digits are written.
        public static string Write(float number)
        {
            var text = number.ToString("R", CultureInfo.InvariantCulture);
            var end = text.IndexOf('E');
            if (end < 0) return text;

            var sign = text[0] == '-' ? "-" : "";
            var digits = text.Substring(sign.Length, end - sign.Length).Replace(".", "");
            // The point stands behind the first digit before the exponent moves it.
            var point = 1 + int.Parse(text.Substring(end + 1), NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (point <= 0) return $"{sign}0.{new string('0', -point)}{digits}";

            return sign + (point < digits.Length ? digits.Insert(point, ".") : digits.PadRight(point, '0'));
        }
    }
}
