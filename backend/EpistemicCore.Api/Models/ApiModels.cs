namespace EpistemicCore.Api.Models;

// ── Session ──────────────────────────────────────────────────────────────────
public sealed record StartSessionRequest(string? Intent = null);
public sealed record StartSessionResponse(string SessionId);

// ── Message ───────────────────────────────────────────────────────────────────
public sealed record SendMessageRequest(string Text);

public sealed record MessageResponse(
    string Reply,
    ThinkingDto Thinking,
    List<AgentActivityDto> Agents,
    List<FormalOperationDto> Trace,
    RevisionEventDto? Revision,
    EpistemicStateSnapshotDto State,
    int InferenceOpsCount,
    int CommonKnowledgeCount);

// ── Thinking ──────────────────────────────────────────────────────────────────
public sealed record ThinkingDto(string Summary, List<string> Gaps);

// ── Agents ────────────────────────────────────────────────────────────────────
public sealed record AgentActivityDto(string Name, string Role, string Decision);

// ── Formal trace ──────────────────────────────────────────────────────────────
public sealed record FormalOperationDto(string Category, string Description, string? Formula);

// ── Revision ──────────────────────────────────────────────────────────────────
public sealed record RevisionEventDto(
    string Type,
    string ConflictDescription,
    string LeviIdentity,
    string Contracted,
    string Expanded,
    int PostulatesSatisfied,
    int PostulatesTotal,
    int? DpSatisfied,
    int? DpTotal,
    string SelectionReason);

// ── Epistemic state snapshot ──────────────────────────────────────────────────
public sealed record EpistemicStateSnapshotDto(
    int CommonKnowledgeCount,
    int DistributedKnowledgeCount,
    int ImplicitKnowledgeCount,
    int TotalRevisions,
    List<AgentStateDto> Agents);

public sealed record AgentStateDto(
    string Name,
    int FactCount,
    List<FactViewDto> SystemKnowledge,
    List<FactViewDto> CommonKnowledge,
    List<FactViewDto> Derived);

public sealed record FactViewDto(
    string Id,
    string Content,
    string? PredicateNotation,
    string Confidence,
    bool IsRevised);

// ── Baseline ──────────────────────────────────────────────────────────────────
public sealed record BaselineMessageRequest(List<BaselineHistoryItem> History, string Text);
public sealed record BaselineHistoryItem(string Role, string Content);
public sealed record BaselineMessageResponse(string Reply);
