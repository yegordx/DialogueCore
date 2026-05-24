using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;
using EpistemicCore.Core.Planning;

namespace EpistemicCore.LLM;

public sealed class ResponseGenerator(OpenAIClient client, IExplainabilityTracer tracer) : IResponseGenerator
{
    private const int MaxFactsPerLayer = 5;
    private const int MaxRecentMessages = 6;

    private const string SystemPromptTemplate = """
        You are a helpful conversational assistant with epistemic awareness.
        You track what you know, what you believe, and what the user knows.

        Current epistemic state:
        - System knows: {systemKnowledge}
        - Believes user knows: {believesUserKnows}
        - Confirmed common knowledge: {confirmedCommon}

        Dialogue plan: {action} — {reasoning}

        Action guidelines:
        - Assert: state the relevant fact clearly
        - Ask: ask a focused question to clarify
        - Clarify: address the contradiction directly
        - Conclude: summarize what was established
        - RespondNormally: respond naturally and helpfully

        Active dialogue goals (information you still need to collect):
        {unachievedGoalsList}

        RESPONSE STRATEGY:
        - Address the user's immediate message first
        - If there are unachieved goals, naturally guide conversation toward collecting that information
        - Don't ask all questions at once — pick the most relevant next one
        - If user provided substantial info, acknowledge it before asking next

        Recent conversation:
        {recentMessages}

        IMPORTANT: Respond in the SAME language the user used in their message.
        If the user wrote in Russian — respond in Russian. If in English — in English. Never mix languages.
        """;

    public async Task<string> GenerateAsync(
        DialoguePlan plan,
        EpistemicState state,
        ParticipantId systemParticipant,
        List<string> recentMessages,
        string userMessage,
        IReadOnlyList<DialogueGoal>? activeGoals = null)
    {
        var systemKnowledge = FormatLayer(state, systemParticipant, EpistemicLayer.SystemKnowledge);
        var believesUserKnows = FormatLayer(state, systemParticipant, EpistemicLayer.SystemBelievesUserKnows);
        var confirmedCommon = FormatLayer(state, systemParticipant, EpistemicLayer.ConfirmedCommon);
        var recentContext = FormatRecentMessages(recentMessages);
        var unachievedGoalsList = FormatUnachievedGoals(activeGoals);

        var systemPrompt = SystemPromptTemplate
            .Replace("{systemKnowledge}", systemKnowledge)
            .Replace("{believesUserKnows}", believesUserKnows)
            .Replace("{confirmedCommon}", confirmedCommon)
            .Replace("{action}", plan.Action.ToString())
            .Replace("{reasoning}", plan.Reasoning)
            .Replace("{unachievedGoalsList}", unachievedGoalsList)
            .Replace("{recentMessages}", recentContext);

        tracer.LogEvent("ResponseGenerator",
            $"Generating for action={plan.Action}, reasoning='{plan.Reasoning}', unachieved goals: {unachievedGoalsList}");

        var reply = await client.CompleteAsync(systemPrompt, userMessage);

        tracer.LogEvent("ResponseGenerator", $"Generated reply: '{reply}'");
        return reply;
    }

    private static string FormatUnachievedGoals(IReadOnlyList<DialogueGoal>? goals)
    {
        if (goals is null || goals.Count == 0)
            return "none";

        var unachieved = goals.Where(g => !g.IsAchieved)
            .Select(g => $"- {g.TargetProposition.Id}: {g.TargetProposition.Content}")
            .ToList();

        return unachieved.Count == 0 ? "none (all goals achieved)" : string.Join("\n", unachieved);
    }

    private static string FormatLayer(EpistemicState state, ParticipantId participant, EpistemicLayer layer)
    {
        if (!state.HasParticipant(participant))
            return "none";

        var facts = state.GetParticipant(participant)
            .GetFacts(layer)
            .TakeLast(MaxFactsPerLayer)
            .Select(f => $"{f.Proposition.Content} [{f.Confidence}]");

        var result = string.Join("; ", facts);
        return string.IsNullOrEmpty(result) ? "none" : result;
    }

    private static string FormatRecentMessages(List<string> messages)
    {
        var recent = messages.TakeLast(MaxRecentMessages).ToList();
        return recent.Count == 0 ? "(none)" : string.Join("\n", recent);
    }
}
