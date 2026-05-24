namespace EpistemicCore.Core.Models;

public sealed class ParticipantState
{
    public ParticipantId Id { get; }

    // Facts grouped by epistemic layer
    private readonly Dictionary<EpistemicLayer, List<Fact>> _layers;

    public ParticipantState(ParticipantId id)
    {
        Id = id;
        _layers = Enum.GetValues<EpistemicLayer>()
            .ToDictionary(layer => layer, _ => new List<Fact>());
    }

    public IReadOnlyList<Fact> GetFacts(EpistemicLayer layer) => _layers[layer];

    public IReadOnlyDictionary<EpistemicLayer, IReadOnlyList<Fact>> AllLayers =>
        _layers.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Fact>)kv.Value);

    public void AddFact(EpistemicLayer layer, Fact fact)
    {
        var existing = _layers[layer].FirstOrDefault(f => f.Proposition.Id == fact.Proposition.Id);
        if (existing is not null)
            _layers[layer].Remove(existing);
        _layers[layer].Add(fact);
    }

    public bool RemoveFact(EpistemicLayer layer, Fact fact) =>
        _layers[layer].Remove(fact);

    public int RemoveFactById(EpistemicLayer layer, string propositionId)
    {
        var toRemove = _layers[layer].Where(f => f.Proposition.Id == propositionId).ToList();
        foreach (var f in toRemove) _layers[layer].Remove(f);
        return toRemove.Count;
    }

    public IReadOnlyList<Fact> GetAllFacts() =>
        _layers.Values.SelectMany(facts => facts).ToList();
}
