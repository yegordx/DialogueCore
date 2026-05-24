using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public sealed class UncertaintyPropagator(IExplainabilityTracer tracer) : IUncertaintyPropagator
{
    public EpistemicState Propagate(EpistemicState state, ParticipantId participant, Fact updatedFact)
    {
        if (!state.HasParticipant(participant))
            return state;

        var participantState = state.GetParticipant(participant);

        foreach (var layer in Enum.GetValues<EpistemicLayer>())
        {
            var dependents = participantState.GetFacts(layer)
                .Where(f => IsDependentOn(f, updatedFact, participant))
                .ToList();

            foreach (var dependent in dependents)
            {
                var downgraded = Downgrade(dependent.Confidence);
                if (downgraded == dependent.Confidence)
                    continue;

                tracer.LogEvent("UncertaintyPropagator",
                    $"Propagated uncertainty from '{updatedFact.Proposition.Id}' to '{dependent.Proposition.Id}': {dependent.Confidence}→{downgraded}");

                participantState.RemoveFact(layer, dependent);
                participantState.AddFact(layer, dependent with { Confidence = downgraded });
            }
        }

        return state;
    }

    private static bool IsDependentOn(Fact candidate, Fact source, ParticipantId participant)
    {
        if (candidate.Proposition.Id == source.Proposition.Id)
            return false;

        if (candidate.Source == FactSource.Inferred && candidate.ModalDepth.Contains(participant))
            return true;

        if (candidate.InferredFromId == source.Proposition.Id)
            return true;

        if (candidate.Proposition.Id.StartsWith(source.Proposition.Id, StringComparison.Ordinal))
            return true;

        return false;
    }

    private static ConfidenceLevel Downgrade(ConfidenceLevel level) => level switch
    {
        ConfidenceLevel.Certain  => ConfidenceLevel.Likely,
        ConfidenceLevel.Likely   => ConfidenceLevel.Unsure,
        ConfidenceLevel.Unsure   => ConfidenceLevel.Unlikely,
        ConfidenceLevel.Unlikely => ConfidenceLevel.Unlikely,
        _ => level
    };
}
