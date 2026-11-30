namespace Jobbliggaren.Application.JobAds.Abstractions;

/// <summary>
/// #2366 — which occupation group JobTech files an occupation name under. Only the labels query reads it, to
/// name a name's wider value in the Yrke dimension (ADR 0043 Amendment 2026-12-01). It is the classification,
/// never the search rule, which stays behind <see cref="IOccupationNameLineageProvider"/>.
/// </summary>
public interface IOccupationNameClassification
{
    /// <summary>The group the name is filed under, or <see langword="null"/> when none is known.</summary>
    string? GroupOf(string occupationNameConceptId);
}
