using EpistemicCore.Core.Models;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.Core.Engine;

public interface IExplanationGenerator
{
    Task<EpistemicExplanation> GenerateAsync(
        EpistemicState state,
        ParticipantId participant,
        DialoguePlan? plan = null,
        IReadOnlyList<DialogueGoal>? goals = null);
}

public sealed record EpistemicExplanation(
    string Summary,
    string ReasoningChain,
    List<string> KeyFacts,
    List<string> Gaps,
    string ConfidenceAssessment);
