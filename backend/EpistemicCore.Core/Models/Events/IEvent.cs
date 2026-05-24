namespace EpistemicCore.Core.Models.Events;

public interface IEvent
{
    Guid EventId { get; }
    DateTime Timestamp { get; }
    ParticipantId SourceParticipant { get; }
}
