using Jobbliggaren.Application.Common.Abstractions;
using Mediator;

namespace Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource;

/// <summary>
/// The current user's latest CV import whose proposals can still be offered, or null when there is none
/// (#2369). Null is an ordinary answer and not an error: the endpoint returns it as 200 with a JSON
/// <c>null</c>. Intentionally NOT <c>IRequiresFieldEncryptionKey</c>: it reads no CV text.
/// </summary>
public sealed record GetCvProposalSourceQuery : IQuery<CvProposalSourceDto?>, IAuthenticatedRequest;
