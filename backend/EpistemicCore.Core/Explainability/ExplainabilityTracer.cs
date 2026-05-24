namespace EpistemicCore.Core.Explainability;

public sealed class ExplainabilityTracer : IExplainabilityTracer
{
    private readonly List<TraceEntry> _entries = new();

    public void LogEvent(string step, string description, object? data = null) =>
        _entries.Add(new TraceEntry(step, description, data, DateTime.UtcNow));

    public IReadOnlyList<TraceEntry> GetTrace() => _entries;

    public void Clear() => _entries.Clear();
}
