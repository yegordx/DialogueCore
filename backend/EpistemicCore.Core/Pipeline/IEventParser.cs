using EpistemicCore.Core.Models;
using EpistemicCore.Core.Models.Events;

namespace EpistemicCore.Core.Pipeline;

public interface IEventParser
{
    Task<List<IEvent>> ParseAsync(
        string userMessage,
        EpistemicState state,
        ParticipantId userParticipant,
        ParticipantId systemParticipant,
        IReadOnlyList<string>? activeGoalIds = null);
}
