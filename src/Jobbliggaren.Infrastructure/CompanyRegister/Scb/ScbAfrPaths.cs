using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Scb;

/// <summary>
/// A legal form code as SCB's code table states it: one to four ASCII digits with no leading zero.
/// It becomes a path segment, so nothing else is accepted.
/// </summary>
internal sealed class ScbLegalFormCode
{
    private const int MaxLength = 4;

    private ScbLegalFormCode(string value) => Value = value;

    public string Value { get; }

    public bool IsExcluded => ScbExcludedLegalForms.Contains(Value);

    public static bool TryCreate(string? raw, [NotNullWhen(true)] out ScbLegalFormCode? code)
    {
        code = null;
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength || !trimmed.All(char.IsAsciiDigit))
            return false;
        if (trimmed.Length > 1 && trimmed[0] == '0')
            return false;

        code = new ScbLegalFormCode(trimmed);
        return true;
    }

    public override string ToString() => Value;
}

/// <summary>
/// A legal form whose rows this build fetches. It cannot be made from a code in
/// <see cref="ScbExcludedLegalForms"/>, and <see cref="ScbAfrPaths.LegalFormPage"/> takes nothing
/// else, so no row-bearing path can be built for an excluded form.
/// </summary>
internal sealed class ScbTraversedLegalForm
{
    private ScbTraversedLegalForm(ScbLegalFormCode code) => Code = code;

    public ScbLegalFormCode Code { get; }

    public static bool TryCreate(ScbLegalFormCode code, [NotNullWhen(true)] out ScbTraversedLegalForm? form)
    {
        ArgumentNullException.ThrowIfNull(code);
        form = code.IsExcluded ? null : new ScbTraversedLegalForm(code);
        return form is not null;
    }
}

/// <summary>
/// Every path the SCB client can send, relative to the versioned base URL. This is the whole
/// surface: SCB's API also lists the register unfiltered and by name, municipality, industry and
/// size, and returns single entities and workplaces, and none of those has a builder here. The
/// unfiltered register and the excluded legal forms have a count path and nothing else.
/// <c>ScbAfrPathsTests</c> pins the set.
/// </summary>
internal static class ScbAfrPaths
{
    public const string ApiInfo = "api-info";
    public const string LegalFormCodes = "kodtabeller/jurformkoder";
    public const string MunicipalityCodes = "kodtabeller/kommunkoder";

    /// <summary>The whole register's size. A count carries no row.</summary>
    public const string RegisterCount = "juridiskaenheter/count";

    /// <summary>One legal form's size. Valid for every code, the excluded ones included.</summary>
    public static string LegalFormCount(ScbLegalFormCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return $"juridiskaenheter/juridiskform/{code.Value}/count";
    }

    /// <summary>One page of one traversed legal form's rows.</summary>
    public static string LegalFormPage(ScbTraversedLegalForm form, int limit, int? cursorId)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var path = string.Create(CultureInfo.InvariantCulture,
            $"juridiskaenheter/juridiskform/{form.Code.Value}/full?limit={limit}");
        return cursorId is { } cursor
            ? string.Create(CultureInfo.InvariantCulture, $"{path}&cursorId={cursor}")
            : path;
    }
}
