namespace Jobbliggaren.Application.Insights.Common;

/// <summary>Reads the newest <see cref="JobMarketPublication"/> from memory (ADR 0211). No request reaches the database.</summary>
public interface IJobMarketPublicationReader
{
    /// <summary><see langword="null"/> when nothing is published: the first count is not done, or none has succeeded for so
    /// long that the figures no longer cover the newest weeks.</summary>
    JobMarketPublication? Current { get; }
}
