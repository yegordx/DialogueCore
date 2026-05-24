using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Logic;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public sealed class FormalGoalChecker(IModelChecker modelChecker, IExplainabilityTracer tracer)
{
    public bool IsAchieved(EpistemicState state, DialogueGoal goal)
    {
        if (goal.FormalCondition is null)
            return CheckByProposition(state, goal);

        var result = modelChecker.CheckDetailed(state, goal.FormalCondition);
        tracer.LogEvent("FormalGoalChecker",
            $"Goal '{goal.TargetProposition.Id}': {goal.FormalCondition} = {result.Holds}");
        return result.Holds;
    }

    private static bool CheckByProposition(EpistemicState state, DialogueGoal goal)
    {
        if (!state.HasParticipant(goal.TargetParticipant)) return false;
        var facts = state.GetParticipant(goal.TargetParticipant).GetFacts(goal.RequiredLayer);
        return facts.Any(f =>
            f.Proposition.Id.Contains(goal.TargetProposition.Id, StringComparison.OrdinalIgnoreCase));
    }
}
