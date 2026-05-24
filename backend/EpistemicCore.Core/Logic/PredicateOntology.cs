namespace EpistemicCore.Core.Logic;

public sealed class PredicateOntology : IPredicateOntology
{
    private readonly Dictionary<string, PredicateMetadata> _registry = new();

    public PredicateOntology()
    {
        Register(new PredicateMetadata("LivesIn",              2, true,  ["Person", "Location"],          "Where a person resides"));
        Register(new PredicateMetadata("HasName",              2, true,  ["Person", "String"],             "Name of a person"));
        Register(new PredicateMetadata("WorksAs",              2, true,  ["Person", "Profession"],         "Occupation of a person"));
        Register(new PredicateMetadata("SpeaksLanguage",       2, false, ["Person", "Language"],           "Language spoken by a person"));
        Register(new PredicateMetadata("IsAvailableOn",        2, false, ["Person", "Day"],                "Days when a person is available"));
        Register(new PredicateMetadata("HasBudget",            2, true,  ["Person", "Amount"],             "Budget a person has"));
        Register(new PredicateMetadata("TravelsToOn",          3, true,  ["Person", "Location", "Date"],   "Travel plan: person, destination, date"));
        Register(new PredicateMetadata("PrefersAccommodation", 2, true,  ["Person", "AccommodationType"],  "Preferred accommodation type"));
        Register(new PredicateMetadata("HasInterestIn",        2, false, ["Person", "Topic"],              "Topics a person is interested in"));
        Register(new PredicateMetadata("HasCompanion",         2, false, ["Person", "Person"],             "Travel companions"));
    }

    public void Register(PredicateMetadata metadata) =>
        _registry[metadata.Name] = metadata;

    public PredicateMetadata? GetMetadata(string predicateName) =>
        _registry.GetValueOrDefault(predicateName);

    public bool IsFunctional(string predicateName) =>
        _registry.TryGetValue(predicateName, out var meta) && meta.IsFunctional;

    public IReadOnlyList<PredicateMetadata> All => _registry.Values.ToList();
}
