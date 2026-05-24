using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public interface IGoalGenerator
{
    Task<List<DialogueGoal>> GenerateGoalsAsync(
        string intentDescription,
        ParticipantId targetParticipant,
        IPredicateOntology ontology);
}
