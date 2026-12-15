using System.Collections.Frozen;
using System.Globalization;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// The legal forms the sync never requests (ADR 0091 D11, widened by #2403 and by ADR 0198's
/// amendment of 2026-12-15). This is the constant's only home, and it is a reviewed constant, never
/// configuration: a setting could be widened to the forms it excludes.
///
/// <list type="bullet">
/// <item><c>10</c>, natural persons (sole traders). Their org.nr is the owner's personnummer.</item>
/// <item><c>21</c>, simple partnerships (enkla bolag), and <c>22</c>, shipping partnerships
/// (partrederier). Neither is a legal person, so GDPR recital 14 does not cover them, and a row's
/// name can be its members' own names.</item>
/// <item><c>91</c>, undivided estates of deceased persons. They are not employers, and their rows
/// can carry the contact details of living heirs.</item>
/// </list>
///
/// <para>
/// The source never requests a row-bearing path for them (<c>ScbAfrPaths</c>: an excluded form can
/// only become a <c>/count</c> path), and <see cref="ScbLegalEntityFilter"/> drops any row that
/// states one of them as its own legal form.
/// </para>
/// </summary>
internal static class ScbExcludedLegalForms
{
    public const string NaturalPersons = "10";
    public const string SimplePartnerships = "21";
    public const string ShippingPartnerships = "22";
    public const string UndividedEstates = "91";

    public static readonly FrozenSet<string> Codes = FrozenSet.ToFrozenSet(
        [NaturalPersons, SimplePartnerships, ShippingPartnerships, UndividedEstates],
        StringComparer.Ordinal);

    private static readonly FrozenSet<int> Numbers = Codes
        .Select(code => int.Parse(code, NumberStyles.None, CultureInfo.InvariantCulture))
        .ToFrozenSet();

    public static bool Contains(string? legalFormCode) =>
        int.TryParse(legalFormCode, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
        && Numbers.Contains(number);
}
