using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public sealed record DialogueGoal(
    ParticipantId TargetParticipant,
    Proposition TargetProposition,
    EpistemicLayer RequiredLayer,
    EpistemicFormula? FormalCondition = null)
{
    public bool IsAchieved { get; set; }
}
