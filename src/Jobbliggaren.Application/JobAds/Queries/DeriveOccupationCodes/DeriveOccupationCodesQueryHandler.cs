using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.DeriveOccupationCodes;

/// <summary>
/// Thin adapter over <see cref="IOccupationCodeDeriver"/> (mirrors
/// <c>ResolveTaxonomyLabelsQueryHandler</c>). No matching logic in the handler —
/// the deterministic derivation lives in the Infrastructure deriver. Its one caller sends the
/// latest role of the user's CV and preselects the answer, so what may not be proposed from a CV
/// is left out (<see cref="ProposableOccupations"/>).
/// </summary>
public sealed class DeriveOccupationCodesQueryHandler(IOccupationCodeDeriver deriver)
    : IQueryHandler<DeriveOccupationCodesQuery, OccupationDerivationResult>
{
    public async ValueTask<OccupationDerivationResult> Handle(
        DeriveOccupationCodesQuery query, CancellationToken cancellationToken)
    {
        var derived = await deriver.DeriveAsync(query.Title, cancellationToken);

        return derived with { Candidates = [.. derived.Candidates.Where(ProposableOccupations.MayPropose)] };
    }
}
