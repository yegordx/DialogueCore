using System.Text.RegularExpressions;
using EpistemicCore.Api.Models;
using EpistemicCore.Core.Agents;
using EpistemicCore.Core.Engine;
using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Pipeline;

namespace EpistemicCore.Api.Mappers;

public static class ResponseMapper
{
    private static readonly HashSet<string> TracedCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "EventParser", "ApplyEvent", "Pipeline:DEL", "AnnouncementOperator",
        "InferenceEngine", "AGM", "AGM:Contract", "AGM:Expand", "AGM:Revise",
        "AGM:Postulates", "AGM:Reject", "SelectionFunction", "FormalContradiction",
        "CommonKnowledge", "CommonKnowledge:Fixpoint", "DistributedKnowledge", "ImplicitKnowledge"
    };

    public static MessageResponse Map(UnifiedTurnResult result, IReadOnlyList<ParticipantId> allParticipants)
    {
        var trace    = MapTrace(result.Trace);
        var revision = ExtractRevision(result.Trace);
        var state    = MapState(result.UpdatedState, allParticipants, result.CommonKnowledge, result.DistributedKnowledge);

        var thinking = new ThinkingDto(
            Summary: BuildThinkingSummary(result),
            Gaps: ExtractGaps(result));

        var agents = result.AgentResults
            .Select(kv => new AgentActivityDto(
                Name: kv.Key.ToString(),
                Role: GuessRole(kv.Key),
                Decision: kv.Value.MessageToGroup ?? kv.Value.Metacognition?.Reasoning ?? string.Empty))
            .ToList();

        return new MessageResponse(
            Reply: result.UserReply,
            Thinking: thinking,
            Agents: agents,
            Trace: trace,
            Revision: revision,
            State: state,
            InferenceOpsCount: result.Inference.AppliedRules.Count,
            CommonKnowledgeCount: result.CommonKnowledge.CurrentCommonKnowledge.Count);
    }

    // ── Trace ─────────────────────────────────────────────────────────────────

    private static List<FormalOperationDto> MapTrace(IReadOnlyList<TraceEntry> entries) =>
        entries
            .Where(e => TracedCategories.Any(c => e.Step.StartsWith(c, StringComparison.OrdinalIgnoreCase)))
            .Select(e =>
            {
                var (desc, formula) = SplitFormula(e.Description);
                return new FormalOperationDto(NormalizeCategory(e.Step), desc, formula);
            })
            .ToList();

    private static (string desc, string? formula) SplitFormula(string msg)
    {
        // Heuristic: if message contains a formal symbol after a separator, split it
        var separators = new[] { " — ", ": ", " = " };
        foreach (var sep in separators)
        {
            var idx = msg.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 0)
            {
                var right = msg[(idx + sep.Length)..].Trim();
                if (ContainsFormalSymbol(right))
                    return (msg[..idx].Trim(), right);
            }
        }
        return (msg, null);
    }

    private static bool ContainsFormalSymbol(string s) =>
        s.Contains('⊢') || s.Contains('φ') || s.Contains("K_") || s.Contains("B_") ||
        s.Contains("C_G") || s.Contains("D_G") || s.Contains("I_G") || s.Contains(" → ") ||
        s.Contains("∃") || s.Contains("∀") || s.Contains("¬") || s.Contains("K *");

    private static string NormalizeCategory(string step)
    {
        if (step.StartsWith("AGM", StringComparison.OrdinalIgnoreCase)) return "AGM";
        if (step.StartsWith("Pipeline:DEL", StringComparison.OrdinalIgnoreCase)) return "AnnouncementOperator";
        if (step.StartsWith("CommonKnowledge", StringComparison.OrdinalIgnoreCase)) return "CommonKnowledge";
        if (step.StartsWith("SelectionFunction", StringComparison.OrdinalIgnoreCase)) return "AGM";
        if (step.StartsWith("FormalContradiction", StringComparison.OrdinalIgnoreCase)) return "AGM";
        return step;
    }

    // ── Revision ──────────────────────────────────────────────────────────────

    private static readonly Regex RxRemoved   = new(@"Removed '([^']+)'",         RegexOptions.Compiled);
    private static readonly Regex RxSelected  = new(@"Selected '([^']+)' over '([^']+)'", RegexOptions.Compiled);
    private static readonly Regex RxRevision  = new(@"Revision:\s*(\d+)/(\d+)",   RegexOptions.Compiled);
    private static readonly Regex RxDP        = new(@"IteratedRevision \(DP\):\s*(\d+)/(\d+)", RegexOptions.Compiled);
    private static readonly Regex RxGapNum    = new(@"confidence gap \((\d+)\)",  RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static RevisionEventDto? ExtractRevision(IReadOnlyList<TraceEntry> entries)
    {
        // Signal: AgmBeliefReviser logged "conflict(s) found"
        var conflictSignal = entries.FirstOrDefault(e =>
            e.Step.Equals("AgmBeliefReviser", StringComparison.OrdinalIgnoreCase) &&
            e.Description.Contains("conflict(s) found", StringComparison.OrdinalIgnoreCase));

        if (conflictSignal is null) return null;

        // Type: check FormalContradiction entry if present, default to FunctionalConflict
        var formalEntry = entries.FirstOrDefault(e =>
            e.Step.StartsWith("FormalContradiction", StringComparison.OrdinalIgnoreCase));
        var type = formalEntry?.Description.Contains("Direct negation", StringComparison.OrdinalIgnoreCase) == true
            ? "DirectNegation"
            : "FunctionalConflict";

        // Contracted: "Removed 'X' from K via Levi identity"
        var contractEntry = entries.FirstOrDefault(e =>
            e.Step.StartsWith("AGM:Contract", StringComparison.OrdinalIgnoreCase) &&
            e.Description.Contains("via Levi identity", StringComparison.OrdinalIgnoreCase));
        var contracted = contractEntry is not null
            ? RxRemoved.Match(contractEntry.Description).Groups[1].Value
            : string.Empty;

        // Expanded (winner): "Selected 'X' over 'Y'"
        var selectionEntry = entries.FirstOrDefault(e =>
            e.Step.StartsWith("SelectionFunction", StringComparison.OrdinalIgnoreCase));
        var selMatch = selectionEntry is not null
            ? RxSelected.Match(selectionEntry.Description)
            : Match.Empty;
        var expanded = selMatch.Success ? selMatch.Groups[1].Value : string.Empty;

        // Conflict description: from FormalContradiction or built from selection
        var conflictDesc = formalEntry is not null
            ? BuildConflictDesc(formalEntry.Description)
            : (selMatch.Success
                ? $"{selMatch.Groups[1].Value} ↔ {selMatch.Groups[2].Value}"
                : conflictSignal.Description);

        // Postulates: last "Revision: N/M postulates satisfied"
        var postulatesEntry = entries.LastOrDefault(e =>
            e.Step.StartsWith("AGM:Postulates", StringComparison.OrdinalIgnoreCase) &&
            e.Description.Contains("Revision:", StringComparison.OrdinalIgnoreCase));
        var (sat, total) = postulatesEntry is not null
            ? ParseRegexFraction(RxRevision, postulatesEntry.Description, 8)
            : (0, 8);

        // DP postulates: last "IteratedRevision (DP): N/M postulates satisfied"
        var dpEntry = entries.LastOrDefault(e =>
            e.Step.StartsWith("AGM:Postulates", StringComparison.OrdinalIgnoreCase) &&
            e.Description.Contains("IteratedRevision (DP):", StringComparison.OrdinalIgnoreCase));
        var (dpSat, dpTotal) = dpEntry is not null
            ? ParseRegexFraction(RxDP, dpEntry.Description, 4)
            : (0, 0);

        // Selection reason
        var selectionReason = ExtractSelectionReason(selectionEntry?.Description ?? string.Empty);

        return new RevisionEventDto(
            Type: type,
            ConflictDescription: conflictDesc,
            LeviIdentity: "K * φ = (K − ¬φ) + φ",
            Contracted: contracted,
            Expanded: expanded,
            PostulatesSatisfied: sat,
            PostulatesTotal: total,
            DpSatisfied: dpSat > 0 ? dpSat : null,
            DpTotal: dpTotal > 0 ? dpTotal : null,
            SelectionReason: selectionReason);
    }

    private static string BuildConflictDesc(string msg)
    {
        // "Functional conflict on LivesIn: LivesIn(user,Kyiv) vs LivesIn(user,London)"
        var idx = msg.IndexOf(':');
        return idx > 0 ? msg[(idx + 1)..].Trim() : msg;
    }

    private static (int satisfied, int total) ParseRegexFraction(Regex rx, string msg, int defaultTotal)
    {
        var m = rx.Match(msg);
        if (m.Success &&
            int.TryParse(m.Groups[1].Value, out var sat) &&
            int.TryParse(m.Groups[2].Value, out var tot))
            return (sat, tot);
        return (0, defaultTotal);
    }

    private static string ExtractSelectionReason(string msg)
    {
        if (msg.Contains("more recent", StringComparison.OrdinalIgnoreCase)) return "recency";
        if (msg.Contains("confidence gap", StringComparison.OrdinalIgnoreCase))
        {
            var m = RxGapNum.Match(msg);
            return m.Success ? $"confidence gap ({m.Groups[1].Value})" : "confidence gap";
        }
        if (msg.Contains("higher confidence", StringComparison.OrdinalIgnoreCase)) return "higher confidence";
        if (msg.Contains("authority", StringComparison.OrdinalIgnoreCase)) return "authority";
        return "formal selection";
    }

    // ── State ─────────────────────────────────────────────────────────────────

    private static EpistemicStateSnapshotDto MapState(
        EpistemicState state,
        IReadOnlyList<ParticipantId> allParticipants,
        CommonKnowledgeReport commonKnowledge,
        DistributedKnowledgeReport distributedKnowledge)
    {
        var agentDtos = allParticipants
            .Where(state.HasParticipant)
            .Select(p => MapAgent(state.GetParticipant(p), p))
            .ToList();

        return new EpistemicStateSnapshotDto(
            CommonKnowledgeCount: commonKnowledge.CurrentCommonKnowledge.Count,
            DistributedKnowledgeCount: distributedKnowledge.TotalUniqueFacts,
            ImplicitKnowledgeCount: distributedKnowledge.ImplicitKnowledge.Count,
            TotalRevisions: state.TotalRevisionCount,
            Agents: agentDtos);
    }

    private static bool IsInternalFact(Fact f)
    {
        var id = f.Proposition.Id;
        return id.StartsWith("plan_planner_", StringComparison.Ordinal) ||
               id.StartsWith("research_researcher_", StringComparison.Ordinal) ||
               id.StartsWith("neg_introspect_", StringComparison.Ordinal) ||
               id.StartsWith("po_", StringComparison.Ordinal) ||
               id.StartsWith("go_", StringComparison.Ordinal) ||
               id.StartsWith("metacog_", StringComparison.Ordinal);
    }

    private static AgentStateDto MapAgent(ParticipantState ps, ParticipantId id)
    {
        var k = ps.GetFacts(EpistemicLayer.SystemKnowledge)
            .Where(f => !IsInternalFact(f))
            .Select(MapFact)
            .ToList();

        var cg = ps.GetFacts(EpistemicLayer.ConfirmedCommon)
            .Where(f => !IsInternalFact(f))
            .Select(MapFact)
            .ToList();

        var derived = ps.GetFacts(EpistemicLayer.SystemKnowledge)
            .Where(f => f.Proposition.Id.StartsWith("exists_", StringComparison.Ordinal) ||
                        f.Proposition.Id.StartsWith("forall_", StringComparison.Ordinal))
            .Select(MapFact)
            .ToList();

        return new AgentStateDto(id.ToString(), k.Count, k, cg, derived);
    }

    private static FactViewDto MapFact(Fact f) => new(
        Id: f.Proposition.Id,
        Content: f.Proposition.Content,
        PredicateNotation: f.StructuredPredicate?.ToString(),
        Confidence: f.Confidence.ToString(),
        IsRevised: false);

    public static EpistemicStateSnapshotDto BuildStateOnly(
        EpistemicState state,
        IReadOnlyList<ParticipantId> allParticipants)
    {
        var agentDtos = allParticipants
            .Where(state.HasParticipant)
            .Select(p => MapAgent(state.GetParticipant(p), p))
            .ToList();

        var cgCount = allParticipants
            .Where(state.HasParticipant)
            .SelectMany(p => state.GetParticipant(p).GetFacts(EpistemicLayer.ConfirmedCommon))
            .GroupBy(f => f.Proposition.Id)
            .Count();

        var distCount = allParticipants
            .Where(state.HasParticipant)
            .SelectMany(p => state.GetParticipant(p).GetFacts(EpistemicLayer.SystemKnowledge))
            .GroupBy(f => f.Proposition.Id)
            .Count();

        return new EpistemicStateSnapshotDto(cgCount, distCount, 0, state.TotalRevisionCount, agentDtos);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string BuildThinkingSummary(UnifiedTurnResult result)
    {
        var comm = result.AgentResults.Values.FirstOrDefault(r => r.Explanation is not null);
        if (comm?.Explanation?.Summary is { Length: > 0 } s) return s;
        var factCount = result.UpdatedState.Participants.Values
            .Sum(p => p.GetFacts(EpistemicLayer.SystemKnowledge).Count);
        return $"Processed turn. State: {factCount} facts, {result.CommonKnowledge.CurrentCommonKnowledge.Count} common, {result.Inference.AppliedRules.Count} inference rules applied.";
    }

    private static List<string> ExtractGaps(UnifiedTurnResult result)
    {
        var comm = result.AgentResults.Values.FirstOrDefault(r => r.Explanation is not null);
        return comm?.Explanation?.Gaps?.ToList() ?? [];
    }

    private static string GuessRole(ParticipantId id) => id.ToString().ToLowerInvariant() switch
    {
        "communicator" => "Communicator",
        "researcher"   => "Researcher",
        "critic"       => "Critic",
        "planner"      => "Planner",
        _              => "Agent"
    };
}
