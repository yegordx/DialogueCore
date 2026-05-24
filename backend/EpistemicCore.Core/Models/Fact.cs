namespace EpistemicCore.Core.Models;

using EpistemicCore.Core.Logic;

public sealed record Fact(
    Proposition Proposition,
    FactSource Source,
    DateTime Timestamp,
    ConfidenceLevel Confidence,
    FactStatus Status,
    IReadOnlyList<ParticipantId> ModalDepth,
    string? InferredFromId = null,
    Predicate? StructuredPredicate = null,
    bool IsNegated = false,
    string? ConditionPropositionId = null);
