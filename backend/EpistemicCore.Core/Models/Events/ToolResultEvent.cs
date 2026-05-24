namespace EpistemicCore.Core.Models.Events;

// NOT IMPLEMENTED — stub for future tool use integration
public sealed record ToolResultEvent(
    Guid EventId,
    DateTime Timestamp,
    ParticipantId SourceParticipant,
    string ToolName,
    string Result
) : IEvent;
