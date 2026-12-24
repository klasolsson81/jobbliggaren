namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The recipients whose followed companies' ads were all graded out tonight, so the next run does not build their
/// CV-derived profile again for the same answer. One instance serves the process and holds one night: a restart only
/// costs one more grading. A hit newer than the graded ones is graded.
/// </summary>
public sealed class HeldBackFollowers
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, DateTimeOffset> _newestGraded = [];
    private DateOnly _night;

    public bool Contains(DateOnly night, Guid userId, DateTimeOffset newestHit)
    {
        lock (_lock)
        {
            return _night == night && _newestGraded.TryGetValue(userId, out var graded) && newestHit <= graded;
        }
    }

    public void Add(DateOnly night, Guid userId, DateTimeOffset newestHit)
    {
        lock (_lock)
        {
            if (_night != night)
            {
                _newestGraded.Clear();
                _night = night;
            }

            _newestGraded[userId] = newestHit;
        }
    }
}
