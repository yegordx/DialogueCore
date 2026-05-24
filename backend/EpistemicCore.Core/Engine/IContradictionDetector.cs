using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Engine;

public interface IContradictionDetector
{
    Task<ContradictionResult?> DetectAsync(
        EpistemicState state,
        ParticipantId participant,
        Fact incomingFact);
}

public sealed record ContradictionResult(
    Fact ExistingFact,
    Fact IncomingFact,
    float SemanticSimilarity,
    string Explanation);
