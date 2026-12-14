using System.Collections.Frozen;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// The legal forms the register never holds (ADR 0091 D11, widened by #2403). This is the constant's
/// only home, and it is a reviewed constant, never configuration: a setting could be widened to the
/// forms it excludes.
///
/// <list type="bullet">
/// <item><c>10</c>, natural persons (sole traders). Their org.nr is the owner's personnummer.</item>
/// <item><c>91</c>, undivided estates of deceased persons. They are not employers, and their rows
/// can carry the contact details of living heirs.</item>
/// </list>
///
/// <para>
/// Both are excluded twice. The source never requests a row-bearing path for them
/// (<c>ScbAfrPaths</c>: an excluded form can only become a <c>/count</c> path), and
/// <see cref="ScbLegalEntityFilter"/> drops any row that states one of them as its own legal form.
/// The second guard is what catches an estate whose org.nr is not personnummer-shaped.
/// </para>
/// </summary>
internal static class ScbExcludedLegalForms
{
    public const string NaturalPersons = "10";
    public const string UndividedEstates = "91";

    public static readonly FrozenSet<string> Codes =
        FrozenSet.ToFrozenSet([NaturalPersons, UndividedEstates], StringComparer.Ordinal);

    public static bool Contains(string? legalFormCode) =>
        legalFormCode is not null && Codes.Contains(legalFormCode.Trim());
}
