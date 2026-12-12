using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ProjectZ.WpfCompatibility;

internal static class LinePathData
{
    internal sealed record Figure(PointF[] Points, bool Closed);

    static readonly Regex Token = new(@"\G([MLZ]|[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)\s*,?\s*",
        RegexOptions.CultureInvariant);

    internal static Figure[]? Parse(string data)
    {
        if (data.Length > 16_384) return null;
        data = data.Trim();
        var figures = new List<Figure>();
        var points = new List<PointF>();
        int index = 0;
        while (index < data.Length)
        {
            var token = Next();
            if (token == "Z")
            {
                if (points.Count < 2) return null;
                figures.Add(new(points.ToArray(), true));
                points.Clear();
                continue;
            }
            if (token == "M")
            {
                if (points.Count == 1) return null;
                if (points.Count > 1) figures.Add(new(points.ToArray(), false));
                points.Clear();
                token = Next();
            }
            else
            {
                if (points.Count == 0) return null;
                if (token == "L") token = Next();
            }
            if (!TryCoordinate(token, out var x) || !TryCoordinate(Next(), out var y)) return null;
            points.Add(new(x, y));
        }
        if (points.Count == 1) return null;
        if (points.Count > 1) figures.Add(new(points.ToArray(), false));
        return figures.Count == 0 ? null : figures.ToArray();

        string Next()
        {
            var match = Token.Match(data, index);
            if (!match.Success) return "";
            index += match.Length;
            return match.Groups[1].Value;
        }

        static bool TryCoordinate(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Math.Abs(value) <= 1_000_000;
    }
}
