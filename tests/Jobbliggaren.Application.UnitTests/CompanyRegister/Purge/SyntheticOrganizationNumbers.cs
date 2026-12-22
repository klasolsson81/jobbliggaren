using System.Globalization;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister.Purge;

/// <summary>
/// Ten-digit numbers that pass <c>OrganizationNumber.Create</c> and that no one holds: each ends in a
/// check digit that fails the Luhn sum every issued organisation number and personnummer passes, so
/// none of them can be a real one. The set file they are written into is personal data in production;
/// here it is invented.
/// </summary>
internal static class SyntheticOrganizationNumbers
{
    /// <summary>A legal-entity-shaped number (third digit 9) for <paramref name="serial"/>, ascending
    /// with it.</summary>
    internal static string Legal(int serial) => WithFailingCheckDigit("599" + Serial(serial));

    /// <summary>A legal-entity-shaped number of the estates' group (first digit 1, third digit 9).</summary>
    internal static string BeginningWith1(int serial) => WithFailingCheckDigit("199" + Serial(serial));

    /// <summary>A personnummer-shaped number (third digit 1), which the set file refuses.</summary>
    internal static string PersonnummerShaped(int serial) => WithFailingCheckDigit("551" + Serial(serial));

    /// <summary>A personnummer-shaped number that begins with 1 (third digit 1).</summary>
    internal static string PersonnummerShapedBeginningWith1(int serial) => WithFailingCheckDigit("191" + Serial(serial));

    internal static string[] Legal(int first, int count) =>
        [.. Enumerable.Range(first, count).Select(serial => Legal(serial))];

    private static string Serial(int serial)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(serial);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(serial, 999_999);
        return serial.ToString("D6", CultureInfo.InvariantCulture);
    }

    private static string WithFailingCheckDigit(string nineDigits)
    {
        var sum = 0;
        for (var i = 0; i < nineDigits.Length; i++)
        {
            var product = (nineDigits[i] - '0') * (i % 2 == 0 ? 2 : 1);
            sum += product > 9 ? product - 9 : product;
        }

        var luhn = (10 - (sum % 10)) % 10;
        return nineDigits + (char)('0' + ((luhn + 1) % 10));
    }
}
