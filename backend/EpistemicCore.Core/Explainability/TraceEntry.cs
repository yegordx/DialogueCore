namespace EpistemicCore.Core.Explainability;

public sealed record TraceEntry(
    string Step,
    string Description,
    object? Data,
    DateTime Timestamp
);
