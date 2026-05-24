namespace EpistemicCore.Core.Models.Events;

public sealed record UncertaintyExpressionEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    Proposition TargetProposition,
    ConfidenceLevel NewConfidence
) : IEvent;
