namespace Jobbliggaren.Application.CompanyRegister.Abstractions;

/// <summary>
/// What one run learned about one legal form: SCB's own count for it and the rows the traversal
/// received. Both are national totals; neither is broken down further.
/// </summary>
/// <param name="Code">The legal form code, from SCB's code table.</param>
/// <param name="Count">SCB's <c>/count</c> for the form.</param>
/// <param name="RowsFetched">Rows received for the form, counted as sent (before any guard).</param>
public sealed record ScbLegalFormTally(string Code, int Count, int RowsFetched);

/// <summary>
/// Mutable recorder for one SCB population run (ADR 0091), written by
/// <see cref="IScbCompanyRegisterSource"/> while it traverses the register one legal form at a time and
/// read by the orchestrator afterwards. The source is the only component that knows whether the
/// extract is complete, and the orchestrator needs that verdict to decide whether the deregister sweep
/// may run.
///
/// <para>
/// <b>Why the latch is load-bearing:</b> the sweep marks companies absent from a fresh extract as
/// deregistered. A run that received only part of the register must never let the sweep flip the
/// rest. Every cause below latches <see cref="TruncatedOrErrored"/>, and nothing clears it: rows
/// already upserted stand, the sweep is skipped, and the next clean run corrects.
/// </para>
///
/// <para>Not thread-safe by design: the source issues one SCB call at a time.</para>
/// </summary>
public sealed class ScbSyncOutcome
{
    private readonly Dictionary<string, (int Count, int RowsFetched)> _legalForms =
        new(StringComparer.Ordinal);
    private readonly List<string> _legalFormOrder = [];
    private int _legalFormsTraversed;
    private int _pagesFetched;
    private int _totalRowsFetched;
    private int _reconciliationGaps;
    private int _failedLegalForms;
    private int _unreadableRows;
    private int _misroutedRows;
    private int? _stoppedByStatusCode;
    private bool _latched;

    /// <summary>Legal forms whose <c>/count</c> was read this run.</summary>
    public int LegalFormsCounted => _legalFormOrder.Count;

    /// <summary>Legal forms traversed to the last page this run.</summary>
    public int LegalFormsTraversed => _legalFormsTraversed;

    /// <summary>Pages received this run.</summary>
    public int PagesFetched => _pagesFetched;

    /// <summary>Rows received this run, counted as sent. One legal entity has one legal form, so a
    /// row is received once.</summary>
    public int TotalRowsFetched => _totalRowsFetched;

    /// <summary>
    /// True when the extract cannot be vouched for as complete. The orchestrator skips the deregister
    /// sweep whenever this is set. (A transport failure is handled differently: it throws out of
    /// <c>RefreshAsync</c> before the sweep is reached.)
    /// </summary>
    public bool TruncatedOrErrored => _latched;

    /// <summary>Traversed legal forms whose received row count differed from SCB's <c>/count</c>.</summary>
    public int ReconciliationGaps => _reconciliationGaps;

    /// <summary>Legal forms whose traversal stopped on a page SCB answered with a non-success
    /// status. Surfaced in the audit row (<c>FailedLegalFormCount</c>).</summary>
    public int FailedLegalFormCount => _failedLegalForms;

    /// <summary>Rows that carried no org.nr or no name. They still reach the ingest filter, which
    /// drops and counts them.</summary>
    public int UnreadableRows => _unreadableRows;

    /// <summary>Rows whose own legal form was not the form requested. They are dropped by the source
    /// and never reach the filter.</summary>
    public int MisroutedRows => _misroutedRows;

    /// <summary>
    /// The HTTP status that stopped the whole run (401, 403 or 429), or null. After such an answer the
    /// source makes no further SCB call in the run. Surfaced as its own sweep-skip reason, so a key
    /// that has lapsed is told apart from every other skipped sweep.
    /// </summary>
    public int? StoppedByStatusCode => _stoppedByStatusCode;

    /// <summary>Per legal form: SCB's count and the rows received, in the order the forms were
    /// counted.</summary>
    public IReadOnlyList<ScbLegalFormTally> LegalForms =>
        [.. _legalFormOrder.Select(code => new ScbLegalFormTally(
            code, _legalForms[code].Count, _legalForms[code].RowsFetched))];

    /// <summary>Records SCB's <c>/count</c> for one legal form.</summary>
    public void RecordLegalFormCounted(string legalFormCode, int count)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(legalFormCode);
        if (!_legalForms.ContainsKey(legalFormCode))
            _legalFormOrder.Add(legalFormCode);
        _legalForms[legalFormCode] = (count, 0);
    }

    /// <summary>Records one received page of a legal form and its row count as sent.</summary>
    public void RecordPageFetched(string legalFormCode, int rows)
    {
        var tally = Require(legalFormCode);
        _legalForms[legalFormCode] = (tally.Count, tally.RowsFetched + rows);
        _pagesFetched++;
        _totalRowsFetched += rows;
    }

    /// <summary>
    /// Records that a legal form was traversed to its last page, and reconciles it: the rows received
    /// must equal SCB's count for the form. Any difference latches the run. Returns false on a gap.
    /// </summary>
    public bool RecordLegalFormTraversed(string legalFormCode)
    {
        var tally = Require(legalFormCode);
        _legalFormsTraversed++;
        if (tally.Count == tally.RowsFetched)
            return true;

        _reconciliationGaps++;
        _latched = true;
        return false;
    }

    /// <summary>Records that a legal form's traversal stopped on a non-success page. Latches: the
    /// form's remaining rows are unfetched and must not be read as vanished.</summary>
    public void RecordLegalFormFailed()
    {
        _failedLegalForms++;
        _latched = true;
    }

    /// <summary>Records a row with no org.nr or no name. Latches: SCB's contract gives every row
    /// both, so a row without them means the response is not what this build reads.</summary>
    public void RecordUnreadableRow()
    {
        _unreadableRows++;
        _latched = true;
    }

    /// <summary>Records a row whose own legal form was not the one requested. Latches.</summary>
    public void RecordMisroutedRow()
    {
        _misroutedRows++;
        _latched = true;
    }

    /// <summary>Records the status (401, 403 or 429) that stopped the whole run. Latches.</summary>
    public void RecordStoppedByStatus(int statusCode)
    {
        _stoppedByStatusCode ??= statusCode;
        _latched = true;
    }

    /// <summary>
    /// Latches the run for a cause that has no counter of its own: a code table that is empty or
    /// unreadable, a response that does not have the documented shape, the legal forms' counts not
    /// summing to the register's total, or SCB's dataset date changing during the run.
    /// </summary>
    public void MarkTruncatedOrErrored() => _latched = true;

    private (int Count, int RowsFetched) Require(string legalFormCode) =>
        _legalForms.TryGetValue(legalFormCode, out var tally)
            ? tally
            : throw new InvalidOperationException(
                $"Legal form {legalFormCode} was not counted before it was traversed.");
}
