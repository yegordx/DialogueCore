namespace EpistemicCore.Core.Logic;

// Atomic formula grounded in a predicate
public sealed record PredicateAtom(Predicate Predicate) : EpistemicFormula
{
    public override string ToString() => Predicate.ToString();
}

// Existential quantifier: ∃x. φ
public sealed record Exists(string Variable, EpistemicFormula Body) : EpistemicFormula
{
    public override string ToString() => $"∃{Variable}.{Body}";
}

// Universal quantifier: ∀x. φ
public sealed record ForAll(string Variable, EpistemicFormula Body) : EpistemicFormula
{
    public override string ToString() => $"∀{Variable}.{Body}";
}
