using System.Globalization;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The numbers that may be a personnummer in text a file holds beside the text that is read as the CV (#2556). Only
/// the digits are kept, and what may stand between them. Everything else in that text is dropped here.
/// </summary>
internal sealed partial class PersonnummerCandidates
{
    internal const int DigitsInPersonnummer = 10;

    internal const int MaxKeptChars = 200_000;

    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private int _keptChars;

    /// <summary>The text held more numbers than are kept.</summary>
    public bool IsFull { get; private set; }

    /// <summary>The numbers, each once and on a line of its own.</summary>
    public string Text => string.Join('\n', _numbers);

    public void Keep(string? value)
    {
        // The address of a link again, which some programs write as its text too, and the number of the template Word
        // made the file from. Both can look like a personnummer.
        if (IsFull || value is not { Length: >= DigitsInPersonnummer }
            || PhoneLink().IsMatch(value) || TemplateNumber().IsMatch(value))
            return;

        // One at a time: a text may hold millions of them.
        var text = MadeId().Replace(value, " x ");
        foreach (var match in Digits().EnumerateMatches(text))
        {
            if (match.Length < DigitsInPersonnummer)
                continue;

            var number = text.Substring(match.Index, match.Length).TrimEnd();
            if (number.Count(IsDigit) < DigitsInPersonnummer || !_numbers.Add(number))
                continue;

            _keptChars += number.Length;
            if (_keptChars <= MaxKeptChars)
                continue;

            IsFull = true;
            _numbers.Remove(number);
            return;
        }
    }

    private static bool IsDigit(char character) =>
        char.GetUnicodeCategory(character) == UnicodeCategory.DecimalDigitNumber;

    // Every character the scan reads as part of a personnummer or bridges inside one
    // (PersonnummerTextNormalizer), from the first digit on. What stands beside the run is no digit.
    [GeneratedRegex(@"\d[\d\p{Zs}\t\p{Cf}+\p{Pd}\u2212]*", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();

    // An id a program made: a GUID, or 32 hex digits or more in a row. A part of it may look like a personnummer.
    [GeneratedRegex(
        "(?<![0-9A-Fa-f])(?=[0-9-]{0,35}[A-Fa-f])(?:[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}|[0-9A-Fa-f]{32,})(?![0-9A-Fa-f])",
        RegexOptions.CultureInvariant)]
    private static partial Regex MadeId();

    [GeneratedRegex(@"\Atel:[+\d().-]+\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PhoneLink();

    [GeneratedRegex(@"\AT[CMP]\d{8}999\d\z", RegexOptions.CultureInvariant)]
    private static partial Regex TemplateNumber();
}
