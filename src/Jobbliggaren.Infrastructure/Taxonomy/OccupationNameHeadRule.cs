namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2367: how a JobTech occupation name is read into its heads, the parts that name the occupation
/// itself. A name lists alternatives ("Systemutvecklare/Programmerare"), and an alternative can carry a
/// qualifier after its head ("Projektledare, social inriktning"). The separator and the qualifier
/// openers come from the committed <c>occupation-head-rule.v1.json</c>, read by
/// <see cref="OccupationNameHeadRuleLoader"/>.
/// </summary>
internal sealed class OccupationNameHeadRule
{
    private readonly string _alternativeSeparator;
    private readonly bool _alternativeContinuesWhenLowercaseFollowsSeparator;
    private readonly string[] _qualifierOpeners;

    internal OccupationNameHeadRule(
        string alternativeSeparator,
        bool alternativeContinuesWhenLowercaseFollowsSeparator,
        IEnumerable<string> qualifierOpeners)
    {
        ArgumentException.ThrowIfNullOrEmpty(alternativeSeparator);

        _alternativeSeparator = alternativeSeparator;
        _alternativeContinuesWhenLowercaseFollowsSeparator = alternativeContinuesWhenLowercaseFollowsSeparator;
        _qualifierOpeners = [.. qualifierOpeners];

        if (Array.Exists(_qualifierOpeners, string.IsNullOrEmpty))
            throw new ArgumentException("A qualifier opener is empty.", nameof(qualifierOpeners));
    }

    /// <summary>
    /// The head of each alternative of <paramref name="label"/>, in the label's order: the alternative's
    /// text before its first qualifier opener, trimmed. An alternative with no text before its qualifier
    /// gives no head.
    /// </summary>
    internal IReadOnlyList<string> HeadsOf(string label)
    {
        var heads = new List<string>();
        var alternativeStart = 0;
        var searchFrom = 0;

        while (searchFrom <= label.Length)
        {
            var separatorAt = label.IndexOf(_alternativeSeparator, searchFrom, StringComparison.Ordinal);
            if (separatorAt < 0)
                break;

            var afterSeparator = separatorAt + _alternativeSeparator.Length;
            searchFrom = afterSeparator;

            // "camping/stugby" is one alternative that lists places, not two occupations.
            if (_alternativeContinuesWhenLowercaseFollowsSeparator
                && afterSeparator < label.Length
                && char.IsLower(label[afterSeparator]))
            {
                continue;
            }

            AddHead(heads, label.AsSpan(alternativeStart, separatorAt - alternativeStart));
            alternativeStart = afterSeparator;
        }

        AddHead(heads, label.AsSpan(alternativeStart));
        return heads;
    }

    private void AddHead(List<string> heads, ReadOnlySpan<char> alternative)
    {
        var headLength = alternative.Length;
        foreach (var opener in _qualifierOpeners)
        {
            var openerAt = alternative.IndexOf(opener, StringComparison.Ordinal);
            if (openerAt >= 0 && openerAt < headLength)
                headLength = openerAt;
        }

        var head = alternative[..headLength].Trim();
        if (!head.IsEmpty)
            heads.Add(head.ToString());
    }
}
