using System.Text;
using Jobbliggaren.Domain.CompanyWatches;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// A set of organisation numbers read from a set file: the key stored rows of
/// <c>company_register</c> are measured and deleted by (ADR 0198, Amendment 2026-12-15 (2)). A set
/// file is handled as personal data, so nothing of it is ever printed: <see cref="ToString"/> names
/// a count, and a file that is refused is refused whole, with a count of its bad lines and none of
/// their text.
///
/// <para>The format is one ten-digit organisation number per line, every line ended by a line feed,
/// in ascending ordinal order (which also makes them unique), in UTF-8 without a byte order mark,
/// with no header and nothing else. Every line must also fit the file's kind
/// (<see cref="CompanyRegisterSetKindRules.Admits"/>), so one kind's file cannot be given as the
/// other's. The export writes the file and reads it back through <see cref="Parse"/>, the same
/// reader the measurement and the deletion use.</para>
/// </summary>
internal sealed class CompanyRegisterSet
{
    /// <summary>A set file larger than this is not read. The measured sets are under 100 kB.</summary>
    internal const long MaxFileBytes = 4 * 1024 * 1024;

    // Strict in both directions: no byte order mark is written, and a byte that is not UTF-8 is
    // refused instead of replaced.
    internal static readonly Encoding FileEncoding =
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private const int OrganizationNumberLength = 10;

    private CompanyRegisterSet(string[] organizationNumbers) => OrganizationNumbers = organizationNumbers;

    internal string[] OrganizationNumbers { get; }

    public int Count => OrganizationNumbers.Length;

    /// <summary>
    /// Reads the set file at <paramref name="path"/>. <paramref name="size"/> is the number of lines
    /// the caller states the file has; a file with any other number is refused, so a copy cut short
    /// on its way to another machine cannot pass for the whole set.
    /// </summary>
    internal static CompanyRegisterSetRead Read(string path, int size, CompanyRegisterSetKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (new FileInfo(path).Length > MaxFileBytes)
            return CompanyRegisterSetRead.Refused(badLines: 0);

        // The bytes are decoded here and not by File.ReadAllText, which strips a byte order mark
        // before the parser can refuse it.
        try
        {
            return Parse(FileEncoding.GetString(File.ReadAllBytes(path)), size, kind);
        }
        catch (DecoderFallbackException)
        {
            return CompanyRegisterSetRead.Refused(badLines: 0);
        }
    }

    internal static CompanyRegisterSetRead Parse(string content, int size, CompanyRegisterSetKind kind)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (size < 1 || content.Length == 0 || content[^1] != '\n')
            return CompanyRegisterSetRead.Refused(badLines: 0);

        var lines = content[..^1].Split('\n');
        var badLines = 0;
        string? previous = null;
        foreach (var line in lines)
        {
            if (!IsLegalEntityOrganizationNumber(line)
                || !kind.Admits(line)
                || (previous is not null && string.CompareOrdinal(previous, line) >= 0))
            {
                badLines++;
            }

            previous = line;
        }

        return badLines > 0 || lines.Length != size
            ? CompanyRegisterSetRead.Refused(badLines)
            : new CompanyRegisterSetRead(new CompanyRegisterSet(lines), BadLines: 0);
    }

    /// <summary>The file text for <paramref name="organizationNumbers"/>, in the order
    /// <see cref="Parse"/> requires. The order is made here with the comparer the parser uses, and
    /// never taken from the database, whose ordering follows the column's collation.</summary>
    internal static string Format(IEnumerable<string> organizationNumbers)
    {
        ArgumentNullException.ThrowIfNull(organizationNumbers);
        var sorted = organizationNumbers.ToArray();
        Array.Sort(sorted, StringComparer.Ordinal);
        return string.Concat(sorted.Select(organizationNumber => organizationNumber + "\n"));
    }

    private static bool IsLegalEntityOrganizationNumber(string line)
    {
        if (line.Length != OrganizationNumberLength || !line.All(char.IsAsciiDigit))
            return false;

        var created = OrganizationNumber.Create(line);
        return created.IsSuccess && !created.Value.IsPersonnummerShaped();
    }

    public override string ToString() => $"CompanyRegisterSet({Count} organisation numbers, redacted)";
}

/// <summary>What reading a set file gave: the set, or a refusal with the number of lines that are
/// not an organisation number of the file's kind in ascending order. A refusal never carries a
/// line.</summary>
internal readonly record struct CompanyRegisterSetRead(CompanyRegisterSet? Set, int BadLines)
{
    internal static CompanyRegisterSetRead Refused(int badLines) => new(Set: null, badLines);
}
