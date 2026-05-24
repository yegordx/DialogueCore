using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public abstract record EpistemicFormula
{
    public abstract override string ToString();
}

// Atomic proposition: φ
public sealed record Atom(string PropositionId) : EpistemicFormula
{
    public override string ToString() => PropositionId;
}

// Negation: ¬φ
public sealed record Not(EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"¬{Formula}";
}

// Conjunction: φ ∧ ψ
public sealed record And(EpistemicFormula Left, EpistemicFormula Right) : EpistemicFormula
{
    public override string ToString() => $"({Left} ∧ {Right})";
}

// Disjunction: φ ∨ ψ
public sealed record Or(EpistemicFormula Left, EpistemicFormula Right) : EpistemicFormula
{
    public override string ToString() => $"({Left} ∨ {Right})";
}

// Implication: φ → ψ
public sealed record Implies(EpistemicFormula Antecedent, EpistemicFormula Consequent) : EpistemicFormula
{
    public override string ToString() => $"({Antecedent} → {Consequent})";
}

// Agent knowledge: K_a(φ)
public sealed record Knows(ParticipantId Agent, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"K_{Agent}({Formula})";
}

// Agent belief: B_a(φ)
public sealed record Believes(ParticipantId Agent, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"B_{Agent}({Formula})";
}

// Everyone knows: E_G(φ)
public sealed record EveryoneKnows(IReadOnlyList<ParticipantId> Group, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"E_{{{string.Join(",", Group)}}}({Formula})";
}

// Common knowledge: C_G(φ)
public sealed record CommonKnowledge(IReadOnlyList<ParticipantId> Group, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"C_{{{string.Join(",", Group)}}}({Formula})";
}

// Distributed knowledge: D_G(φ)
public sealed record DistributedKnowledge(IReadOnlyList<ParticipantId> Group, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"D_{{{string.Join(",", Group)}}}({Formula})";
}

// Implicit knowledge: I_G(φ) — what follows from the union of the group's knowledge
public sealed record ImplicitKnowledge(IReadOnlyList<ParticipantId> Group, EpistemicFormula Formula) : EpistemicFormula
{
    public override string ToString() => $"I_{{{string.Join(",", Group)}}}({Formula})";
}

// Conditional knowledge: K_a(φ | ψ) — agent a knows φ given ψ
public sealed record ConditionalKnowledge(
    ParticipantId Agent,
    EpistemicFormula Condition,
    EpistemicFormula Knowledge) : EpistemicFormula
{
    public override string ToString() => $"K_{Agent}({Knowledge} | {Condition})";
}

// Conditional belief: B_a^ψ(φ) — agent a believes φ given condition ψ
public sealed record ConditionalBelief(
    ParticipantId Agent,
    EpistemicFormula Condition,
    EpistemicFormula Belief) : EpistemicFormula
{
    public override string ToString() => $"B_{Agent}^({Condition})({Belief})";
}
