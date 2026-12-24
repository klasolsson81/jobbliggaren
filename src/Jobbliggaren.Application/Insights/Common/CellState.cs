using System.Text.Json.Serialization;

namespace Jobbliggaren.Application.Insights.Common;

/// <summary>How a count is published (ADR 0212).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CellState>))]
public enum CellState
{
    /// <summary>The number itself; always at least ten.</summary>
    [JsonStringEnumMemberName("exact")]
    Exact,

    /// <summary>Zero to nine. Which of them is never told.</summary>
    [JsonStringEnumMemberName("belowThreshold")]
    BelowThreshold,

    /// <summary>At least ten, hidden because the number would reveal a smaller one.</summary>
    [JsonStringEnumMemberName("withheld")]
    Withheld,
}
