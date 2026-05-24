using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.LLM;

public sealed class LlmDistributedKnowledgeAggregator(
    OpenAIClient llmClient,
    IExplainabilityTracer tracer) : IDistributedKnowledgeAggregator
{
    public async Task<DistributedKnowledgeReport> AggregateAsync(
        EpistemicState state,
        IReadOnlyList<ParticipantId> group,
        string? query = null)
    {
        var members = group.Where(state.HasParticipant).ToList();

        // Collect all facts per agent
        var factsPerAgent = new Dictionary<ParticipantId, List<Proposition>>();
        foreach (var id in members)
        {
            factsPerAgent[id] = state.GetParticipant(id)
                .GetAllFacts()
                .Select(f => f.Proposition)
                .ToList();
        }

        // Unique propositions across all agents (by Id)
        var allUnique = factsPerAgent.Values
            .SelectMany(ps => ps)
            .GroupBy(p => p.Id)
            .Select(g => g.First())
            .ToList();

        var factsPerAgentCount = factsPerAgent.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Count);

        // Asymmetric: propositions known by exactly one agent
        var asymmetric = allUnique
            .Where(p => factsPerAgent.Values.Count(ps => ps.Any(f => f.Id == p.Id)) == 1)
            .ToList();

        tracer.LogEvent("DistributedKnowledge",
            $"{allUnique.Count} unique facts across {members.Count} agents");
        tracer.LogEvent("DistributedKnowledge",
            $"Asymmetric: {asymmetric.Count} facts known by only one agent");

        // LLM synthesis
        var factLines = allUnique
            .Take(20)
            .Select(p => $"- {p.Content}");
        var factsStr = string.Join("\n", factLines);
        if (string.IsNullOrEmpty(factsStr)) factsStr = "(no facts yet)";

        var systemPrompt = "You are a knowledge synthesizer. Given facts known to a group, synthesize a single coherent picture. 2-3 sentences max.";
        var userPrompt = $"Facts known to the group:\n{factsStr}\n\nQuery context: {query ?? "general synthesis"}";

        string synthesis;
        try
        {
            synthesis = await llmClient.CompleteAsync(systemPrompt, userPrompt);
        }
        catch (Exception ex)
        {
            synthesis = $"Synthesis unavailable: {ex.Message}";
        }

        tracer.LogEvent("DistributedKnowledge", $"Synthesis: {synthesis[..Math.Min(120, synthesis.Length)]}");

        // I_G: union of all agents' SystemKnowledge — facts derivable from combined group knowledge
        var implicitKnowledge = state.Participants.Values
            .SelectMany(p => p.GetFacts(EpistemicLayer.SystemKnowledge))
            .GroupBy(f => f.Proposition.Id)
            .Select(g => g.First().Proposition)
            .ToList();

        tracer.LogEvent("ImplicitKnowledge",
            $"I_G: {implicitKnowledge.Count} propositions accessible via group combination");

        return new DistributedKnowledgeReport(
            allUnique.Count, factsPerAgentCount, asymmetric, synthesis, implicitKnowledge);
    }
}
