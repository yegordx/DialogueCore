using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Planning;

public sealed record DialoguePlan(
    DialogueAction Action,
    Proposition? TargetProposition,
    string Reasoning
);
