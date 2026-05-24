using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Pipeline;

public sealed record TurnResult(
    EpistemicState UpdatedState,
    string SystemReply,
    DialoguePlan Plan,
    IReadOnlyList<TraceEntry> Trace
);
