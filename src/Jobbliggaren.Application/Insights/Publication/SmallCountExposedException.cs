namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>
/// No publication of these counts keeps the promise of <see cref="SmallCellSuppression"/>. Nothing is published then, and
/// the previous figures stand.
/// </summary>
public sealed class SmallCountExposedException()
    : Exception("A number that is already decided tells more about a small count than its label does.");
