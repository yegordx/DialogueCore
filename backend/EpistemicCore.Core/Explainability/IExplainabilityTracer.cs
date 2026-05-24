namespace EpistemicCore.Core.Explainability;

public interface IExplainabilityTracer
{
    void LogEvent(string step, string description, object? data = null);

    IReadOnlyList<TraceEntry> GetTrace();

    void Clear();
}
