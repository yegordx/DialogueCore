using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Pipeline;

public interface IResponseGenerator
{
    Task<string> GenerateAsync(
        DialoguePlan plan,
        EpistemicState state,
        ParticipantId systemParticipant,
        List<string> recentMessages,
        string userMessage,
        IReadOnlyList<DialogueGoal>? activeGoals = null);
}
