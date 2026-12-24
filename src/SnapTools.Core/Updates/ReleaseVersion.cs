using System.Globalization;
using System.Text.RegularExpressions;

namespace SnapTools.Core.Updates;

/// <summary>Versión semántica ("1.2.0-alpha.1") con su orden: alpha.2 &lt; alpha.10 &lt; rc.1 &lt; la definitiva.</summary>
public sealed partial record ReleaseVersion(int Major, int Minor, int Patch, string Prerelease) : IComparable<ReleaseVersion>
{
    public bool IsPrerelease => Prerelease.Length > 0;

    /// <summary>Acepta la "v" de las etiquetas de git. Cualquier otra cosa devuelve null.</summary>
    public static ReleaseVersion? Parse(string? text)
    {
        if (text is not { Length: < 64 } || Pattern().Match(text) is not { Success: true } match) return null;
        return new ReleaseVersion(Number(1), Number(2), Number(3), match.Groups[4].Value);

        int Number(int group) => int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        int order = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (order != 0) return order;
        if (!IsPrerelease || !other.IsPrerelease) return other.IsPrerelease.CompareTo(IsPrerelease);

        string[] mine = Prerelease.Split('.'), theirs = other.Prerelease.Split('.');
        for (int i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
        {
            bool isNumber = int.TryParse(mine[i], CultureInfo.InvariantCulture, out int a), otherIsNumber = int.TryParse(theirs[i], CultureInfo.InvariantCulture, out int b);
            order = (isNumber, otherIsNumber) switch
            {
                (true, true) => a.CompareTo(b),
                (false, false) => string.CompareOrdinal(mine[i], theirs[i]),
                _ => otherIsNumber.CompareTo(isNumber), // los números van antes que las palabras
            };
            if (order != 0) return order;
        }
        return mine.Length.CompareTo(theirs.Length);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}{(IsPrerelease ? "-" + Prerelease : "")}");

    [GeneratedRegex(@"\Av?([0-9]{1,6})\.([0-9]{1,6})\.([0-9]{1,6})(?:-([0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*))?\z")]
    private static partial Regex Pattern();
}
