namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;

/// <summary>What the CSV query answers. A closed union, so the endpoint maps it by type.</summary>
public abstract record JobMarketCsvAnswer
{
    private JobMarketCsvAnswer()
    {
    }

    /// <param name="Content">The whole file, byte order mark included.</param>
    public sealed record Available(ReadOnlyMemory<byte> Content, string FileName) : JobMarketCsvAnswer;

    public sealed record NoSuchFigure : JobMarketCsvAnswer;

    /// <summary>Nothing is published right now.</summary>
    public sealed record Unavailable : JobMarketCsvAnswer;
}
