using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jobbliggaren.Domain.Privacy;

/// <summary>
/// Redacts Swedish personal identity numbers from free text (ADR 0074 Invariant 1; CLAUDE.md §5).
/// Reuses the same detection as <see cref="PersonnummerScanner"/> (regex candidates gated by
/// <c>Personnummer.TryParse</c>'s strict date + Luhn check) and replaces each matched span with
/// its <c>Masked</c> form (every digit → <c>*</c>, separators kept) — so only REAL personnummer
/// are touched, never arbitrary digit runs. Deterministic, allocation-light, never throws.
///
/// <para>Used to harden CV-review evidence: a verdict's cited text-span may quote a slice of the
/// user's CV that contains a personnummer (the user wrote it there); this strips it before the
/// evidence can be logged/cached/persisted. Detection uses the GAP-AWARE scan
/// (<see cref="PersonnummerScanner.ScanWithGaps"/>), whose match spans point into the ORIGINAL
/// text INCLUDING any bridging gap — so a spaced/OCR-gapped or zero-width-gapped personnummer
/// INSIDE a single quoted snippet is masked too (#427 V1/V2), and the offsets still map correctly
/// because the span is masked in place.</para>
/// </summary>
public static partial class PersonnummerRedactor
{
    /// <summary>
    /// Returns <paramref name="text"/> with every detected personnummer/samordningsnummer replaced
    /// by its masked form. Returns the input unchanged when there is nothing to redact.
    /// </summary>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? string.Empty;

        var matches = PersonnummerScanner.ScanWithGaps(text);
        if (matches.Count == 0)
            return text;

        // Each masked form is length-preserving (Personnummer.MaskSpan keeps every non-digit),
        // so replacing right-to-left keeps the not-yet-processed offsets valid regardless.
        var buffer = new StringBuilder(text);
        foreach (var match in matches.OrderByDescending(m => m.StartOffset))
            buffer.Remove(match.StartOffset, match.Length).Insert(match.StartOffset, match.Masked);

        return buffer.ToString();
    }

    // The digits with at most one hyphen after each, and up to two columns before the last four.
    [GeneratedRegex(@"(?<!\d)(?:(?:\d-?){8}|(?:\d-?){6})(?:[\p{Zs}\t]-?){0,2}\d(?:-?\d){3}(?!-?\d)", RegexOptions.CultureInvariant)]
    private static partial Regex HyphenatedCandidateRegex();

    /// <summary>
    /// <see cref="Redact"/> for text cited from a CV that the import scan flagged. It also masks a personnummer with a
    /// hyphen anywhere among its digits, as in "1981-12-18-9876": the scan joins the digits around a Word file's
    /// non-breaking hyphens, and the text shows them (#2465). Only for a flagged CV, because telephone numbers and dates
    /// have the same shape.
    /// </summary>
    public static string RedactFlagged(string text)
    {
        var redacted = Redact(text);
        StringBuilder? buffer = null;
        Span<char> digits = stackalloc char[12];
        var start = 0;
        while (start < redacted.Length)
        {
            var candidates = HyphenatedCandidateRegex().EnumerateMatches(redacted, start);
            if (!candidates.MoveNext())
                break;

            var candidate = candidates.Current;
            var span = redacted.AsSpan(candidate.Index, candidate.Length);
            var length = 0;
            foreach (var c in span)
            {
                if (CharUnicodeInfo.GetDecimalDigitValue(c) >= 0)
                    digits[length++] = c;
            }

            // A rejected candidate must not hide a personnummer that starts inside it.
            if (!Personnummer.TryParse(digits[..length], out _))
            {
                start = candidate.Index + 1;
                continue;
            }

            buffer ??= new StringBuilder(redacted);
            buffer.Remove(candidate.Index, candidate.Length).Insert(candidate.Index, Personnummer.MaskSpan(span));
            start = candidate.Index + candidate.Length;
        }

        return buffer?.ToString() ?? redacted;
    }
}
