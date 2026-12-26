using System.Globalization;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Domain.Resumes;

/// <summary>
/// The one check for a personnummer in a profile link (#2356, ADR 0215). The reader that takes a link
/// out of a CV and the guard on every write both ask here, so neither can let through what the other
/// refuses.
///
/// <para>It is wider than the scan of running text on purpose. An address writes a date with any mark
/// between the parts, sets other numbers beside it, and hides a mark behind an escape, or an escape of an
/// escape. Refusing a link that held no personnummer costs little: the import leaves it as text.</para>
/// </summary>
public static class ProfileLinkScan
{
    private const int ShortForm = 10;
    private const int LongForm = 12;

    /// <summary>
    /// The link as written, and percent-decoded again and again until nothing changes. Each round makes it
    /// shorter, so a link within <see cref="PersonalInfo.MaxLinkLength"/> always comes to its end. A longer
    /// one is never saved, and is decoded once: its length is the sender's choice.
    /// </summary>
    public static IEnumerable<string> Readings(string link)
    {
        ArgumentNullException.ThrowIfNull(link);

        yield return link;
        var rounds = link.Length <= PersonalInfo.MaxLinkLength ? link.Length : 1;
        for (var (reading, round) = (link, 0); round < rounds; round++)
        {
            var decoded = Uri.UnescapeDataString(reading);
            if (decoded == reading)
                yield break;

            yield return reading = decoded;
        }
    }

    /// <summary>
    /// The first personnummer found in any of the link's <see cref="Readings"/>, or nothing. The match
    /// covers the whole link, because a decoded place in it has no offset in what was written, and its masked
    /// form is only stars, because the rest of a link is often a name.
    /// </summary>
    public static IReadOnlyList<PersonnummerMatch> FindPersonnummer(string link)
    {
        ArgumentNullException.ThrowIfNull(link);

        foreach (var reading in Readings(link))
        {
            if (KindIn(reading) is { } kind)
                return [PersonnummerMatch.Create(0, link.Length, kind, new string('*', link.Length))];
        }

        return [];
    }

    // Digit groups with anything but a letter between them are read together, every run of whole groups
    // that holds as many digits as a personnummer.
    private static PersonnummerKind? KindIn(string text)
    {
        var groups = new List<string>();
        for (var i = 0; i < text.Length;)
        {
            var start = i;
            while (i < text.Length && CharUnicodeInfo.GetDecimalDigitValue(text[i]) >= 0)
                i++;

            if (i > start)
            {
                groups.Add(text[start..i]);
                if (KindAtTheEndOf(groups) is { } kind)
                    return kind;

                continue;
            }

            if (char.IsLetter(text[i]))
                groups.Clear();

            i++;
        }

        return null;
    }

    private static PersonnummerKind? KindAtTheEndOf(List<string> groups)
    {
        var digits = string.Empty;
        for (var i = groups.Count - 1; i >= 0 && digits.Length + groups[i].Length <= LongForm; i--)
        {
            digits = groups[i] + digits;
            if (digits.Length is ShortForm or LongForm && Personnummer.TryParse(digits, out var found))
                return found.Kind;
        }

        return null;
    }
}
