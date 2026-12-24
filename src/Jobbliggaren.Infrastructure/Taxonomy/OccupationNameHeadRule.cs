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
    internal IReadOnlyList<string> HeadsOf(string label) =>
        [.. AlternativesOf(label).Select(HeadOf).Where(head => head.Length > 0)];

    /// <summary>
    /// <paramref name="label"/> without the alternatives that say an occupation <paramref name="leftOut"/>
    /// answers true for, or null where none is left. An alternative says the longest known name it is, or
    /// begins with before a qualifier: "Handläggare, intresseorganisation, vikarie" says "Handläggare,
    /// intresseorganisation", and "Organisationschef, kommun" says itself and not "Organisationschef".
    /// </summary>
    /// <param name="label">The text to read.</param>
    /// <param name="leftOut">Whether a name is left out, or null for what is no known name.</param>
    internal string? WithoutAlternatives(string label, Func<string, bool?> leftOut)
    {
        var alternatives = AlternativesOf(label);
        var rest = alternatives
            .Where(alternative => UpToEachQualifier(alternative).Select(leftOut).FirstOrDefault(known => known is not null) is not true)
            .ToList();
        if (rest.Count == alternatives.Count)
            return label;

        return rest.Count == 0 ? null : string.Join(_alternativeSeparator, rest);
    }

    private List<string> AlternativesOf(string label)
    {
        var alternatives = new List<string>();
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

            alternatives.Add(label[alternativeStart..separatorAt]);
            alternativeStart = afterSeparator;
        }

        alternatives.Add(label[alternativeStart..]);
        return alternatives;
    }

    // No occupation name is near this long. A line of a CV has no such limit, and reading every beginning of a
    // very long one would take time that grows with the square of its length.
    private const int MaxNameLength = 200;

    // Longest first: the whole alternative, and then what stands before each qualifier in it.
    private IEnumerable<string> UpToEachQualifier(string alternative)
    {
        var ends = new SortedSet<int> { alternative.Length };
        foreach (var opener in _qualifierOpeners)
        {
            for (var at = alternative.IndexOf(opener, StringComparison.Ordinal);
                at is >= 0 and <= MaxNameLength;
                at = alternative.IndexOf(opener, at + opener.Length, StringComparison.Ordinal))
            {
                ends.Add(at);
            }
        }

        return ends.Reverse().Select(end => alternative[..end].Trim());
    }

    private string HeadOf(string alternative)
    {
        var headLength = alternative.Length;
        foreach (var opener in _qualifierOpeners)
        {
            var openerAt = alternative.IndexOf(opener, StringComparison.Ordinal);
            if (openerAt >= 0 && openerAt < headLength)
                headLength = openerAt;
        }

        return alternative[..headLength].Trim();
    }
}
