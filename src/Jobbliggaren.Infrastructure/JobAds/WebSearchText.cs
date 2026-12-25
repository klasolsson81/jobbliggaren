using System.Text.RegularExpressions;

namespace Jobbliggaren.Infrastructure.JobAds;

/// <summary>
/// #2147 (ADR 0167) — a positive search text as <c>websearch_to_tsquery</c> may read it. Only a
/// token-initial dash excludes, and the parser has already taken those out. websearch reads one more dash
/// as NOT: one inside a word that stands where it expects an operand, so <c>i(-deltid</c> became
/// <c>!'deltid'</c>, every ad but the ones the word finds.
/// </summary>
internal static partial class WebSearchText
{
    /// <summary>
    /// Drops every dash run that stands where websearch expects an operand: at the start, or after
    /// whitespace, a quote or an operator it skips (<c>! &amp; | ( ) &lt;</c>, PostgreSQL's
    /// <c>ISOPERATOR</c>). Every other dash is part of a word and stays. The set rests on PostgreSQL's lexer,
    /// so <c>PositiveTermTsQueryTests</c> holds it against the real server.
    /// </summary>
    public static string WithoutNegation(string text) => OperandPositionDashes().Replace(text, string.Empty);

    [GeneratedRegex("""(?<=^|[\s!&|()<"])-+""", RegexOptions.CultureInvariant)]
    private static partial Regex OperandPositionDashes();
}
