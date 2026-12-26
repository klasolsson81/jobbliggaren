namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>#1665 — which matches a grant of the e-mail consent turned on in the periodic report.</summary>
public readonly record struct ReportMatchesTurnedOn(bool Top, bool Good);
