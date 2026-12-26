using System.Globalization;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The numbers that may be a personnummer in text a file holds beside the text that is read as the CV (#2556). Only
/// the digits are kept, and what may stand between them. Everything else in that text is dropped here.
/// </summary>
internal sealed partial class PersonnummerCandidates
{
    private const int DigitsInPersonnummer = 10;

    internal const int MaxKeptChars = 200_000;

    private readonly HashSet<string> _numbers = new(StringComparer.Ordinal);
    private int _keptChars;

    /// <summary>The text held more numbers than are kept.</summary>
    public bool IsFull { get; private set; }

    /// <summary>The numbers <paramref name="text"/> does not hold, each on a line of its own, so a number the file
    /// shows twice is counted once. A number that is only a part of a longer one there is not held by it: the scan
    /// does not find it there.</summary>
    public string NotIn(string text)
    {
        var held = Digits().Matches(text).Select(match => match.Value.TrimEnd()).ToHashSet(StringComparer.Ordinal);
        return string.Join('\n', _numbers.Where(number => !held.Contains(number)));
    }

    public void Keep(string? value)
    {
        // The address of a link again, which some programs write as its text too, and the number of the template Word
        // made the file from. Both can look like a personnummer.
        if (value is null || PhoneLink().IsMatch(value) || TemplateNumber().IsMatch(value))
            return;

        foreach (Match match in Digits().Matches(value))
        {
            var number = match.Value.TrimEnd();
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

    [GeneratedRegex(@"\Atel:[+\d().-]+\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PhoneLink();

    [GeneratedRegex(@"\AT[CMP]\d{8}999\d\z", RegexOptions.CultureInvariant)]
    private static partial Regex TemplateNumber();
}
