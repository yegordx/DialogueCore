using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public sealed class CommonKnowledgeTracker(IExplainabilityTracer tracer) : ICommonKnowledgeTracker
{
    private const int MaxIterations = 5;

    public Task<CommonKnowledgeReport> UpdateAsync(EpistemicState state, IReadOnlyList<ParticipantId> group)
    {
        var members = group.Where(state.HasParticipant).ToList();
        if (members.Count == 0)
            return Task.FromResult(new CommonKnowledgeReport([], [], 0));

        // C_G(φ) = lfp X. (φ ∧ E_G(X))
        // Computed by iterating E_G^n until fixpoint:
        //   E_G^0(φ) = all propositions known by every agent (intersection of SystemKnowledge)
        //   E_G^(n+1)(φ) = those in E_G^n also present in every agent's SystemBelievesUserKnows
        //   Fixpoint = C_G

        // Step 1: E_G^1 — propositions in SystemKnowledge of EVERY group member
        // Build index: propId → representative Fact
        var factIndex = new Dictionary<string, Fact>();
        foreach (var m in members)
        {
            foreach (var f in state.GetParticipant(m).GetFacts(EpistemicLayer.SystemKnowledge))
                factIndex.TryAdd(f.Proposition.Id, f);
        }

        var surviving = factIndex.Keys
            .Where(propId => members.All(m =>
                state.GetParticipant(m).GetFacts(EpistemicLayer.SystemKnowledge)
                    .Any(f => f.Proposition.Id == propId)))
            .ToHashSet();

        tracer.LogEvent("CommonKnowledge:Fixpoint",
            $"E_G^1: {surviving.Count} propositions known by all {members.Count} agents");

        // Step 2: iterate higher-order until fixpoint
        for (var iteration = 1; iteration < MaxIterations && surviving.Count > 0; iteration++)
        {
            var nextSurviving = surviving
                .Where(propId => members.All(m =>
                    state.GetParticipant(m).GetFacts(EpistemicLayer.SystemBelievesUserKnows)
                        .Any(f => f.Proposition.Id == propId || f.InferredFromId == propId)))
                .ToHashSet();

            tracer.LogEvent("CommonKnowledge:Fixpoint",
                $"E_G^{iteration + 1}: {nextSurviving.Count} propositions survive higher-order check");

            if (nextSurviving.SetEquals(surviving))
            {
                tracer.LogEvent("CommonKnowledge:Fixpoint",
                    $"Fixpoint reached at iteration {iteration + 1}: |C_G| = {surviving.Count}");
                break;
            }

            surviving = nextSurviving;
        }

        // Step 3: materialise into ConfirmedCommon layer
        var newlyCommon  = new List<Proposition>();
        var currentCommon = new List<Proposition>();

        foreach (var propId in surviving)
        {
            if (!factIndex.TryGetValue(propId, out var fact)) continue;

            var alreadyMarked = members.Any(m =>
                state.GetParticipant(m).GetFacts(EpistemicLayer.ConfirmedCommon)
                    .Any(f => f.Proposition.Id == propId));

            if (!alreadyMarked)
            {
                foreach (var m in members)
                {
                    if (state.HasParticipant(m))
                        state.GetParticipant(m).AddFact(EpistemicLayer.ConfirmedCommon, fact);
                }
                newlyCommon.Add(fact.Proposition);
                tracer.LogEvent("CommonKnowledge:Fixpoint",
                    $"'{propId}' is in C_G via fixpoint computation");
            }

            currentCommon.Add(fact.Proposition);
        }

        return Task.FromResult(new CommonKnowledgeReport(newlyCommon, currentCommon, members.Count));
    }
}
