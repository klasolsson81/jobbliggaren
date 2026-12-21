using Jobbliggaren.Application.Common.Auditing;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// Which stored rows a set file names (ADR 0198, Amendment 2026-12-15 (2)). The kind alone decides
/// how the export selects, what a line of the file may look like, and the ground the deletion's
/// audit row states, so no two inputs can disagree about them.
/// </summary>
public enum CompanyRegisterSetKind
{
    /// <summary>The rows of legal forms 21 and 22, stored before the sync stopped fetching them.</summary>
    LegalForms21And22,

    /// <summary>The rows whose organisation number begins with 1, the group number the numbering
    /// gives estates, that no run since 2026-07-11 has delivered.</summary>
    OrgNrBeginningWith1,
}

/// <summary>What follows from a kind inside the Purge.</summary>
internal static class CompanyRegisterSetKindRules
{
    /// <summary>The group number of <see cref="CompanyRegisterSetKind.OrgNrBeginningWith1"/>. A
    /// constant of the code and of the statements' text, never an input.</summary>
    internal const char EstateGroupNumber = '1';

    /// <summary>Every line of the one kind begins with the group number, and no line of the other
    /// does: a file is of exactly one kind.</summary>
    internal static bool Admits(this CompanyRegisterSetKind kind, string organizationNumber) =>
        kind switch
        {
            CompanyRegisterSetKind.LegalForms21And22 => organizationNumber[0] != EstateGroupNumber,
            CompanyRegisterSetKind.OrgNrBeginningWith1 => organizationNumber[0] == EstateGroupNumber,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    internal static string Ground(this CompanyRegisterSetKind kind) =>
        kind switch
        {
            CompanyRegisterSetKind.LegalForms21And22 => CompanyRegisterRowsDeleted.GroundLegalForms21And22,
            CompanyRegisterSetKind.OrgNrBeginningWith1 => CompanyRegisterRowsDeleted.GroundOrgNrBeginningWith1,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}
